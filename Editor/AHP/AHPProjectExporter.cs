using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace WeChatWASM
{
    /// <summary>
    /// AHP build Phase 1: PreCheck → BuildPlayer → export Android Gradle project.
    /// Phase 2 (Gradle patching + assemblePluginRelease) → AHPProjectBuilder.
    /// </summary>
    public static class AHPProjectExporter
    {
        private const string TAG = "[AHPProjectExporter] ";
        // All generated output/cache directory names are lowercase so exports
        // behave consistently on case-sensitive and case-insensitive filesystems.
        /// <summary>
        /// Export the Unity project as an Android Gradle project folder.
        /// NOTE: Does NOT call SwitchActiveBuildTarget on success — caller (ExportAHP) must call
        /// RestoreBuildTarget() after the full AHP pipeline (including Gradle build) completes,
        /// to avoid clearing Console logs that are needed for Gradle error diagnosis.
        /// </summary>
        public static bool ExportAndroidProjectFolder(
            out bool isCancelBuild,
            out string outputPath)
        {
            isCancelBuild = false;
            outputPath    = "";

            if (!PreCheckPlayerSettings(out var preCheckWarnings))
                return false;

            // 导出前提示将被强制设置的 PlayerSettings 选项
            if (preCheckWarnings.Count > 0)
            {
                foreach (var w in preCheckWarnings)
                    Debug.LogWarning(TAG + w);

                if (!Application.isBatchMode)
                    ShowPreCheckWarningDialog(preCheckWarnings);
            }

            outputPath = GetApkOutputPath();
            UnityUtil.DelectDir(outputPath);

            if (!Application.isBatchMode && !ShowConfirmDialog(outputPath))
            {
                isCancelBuild = true;
                return false;
            }

            if (!CreateDirectoryIfNotExists(Path.GetDirectoryName(outputPath)))
                return false;

            s_savedTarget              = EditorUserBuildSettings.activeBuildTarget;
            s_savedTargetGroup         = BuildPipeline.GetBuildTargetGroup(s_savedTarget);
            s_hasSavedTarget           = true;
            var savedStripEngineCode     = PlayerSettings.stripEngineCode;
            var savedExportGradleProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            var envBackup                = BackupAndroidEnvVars();

            bool buildOk = false;
            try
            {
                SetupPlayerForAndroid();
                BuildOptions buildOptions = GetBuildPipelineOptions(BuildOptions.CompressWithLz4);
                buildOk = StartBuild(outputPath, buildOptions, out isCancelBuild);
                return buildOk;
            }
            finally
            {
                // Restore process env vars (NDK/SDK/JDK). AndroidExternalToolsSettings is never modified.
                // PreCheck auto-fixes (optimizedFramePacing, ARM64, IL2CPP) are NOT restored — AHP mandatory.
                RestoreAndroidEnvVars(envBackup);

                PlayerSettings.stripEngineCode = savedStripEngineCode;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = savedExportGradleProject;

                // SwitchActiveBuildTarget is deliberately NOT called here.
                // It triggers domain reload which clears Console — wiping patch/env logs
                // needed for diagnosing Gradle build failures in the next phase.
                // Caller must invoke RestoreBuildTarget() after the full pipeline completes.
            }
        }

        // ── Deferred platform restore ──────────────────────────────────────────

        private static BuildTarget      s_savedTarget;
        private static BuildTargetGroup s_savedTargetGroup;
        private static bool             s_hasSavedTarget;

        /// <summary>
        /// Restore the original build target after the full AHP pipeline completes.
        /// Must be called by ExportAHP at the very end (success or failure) to avoid
        /// clearing Console logs during intermediate Gradle build steps.
        /// On failure: skip switch to keep error logs visible.
        /// </summary>
        public static void RestoreBuildTarget(bool pipelineSuccess)
        {
            if (!s_hasSavedTarget)
                return;
            s_hasSavedTarget = false;

            if (pipelineSuccess && s_savedTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(s_savedTargetGroup, s_savedTarget);
            }
        }

        // ── PlayerSettings pre-check ───────────────────────────────────────────

        /// <summary>
        /// Validates and auto-fixes PlayerSettings incompatible with AHP.
        /// Produces per-item human-readable warnings via out parameter.
        /// Returns false if any blocking issue is found.
        /// 先只读校验阻断项，通过后才改写 PlayerSettings。
        /// </summary>
        private static bool PreCheckPlayerSettings(out List<string> warnings)
        {
            var autoFixed = new List<string>();
            var errors    = new List<string>();
            warnings = new List<string>();

            // 只读校验（阻断项）
            CheckActiveInputHandling(warnings, errors);
            if (errors.Count > 0)
            {
                ReportPreCheckResult(false, autoFixed, errors);
                return false;
            }

            // 自动修正（非阻断项，会改写 PlayerSettings）

            // Item 1 — Optimized Frame Pacing
            if (PlayerSettings.Android.optimizedFramePacing)
            {
                warnings.Add("1. Optimized Frame Pacing: 当前=开启 → 导出时强制=关闭");
                PlayerSettings.Android.optimizedFramePacing = false;
                autoFixed.Add("Optimized Frame Pacing → 已自动关闭（AHP 帧调度由微信宿主控制）");
            }

            // Item 2 — Target Architectures
            if (PlayerSettings.Android.targetArchitectures != UnityEditor.AndroidArchitecture.ARM64)
            {
                var before = PlayerSettings.Android.targetArchitectures;
                warnings.Add($"2. Target Architectures: 当前={before} → 导出时强制=ARM64");
                PlayerSettings.Android.targetArchitectures = UnityEditor.AndroidArchitecture.ARM64;
                autoFixed.Add($"Target Architecture → 已自动切换为 ARM64（AHP 只支持 ARM64，原值 {before}）");
            }

            // Item 3 — Graphics APIs (remove Vulkan)
            {
                var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
                bool hasVulkan = System.Array.Exists(apis, a => a == GraphicsDeviceType.Vulkan);
                if (hasVulkan)
                {
                    string currentApis = string.Join(", ", apis);
                    var filtered = System.Array.FindAll(apis, a => a != GraphicsDeviceType.Vulkan);
                    if (filtered.Length == 0)
                        filtered = new[] { GraphicsDeviceType.OpenGLES3 };
                    warnings.Add($"3. Graphics APIs: 当前={currentApis} → 导出时强制=OpenGLES3（禁用Vulkan）");
                    PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, filtered);
                    autoFixed.Add($"Graphics APIs → 已自动移除 Vulkan（AHP 不支持）。当前: {string.Join(", ", filtered)}");
                }
            }

            // 切 IL2CPP 会触发脚本重编译，本轮继续 BuildPlayer 会用旧程序集，需等待编译完成后重跑
            if (PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) != ScriptingImplementation.IL2CPP)
            {
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
                autoFixed.Add("Scripting Backend → 已自动切换为 IL2CPP（AHP 要求 IL2CPP）");
                warnings.Add("Scripting Backend: 当前≠IL2CPP → 已自动切换为 IL2CPP，需等待编译完成后重新导出");
                errors.Add("Scripting Backend 已自动切换为 IL2CPP，Editor 需要重新编译脚本。\n"
                    + "请等待编译完成后重新执行 AHP 导出（本次导出已中止，避免用旧程序集继续 BuildPlayer）。");
            }

            bool passed = errors.Count == 0;
            ReportPreCheckResult(passed, autoFixed, errors);
            return passed;
        }

        /// <summary>只读校验 Active Input Handling（阻断项）。</summary>
        private static void CheckActiveInputHandling(List<string> warnings, List<string> errors)
        {
            try
            {
                int mode = -1;
                bool resolved = false;

                var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
                if (assets != null && assets.Length > 0)
                {
                    var so = new SerializedObject(assets[0]);
                    // Unity 序列化字段名在不同版本可能有差异，做兜底探测。
                    var prop = so.FindProperty("activeInputHandler")
                               ?? so.FindProperty("activeInputHandling");
                    if (prop != null)
                    {
                        mode = prop.intValue;
                        resolved = true;
                    }
                }

                // 0 = Input Manager (Old), 1 = Input System (New), 2 = Both
                if (!resolved)
                {
                    warnings.Add("4. Active Input Handling: 当前=读取失败 → 导出时强制=Input Manager (Old)");
                    errors.Add("无法读取 Active Input Handling 配置。AHP 需要该项为 'Input Manager (Old)'。\n"
                        + "请前往 Project Settings > Player > Other Settings 确认后重试导出。");
                }
                else if (mode != 0)
                {
                    string modeName = mode == 1 ? "Input System (New)"
                        : mode == 2 ? "Both"
                        : $"Unknown({mode})";
                    warnings.Add($"4. Active Input Handling: 当前={modeName} → 导出时强制=Input Manager (Old)\n  ⚠ 无法自动修改，请前往 Project Settings > Player > Other Settings > Active Input Handling 手动调整");
                    errors.Add($"Active Input Handling 当前为 '{modeName}'，AHP 要求必须为 'Input Manager (Old)'。\n"
                        + "请前往 Project Settings > Player > Other Settings > Active Input Handling 手动修改后重新导出。");
                }
                else
                {
                    Debug.Log(TAG + "Pre-check: Active Input Handling = Input Manager (Old)");
                }
            }
            catch (Exception e)
            {
                warnings.Add("4. Active Input Handling: 当前=检查异常 → 导出时强制=Input Manager (Old)");
                errors.Add("检查 Active Input Handling 失败，AHP 无法继续导出。\n"
                    + "请确认该项为 'Input Manager (Old)' 后重试。\n"
                    + "详细错误: " + e.Message);
            }
        }

        /// <summary>统一输出预检结果：自动修正日志 + 阻断错误。</summary>
        private static void ReportPreCheckResult(bool passed, List<string> autoFixed, List<string> errors)
        {
            foreach (var fix in autoFixed)
                Debug.Log(TAG + "自动修正: " + fix);

            if (passed)
                return;

            Debug.LogError(TAG + "PlayerSettings 预检失败:\n" + string.Join("\n", errors));
            // batch mode 下 DisplayDialog 非法，跳过弹窗
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("AHP 导出预检失败", string.Join("\n\n", errors), "确定");
        }

        // ── PlayerSettings setup ───────────────────────────────────────────────

        private static void SetupPlayerForAndroid()
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            PlayerSettings.stripEngineCode = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
        }

        // ── Build ──────────────────────────────────────────────────────────────

        private static bool StartBuild(string outputPath, BuildOptions options, out bool isCancelBuild)
        {
            isCancelBuild = false;
            SetAndroidEnvVarsIfNeeded();
            var report = BuildPipeline.BuildPlayer(GetBuildScenes(), outputPath, BuildTarget.Android, options);
            switch (report.summary.result)
            {
                case BuildResult.Succeeded:
                    return true;
                case BuildResult.Cancelled:
                    isCancelBuild = true;
                    return false;
                default:
                    Debug.LogError(TAG + "Build Failed!");
                    Debug.LogError(TAG + "首次出包有可能失败, 请重试。 如果还是失败, 请联系微信小游戏团队");
                    return false;
            }
        }

        private static string[] GetBuildScenes()
        {
            var scenes = new List<string>();
            foreach (var scene in EditorBuildSettings.scenes)
            {
                if (scene != null && scene.enabled)
                    scenes.Add(scene.path);
            }
            return scenes.ToArray();
        }

        // ── Process env var management ───────────────────────────────────────
        // AndroidExternalToolsSettings is NEVER modified — only process env vars are
        // set here (for Burst etc.) and restored in finally.

        /// <summary>Snapshot process env vars for restore after build.</summary>
        private static Dictionary<string, string> BackupAndroidEnvVars()
        {
            var keys   = new[] { "ANDROID_NDK_ROOT", "ANDROID_SDK_ROOT", "ANDROID_HOME", "JAVA_HOME" };
            var backup = new Dictionary<string, string>();
            foreach (var key in keys)
                backup[key] = Environment.GetEnvironmentVariable(key);
            return backup;
        }

        /// <summary>
        /// Set process env vars for Burst and other build-time tools.
        /// Never writes to AndroidExternalToolsSettings.
        /// </summary>
        private static void SetAndroidEnvVarsIfNeeded()
        {
            var projConf = UnityUtil.GetEditorConf().ProjectConf;
            bool useCustomEnv = projConf != null && projConf.ahpUseCustomEnv;

            string unitySdk = ResolveToolchainPath(
                AHPPathUtils.AndroidToolchain.SDK,
                null,
                AndroidToolsSettingsProxy.SdkRootPath,
                "ANDROID_SDK_ROOT",
                out string unitySdkSource);
            string customSdk = projConf != null ? projConf.ahpCustomSdkPath : null;
            bool customSdkEffective = useCustomEnv
                && AHPPathUtils.IsEffectiveCustomDirectory(customSdk, unitySdk);

            string unityJdk = AHPPathUtils.ResolveJdkRoot(out string unityJdkSource, out string unityJdkMissLog);
            string customJdk = projConf != null ? projConf.ahpCustomJdkPath : null;
            bool customJdkEffective = useCustomEnv
                && AHPPathUtils.IsEffectiveCustomJdk(customJdk, unityJdk);

            string resolvedNdk = "";
            string resolvedNdkSource = "";
            // ANDROID_NDK_ROOT — 3 级 fallback：AndroidExternalToolsSettings > env > Unity-bundled
            {
                resolvedNdk = ResolveToolchainPath(
                    AHPPathUtils.AndroidToolchain.NDK,
                    null,
                    AndroidToolsSettingsProxy.NdkRootPath,
                    "ANDROID_NDK_ROOT",
                    out resolvedNdkSource);

                if (!string.IsNullOrEmpty(resolvedNdk))
                    Environment.SetEnvironmentVariable("ANDROID_NDK_ROOT", resolvedNdk);
                else
                    Debug.LogWarning(TAG + "NDK path not found. Checked: "
                        + "AndroidExternalToolsSettings.ndkRootPath, env ANDROID_NDK_ROOT, "
                        + "Unity-bundled AndroidPlayer/NDK.");
            }

            string resolvedSdk = "";
            string resolvedSdkSource = "";
            // ANDROID_SDK_ROOT — 3 级 fallback：AndroidExternalToolsSettings > env > Unity-bundled
            {
                resolvedSdk = ResolveToolchainPath(
                    AHPPathUtils.AndroidToolchain.SDK,
                    customSdkEffective ? customSdk : null,
                    AndroidToolsSettingsProxy.SdkRootPath,
                    "ANDROID_SDK_ROOT",
                    out resolvedSdkSource);

                if (!string.IsNullOrEmpty(resolvedSdk))
                {
                    Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", resolvedSdk);
                    Environment.SetEnvironmentVariable("ANDROID_HOME", resolvedSdk);
                }
                else
                {
                    Debug.LogWarning(TAG + "SDK path not found. Checked: "
                        + "AndroidExternalToolsSettings.sdkRootPath, env ANDROID_SDK_ROOT, "
                        + "Unity-bundled AndroidPlayer/SDK.");
                }
            }

            // JAVA_HOME — custom 优先，失效时回退原 3 级 fallback：ExternalTools > env > Unity-bundled。
            {
                string jdk = customJdkEffective ? customJdk : unityJdk;
                string jdkSource = customJdkEffective ? "custom" : unityJdkSource;
                string jdkMissLog = customJdkEffective ? "" : unityJdkMissLog;

                if (!string.IsNullOrEmpty(jdk))
                {
                    string jdkHome = AHPPathUtils.ResolveJdkHome(jdk);
                    if (!string.IsNullOrEmpty(jdkHome) && Directory.Exists(jdkHome))
                    {
                        Debug.Log(TAG + "JDK: " + jdkHome
                            + " (source=" + jdkSource + ", exists=True)"
                            + (string.IsNullOrEmpty(jdkMissLog) ? "" : " | skipped: " + jdkMissLog));
                        Environment.SetEnvironmentVariable("JAVA_HOME", jdkHome);
                    }
                    else
                        Debug.LogWarning(TAG + "JDK path resolved but ResolveJdkHome failed: '" + jdk + "'");
                }
                else
                {
                    Debug.LogWarning(TAG + "JDK path not found. Candidates: " + jdkMissLog);
                }
            }

            Debug.Log(TAG + "[ENV] Android environment resolved: mode=" + (useCustomEnv ? "custom" : "unity")
                + ", JDK source=" + (customJdkEffective
                    ? "custom"
                    : (string.IsNullOrEmpty(unityJdkSource) ? "none" : unityJdkSource))
                + ", JDK root='" + (customJdkEffective ? customJdk : unityJdk) + "'"
                + ", SDK baselineSource=" + (string.IsNullOrEmpty(unitySdkSource) ? "none" : unitySdkSource)
                + ", SDK source=" + (string.IsNullOrEmpty(resolvedSdkSource) ? "none" : resolvedSdkSource)
                + ", SDK root='" + resolvedSdk + "'"
                + ", SDK exists=" + Directory.Exists(resolvedSdk ?? "")
                + ", NDK source=" + (string.IsNullOrEmpty(resolvedNdkSource) ? "none" : resolvedNdkSource)
                + ", NDK root='" + resolvedNdk + "'"
                + ", NDK exists=" + Directory.Exists(resolvedNdk ?? ""));

            if (useCustomEnv)
            {
                if (!customSdkEffective && !string.IsNullOrWhiteSpace(customSdk))
                {
                    string reason = Directory.Exists((customSdk ?? "").Trim()) ? "same as unity" : "not found";
                    Debug.Log(TAG + "Custom SDK skipped (" + reason + "): " + customSdk);
                }
                if (!customJdkEffective && !string.IsNullOrWhiteSpace(customJdk))
                {
                    string customJdkTrim = (customJdk ?? "").Trim();
                    string reason;
                    if (AHPPathUtils.IsValidJdkRoot(customJdkTrim))
                        reason = "same as unity";
                    else
                        reason = Directory.Exists(customJdkTrim) ? "invalid jdk" : "not found";
                    Debug.Log(TAG + "Custom JDK skipped (" + reason + "): " + customJdk);
                }
            }
        }

        /// <summary>
        /// Resolve toolchain path: custom → AndroidExternalToolsSettings → env var →
        /// Unity-bundled AndroidPlayer/{SDK,NDK,OpenJDK}. Thin delegate to the shared
        /// resolver in AHPPathUtils so Phase 1 (export) and Phase 2 (build) agree.
        /// </summary>
        private static string ResolveToolchainPath(
            AHPPathUtils.AndroidToolchain toolchain,
            string customPath,
            string editorSettingsPath,
            string envVarName)
        {
            return AHPPathUtils.ResolveAndroidToolchain(
                toolchain, customPath, editorSettingsPath, envVarName);
        }

        private static string ResolveToolchainPath(
            AHPPathUtils.AndroidToolchain toolchain,
            string customPath,
            string editorSettingsPath,
            string envVarName,
            out string source)
        {
            return AHPPathUtils.ResolveAndroidToolchain(
                toolchain, customPath, editorSettingsPath, envVarName, out source);
        }

        /// <summary>Restore process env vars to pre-build values.</summary>
        private static void RestoreAndroidEnvVars(Dictionary<string, string> backup)
        {
            if (backup == null)
                return;

            foreach (var kvp in backup)
                Environment.SetEnvironmentVariable(kvp.Key, kvp.Value);
        }

        // ── Output path ────────────────────────────────────────────────────────

        internal static string GetApkOutputPath()
        {
            var projConf = UnityUtil.GetEditorConf().ProjectConf;
            string dir = string.IsNullOrEmpty(projConf.DST) || !Directory.Exists(projConf.DST)
                ? AHPPathUtils.GetDefaultApkOutputDir()
                : projConf.DST;

            string arch = PlayerSettings.Android.targetArchitectures.ToString().ToLowerInvariant();
            string ext  = EditorUserBuildSettings.exportAsGoogleAndroidProject ? "" : ".apk";
            // Short GUID to avoid Windows MAX_PATH with deep Gradle intermediates.
            string shortGuid = Guid.NewGuid().ToString().Substring(0, 8);
            // BuildPlayer consumes this cache directory as the intermediate Gradle project/output path.
            return AHPPathUtils.GetCacheProjectPath(dir, arch, shortGuid, ext);
        }

        // ── Cross-machine path scrubbing (FromExistingAndroidProject) ──────────

        /// <summary>
        /// 移除用户原工程中跨机器硬编码的 JDK/JAVA_HOME 路径,
        /// 让 RunGradleProcess 注入的 env var 生效.
        /// 已知泄漏点 (Tuanjie BuildPlayer 特有):
        ///   - gradlew.bat:        set JAVA_HOME=...
        ///   - gradlew (unix):     JAVA_HOME=...
        ///   - gradle.properties:  org.gradle.java.home=...
        /// local.properties 的 sdk.dir 由 AHPProjectBuilder.EnsureLocalProperties 处理, 此处不重复.
        /// </summary>
        internal static void ScrubMachineSpecificPaths(string projectPath)
        {
            ScrubLineInFile(
                AHPPathUtils.GetProjectGradlew(projectPath, true),
                @"^\s*set\s+JAVA_HOME\s*=.*$",
                "@rem JAVA_HOME line removed by AHP SDK (use environment variable)");

            ScrubLineInFile(
                AHPPathUtils.GetProjectGradlew(projectPath, false),
                @"^\s*JAVA_HOME\s*=.*$",
                "# JAVA_HOME line removed by AHP SDK (use environment variable)");

            ScrubLineInFile(
                AHPPathUtils.GetGradlePropertiesFile(projectPath),
                @"^\s*org\.gradle\.java\.home\s*=.*$",
                "# org.gradle.java.home removed by AHP SDK");
        }

        private static void ScrubLineInFile(string path, string regex, string replacement)
        {
            if (!File.Exists(path)) return;
            try
            {
                var lines = File.ReadAllLines(path);
                var rx    = new Regex(regex, RegexOptions.IgnoreCase);
                int hits  = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    if (rx.IsMatch(lines[i]))
                    {
                        Debug.Log("[AHP] Scrub " + Path.GetFileName(path) + " L" + (i + 1) + ": '" + lines[i].Trim() + "'");
                        lines[i] = replacement;
                        hits++;
                    }
                }
                if (hits > 0)
                {
                    File.WriteAllLines(path, lines);
                    Debug.Log("[AHP] Scrubbed " + hits + " line(s) in " + path);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[AHP] ScrubLineInFile failed for " + path + ": " + ex.Message);
            }
        }

        // ── Build options ──────────────────────────────────────────────────────

        private static BuildOptions GetBuildPipelineOptions(BuildOptions compressMethod)
        {
            bool         development = EditorUserBuildSettings.development;
            BuildOptions options     = development ? BuildOptions.Development : BuildOptions.None;

            if (development)
                Debug.LogWarning(TAG + "开启 BuildOptions.Development.");

            options |= compressMethod & (BuildOptions.CompressWithLz4 | BuildOptions.CompressWithLz4HC);
            return options;
        }

        // ── Helpers ────────────────────────────────────────────────────────────

        private static bool ShowConfirmDialog(string outputPath)
            => EditorUtility.DisplayDialog(
                "打包 Android High Performance 小游戏",
                "输出目录:\n" + Path.GetDirectoryName(outputPath),
                "Build", "Cancel");

        /// <summary>
        /// GUI：弹出提示框，告知将被强制设置的 PlayerSettings 选项。
        /// 不可取消。勾选"不再提醒"则通过 ProjectConf 持久化。
        /// </summary>
        private static void ShowPreCheckWarningDialog(List<string> warnings)
        {
            var projConf = UnityUtil.GetEditorConf();
            if (projConf.ProjectConf.ahpSkipPreExportWarning)
                return;

            var strb = new StringBuilder();
            strb.AppendLine("导出过程会强制设置如下选项，请评估对项目影响：");
            strb.AppendLine();
            foreach (var w in warnings)
                strb.AppendLine(w);
            AHPPreExportWarningWindow.Show(strb.ToString().TrimEnd(), projConf);
        }

        private static bool CreateDirectoryIfNotExists(string dirPath)
        {
            if (Directory.Exists(dirPath)) return true;
            try
            {
                Directory.CreateDirectory(dirPath);
            }
            catch (Exception e)
            {
                Debug.LogError(string.Format(TAG + "创建失败: {0}, 错误: {1}", dirPath, e));
                return false;
            }
            return Directory.Exists(dirPath);
        }

        // ── Minimal warning dialog ────────────────────────────────────────────

        private class AHPPreExportWarningWindow : EditorWindow
        {
            private string _message;
            private bool _dontShowAgain;
            private WXEditorScriptObject _config;

            public static void Show(string message, WXEditorScriptObject config)
            {
                var w = GetWindow<AHPPreExportWarningWindow>(true, "AHP 导出设置", true);
                w._message = message;
                w._dontShowAgain = false;
                w._config = config;
                w.minSize = new Vector2(440, 240);
                w.maxSize = new Vector2(560, 360);
                w.ShowModalUtility();
            }

            private void OnGUI()
            {
                EditorGUILayout.Space(10);
                EditorGUILayout.LabelField(_message, EditorStyles.wordWrappedLabel);
                EditorGUILayout.Space(8);
                _dontShowAgain = EditorGUILayout.ToggleLeft("不再提醒", _dontShowAgain);
                EditorGUILayout.Space(8);
                EditorGUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("已知悉", GUILayout.Width(100), GUILayout.Height(24)))
                    Close();
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.Space(6);
            }

            private void OnDestroy()
            {
                if (_dontShowAgain && _config != null)
                {
                    _config.ProjectConf.ahpSkipPreExportWarning = true;
                    EditorUtility.SetDirty(_config);
                }
            }
        }
    }
}
