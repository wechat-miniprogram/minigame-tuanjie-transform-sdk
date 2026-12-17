using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

namespace WeChatWASM
{
    internal static class AHPProjectBuilder
    {
        private const string TAG = "[AHPProjectBuilder] ";

        // ── Entry point ────────────────────────────────────────────────────────

        internal static AHPBuildResult Build(
            string projectPath,
            string buildOutputDir,
            string expectedMainActivityClassName,
            bool cleanupProjectDir = false)
        {
            var result = new AHPBuildResult();
            result.mainActivityExpectedClassName = expectedMainActivityClassName == null
                ? string.Empty
                : expectedMainActivityClassName.Trim();

            if (!PreCheckEnv(projectPath, out string javaPath, out UnityVersionId version, out string gradlePath, out string sdkRoot, out string ndkRoot))
            {
                Debug.LogError(TAG + "Pre-check failed, aborting.");
                ShowBuildErrorDialog();
                return result;
            }

            EditorUtility.DisplayProgressBar("提示", "打包中,此过程需要较长时间,请耐心等待...", 0.5f);

            AHPTaskResult taskResult;
            try
            {
                taskResult = BuildInternal(javaPath, gradlePath, projectPath, version, sdkRoot, ndkRoot);
            }
            finally
            {
                // Stop Gradle daemon/JVM to release file handles before artifact copy / cleanup
                StopGradleDaemon(gradlePath, javaPath);

                EditorUtility.DisplayProgressBar("提示", "打包中,此过程需要较长时间,请耐心等待...", 1.0f);
                EditorUtility.ClearProgressBar();
            }

            if (!taskResult.success)
            {
                Debug.LogError(TAG + "Gradle build failed.");
                // Cleanup on failure too — no artifact to preserve
                if (cleanupProjectDir && Directory.Exists(projectPath))
                    CleanupDirectory(projectPath);
                ShowBuildErrorDialog();
                return result;
            }

            CheckMainActivity(projectPath, ref result);

            Debug.Log(TAG + "Gradle build succeeded. Copying artifact...");
            if (!Directory.Exists(buildOutputDir))
                Directory.CreateDirectory(buildOutputDir);

            string targetFileName = taskResult.outputPath.EndsWith(".aab")
                ? Path.GetFileName(taskResult.outputPath)
                : AHPPathUtils.AhpWxapkgFileName;
            // The wxapkg output name is consumed by the host integration; AAB keeps Gradle's filename.
            string targetPath = AHPPathUtils.GetOutputFilePath(buildOutputDir, targetFileName);
            long sourceBytes = 0;
            bool sourceExists = File.Exists(taskResult.outputPath);
            if (sourceExists)
            {
                try { sourceBytes = new FileInfo(taskResult.outputPath).Length; } catch { }
            }
            Debug.Log(TAG + "Artifact mv: src=" + taskResult.outputPath
                + " (exists=" + sourceExists
                + ", size=" + (sourceBytes / 1024.0 / 1024.0).ToString("F2") + " MiB)"
                + " -> dst=" + targetPath);
            try
            {
                if (File.Exists(targetPath))
                {
                    Debug.Log(TAG + "Artifact mv: destination exists, deleting first: " + targetPath);
                    File.Delete(targetPath);
                }
                File.Move(taskResult.outputPath, targetPath);
                long movedBytes = 0;
                try { movedBytes = new FileInfo(targetPath).Length; } catch { }
                Debug.Log(TAG + "Artifact mv done: dst=" + targetPath
                    + " (exists=" + File.Exists(targetPath)
                    + ", size=" + (movedBytes / 1024.0 / 1024.0).ToString("F2") + " MiB"
                    + ", srcGone=" + (!File.Exists(taskResult.outputPath)) + ")");
            }
            catch (Exception ex)
            {
                Debug.LogError(TAG + "Failed to move artifact: " + ex.Message);
                Debug.LogException(ex);
                ShowBuildErrorDialog();
                return result;
            }
            finally
            {
                // Cleanup: delete the intermediate Android project AFTER artifact has been moved out
                if (cleanupProjectDir && Directory.Exists(projectPath))
                {
                    Debug.Log(TAG + "cleanupProjectDir=true, invoking CleanupDirectory: " + projectPath);
                    CleanupDirectory(projectPath);
                    Debug.Log(TAG + "CleanupDirectory done. stillExists=" + Directory.Exists(projectPath));
                }
                else
                {
                    Debug.Log(TAG + "Cache preserved (cleanupProjectDir=" + cleanupProjectDir
                        + ", exists=" + Directory.Exists(projectPath) + "): " + projectPath);
                }
            }

            result.success = true;
            result.zipPath = targetPath;
            Debug.Log(TAG + "Build complete. Artifact: " + targetPath);
            return result;
        }

        // ── Pre-check ──────────────────────────────────────────────────────────

        private static bool PreCheckEnv(
            string projectPath,
            out string javaPath,
            out UnityVersionId version,
            out string gradlePath,
            out string sdkRoot,
            out string ndkRoot)
        {
            javaPath   = null;
            version    = default;
            gradlePath = null;
            sdkRoot    = null;
            ndkRoot    = null;

            Debug.Log(TAG + "Pre-check start. projectPath=" + projectPath);

            if (!Directory.Exists(projectPath))
            {
                Debug.LogError(TAG + "Project directory does not exist: " + projectPath);
                return false;
            }

            // Version detection
            version = GradleProjectVersion.Detect(projectPath, Application.unityVersion);
            Debug.Log(TAG + "Detected version: " + version);

            // Validate required Gradle files
            if (!File.Exists(AHPPathUtils.GetGradleRootBuildFile(projectPath)))
            {
                Debug.LogError(TAG + "Root build.gradle not found in: " + projectPath);
                return false;
            }

            // Module-level files (launcher/build.gradle, <library>/build.gradle) are intentionally
            // NOT hard-validated here. Detection is "open": GradleFilePatcher.Apply warns and skips
            // a missing target's patches, and the Gradle build decides the real outcome. This lets
            // composite / reference projects (which may have no top-level `launcher` module) proceed
            // instead of being aborted up-front. See GradleFilePatcher.Apply.

            var projConf = UnityUtil.GetEditorConf().ProjectConf;
            bool useCustomEnv = projConf != null && projConf.ahpUseCustomEnv;
            string customJdkInput = projConf != null ? (projConf.ahpCustomJdkPath ?? "").Trim() : "";
            string customSdkInput = projConf != null ? (projConf.ahpCustomSdkPath ?? "").Trim() : "";
            string customGradleInput = projConf != null ? (projConf.ahpCustomGradlePath ?? "").Trim() : "";
            Debug.Log(TAG + "[ENV] Policy: useCustomEnv=" + useCustomEnv
                + ", customJdkInput='" + customJdkInput
                + "', customSdkInput='" + customSdkInput
                + "', customGradleInput='" + customGradleInput + "'");

            // Write local.properties (sdk.dir / ndk.dir)
            string unitySdkForCompare = AHPPathUtils.ResolveAndroidToolchain(
                AHPPathUtils.AndroidToolchain.SDK,
                null,
                AndroidToolsSettingsProxy.SdkRootPath,
                "ANDROID_SDK_ROOT");
            if (!EnsureLocalProperties(
                projectPath,
                useCustomEnv ? customSdkInput : null,
                unitySdkForCompare,
                out sdkRoot,
                out ndkRoot))
                return false;

            // Resolve Java path. custom 优先，失效时回退原 3 级 fallback。
            string jdkSource;
            string jdkMissLog;
            string jdkRootPath = useCustomEnv
                ? AHPPathUtils.ResolveJdkRootWithCustom(
                    customJdkInput,
                    out jdkSource, out jdkMissLog)
                : AHPPathUtils.ResolveJdkRoot(out jdkSource, out jdkMissLog);
            javaPath = AHPPathUtils.GetJavaExecutablePath(jdkRootPath);
            Debug.Log(TAG + "JDK: " + jdkRootPath
                + " (source=" + (string.IsNullOrEmpty(jdkSource) ? "none" : jdkSource)
                + ", exists=" + Directory.Exists(jdkRootPath ?? "") + ")"
                + (string.IsNullOrEmpty(jdkMissLog) ? "" : " | skipped: " + jdkMissLog));
            Debug.Log(TAG + "[ENV] JDK resolved: customInput='" + customJdkInput
                + "', root='" + (jdkRootPath ?? "")
                + "', javaBin='" + (javaPath ?? "")
                + "', source='" + (string.IsNullOrEmpty(jdkSource) ? "none" : jdkSource) + "'");

            if (string.IsNullOrEmpty(jdkRootPath) || !Directory.Exists(jdkRootPath) || !File.Exists(javaPath))
            {
                Debug.LogError(TAG + "JDK pre-check failed."
                    + " jdkRoot='" + (jdkRootPath ?? "") + "'"
                    + ", javaBin='" + (javaPath ?? "") + "' (exists=" + File.Exists(javaPath ?? "") + ")"
                    + " | candidates: " + jdkMissLog);
                return false;
            }

            // JDK 策略：使用解析到的 JDK（最终兜底 Unity 自带 AndroidPlayer/OpenJDK），
            // 不做版本强制检查——兼容性由构建链自行处理。
            Debug.Log(TAG + "JDK: " + javaPath);

            // Resolve Gradle executable.
            // 来源优先级：custom > unity gradle > AHP 自带完整 gradle（offline dist）。
            // custom 生效条件：custom 可解析且不等于 Unity Android 环境 Gradle 信息。
            var ctx = new GradlePatchContext(version, projectPath);
            string unityGradleForCompare = null;
            if (useCustomEnv)
            {
                TryResolveUnityGradleCommandForSettings(out unityGradleForCompare, out _);
                Debug.Log(TAG + "Gradle policy active: custom > unity gradle > sdk-offline-dist. "
                    + "customInput='" + customGradleInput + "', compareBaseline='"
                    + (unityGradleForCompare ?? "(not found)") + "'");
            }
            else
            {
                Debug.Log(TAG + "Gradle policy active: unity gradle > sdk-offline-dist (custom disabled).");
            }

            string customGradlePath = null;
            string customGradleSource = null;
            string customGradleSkipReason = "";
            string resolvedGradleSource = "";
            bool customGradleEffective = useCustomEnv
                && TryResolveEffectiveCustomGradleForSettings(
                    customGradleInput,
                    unityGradleForCompare,
                    out customGradlePath,
                    out customGradleSource,
                    out customGradleSkipReason);
            Debug.Log(TAG + "[ENV] Gradle custom evaluation: enabled=" + useCustomEnv
                + ", input='" + customGradleInput
                + "', baseline='" + (unityGradleForCompare ?? "(not found)")
                + "', effective=" + customGradleEffective
                + ", resolvedCustom='" + (customGradlePath ?? "")
                + "', skipReason='" + (customGradleSkipReason ?? "") + "'");

            if (customGradleEffective)
            {
                gradlePath = customGradlePath;
                resolvedGradleSource = customGradleSource ?? "custom";
                Debug.Log(TAG + "Gradle custom source: " + customGradleSource);
                EnsureGradlewExecutable(gradlePath);
            }
            else
            {
                if (useCustomEnv && !string.IsNullOrWhiteSpace(customGradleInput))
                {
                    Debug.LogWarning(TAG + "Custom Gradle skipped (" + customGradleSkipReason
                        + "): " + DescribeCustomGradleSkipReason(customGradleSkipReason, customGradleInput, unityGradleForCompare)
                        + ", fallback to default source chain.");
                }
                gradlePath = ResolveGradleCommand(projectPath, ctx, out resolvedGradleSource);
            }
            Debug.Log(TAG + "Gradle resolved: source="
                + (string.IsNullOrEmpty(resolvedGradleSource) ? "(unknown)" : resolvedGradleSource)
                + ", command=" + (string.IsNullOrEmpty(gradlePath) ? "(empty)" : gradlePath));

            // Guard: ensure resolved path exists on disk
            if (string.IsNullOrEmpty(gradlePath) || !File.Exists(gradlePath))
            {
                Debug.LogError(TAG + "Resolved Gradle command does not exist on disk: '"
                    + (gradlePath ?? "(null)") + "'. Aborting pre-check.");
                return false;
            }

            string resolvedGradleVersion = "";
            string detectedAgpVersion = "";
            try
            {
                resolvedGradleVersion = ctx.GradleVersion;
                detectedAgpVersion = ctx.DetectedAgpVersion;
            }
            catch (Exception ex)
            {
                Debug.LogWarning(TAG + "[ENV] Failed to capture Gradle/AGP version summary: " + ex.Message);
            }
            Debug.Log(TAG + "[ENV_SUMMARY] version=" + version
                + ", useCustomEnv=" + useCustomEnv
                + ", jdkSource=" + (string.IsNullOrEmpty(jdkSource) ? "none" : jdkSource)
                + ", jdkRoot='" + (jdkRootPath ?? "")
                + "', javaBin='" + (javaPath ?? "")
                + "', sdkRoot='" + (sdkRoot ?? "")
                + "', ndkRoot='" + (ndkRoot ?? "")
                + "', gradleSource='" + (string.IsNullOrEmpty(resolvedGradleSource) ? "(unknown)" : resolvedGradleSource)
                + "', gradleCmd='" + (gradlePath ?? "")
                + "', gradleVersion='" + resolvedGradleVersion
                + "', agpVersion='" + detectedAgpVersion + "'");

            Debug.Log(TAG + "Pre-check passed.");
            return true;
        }

        // ── Core build pipeline ────────────────────────────────────────────────

        private static AHPTaskResult BuildInternal(
            string javaPath,
            string gradlePath,
            string projectPath,
            UnityVersionId version,
            string sdkRoot,
            string ndkRoot)
        {
            try
            {
                string libraryDirName      = GradleProjectVersion.GetLibraryDirName(version);
                var projConf = UnityUtil.GetEditorConf().ProjectConf;
                bool isBundle = projConf.ahpBuildOutput == AHPBuildOutput.Bundle;

                // Flat 单模块工程（app 模块=根目录、无 launcher 子模块）：assemblePluginRelease
                // task 属于 root project，产物落在 root 的 build/outputs 下；标准工程落在 launcher 下。
                var flatCtx = new GradlePatchContext(version, projectPath);
                bool isFlat = flatCtx.IsFlatAppRoot;

                // 产物搜索根目录（flat=root，标准=launcher）。产物文件名与 outputs 下的具体
                // 层级由 AGP / minigame 插件决定，可能多变（前缀含 project 名、带 -unsigned 等），
                // 因此不硬编码全路径/文件名，构建后在 outputsDir 下按扩展名+关键词自动识别。
                string artifactModuleDir = isFlat
                    ? projectPath
                    : AHPPathUtils.GetGradleModuleDirectory(
                        projectPath, AHPPathUtils.LauncherModuleName);
                string outputsDir = AHPPathUtils.GetGradleOutputsDirectory(artifactModuleDir);
                string artifactExt = isBundle ? ".aab" : ".apk";

                // Patch AndroidManifest files
                if (isFlat)
                {
                    // Flat 单模块：manifest 在 root/src/main 下。
                    FixAndroidManifest(AHPPathUtils.GetGradleRootManifest(projectPath));
                }
                else
                {
                    FixAndroidManifest(AHPPathUtils.GetGradleModuleManifest(
                        projectPath, AHPPathUtils.LauncherModuleName));
                    FixAndroidManifest(AHPPathUtils.GetGradleModuleManifest(projectPath, libraryDirName));
                }

                var ctx     = flatCtx;

                // Copy ahp-build plugin template and rewrite version bindings
                CopyAhpBuildTemplate(projectPath, ctx);

                var patcher = new GradleFilePatcher(ctx);

                patcher.Apply(GradleTargetFile.GradleProperties);
                patcher.Apply(GradleTargetFile.RootBuildGradle);
                patcher.Apply(GradleTargetFile.LauncherBuildGradle);
                patcher.Apply(GradleTargetFile.LibraryBuildGradle);
                patcher.Apply(GradleTargetFile.SettingsGradle);   // no-op when no patches registered
                patcher.Apply(GradleTargetFile.GradleWrapperProperties); // no-op for all current variants (wrapper stays as-is)

                // 构建前清理：删除 outputs 下所有目标扩展名的历史产物，避免构建后自动识别命中旧残留。
                if (Directory.Exists(outputsDir))
                {
                    foreach (var stale in Directory.GetFiles(outputsDir, "*" + artifactExt, SearchOption.AllDirectories))
                    {
                        try { File.Delete(stale); }
                        catch (Exception e) { Debug.LogWarning(TAG + "Failed to delete stale artifact " + stale + ": " + e.Message); }
                    }
                }
                EditorUtility.DisplayProgressBar("提示", "打包中,此过程需要较长时间,请耐心等待...", 0.6f);

                // Derive JAVA_HOME from javaPath: strip /bin/java(.exe) suffix,
                // then resolve macOS .jdk bundle (Contents/Home) if needed.
                string jdkHome = Regex.Replace(javaPath, @"[/\\]bin[/\\]java(\.exe)?$", "", RegexOptions.IgnoreCase);

                // Build environment variables for the Gradle subprocess.
                // ndkRoot / sdkRoot are already resolved and validated by PreCheckEnv.
                var envVars = new Dictionary<string, string>();
                envVars["JAVA_HOME"] = jdkHome;
                if (!string.IsNullOrEmpty(ndkRoot))
                    envVars["ANDROID_NDK_ROOT"] = ndkRoot;
                if (!string.IsNullOrEmpty(sdkRoot))
                    envVars["ANDROID_SDK_ROOT"] = sdkRoot;
                // Force UTF-8 for Gradle JVM output on all platforms (Windows GBK default causes garbled Chinese).
                envVars["JAVA_TOOL_OPTIONS"] = "-Dfile.encoding=UTF-8 -Dsun.stdout.encoding=UTF-8 -Dsun.stderr.encoding=UTF-8";

                Debug.Log(TAG + "Gradle env: JAVA_HOME=" + jdkHome
                    + ", ANDROID_NDK_ROOT=" + (string.IsNullOrEmpty(ndkRoot) ? "(not set)" : ndkRoot)
                    + ", ANDROID_SDK_ROOT=" + (string.IsNullOrEmpty(sdkRoot) ? "(not set)" : sdkRoot));
                EditorUtility.DisplayProgressBar("提示", "打包中,此过程需要较长时间,请耐心等待...", 0.7f);

                var stdoutLogs = new List<string>();
                var stderrLogs = new List<string>();
                string gradleTask = isBundle
                    ? "bundlePluginRelease --no-daemon --stacktrace"
                    : "assemblePluginRelease --no-daemon --stacktrace";
                Debug.Log(TAG + "[ENV] Gradle invocation: command='" + gradlePath
                    + "', task='" + gradleTask
                    + "', cwd='" + projectPath
                    + "', JAVA_HOME='" + jdkHome
                    + "', ANDROID_SDK_ROOT='" + (sdkRoot ?? "")
                    + "', ANDROID_NDK_ROOT='" + (ndkRoot ?? "") + "'");
                int gradleExitCode = RunGradleProcess(gradlePath, gradleTask,
                    projectPath, envVars, stdoutLogs, stderrLogs);

                // 必须校验退出码，残留旧产物不能判定为成功
                if (gradleExitCode != 0)
                {
                    EditorUtility.ClearProgressBar();
                    Debug.LogError(TAG + "Gradle 构建失败，退出码=" + gradleExitCode);
                    string gradleStderr = string.Join("\n", stderrLogs);
                    if (!string.IsNullOrEmpty(gradleStderr))
                        Debug.LogError(TAG + "Gradle stderr:\n" + gradleStderr);
                    if (stdoutLogs.Count > 0)
                    {
                        var gradleTail = stdoutLogs.Skip(Math.Max(0, stdoutLogs.Count - 50));
                        Debug.LogError(TAG + "Gradle stdout (last 50 lines):\n" + string.Join("\n", gradleTail));
                    }
                    return new AHPTaskResult { success = false, outputPath = "" };
                }

                EditorUtility.DisplayProgressBar("提示", "打包中,此过程需要较长时间,请耐心等待...", 0.9f);

                // 自动识别产物：在 build/outputs 下递归搜索目标扩展名文件。minigame 插件的
                // 插件产物固定落在 plugin flavor 的 release 目录（apk/plugin/release、
                // bundle/pluginRelease 等），相对路径同时含 "plugin" 与 "release"。不硬编码
                // 完整层级/文件名——文件名（前缀含 project 名、带 -unsigned 等）可能多变。
                // 加 "plugin" 关键词是为了排除 minigame 同时创建的 normal flavor release 产物。
                string outputPluginZipPath = null;
                if (Directory.Exists(outputsDir))
                {
                    var candidates = Directory.GetFiles(outputsDir, "*" + artifactExt, SearchOption.AllDirectories)
                        .Where(f =>
                        {
                            // 用相对路径做关键词判断，避免命中 outputsDir 之上路径里的关键词（如用户目录名）。
                            string rel = f.Substring(outputsDir.Length).Replace('\\', '/').ToLowerInvariant();
                            return rel.Contains("plugin") && rel.Contains("release") && !rel.Contains("debug");
                        })
                        .OrderByDescending(f => new FileInfo(f).LastWriteTimeUtc)
                        .ToList();

                    if (candidates.Count > 0)
                    {
                        outputPluginZipPath = candidates[0];
                        Debug.Log(TAG + "Artifact auto-detected: " + outputPluginZipPath
                            + " (matched " + candidates.Count + " " + artifactExt + " file(s) under " + outputsDir + ")");
                    }
                }

                if (string.IsNullOrEmpty(outputPluginZipPath) || !File.Exists(outputPluginZipPath))
                {
                    EditorUtility.ClearProgressBar();
                    string stderrStr = string.Join("\n", stderrLogs);
                    if (!string.IsNullOrEmpty(stderrStr))
                        Debug.LogError(TAG + "Gradle stderr:\n" + stderrStr);
                    if (stdoutLogs.Count > 0)
                    {
                        var tail = stdoutLogs.Skip(Math.Max(0, stdoutLogs.Count - 50));
                        Debug.LogError(TAG + "Gradle build error, stdout (last 50 lines):\n" + string.Join("\n", tail));
                    }
                    else
                    {
                        Debug.LogError(TAG + "Gradle build error, no stdout/stderr (Gradle may not have started)");
                    }
                    Debug.LogError(TAG + "Release artifact (" + artifactExt + ") not found under: " + outputsDir);
                    return new AHPTaskResult { success = false, outputPath = outputPluginZipPath ?? "" };
                }

                return new AHPTaskResult { success = true, outputPath = outputPluginZipPath };
            }
            catch (Exception ex)
            {
                EditorUtility.ClearProgressBar();
                Debug.LogError(TAG + "BuildInternal exception: " + ex);
                return new AHPTaskResult { success = false, outputPath = "" };
            }
        }

        private static void CheckMainActivity(string projectPath, ref AHPBuildResult result)
        {
            string filePath = AHPPathUtils.GetGradleShadowMainActivityFile(projectPath);
            result.mainActivityPath = filePath;

            if (!File.Exists(filePath))
            {
                result.mainActivityError = "MainActivity.txt 不存在";
                return;
            }

            try
            {
                result.mainActivityClassName = File.ReadAllText(filePath).Trim();
                if (string.IsNullOrEmpty(result.mainActivityClassName))
                {
                    result.mainActivityError = "MainActivity.txt 内容为空";
                    return;
                }
            }
            catch (Exception ex)
            {
                result.mainActivityError = "读取 MainActivity.txt 失败: " + ex.Message;
            }
        }

        // ── ahp-build template copy ─────────────────────────────────────────

        private static void CopyAhpBuildTemplate(string projectPath, GradlePatchContext ctx)
        {
            string sdkRoot = UnityUtil.GetWxSDKRootPath();
            string srcDir  = AHPPathUtils.GetSdkAhpBuildDirectory(sdkRoot);
            string dstDir  = AHPPathUtils.GetProjectAhpBuildDirectory(projectPath);

            if (!Directory.Exists(srcDir))
                throw new System.IO.FileNotFoundException(
                    TAG + "ahp-build template not found: " + srcDir);

            if (Directory.Exists(dstDir))
                Directory.Delete(dstDir, true);

            AHPPathUtils.CopyDirectoryRecursive(srcDir, dstDir,
                skipExtensions: new[] { ".meta" });

            RewriteAhpBuildVersions(dstDir, ctx);

            Debug.Log(TAG + "ahp-build template copied: " + srcDir + " -> " + dstDir
                + " (Sdk=" + ctx.SdkPluginVersion
                + ", Kotlin=" + ctx.KotlinVersion
                + ", AGP=" + ctx.DetectedAgpVersion + ")");
        }

        private static void RewriteAhpBuildVersions(string ahpBuildDir, GradlePatchContext ctx)
        {
            string buildGradlePath = AHPPathUtils.GetGradleRootBuildFile(ahpBuildDir);
            string content = File.ReadAllText(buildGradlePath);

            content = Regex.Replace(content,
                @"(AhpSdkVersion\s*=\s*)['""][^'""]*['""]",
                "${1}'" + ctx.SdkPluginVersion + "'");
            content = Regex.Replace(content,
                @"(GradlePluginKotlinVersion\s*=\s*)['""][^'""]*['""]",
                "${1}'" + ctx.KotlinVersion + "'");
            content = Regex.Replace(content,
                @"(compileOnly\s+['""]com\.android\.tools\.build:gradle:)[^'""]+(['""])",
                "${1}" + ctx.DetectedAgpVersion + "${2}");

            File.WriteAllText(buildGradlePath, content);

            // Verify substitutions
            string verified = File.ReadAllText(buildGradlePath);
            if (!verified.Contains("AhpSdkVersion = '" + ctx.SdkPluginVersion + "'"))
                throw new InvalidOperationException(TAG + "AhpSdkVersion rewrite failed in " + buildGradlePath);
            if (!verified.Contains("GradlePluginKotlinVersion = '" + ctx.KotlinVersion + "'"))
                throw new InvalidOperationException(TAG + "GradlePluginKotlinVersion rewrite failed in " + buildGradlePath);
            if (!verified.Contains("com.android.tools.build:gradle:" + ctx.DetectedAgpVersion))
                throw new InvalidOperationException(TAG + "AGP compileOnly rewrite failed in " + buildGradlePath);
        }

        // ── Gradle command resolution ────────────────────────────────────

        /// <summary>
        /// Resolves Gradle launch command. Fallback:
        /// L1 Unity-bundled gradle executable →
        /// L2 existing project gradlew →
        /// L3 Unity-bundled gradlew →
        /// L4 AHP SDK offline gradle →
        /// L5 AHP SDK gradlew template.
        /// </summary>
        private static string ResolveGradleCommand(string projectPath, GradlePatchContext ctx, out string resolvedSource)
        {
            resolvedSource = "";
            string expectedGradleVersion = "";
            try
            {
                expectedGradleVersion = ctx.GradleVersion;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{TAG}Unable to determine expected Gradle version before source selection: {ex.Message}");
            }
            Debug.Log($"{TAG}Gradle fallback resolve start: project={projectPath}"
                + $", expectedGradleVersion={(string.IsNullOrEmpty(expectedGradleVersion) ? "(unknown)" : expectedGradleVersion)}");

            // L1) Unity/Tuanjie editor-bundled Gradle executable (Unity 2022+ variant).
            string unityGradleExecutable = FindUnityBundledGradleExecutable();
            if (!string.IsNullOrEmpty(unityGradleExecutable))
            {
                string unityGradleVersion = GradlePatchContext.DetectUnityGradleVersionForSettings();
                bool versionMatches = string.IsNullOrEmpty(expectedGradleVersion)
                    || string.IsNullOrEmpty(unityGradleVersion)
                    || string.Equals(expectedGradleVersion, unityGradleVersion, StringComparison.Ordinal);
                if (versionMatches)
                {
                    resolvedSource = "Unity-bundled gradle";
                    Debug.Log($"{TAG}Gradle source hit: {resolvedSource}: {unityGradleExecutable}"
                        + ", version=" + (string.IsNullOrEmpty(unityGradleVersion) ? "(unknown)" : unityGradleVersion));
                    EnsureGradlewExecutable(unityGradleExecutable);
                    return unityGradleExecutable;
                }

                Debug.LogWarning($"{TAG}Unity-bundled gradle version mismatch: expected="
                    + expectedGradleVersion + ", actual=" + unityGradleVersion
                    + ". Falling back to gradlew.");
            }
            if (string.IsNullOrEmpty(unityGradleExecutable))
            {
                Debug.LogWarning($"{TAG}Gradle source miss: Unity-bundled gradle executable not found in current Editor AndroidPlayer.");
            }

            // L2) Existing wrapper exported with the project. This is the normal
            // fallback when Unity exposes its Gradle installation as lib/*.jar
            // without a standalone bin/gradle script.
            string projectGradlew = TryUseProjectExistingWrapper(projectPath);
            if (!string.IsNullOrEmpty(projectGradlew))
            {
                resolvedSource = "Project gradlew";
                EnsureGradlewExecutable(projectGradlew);
                return projectGradlew;
            }
            Debug.LogWarning($"{TAG}Gradle source miss: existing project gradlew is not usable.");

            // L3) Unity-bundled Gradle wrapper, if the Editor installation provides one.
            string unityWrapperDir = FindUnityBundledGradleWrapper();
            if (!string.IsNullOrEmpty(unityWrapperDir))
            {
                string unityGradlew = CopyUnityGradleWrapperToProject(projectPath, unityWrapperDir);
                if (!string.IsNullOrEmpty(unityGradlew))
                {
                    resolvedSource = "Unity-bundled gradlew";
                    EnsureGradlewExecutable(unityGradlew);
                    return unityGradlew;
                }
            }

            // L4) SDK-bundled offline Gradle distribution matching the project.
            Debug.Log($"{TAG}Gradle fallback to SDK offline dist: expectedGradleVersion="
                + (string.IsNullOrEmpty(expectedGradleVersion) ? "(unknown)" : expectedGradleVersion));
            string sdkOfflineDistDir = GetSdkBundledGradleDistDir(expectedGradleVersion);
            string offlineGradle = FindSdkBundledOfflineGradle(sdkOfflineDistDir);
            if (!string.IsNullOrEmpty(offlineGradle))
            {
                resolvedSource = "SDK-offline-dist";
                Debug.Log($"{TAG}Gradle source hit: {resolvedSource}: {offlineGradle}");
                EnsureGradlewExecutable(offlineGradle);
                return offlineGradle;
            }

            // L5) SDK 内置 wrapper 模板兜底：把 gradlew + gradle-wrapper.jar 拷进工程，
            //     distributionUrl 改写为工程期望版本，由 wrapper 走本机缓存或联网下载。
            string sdkGradlew = CopyGradleWrapperToProject(projectPath, ctx);
            if (!string.IsNullOrEmpty(sdkGradlew))
            {
                resolvedSource = "SDK gradlew";
                Debug.Log($"{TAG}Gradle source hit: {resolvedSource}: {sdkGradlew}");
                EnsureGradlewExecutable(sdkGradlew);
                return sdkGradlew;
            }

            // L4 离线发行版与 L5 wrapper 都不可用：报错终止，提示用户下载对应版本 Gradle
            ReportGradleDistMissing(expectedGradleVersion, sdkOfflineDistDir);
            return "";
        }

        /// <summary>SDK 内置离线 Gradle 发行版目录：GradleDist/gradle-{ver}/，不存在返回 null。</summary>
        private static string GetSdkBundledGradleDistDir(string gradleVersion)
        {
            if (string.IsNullOrEmpty(gradleVersion))
                return null;

            string sdkRoot = UnityUtil.GetWxSDKRootPath();
            if (string.IsNullOrEmpty(sdkRoot))
                return null;

            string distDir = AHPPathUtils.GetSdkGradleDistributionDirectory(sdkRoot, gradleVersion);
            return Directory.Exists(distDir) ? distDir : null;
        }

        /// <summary>离线 Gradle 发行版缺失时直接报错。</summary>
        private static void ReportGradleDistMissing(string gradleVersion, string distDir)
        {
            string expectedDir = distDir;
            if (string.IsNullOrEmpty(expectedDir))
            {
                string sdkRoot = UnityUtil.GetWxSDKRootPath();
                expectedDir = string.IsNullOrEmpty(sdkRoot)
                    ? "(SDK 根目录未解析)"
                    : AHPPathUtils.GetSdkGradleDistributionDirectory(sdkRoot, gradleVersion ?? "");
            }

            string versionLabel = string.IsNullOrEmpty(gradleVersion) ? "<version>" : gradleVersion;
            string message =
                $"未找到离线 Gradle 发行版 gradle-{versionLabel}，AHP 导出已终止。\n\n"
                + "处理方式：请前往微信小游戏开发者文档下载对应版本的 Gradle 发行版并解压，"
                + "然后在 AHP 设置面板的 Gradle 一栏选择解压后的 Gradle 目录"
                + "（面板需先切换为「自定义 Android 环境信息」）。\n\n"
                + "正确路径示例：\n"
                + $"  D:/gradle/gradle-{versionLabel}\n"
                + "  （该目录下应有 bin/gradle.bat 或 bin/gradle）\n\n"
                + "也可以直接解压到下面的 SDK 离线发行版目录：\n"
                + $"{expectedDir}\n\n"
                + $"inventory={DescribeSdkOfflineDistInventory()}";

            Debug.LogError($"{TAG}{message}");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog("缺少离线 Gradle 发行版", message, "确定");
            }
        }

        /// <summary>
        /// L5: 把 SDK 内置 wrapper 模板拷到工程，并按工程期望版本改写 distributionUrl。
        /// 返回 wrapper 启动脚本路径；失败返回 null。
        /// </summary>
        private static string CopyGradleWrapperToProject(string projectPath, GradlePatchContext ctx)
        {
            string templateDir = ctx.GradleWrapperTemplateDir;
            if (string.IsNullOrEmpty(templateDir))
            {
                Debug.Log($"{TAG}SDK Gradle Wrapper template not found (GradleWrapperTemplateDir is null).");
                return null;
            }

            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;

            try
            {
                // Copy wrapper scripts
                string srcGradlew    = AHPPathUtils.GetProjectGradlew(templateDir, false);
                string srcGradlewBat = AHPPathUtils.GetProjectGradlew(templateDir, true);
                string dstGradlew    = AHPPathUtils.GetProjectGradlew(projectPath, false);
                string dstGradlewBat = AHPPathUtils.GetProjectGradlew(projectPath, true);

                if (File.Exists(srcGradlew))
                    File.Copy(srcGradlew, dstGradlew, true);
                if (File.Exists(srcGradlewBat))
                    File.Copy(srcGradlewBat, dstGradlewBat, true);

                // Copy gradle-wrapper.jar
                string srcJar = AHPPathUtils.GetGradleWrapperFile(
                    templateDir, AHPPathUtils.GradleWrapperJarFileName);
                string dstWrapperDir = AHPPathUtils.GetGradleWrapperDirectory(projectPath);
                string dstJar = AHPPathUtils.GetGradleWrapperFile(
                    projectPath, AHPPathUtils.GradleWrapperJarFileName);

                if (!File.Exists(srcJar))
                {
                    Debug.LogWarning($"{TAG}gradle-wrapper.jar not found in template: {srcJar}");
                    return null;
                }

                if (!Directory.Exists(dstWrapperDir))
                    Directory.CreateDirectory(dstWrapperDir);
                File.Copy(srcJar, dstJar, true);

                // Write version-specific gradle-wrapper.properties
                string srcProps = AHPPathUtils.GetGradleWrapperFile(
                    templateDir, AHPPathUtils.GradleWrapperPropertiesFileName);
                if (!File.Exists(srcProps))
                {
                    Debug.LogWarning($"{TAG}gradle-wrapper.properties not found in template: {srcProps}");
                    return null;
                }

                string gradleVersion = ctx.GradleVersion;
                string propsContent = File.ReadAllText(srcProps);
                propsContent = Regex.Replace(
                    propsContent,
                    @"gradle-[^-]+-(all|bin)\.zip",
                    $"gradle-{gradleVersion}-$1.zip");
                string dstProps = AHPPathUtils.GetGradleWrapperFile(
                    projectPath, AHPPathUtils.GradleWrapperPropertiesFileName);
                File.WriteAllText(dstProps, propsContent);

                string wrapperPath = isWindows ? dstGradlewBat : dstGradlew;
                if (!File.Exists(wrapperPath))
                {
                    Debug.LogWarning($"{TAG}Copied wrapper script not found: {wrapperPath}");
                    return null;
                }

                Debug.Log($"{TAG}SDK Gradle Wrapper copied to project. gradleVersion={gradleVersion}, wrapper={wrapperPath}");
                return wrapperPath;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{TAG}Failed to copy Gradle Wrapper to project: {ex.Message}");
                return null;
            }
        }

        private static string DescribeSdkOfflineDistInventory()
        {
            string sdkRoot = UnityUtil.GetWxSDKRootPath();
            if (string.IsNullOrEmpty(sdkRoot))
                return "sdkRoot=(empty)";

            string distRoot = AHPPathUtils.GetSdkGradleDistRoot(sdkRoot);
            if (!Directory.Exists(distRoot))
                return "distRoot missing: " + distRoot;

            string[] dirs = Directory.GetDirectories(distRoot, AHPPathUtils.GradleDistributionGlob)
                .Select(Path.GetFileName)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            string listing = dirs.Length == 0 ? "(none)" : string.Join(", ", dirs);
            return distRoot + " => dirs: " + listing;
        }

        /// <summary>
        /// Resolves SDK-bundled offline Gradle executable from a distribution directory.
        /// </summary>
        private static string FindSdkBundledOfflineGradle(string distDir)
        {
            if (string.IsNullOrEmpty(distDir))
                return null;

            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;
            string exe = AHPPathUtils.GetGradleExecutable(
                distDir, AHPPathUtils.GetGradleExecutableName(isWindows));
            if (File.Exists(exe))
            {
                Debug.Log($"{TAG}Using SDK offline Gradle distribution: {exe}");
                return exe;
            }

            Debug.LogWarning($"{TAG}SDK offline Gradle distribution found but executable missing: {exe}");
            return null;
        }

        /// <summary>
        /// On Unix: converts CRLF→LF and sets executable permission on a shell script.
        /// No-op on Windows.
        /// </summary>
        private static void EnsureGradlewExecutable(string scriptPath)
        {
            switch (Application.platform)
            {
                case RuntimePlatform.OSXEditor:
                case RuntimePlatform.LinuxEditor:
                    // Fix CRLF line endings
                    string content = File.ReadAllText(scriptPath);
                    if (content.Contains("\r\n"))
                    {
                        content = content.Replace("\r\n", "\n");
                        File.WriteAllText(scriptPath, content);
                    }
                    // Set executable permission
                    string escaped = scriptPath.Replace("'", "'\\''");
                    UnityUtil.RunCmdWithCallback("/bin/sh", $"-c \"chmod +x '{escaped}'\"", "",
                        (int code, string result) =>
                        {
                            if (code == 1 && !string.IsNullOrEmpty(result))
                                Debug.LogWarning(TAG + "chmod +x failed: " + result);
                        });
                    break;
            }
        }

        // ── Gradle command resolution helpers ─────────────────────────────

        /// <summary>
        /// Resolves custom Gradle command path. Accepts either:
        /// 1) direct gradle executable path (gradle[.bat]);
        /// 2) Gradle home directory containing bin/gradle[.bat].
        /// Wrapper paths (gradlew[.bat]) are intentionally rejected to avoid runtime downloads.
        /// Returns null when unresolved.
        /// </summary>
        internal static string ResolveCustomGradleCommand(string customGradlePath, out string resolvedSource)
        {
            resolvedSource = null;
            if (string.IsNullOrWhiteSpace(customGradlePath))
                return null;

            string path = customGradlePath.Trim();
            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;
            string gradleExeName = AHPPathUtils.GetGradleExecutableName(isWindows);
            // 1) Direct gradle executable path.
            if (File.Exists(path))
            {
                string fileName = Path.GetFileName(path);
                bool isGradleExe = string.Equals(fileName, gradleExeName, StringComparison.OrdinalIgnoreCase);
                if (isGradleExe)
                {
                    resolvedSource = "Custom executable: " + path;
                    return path;
                }
                return null;
            }

            // 2) Directory path: Gradle home.
            if (Directory.Exists(path))
            {
            string gradleHomeCandidate = AHPPathUtils.GetGradleExecutable(path, gradleExeName);
                if (File.Exists(gradleHomeCandidate))
                {
                    resolvedSource = "Custom Gradle home: " + gradleHomeCandidate;
                    return gradleHomeCandidate;
                }
            }

            return null;
        }

        /// <summary>
        /// Resolve Unity Android 环境 Gradle 命令（不依赖 projectPath）：
        /// Unity-bundled gradle 可执行 -> SDK offline dist（兜底）。
        /// 该方法只用于设置面板的基线展示，不负责 project gradlew fallback。
        /// 返回可执行命令路径（gradle）。
        /// </summary>
        internal static bool TryResolveUnityGradleCommandForSettings(out string gradleCommandPath, out string resolvedSource)
        {
            gradleCommandPath = null;
            resolvedSource = null;

            // L1: Unity/Tuanjie bundled gradle executable (Unity 2022+ variant)
            string unityGradleExecutable = FindUnityBundledGradleExecutable();
            if (!string.IsNullOrEmpty(unityGradleExecutable))
            {
                gradleCommandPath = unityGradleExecutable;
                resolvedSource = "Unity-bundled gradle";
                return true;
            }

            // L2: SDK-bundled offline distributions（兜底）
            string sdkRoot = UnityUtil.GetWxSDKRootPath();
            if (!string.IsNullOrEmpty(sdkRoot))
            {
                string patchRoot = AHPPathUtils.GetSdkGradleDistRoot(sdkRoot);
                if (!string.IsNullOrEmpty(patchRoot) && Directory.Exists(patchRoot))
                {
                    string[] offlineDirs = Directory.GetDirectories(
                        patchRoot, AHPPathUtils.GradleDistributionGlob);
                    Array.Sort(offlineDirs, StringComparer.OrdinalIgnoreCase);
                    foreach (string dir in offlineDirs)
                    {
                        bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;
                        string exe = AHPPathUtils.GetGradleExecutable(
                            dir, AHPPathUtils.GetGradleExecutableName(isWindows));
                        if (File.Exists(exe))
                        {
                            gradleCommandPath = exe;
                            resolvedSource = "SDK-offline-dist";
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Finds Unity/Tuanjie bundled Gradle executable path (bin/gradle[.bat]).
        /// Used for Unity 2022+ variants where wrapper files may be absent.
        /// </summary>
        private static string FindUnityBundledGradleExecutable()
        {
            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;
            string gradleExeName = AHPPathUtils.GetGradleExecutableName(isWindows);

            string androidPlayerDir = AHPPathUtils.GetUnityBundledAndroidPlayerDir();
            if (string.IsNullOrEmpty(androidPlayerDir) || !Directory.Exists(androidPlayerDir))
                return null;

            // Gradle directory candidates inside AndroidPlayer
            string[] gradleCandidates = new string[]
            {
                AHPPathUtils.GetUnityGradleDirectory(androidPlayerDir),
                AHPPathUtils.GetUnityGradleTemplatesDirectory(androidPlayerDir),
                AHPPathUtils.GetDirectUnityGradleDirectory(androidPlayerDir),
            };

            foreach (string gradleDir in gradleCandidates)
            {
                if (!Directory.Exists(gradleDir))
                    continue;

                string gradleExe = AHPPathUtils.GetGradleExecutable(gradleDir, gradleExeName);
                if (File.Exists(gradleExe))
                    return gradleExe;

                try
                {
                    foreach (string subDir in Directory.GetDirectories(gradleDir))
                    {
                        string subGradleExe = AHPPathUtils.GetGradleExecutable(subDir, gradleExeName);
                        if (File.Exists(subGradleExe))
                        {
                            return subGradleExe;
                        }
                    }
                }
                catch (Exception)
                {
                    // Ignore permission / IO errors during directory enumeration
                }
            }

            return null;
        }

        /// <summary>
        /// Custom Gradle 生效条件：
        /// 1) custom 可解析成可执行命令；
        /// 2) custom 命令路径不等于 Unity Android 环境 Gradle 命令路径。
        /// </summary>
        internal static bool TryResolveEffectiveCustomGradleForSettings(
            string customGradlePath,
            string unityGradleCommandPath,
            out string resolvedCommandPath,
            out string resolvedSource,
            out string skipReason)
        {
            resolvedCommandPath = null;
            resolvedSource = null;
            skipReason = "";

            if (string.IsNullOrWhiteSpace(customGradlePath))
            {
                skipReason = "empty";
                return false;
            }

            resolvedCommandPath = ResolveCustomGradleCommand(customGradlePath, out resolvedSource);
            if (string.IsNullOrEmpty(resolvedCommandPath))
            {
                skipReason = "invalid";
                return false;
            }

            if (!string.IsNullOrEmpty(unityGradleCommandPath)
                && AHPPathUtils.IsSamePath(resolvedCommandPath, unityGradleCommandPath))
            {
                skipReason = "same-as-unity";
                resolvedCommandPath = null;
                resolvedSource = null;
                return false;
            }

            return true;
        }

        private static string DescribeCustomGradleSkipReason(
            string skipReason,
            string customGradlePath,
            string baselineGradlePath)
        {
            switch (skipReason)
            {
                case "empty":
                    return "custom 为空，按策略回退到 Unity/offline 链路";
                case "invalid":
                    return "custom 未解析到 gradle 可执行（仅支持 gradle(.bat) 或 GradleHome/bin/gradle(.bat)）: "
                        + (string.IsNullOrEmpty(customGradlePath) ? "(empty)" : customGradlePath);
                case "same-as-unity":
                    return "custom 与当前基线一致，视为无有效覆盖: "
                        + (string.IsNullOrEmpty(baselineGradlePath) ? "(baseline not found)" : baselineGradlePath);
                default:
                    return "unknown reason";
            }
        }

        /// <summary>
        /// Settings-time (pre-export) check of whether a Gradle source will be available.
        /// Returns a human-readable source description.
        /// </summary>
        internal static bool IsGradleSourceAvailableForSettings(out string resolvedSource)
        {
            resolvedSource = null;

            if (TryResolveUnityGradleCommandForSettings(out string gradleCommandPath, out string source))
            {
                resolvedSource = source + ": " + gradleCommandPath;
                return true;
            }
            return false;
        }

        // Wrapper helpers are used by ResolveGradleCommand when Unity does not
        // expose a matching standalone gradle executable.
        // Current strategy: custom > Unity gradle > project/Unity gradlew >
        // matching SDK offline gradle > SDK gradlew template.
        /// <summary>
        /// L2: validates and uses the project's own Gradle wrapper exported by Unity.
        /// Requires: launch script + wrapper jar + properties with usable distributionUrl.
        /// Returns launch script path or null.
        /// </summary>
        private static string TryUseProjectExistingWrapper(string projectPath)
        {
            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;

            string launchScript = AHPPathUtils.GetProjectGradlew(projectPath, isWindows);
            if (!File.Exists(launchScript))
            {
                Debug.Log($"{TAG}L1 miss: project launch script not found: {launchScript}");
                return null;
            }

            string wrapperJar = AHPPathUtils.GetGradleWrapperFile(
                projectPath, AHPPathUtils.GradleWrapperJarFileName);
            if (!File.Exists(wrapperJar))
            {
                Debug.Log($"{TAG}L1 miss: gradle-wrapper.jar not found in project: {wrapperJar}");
                return null;
            }

            string propsPath = AHPPathUtils.GetGradleWrapperFile(
                projectPath, AHPPathUtils.GradleWrapperPropertiesFileName);
            if (!File.Exists(propsPath))
            {
                Debug.Log($"{TAG}L1 miss: gradle-wrapper.properties not found in project: {propsPath}");
                return null;
            }

            // distributionUrl must be reachable (https/http/file with existing target).
            if (!IsProjectDistributionUrlUsable(propsPath, out string urlReason))
            {
                Debug.LogWarning($"{TAG}L1 miss: project distributionUrl unusable — {urlReason}. "
                    + "Falling back to Unity-bundled / SDK-bundled Gradle sources.");
                return null;
            }

            Debug.Log($"{TAG}L1 hit: using project's own Gradle Wrapper: {launchScript}");
            return launchScript;
        }

        /// <summary>
        /// Validates distributionUrl: accepts https/http or file:// with existing target.
        /// </summary>
        private static bool IsProjectDistributionUrlUsable(string propsPath, out string failureReason)
        {
            failureReason = null;
            try
            {
                string content = File.ReadAllText(propsPath);
                var lineMatch = Regex.Match(content,
                    @"(?m)^[ \t]*distributionUrl[ \t]*=[ \t]*(.+)$");
                if (!lineMatch.Success)
                {
                    failureReason = "no distributionUrl entry";
                    return false;
                }

                // Properties files escape colons / equals / backslashes.
                string url = lineMatch.Groups[1].Value.Trim()
                    .Replace("\\:", ":")
                    .Replace("\\=", "=")
                    .Replace("\\\\", "\\");

                if (url.StartsWith("https://") || url.StartsWith("http://"))
                    return true;

                if (url.StartsWith("file:"))
                {
                    string localPath = ConvertFileUriToLocalPath(url);
                    if (string.IsNullOrEmpty(localPath))
                    {
                        failureReason = "unparseable file:// URL: " + url;
                        return false;
                    }
                    if (File.Exists(localPath))
                        return true;

                    failureReason = "file:// target not found: " + localPath;
                    return false;
                }

                failureReason = "unsupported scheme: " + url;
                return false;
            }
            catch (Exception ex)
            {
                failureReason = "exception: " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Converts file:// URI to local path. Returns null on failure.
        /// </summary>
        private static string ConvertFileUriToLocalPath(string url)
        {
            string body;
            if (url.StartsWith("file:///"))
                body = url.Substring("file:///".Length);
            else if (url.StartsWith("file://"))
                body = url.Substring("file://".Length);
            else
                return null;

            // Decode common percent-encodings.
            body = body.Replace("%20", " ").Replace("%25", "%");

            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;
            if (!isWindows && !body.StartsWith("/"))
                body = "/" + body;

            return body;
        }

        /// <summary>Finds Unity/Tuanjie bundled Gradle wrapper directory.</summary>
        private static string FindUnityBundledGradleWrapper()        {
            string androidPlayerDir = AHPPathUtils.GetUnityBundledAndroidPlayerDir();
            if (string.IsNullOrEmpty(androidPlayerDir) || !Directory.Exists(androidPlayerDir))
                return null;

            // Gradle directory candidates inside AndroidPlayer
            string[] gradleCandidates = new string[]
            {
                AHPPathUtils.GetUnityGradleDirectory(androidPlayerDir),
                AHPPathUtils.GetUnityGradleTemplatesDirectory(androidPlayerDir),
                AHPPathUtils.GetDirectUnityGradleDirectory(androidPlayerDir),
            };

            foreach (string gradleDir in gradleCandidates)
            {
                if (!Directory.Exists(gradleDir))
                    continue;

                // Check wrapper directly in this directory
                if (HasGradleWrapper(gradleDir))
                    return gradleDir;

                // Unity 2021 variant: nested sub-directory (e.g. gradle-6.7.1/)
                try
                {
                    foreach (string subDir in Directory.GetDirectories(gradleDir))
                    {
                        if (HasGradleWrapper(subDir))
                            return subDir;
                    }
                }
                catch (Exception)
                {
                    // Ignore permission / IO errors during directory enumeration
                }
            }

            return null;
        }

        /// <summary>Checks directory has gradlew + wrapper jar + properties.</summary>
        private static bool HasGradleWrapper(string dir)
        {
            string launchScript = Application.platform == RuntimePlatform.WindowsEditor
                ? AHPPathUtils.GetProjectGradlew(dir, true)
                : AHPPathUtils.GetProjectGradlew(dir, false);
            return File.Exists(launchScript)
                && File.Exists(AHPPathUtils.GetGradleWrapperFile(
                    dir, AHPPathUtils.GradleWrapperJarFileName))
                && File.Exists(AHPPathUtils.GetGradleWrapperFile(
                    dir, AHPPathUtils.GradleWrapperPropertiesFileName));
        }

        /// <summary>Copies Unity-bundled wrapper to project. Returns path or null.</summary>
        private static string CopyUnityGradleWrapperToProject(string projectPath, string wrapperDir)
        {
            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;

            try
            {
                // Copy wrapper scripts
                string srcGradlew    = AHPPathUtils.GetProjectGradlew(wrapperDir, false);
                string srcGradlewBat = AHPPathUtils.GetProjectGradlew(wrapperDir, true);
                string dstGradlew    = AHPPathUtils.GetProjectGradlew(projectPath, false);
                string dstGradlewBat = AHPPathUtils.GetProjectGradlew(projectPath, true);

                if (File.Exists(srcGradlew))
                    File.Copy(srcGradlew, dstGradlew, true);
                if (File.Exists(srcGradlewBat))
                    File.Copy(srcGradlewBat, dstGradlewBat, true);

                // Copy wrapper artifacts
                string srcJar = AHPPathUtils.GetGradleWrapperFile(
                    wrapperDir, AHPPathUtils.GradleWrapperJarFileName);
                string srcProps = AHPPathUtils.GetGradleWrapperFile(
                    wrapperDir, AHPPathUtils.GradleWrapperPropertiesFileName);
                string dstWrapperDir = AHPPathUtils.GetGradleWrapperDirectory(projectPath);

                if (!Directory.Exists(dstWrapperDir))
                    Directory.CreateDirectory(dstWrapperDir);

                File.Copy(srcJar, AHPPathUtils.GetGradleWrapperFile(
                    projectPath, AHPPathUtils.GradleWrapperJarFileName), true);
                string dstPropsPath = AHPPathUtils.GetGradleWrapperFile(
                    projectPath, AHPPathUtils.GradleWrapperPropertiesFileName);
                File.Copy(srcProps, dstPropsPath, true);

                // distributionUrl must be downloadable; otherwise use SDK fallback.
                if (!IsDistributionUrlDownloadable(dstPropsPath))
                {
                    Debug.LogWarning($"{TAG}Unity bundled wrapper distributionUrl is not "
                        + "a downloadable https:// URL (likely file:/// or relative path). "
                        + "Falling back to SDK-bundled wrapper.");
                    return null;
                }

                string wrapperPath = isWindows ? dstGradlewBat : dstGradlew;
                if (!File.Exists(wrapperPath))
                {
                    Debug.LogWarning($"{TAG}Unity wrapper script not found after copy: {wrapperPath}");
                    return null;
                }

                Debug.Log($"{TAG}Unity bundled Gradle Wrapper copied to project. source={wrapperDir}, wrapper={wrapperPath}");
                return wrapperPath;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{TAG}Failed to copy Unity Gradle Wrapper: {ex.Message}");
                return null;
            }
        }

        /// <summary>Checks distributionUrl is a downloadable https:// URL.</summary>
        private static bool IsDistributionUrlDownloadable(string propsPath)
        {
            try
            {
                if (!File.Exists(propsPath))
                    return false;

                string content = File.ReadAllText(propsPath);
                // Properties files escape colons: https\://  file\:///  etc.
                var lineMatch = Regex.Match(content,
                    @"(?m)^[ \t]*distributionUrl[ \t]*=[ \t]*(.+)$");
                if (!lineMatch.Success)
                    return false;

                string url = lineMatch.Groups[1].Value.Trim();
                // Unescape properties format: \: → :  \= → =  \\ → \
                url = url.Replace("\\:", ":").Replace("\\=", "=").Replace("\\\\", "\\");

                // Accept only https:// URLs (http:// technically works but shouldn't appear)
                if (url.StartsWith("https://") || url.StartsWith("http://"))
                    return true;

                Debug.LogWarning($"{TAG}distributionUrl is not downloadable: {url}");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{TAG}Failed to validate distributionUrl in {propsPath}: {ex.Message}");
                return false;
            }
        }

        // ── Gradle process execution ────────────────────────────────────────

        /// <summary>Runs Gradle via Process with env vars. Returns the process exit code; -1 when the process could not be started.</summary>
        private static int RunGradleProcess(
            string gradlePath,
            string gradleArgs,
            string workDir,
            Dictionary<string, string> envVars,
            List<string> stdoutLogs,
            List<string> stderrLogs)
        {
            var psi = new System.Diagnostics.ProcessStartInfo();
            string processFileName = gradlePath;
            string processArguments = gradleArgs ?? "";
            bool isWindowsBatch = Application.platform == RuntimePlatform.WindowsEditor
                && string.Equals(Path.GetExtension(gradlePath), ".bat", StringComparison.OrdinalIgnoreCase);
            if (isWindowsBatch)
            {
                // CreateProcess cannot directly execute a .bat file with
                // UseShellExecute=false. Keep shell execution disabled so the
                // injected environment variables and redirected output work.
                processFileName = Environment.GetEnvironmentVariable("ComSpec");
                if (string.IsNullOrEmpty(processFileName))
                    processFileName = "cmd.exe";
                processArguments = "/d /s /c \"\"" + gradlePath + "\" "
                    + processArguments + "\"";
            }
            psi.FileName = processFileName;
            psi.Arguments = processArguments;
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = System.Text.Encoding.UTF8;
            psi.StandardErrorEncoding = System.Text.Encoding.UTF8;
            if (!string.IsNullOrEmpty(workDir))
                psi.WorkingDirectory = workDir;

            // Set environment variables on the child process.
            if (envVars != null)
            {
                foreach (var kvp in envVars)
                {
                    if (psi.EnvironmentVariables.ContainsKey(kvp.Key))
                        psi.EnvironmentVariables[kvp.Key] = kvp.Value;
                    else
                        psi.EnvironmentVariables.Add(kvp.Key, kvp.Value);
                }
            }

            Debug.Log(TAG + "RunGradleProcess: " + processFileName + " " + processArguments
                + " (target=" + gradlePath + ")"
                + (string.IsNullOrEmpty(workDir) ? "" : " (cwd=" + workDir + ")"));

            var p = System.Diagnostics.Process.Start(psi);
            if (p == null)
            {
                Debug.LogError(TAG + "Failed to start Gradle process: " + processFileName);
                return -1;
            }

            // Async read for both stdout and stderr to avoid pipe deadlock.
            p.OutputDataReceived += (sender, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    if (stdoutLogs != null)
                        stdoutLogs.Add(e.Data);
                    string msg = TAG + "[Gradle] " + e.Data;
                    if (e.Data.Contains("FAILURE") || e.Data.Contains("ERROR")
                        || e.Data.StartsWith("e: ") || e.Data.StartsWith("E/"))
                        Debug.LogError(msg);
                    else if (e.Data.Contains("WARNING") || e.Data.Contains("WARN")
                        || e.Data.StartsWith("w: ") || e.Data.StartsWith("W/"))
                        Debug.LogWarning(msg);
                    else
                        Debug.Log(msg);
                }
            };
            p.ErrorDataReceived += (sender, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    if (stderrLogs != null)
                        stderrLogs.Add(e.Data);
                    string msg = TAG + "[Gradle] " + e.Data;
                    if (e.Data.Contains("FAILURE") || e.Data.Contains("ERROR")
                        || e.Data.StartsWith("e: ") || e.Data.StartsWith("E/"))
                        Debug.LogError(msg);
                    else if (e.Data.Contains("WARNING") || e.Data.Contains("WARN")
                        || e.Data.StartsWith("w: ") || e.Data.StartsWith("W/"))
                        Debug.LogWarning(msg);
                    else
                        Debug.Log(msg);
                }
            };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            p.WaitForExit();
            int exitCode;
            try
            {
                exitCode = p.ExitCode;
            }
            finally
            {
                p.Close();
            }
            Debug.Log(TAG + "RunGradleProcess exit code: " + exitCode);
            return exitCode;
        }

        // ── Gradle daemon stop + directory cleanup ──────────────────────────

        /// <summary>Stops Gradle daemon to release file handles before cleanup.</summary>
        private static void StopGradleDaemon(string gradlePath, string javaPath)
        {
            try
            {
                string jdkHome = Regex.Replace(javaPath, @"[/\\]bin[/\\]java(\.exe)?$", "", RegexOptions.IgnoreCase);
                var envVars = new Dictionary<string, string>();
                envVars["JAVA_HOME"] = jdkHome;
                envVars["JAVA_TOOL_OPTIONS"] = "-Dfile.encoding=UTF-8 -Dsun.stdout.encoding=UTF-8 -Dsun.stderr.encoding=UTF-8";
                RunGradleProcess(gradlePath, "--stop", null, envVars, null, null);
            }
            catch (Exception ex)
            {
                // Non-fatal: if stop fails, cleanup will still retry
                Debug.LogWarning(TAG + "Failed to stop Gradle daemon: " + ex.Message);
            }
        }

        /// <summary>Deletes directory with native-command retry for transient locks.</summary>
        private static void CleanupDirectory(string dirPath)
        {
            Debug.Log(TAG + "CleanupDirectory: " + dirPath);
            try
            {
                Directory.Delete(dirPath, true);
            }
            catch (DirectoryNotFoundException)
            {
                // Already gone — fine
            }
            catch (Exception)
            {
                // Transient lock / long path / access denied — retry via native command
                Debug.LogWarning(TAG + "Retrying cleanup via native command: " + dirPath);
                try
                {
                    string shell, args;
                    switch (Application.platform)
                    {
                        case RuntimePlatform.OSXEditor:
                        case RuntimePlatform.LinuxEditor:
                            shell = "/bin/sh";
                            string escaped = dirPath.Replace("'", "'\\''");
                            args = $"-c \"rm -rf '{escaped}'\"";
                            break;
                        default:
                            shell = "cmd.exe";
                            args = "/c rd /s /q \"" + dirPath + "\"";
                            break;
                    }
                    using (var p = new System.Diagnostics.Process())
                    {
                        p.StartInfo.FileName = shell;
                        p.StartInfo.Arguments = args;
                        p.StartInfo.UseShellExecute = false;
                        p.StartInfo.CreateNoWindow = true;
                        p.Start();
                        p.WaitForExit(30000);
                    }
                }
                catch (Exception ex2)
                {
                    Debug.LogWarning(TAG + "Failed to cleanup directory: " + ex2.Message);
                }
            }
        }

        // ── AndroidManifest helper ─────────────────────────────────────────────

        /// <summary>Sets extractNativeLibs="false" on the application element.</summary>
        private static void FixAndroidManifest(string manifestPath)
        {
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning(TAG + "AndroidManifest.xml not found, skipping: " + manifestPath);
                return;
            }
            XDocument doc = XDocument.Parse(File.ReadAllText(manifestPath));
            XNamespace ns  = doc.Root.GetNamespaceOfPrefix("android")
                             ?? "http://schemas.android.com/apk/res/android";
            XElement app   = doc.Descendants("application").FirstOrDefault();
            if (app != null)
            {
                var attr = app.Attributes().FirstOrDefault(
                    a => a.Name.Namespace == ns && a.Name.LocalName == "extractNativeLibs");
                if (attr != null) attr.Value = "false";
                else app.SetAttributeValue(ns + "extractNativeLibs", "false");
            }
            File.WriteAllText(manifestPath, doc.ToString());
        }

        // ── local.properties helper ────────────────────────────────────────────

        private static bool EnsureLocalProperties(
            string projectPath,
            string customSdkPath,
            string unitySdkPathForCompare,
            out string resolvedSdkDir,
            out string resolvedNdkDir)
        {
            resolvedSdkDir = "";
            resolvedNdkDir = "";
            string localPropertiesPath = AHPPathUtils.GetGradleLocalPropertiesFile(projectPath);
            string sdkDir = "";
            string ndkDir = "";
            string sdkSource = "";
            string ndkSource = "";
            string localPropsSdkRaw = "";
            string localPropsNdkRaw = "";
            Debug.Log(TAG + "[ENV] SDK/NDK resolve start: localPropertiesPath=" + localPropertiesPath
                + ", customSdkInput='" + (customSdkPath ?? "")
                + "', unitySdkBaseline='" + (unitySdkPathForCompare ?? "") + "'");

            // ── Step 1: scan existing local.properties ──
            if (File.Exists(localPropertiesPath))
            {
                ReadLocalProperties(localPropertiesPath, out sdkDir, out ndkDir);
                localPropsSdkRaw = sdkDir;
                localPropsNdkRaw = ndkDir;
                if (sdkDir.Length > 0 && !Directory.Exists(sdkDir))
                {
                    Debug.LogWarning(TAG + "sdk.dir in local.properties not found, discarded: " + sdkDir);
                    sdkDir = "";
                }
                if (ndkDir.Length > 0 && !Directory.Exists(ndkDir))
                {
                    Debug.LogWarning(TAG + "ndk.dir in local.properties not found, discarded: " + ndkDir);
                    ndkDir = "";
                }
                if (ndkDir.Length > 0)
                {
                    ndkSource = AHPPathUtils.LocalPropertiesFileName;
                }
            }
            else
            {
                Debug.Log(TAG + "[ENV] local.properties not found, will resolve sdk/ndk from policy.");
            }

            // ── Step 2: resolve SDK (strict precedence: custom > local.properties > fallback chain) ──
            string customSdk = (customSdkPath ?? "").Trim();
            bool customSdkExists = !string.IsNullOrEmpty(customSdk) && Directory.Exists(customSdk);
            bool customSdkEffective = customSdkExists
                && (string.IsNullOrEmpty(unitySdkPathForCompare)
                    || !AHPPathUtils.IsSamePath(customSdk, unitySdkPathForCompare));

            if (customSdkEffective)
            {
                sdkDir = customSdk;
                sdkSource = "custom";
            }
            else if (sdkDir.Length > 0)
            {
                // local.properties is only used when custom is empty/invalid.
                sdkSource = AHPPathUtils.LocalPropertiesFileName;
            }
            else
            {
                if (!string.IsNullOrEmpty(customSdk))
                {
                    string reason = customSdkExists ? "same as unity" : "not found";
                    Debug.LogWarning(TAG + "custom SDK skipped (" + reason + "), fallback to default chain: " + customSdk);
                }

                sdkDir = AHPPathUtils.ResolveAndroidToolchain(
                    AHPPathUtils.AndroidToolchain.SDK,
                    null,
                    AndroidToolsSettingsProxy.SdkRootPath,
                    "ANDROID_SDK_ROOT",
                    out sdkSource);
            }
            Debug.Log(TAG + "[ENV] SDK resolved: source=" + (string.IsNullOrEmpty(sdkSource) ? "none" : sdkSource)
                + ", value='" + (sdkDir ?? "")
                + "', customEffective=" + customSdkEffective
                + ", customExists=" + customSdkExists
                + ", localPropertiesSdkRaw='" + localPropsSdkRaw + "'");

            if (sdkDir.Length < 1 || !Directory.Exists(sdkDir))
            {
                Debug.LogError(TAG + "Android SDK path invalid: '" + sdkDir + "' (exists=" + Directory.Exists(sdkDir ?? "") + ")"
                    + " | candidates: custom='" + (customSdkPath ?? "")
                    + "', Unity='" + (AndroidToolsSettingsProxy.SdkRootPath ?? "")
                    + "', bundled='" + AHPPathUtils.GetUnityBundledAndroidPlayerDir() + "/SDK'");
                return false;
            }

            // ── Step 3: resolve NDK ──
            if (ndkDir.Length < 1)
            {
                ndkDir = AHPPathUtils.ResolveAndroidToolchain(
                    AHPPathUtils.AndroidToolchain.NDK,
                    null,
                    AndroidToolsSettingsProxy.NdkRootPath,
                    "ANDROID_NDK_ROOT",
                    out ndkSource);
            }
            Debug.Log(TAG + "[ENV] NDK resolved: source=" + (string.IsNullOrEmpty(ndkSource) ? "none" : ndkSource)
                + ", value='" + (ndkDir ?? "")
                + "', localPropertiesNdkRaw='" + localPropsNdkRaw + "'");
            if (ndkDir.Length < 1 || !Directory.Exists(ndkDir))
            {
                Debug.LogError(TAG + "Android NDK path invalid: '" + ndkDir + "' (exists=" + Directory.Exists(ndkDir ?? "") + ")"
                    + " | candidates: Unity='" + (AndroidToolsSettingsProxy.NdkRootPath ?? "")
                    + "', bundled='" + AHPPathUtils.GetUnityBundledAndroidPlayerDir() + "/NDK'");
                return false;
            }

            Debug.Log(TAG + "SDK: " + sdkDir + " | NDK: " + ndkDir
                + " (sdkSource=" + sdkSource + ", ndkSource=" + ndkSource + ")");

            // Normalize paths for local.properties (resolves relative segments + forward slashes)
            string sdkDirNorm = AHPPathUtils.NormalizePathForProperties(sdkDir);
            string ndkDirNorm = AHPPathUtils.NormalizePathForProperties(ndkDir);

            // Always write ndk.dir — LibraryFixIl2CppBuildPatch will comment out ndkPath,
            // getNdkDir() reads ndk.dir from local.properties.
            Debug.Log(TAG + "Writing local.properties: sdk.dir=" + sdkDirNorm + ", ndk.dir=" + ndkDirNorm);

            // Output the validated (non-normalized) paths for the caller to pass
            // to the Gradle subprocess as environment variables.
            resolvedSdkDir = sdkDir;
            resolvedNdkDir = ndkDir;

            return WriteLocalProperties(localPropertiesPath, sdkDirNorm, ndkDirNorm);
        }

        private static void ReadLocalProperties(string path, out string sdkDir, out string ndkDir)
        {
            sdkDir = "";
            ndkDir = "";
            foreach (string raw in File.ReadAllText(path).Trim().Split(new char[] { '\n' }, StringSplitOptions.None))
            {
                string line = raw.Trim();
                if (line.StartsWith("#")) continue;
                string[] parts = line.Split(new char[] { '=' }, 2);
                if (parts.Length < 2) continue;
                string key = parts[0].Trim().ToLower();
                // Java properties escape: \\ → \, \: → :, \= → =, \# → #, \! → !
                string val = parts[1].Trim()
                    .Replace("\\\\", "\x00")  // placeholder to avoid double-unescape
                    .Replace("\\:", ":")
                    .Replace("\\=", "=")
                    .Replace("\\#", "#")
                    .Replace("\\!", "!")
                    .Replace("\x00", "\\");
                if      (key == "sdk.dir") sdkDir = val;
                else if (key == "ndk.dir") ndkDir = val;
                if (sdkDir.Length > 0 && ndkDir.Length > 0) break;
            }
        }

        private static bool WriteLocalProperties(string path, string sdkDir, string ndkDir)
        {
            var lines = new List<string>();
            if (File.Exists(path))
            {
                foreach (string raw in File.ReadAllText(path).Trim().Split(new char[] { '\n' }, StringSplitOptions.None))
                {
                    string lower = raw.Trim().ToLower();
                    if (!lower.StartsWith("sdk.dir") && !lower.StartsWith("ndk.dir"))
                        lines.Add(raw);
                }
            }
            lines.Add("sdk.dir=" + sdkDir);
            if (ndkDir.Length > 0)
                lines.Add("ndk.dir=" + ndkDir);
            try
            {
                File.WriteAllText(path, string.Join("\n", lines));
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError(TAG + "Failed to write local.properties: " + ex.Message);
                Debug.LogException(ex);
                return false;
            }
        }

        // ── Dialog helper ──────────────────────────────────────────────────────

        private static void ShowBuildErrorDialog()
        {
            // batch mode（CI 无头构建）下 EditorUtility.DisplayDialog 非法，会抛
            // "This should not be called in batch mode"。错误已打到 console/日志，直接跳过弹窗。
            if (Application.isBatchMode)
                return;
            EditorUtility.DisplayDialog("构建失败", "构建失败，请检查控制台日志输出", "确定");
        }

        // ── Result types ───────────────────────────────────────────────────────

        internal struct AHPBuildResult
        {
            public bool   success;
            public string zipPath;
            public string mainActivityExpectedClassName;
            public string mainActivityPath;
            public string mainActivityClassName;
            public string mainActivityError;
        }

        private struct AHPTaskResult
        {
            public bool   success;
            public string outputPath;
        }
    }
}
