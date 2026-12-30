using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>反射访问 UnityEditor.Android.AndroidExternalToolsSettings，未安装 Android Build Support 时返回 null。</summary>
    internal static class AndroidToolsSettingsProxy
    {
        private const string TypeName = "UnityEditor.Android.AndroidExternalToolsSettings";
        private static Type _type;
        private static bool _resolved;

        internal static Type SettingsType
        {
            get
            {
                if (_resolved) return _type;
                _resolved = true;
                try
                {
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var t = asm.GetType(TypeName, false);
                        if (t != null)
                        {
                            _type = t;
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[AHP] 反射查找 AndroidExternalToolsSettings 失败: " + ex.Message);
                }
                return _type;
            }
        }

        /// <summary>Android Build Support 模块是否可用（类型可解析）。</summary>
        internal static bool IsAvailable { get { return SettingsType != null; } }

        internal static string SdkRootPath { get { return GetStaticString("sdkRootPath"); } }
        internal static string NdkRootPath { get { return GetStaticString("ndkRootPath"); } }
        internal static string JdkRootPath { get { return GetStaticString("jdkRootPath"); } }
        internal static string GradlePath { get { return GetStaticString("gradlePath"); } }

        private static string GetStaticString(string propertyName)
        {
            var t = SettingsType;
            if (t == null) return null;
            try
            {
                var p = t.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Static);
                if (p == null) return null;
                return p.GetValue(null) as string;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[AHP] 读取 AndroidExternalToolsSettings." + propertyName + " 失败: " + ex.Message);
                return null;
            }
        }
    }

    internal static class AHPPathUtils
    {
        // SDK-owned AHP source and build directories.
        // Keep path segments centralized; callers compose full paths with Path.Combine.
        internal const string EditorDirectoryName = "Editor";
        internal const string AhpDirectoryName = "AHP";
        internal const string SdkDirectoryName = "WX-WASM-SDK-V3";
        internal const string LocalAarDirectoryName = "localAar";
        internal const string AhpBuildDirectoryName = "ahp-build";
        internal const string GradlePatchDirectoryName = "GradlePatch";
        internal const string GradleDistDirectoryName = "GradleDist";

        // Android Gradle project directory layout emitted by Unity.
        internal const string BuildDirectoryName = "build";
        internal const string OutputsDirectoryName = "outputs";
        internal const string ShadowDirectoryName = "shadow";
        internal const string SrcDirectoryName = "src";
        internal const string MainDirectoryName = "main";
        internal const string GradleDirectoryName = "gradle";
        internal const string WrapperDirectoryName = "wrapper";

        // Android Gradle module names used to locate module-specific files and artifacts.
        internal const string LauncherModuleName = "launcher";
        internal const string UnityLibraryModuleName = "unityLibrary";
        internal const string TuanjieLibraryModuleName = "tuanjieLibrary";

        // Gradle project files and wrapper launchers.
        internal const string RootBuildGradleFileName = "build.gradle";
        internal const string SettingsGradleFileName = "settings.gradle";
        internal const string GradlePropertiesFileName = "gradle.properties";
        internal const string LocalPropertiesFileName = "local.properties";
        internal const string GradleWrapperJarFileName = "gradle-wrapper.jar";
        internal const string GradleWrapperPropertiesFileName = "gradle-wrapper.properties";
        internal const string GradlewFileName = "gradlew";
        internal const string GradlewBatFileName = "gradlew.bat";

        // Exported AHP directories and package artifacts; these names are part of the output contract.
        internal const string AhpCacheProjectDirectoryPrefix = "ahp";
        internal const string AhpProductDirectoryName = "ahp-product";
        internal const string AhpStartDemoDirectoryName = "ahp-minigame-startdemo";
        // 接入参考样例，不随导出拷贝
        internal const string AhpIntegrationDemoDirectoryName = "ahp-integration-demo";
        internal const string AhpPackageCodeDirectoryName = "pkgcode";
        internal const string AhpWxapkgFileName = "plugin-debug.wxapkg";

        // startdemo 模板里的 AppID 占位符，导出时替换为 config.ProjectConf.Appid
        internal const string AhpAppIdPlaceholder = "$AHP_APPID";

        // Android build outputs and Maven-local artifact layout.
        internal const string AndroidManifestFileName = "AndroidManifest.xml";
        internal const string MainActivityFileName = "MainActivity.txt";
        internal const string ApkDirectoryName = "apk";
        internal const string MavenGroupRootDirectoryName = "com";
        internal const string MavenTencentDirectoryName = "tencent";
        internal const string MavenMmDirectoryName = "mm";
        internal const string MavenMinigameDirectoryName = "minigame";
        internal const string GradlePluginArtifactDirectoryName = "gradle-plugin";
        internal const string MavenMetadataFileName = "maven-metadata.xml";

        // Gradle distributions and executables used for AHP builds.
        internal const string GradleBinaryDirectoryName = "bin";
        internal const string GradleLibDirectoryName = "lib";
        internal const string GradleExecutableName = "gradle";
        internal const string GradleBatExecutableName = "gradle.bat";
        internal const string GradleDistributionPrefix = "gradle-";
        internal const string GradleDistributionGlob = "gradle-*";
        internal const string GradleWrapperTemplateDirectoryName = "gradlew-9.4.1";

        // Unity Editor's bundled Android SDK, JDK, and Gradle directory layout.
        internal const string PlaybackEnginesDirectoryName = "PlaybackEngines";
        internal const string AndroidPlayerDirectoryName = "AndroidPlayer";
        internal const string AndroidSdkDirectoryName = "SDK";
        internal const string AndroidNdkDirectoryName = "NDK";
        internal const string OpenJdkDirectoryName = "OpenJDK";
        internal const string PlatformToolsDirectoryName = "platform-tools";
        internal const string AndroidDirectoryName = "Android";
        internal const string AndroidSdkLowercaseDirectoryName = "sdk";
        internal const string MacLibraryDirectoryName = "Library";
        internal const string JdkContentsDirectoryName = "Contents";
        internal const string JdkHomeDirectoryName = "Home";
        internal const string UnityToolsDirectoryName = "Tools";
        internal const string UnityGradleTemplatesDirectoryName = "GradleTemplates";
        internal const string UnityGradleDirectoryName = "gradle";

        internal sealed class AhpOutputCopyConfig
        {
            internal readonly string SourceRelativeDirectory;
            internal readonly string[] ArtifactDestinationRelativeDirectories;

            internal AhpOutputCopyConfig(
                string sourceRelativeDirectory,
                params string[] artifactDestinationRelativeDirectories)
            {
                SourceRelativeDirectory = sourceRelativeDirectory;
                ArtifactDestinationRelativeDirectories =
                    artifactDestinationRelativeDirectories ?? new string[0];
            }
        }

        // AHP SDK content copied recursively from Editor/AHP into the export.
        // Keep source names and generated-artifact destinations together here.
        private static readonly AhpOutputCopyConfig[] AhpOutputCopyConfigs =
        {
            new AhpOutputCopyConfig(
                AhpStartDemoDirectoryName,
                Path.Combine(AhpStartDemoDirectoryName, AhpPackageCodeDirectoryName)),
        };

        internal static IEnumerable<AhpOutputCopyConfig> GetAhpOutputCopyConfigs()
            => AhpOutputCopyConfigs;

        internal static string GetSdkAhpRoot(string sdkRoot)
            => Path.Combine(sdkRoot, EditorDirectoryName, AhpDirectoryName);

        internal static string GetCommonAhpRoot()
            => Path.Combine(Application.dataPath, SdkDirectoryName, EditorDirectoryName, AhpDirectoryName);

        internal static string GetSdkAhpDirectory(string sdkRoot, string relativeDirectory)
            => Path.Combine(GetSdkAhpRoot(sdkRoot), relativeDirectory);

        internal static string GetSdkAarDirectory(string sdkRoot)
            => Path.Combine(GetSdkAhpRoot(sdkRoot), LocalAarDirectoryName);

        internal static string GetSdkAhpBuildDirectory(string sdkRoot)
            => Path.Combine(GetSdkAhpRoot(sdkRoot), AhpBuildDirectoryName);

        internal static string GetProjectAhpLocalAarDirectory(string projectPath)
            => Path.Combine(projectPath, LocalAarDirectoryName);

        internal static string GetProjectAhpBuildDirectory(string projectPath)
            => Path.Combine(projectPath, AhpBuildDirectoryName);

        internal static string GetAhpStartDemoOutputDirectory(string exportPath)
            => Path.Combine(exportPath, AhpStartDemoDirectoryName);

        internal static string GetAhpIntegrationDemoOutputDirectory(string exportPath)
            => Path.Combine(exportPath, AhpIntegrationDemoDirectoryName);

        internal static string GetAhpPackageCodeOutputDirectory(string exportPath)
            => Path.Combine(GetAhpStartDemoOutputDirectory(exportPath), AhpPackageCodeDirectoryName);

        internal static string GetAhpPackageCodeRelativeDirectory()
            => Path.Combine(AhpStartDemoDirectoryName, AhpPackageCodeDirectoryName);

        internal static string GetAhpArtifactPath(string ahpOutputDirectory, string artifactFileName)
            => Path.Combine(ahpOutputDirectory, artifactFileName);

        internal static string GetOutputFilePath(string outputDirectory, string fileName)
            => Path.Combine(outputDirectory, fileName);

        internal static string GetAhpOutputDirectory(string exportPath)
            => Path.Combine(exportPath, AhpProductDirectoryName);

        internal static string GetOutputRelativeDirectory(string exportPath, string relativeDirectory)
            => Path.Combine(exportPath, relativeDirectory);

        internal static string GetGradleRootBuildFile(string projectPath)
            => Path.Combine(projectPath, RootBuildGradleFileName);

        internal static string GetGradleSettingsFile(string projectPath)
            => Path.Combine(projectPath, SettingsGradleFileName);

        internal static string GetGradlePropertiesFile(string projectPath)
            => Path.Combine(projectPath, GradlePropertiesFileName);

        internal static string GetGradleLocalPropertiesFile(string projectPath)
            => Path.Combine(projectPath, LocalPropertiesFileName);

        internal static string GetGradleModuleDirectory(string projectPath, string moduleName)
            => Path.Combine(projectPath, moduleName);

        internal static string GetGradleBuildDirectory(string projectPath)
            => Path.Combine(projectPath, BuildDirectoryName);

        internal static string GetGradleOutputsDirectory(string projectPath)
            => Path.Combine(GetGradleBuildDirectory(projectPath), OutputsDirectoryName);

        internal static string GetGradleModuleBuildFile(string projectPath, string moduleName)
            => Path.Combine(GetGradleModuleDirectory(projectPath, moduleName), RootBuildGradleFileName);

        internal static string GetGradleModuleManifest(string projectPath, string moduleName)
            => Path.Combine(
                GetGradleModuleDirectory(projectPath, moduleName),
                SrcDirectoryName, MainDirectoryName, AndroidManifestFileName);

        internal static string GetGradleRootManifest(string projectPath)
            => Path.Combine(projectPath, SrcDirectoryName, MainDirectoryName, AndroidManifestFileName);

        internal static string GetGradleModuleOutputsDirectory(string projectPath, string moduleName)
            => Path.Combine(
                GetGradleModuleDirectory(projectPath, moduleName),
                BuildDirectoryName, OutputsDirectoryName);

        internal static string GetGradleShadowMainActivityFile(string projectPath)
            => Path.Combine(projectPath, BuildDirectoryName, ShadowDirectoryName, MainActivityFileName);

        internal static string GetGradleWrapperDirectory(string projectPath)
            => Path.Combine(projectPath, GradleDirectoryName, WrapperDirectoryName);

        internal static string GetGradleWrapperFile(string projectPath, string fileName)
            => Path.Combine(GetGradleWrapperDirectory(projectPath), fileName);

        internal static string GetCacheProjectPath(
            string parentDirectory, string architecture, string shortGuid, string extension)
            => Path.Combine(
                parentDirectory,
                AhpCacheProjectDirectoryPrefix + "-" + architecture + "-" + shortGuid + extension);

        internal static string GetGradlePluginPomPath(string localAarDirectory, string sdkVersion)
            => Path.Combine(
                localAarDirectory, MavenGroupRootDirectoryName, MavenTencentDirectoryName,
                MavenMmDirectoryName, MavenMinigameDirectoryName,
                GradlePluginArtifactDirectoryName, sdkVersion,
                "gradle-plugin-" + sdkVersion + ".pom");

        internal static string GetGradlePluginMetadataPath(string localAarDirectory)
            => Path.Combine(
                localAarDirectory, MavenGroupRootDirectoryName, MavenTencentDirectoryName,
                MavenMmDirectoryName, MavenMinigameDirectoryName,
                GradlePluginArtifactDirectoryName, MavenMetadataFileName);

        internal static string GetUnityGradleToolsDirectory(string androidPlayerDirectory)
            => Path.Combine(androidPlayerDirectory, UnityToolsDirectoryName);

        internal static string GetUnityGradleDirectory(string androidPlayerDirectory)
            => Path.Combine(GetUnityGradleToolsDirectory(androidPlayerDirectory), UnityGradleDirectoryName);

        internal static string GetUnityGradleTemplatesDirectory(string androidPlayerDirectory)
            => Path.Combine(GetUnityGradleToolsDirectory(androidPlayerDirectory), UnityGradleTemplatesDirectoryName);

        internal static string GetGradleExecutable(string gradleDirectory, string executableName)
            => Path.Combine(gradleDirectory, GradleBinaryDirectoryName, executableName);

        internal static string GetGradleLibDirectory(string gradleDirectory)
            => Path.Combine(gradleDirectory, GradleLibDirectoryName);

        internal static string GetProjectGradlew(string projectPath, bool isWindows)
            => Path.Combine(projectPath, isWindows ? GradlewBatFileName : GradlewFileName);

        internal static string GetDirectUnityGradleDirectory(string androidPlayerDirectory)
            => Path.Combine(androidPlayerDirectory, UnityGradleDirectoryName);

        internal static string GetUnityBundledToolchainDirectory(
            string androidPlayerDirectory, AndroidToolchain toolchain)
            => Path.Combine(androidPlayerDirectory, GetAndroidToolchainDirectoryName(toolchain));

        internal static string GetAndroidToolchainDirectoryName(AndroidToolchain toolchain)
        {
            switch (toolchain)
            {
                case AndroidToolchain.SDK: return AndroidSdkDirectoryName;
                case AndroidToolchain.NDK: return AndroidNdkDirectoryName;
                case AndroidToolchain.OpenJDK: return OpenJdkDirectoryName;
                default: throw new ArgumentOutOfRangeException(nameof(toolchain), toolchain, null);
            }
        }

        internal static string GetSdkGradleDistRoot(string sdkRoot)
            => string.IsNullOrEmpty(sdkRoot)
                ? string.Empty
                : Path.Combine(
                    GetSdkAhpRoot(sdkRoot),
                    GradlePatchDirectoryName,
                    GradleDistDirectoryName);

        internal static string GetSdkGradleWrapperTemplate(string sdkRoot, string templateName)
            => string.IsNullOrEmpty(sdkRoot) || string.IsNullOrEmpty(templateName)
                ? string.Empty
                : Path.Combine(GetSdkGradleDistRoot(sdkRoot), templateName);

        internal static string GetSdkGradleDistributionDirectory(string sdkRoot, string gradleVersion)
            => string.IsNullOrEmpty(sdkRoot)
                ? string.Empty
                : Path.Combine(
                    GetSdkGradleDistRoot(sdkRoot),
                    GradleDistributionPrefix + gradleVersion);

        internal static string GetGradleExecutableName(bool isWindows)
            => isWindows ? GradleBatExecutableName : GradleExecutableName;

        internal static string GetDefaultApkOutputDir()
            => Path.Combine(GetProjectDir(), BuildDirectoryName, ApkDirectoryName);

        internal static string GetDefaultBuildOutputDir()
            => GetGradleBuildDirectory(GetProjectDir());

        internal static string GetProjectDir()
            => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        internal static string GetCommonAhpLocalAarDir()
            => Path.Combine(GetCommonAhpRoot(), LocalAarDirectoryName);

        internal static string GetSdkAhpLocalAarDir()
        {
            string sdkRoot = UnityUtil.GetWxSDKRootPath();
            if (string.IsNullOrEmpty(sdkRoot))
                return GetCommonAhpLocalAarDir();
            return GetSdkAarDirectory(sdkRoot);
        }

        internal static string ResolveAhpLocalAarDir(bool preferCommon, out string firstTryDir, out string secondTryDir)
        {
            string commonDir = GetCommonAhpLocalAarDir();
            string sdkDir    = GetSdkAhpLocalAarDir();

            firstTryDir  = preferCommon ? commonDir : sdkDir;
            secondTryDir = preferCommon ? sdkDir : commonDir;

            if (!string.IsNullOrEmpty(firstTryDir) && Directory.Exists(firstTryDir))
                return firstTryDir;
            if (!string.IsNullOrEmpty(secondTryDir) && Directory.Exists(secondTryDir))
                return secondTryDir;

            return firstTryDir;
        }

        /// <summary>
        /// Normalizes path for Gradle property values (local.properties).
        /// Resolves relative segments, converts backslashes, escapes # and !.
        /// : and = are NOT escaped — they only need escaping in keys, not values.
        /// </summary>
        internal static string NormalizePathForProperties(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;
            string normalized = Path.GetFullPath(path).Replace('\\', '/');
            normalized = normalized.Replace("#", "\\#");
            normalized = normalized.Replace("!", "\\!");
            return normalized;
        }

        /// <summary>
        /// Canonical path for equality compare:
        /// - trim spaces
        /// - expand to full path when possible
        /// - trim trailing separator
        /// - unify separator to '/'
        /// - lower-case on Windows
        /// Returns empty when input is empty.
        /// </summary>
        internal static string NormalizePathForCompare(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "";

            string p = path.Trim();
            try
            {
                p = Path.GetFullPath(p);
            }
            catch
            {
                // Keep original trimmed value for compare if GetFullPath fails.
            }

            p = p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                 .Replace('\\', '/');

            if (Application.platform == RuntimePlatform.WindowsEditor)
                p = p.ToLowerInvariant();

            return p;
        }

        /// <summary>
        /// Compare two paths after canonical normalization.
        /// Empty paths are treated as not equal for override decisions.
        /// </summary>
        internal static bool IsSamePath(string left, string right)
        {
            string l = NormalizePathForCompare(left);
            string r = NormalizePathForCompare(right);
            if (string.IsNullOrEmpty(l) || string.IsNullOrEmpty(r))
                return false;
            return string.Equals(l, r, StringComparison.Ordinal);
        }

        /// <summary>
        /// Whether custom directory is an effective override against unityResolvedPath:
        /// 1) custom exists on disk;
        /// 2) custom is different from unityResolvedPath.
        /// </summary>
        internal static bool IsEffectiveCustomDirectory(string customPath, string unityResolvedPath)
        {
            string custom = (customPath ?? "").Trim();
            if (string.IsNullOrEmpty(custom) || !Directory.Exists(custom))
                return false;

            if (string.IsNullOrEmpty(unityResolvedPath))
                return true;

            return !IsSamePath(custom, unityResolvedPath);
        }

        /// <summary>
        /// Whether the given JDK root path is valid for build usage:
        /// directory exists and java executable exists.
        /// </summary>
        internal static bool IsValidJdkRoot(string jdkRootPath)
        {
            string root = (jdkRootPath ?? "").Trim();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                return false;

            string javaPath = GetJavaExecutablePath(root);
            return !string.IsNullOrEmpty(javaPath) && File.Exists(javaPath);
        }

        /// <summary>
        /// Whether custom JDK is an effective override against unityResolvedPath:
        /// 1) custom JDK is valid (directory + java executable);
        /// 2) custom is different from unityResolvedPath.
        /// </summary>
        internal static bool IsEffectiveCustomJdk(string customPath, string unityResolvedPath)
        {
            string custom = (customPath ?? "").Trim();
            if (!IsValidJdkRoot(custom))
                return false;

            if (string.IsNullOrEmpty(unityResolvedPath))
                return true;

            string customHome = ResolveJdkHome(custom);
            string unityHome = ResolveJdkHome(unityResolvedPath);
            return !IsSamePath(customHome, unityHome);
        }

        /// <summary>Handles macOS .jdk bundle → Contents/Home.</summary>
        internal static string ResolveJdkHome(string jdkRootPath)
        {
            if (string.IsNullOrEmpty(jdkRootPath))
                return jdkRootPath;
            if (jdkRootPath.EndsWith(".jdk", StringComparison.OrdinalIgnoreCase))
            {
                string contentsHome = Path.Combine(
                    jdkRootPath, JdkContentsDirectoryName, JdkHomeDirectoryName);
                if (Directory.Exists(contentsHome))
                    return contentsHome;
            }
            return jdkRootPath;
        }

        internal static string GetJavaExecutablePath(string jdkRootPath)
        {
            string home     = ResolveJdkHome(jdkRootPath);
            string exeName  = Application.platform == RuntimePlatform.WindowsEditor
                ? "java.exe" : "java";
            return Path.Combine(home, GradleBinaryDirectoryName, exeName);
        }

        // ── Android toolchain resolution ─────────────────────────────────────────

        /// <summary>Bundled Android build support root: &lt;EditorApp&gt;/PlaybackEngines/AndroidPlayer.</summary>
        internal static string GetUnityBundledAndroidPlayerDir()
        {
            string contentsPath = EditorApplication.applicationContentsPath;
            string applicationPath = EditorApplication.applicationPath;
            var roots = new List<string>();

            AddPathCandidate(roots, contentsPath);
            AddPathCandidate(roots, Path.GetDirectoryName(contentsPath));
            AddPathCandidate(roots, Path.GetDirectoryName(Path.GetDirectoryName(contentsPath)));

            AddPathCandidate(roots, Path.GetDirectoryName(applicationPath));
            AddPathCandidate(roots, Path.GetDirectoryName(Path.GetDirectoryName(applicationPath)));
            AddPathCandidate(roots, Path.GetDirectoryName(Path.GetDirectoryName(
                Path.GetDirectoryName(applicationPath))));

            foreach (string root in roots)
            {
                string candidate = Path.Combine(
                    root, PlaybackEnginesDirectoryName, AndroidPlayerDirectoryName);
                if (Directory.Exists(candidate))
                    return candidate;
            }

            string fallbackRoot = Application.platform == RuntimePlatform.WindowsEditor
                ? contentsPath
                : Path.GetDirectoryName(applicationPath);
            return string.IsNullOrEmpty(fallbackRoot)
                ? ""
                : Path.Combine(
                    fallbackRoot, PlaybackEnginesDirectoryName, AndroidPlayerDirectoryName);
        }

        private static void AddPathCandidate(List<string> candidates, string path)
        {
            if (!string.IsNullOrEmpty(path) && !candidates.Contains(path))
                candidates.Add(path);
        }

        internal enum AndroidToolchain { SDK, NDK, OpenJDK }

        /// <summary>
        /// Resolves an Android toolchain path via 4-tier fallback:
        ///   1. custom path
        ///   2. Unity External Tools settings
        ///   3. process env var
        ///   4. Unity-bundled AndroidPlayer/{SDK,NDK,OpenJDK}
        /// Returns the first existing directory, or "".
        /// 用于 SDK / NDK 解析（支持 custom）。JDK 解析见 ResolveJdkRoot（2 级、无 custom）。
        /// </summary>
        internal static string ResolveAndroidToolchain(
            AndroidToolchain toolchain, string customPath, string editorSettingsPath, string envVarName)
        {
            return ResolveAndroidToolchain(
                toolchain, customPath, editorSettingsPath, envVarName, out _);
        }

        /// <summary>
        /// Resolves an Android toolchain path and reports which fallback tier won.
        /// source is one of: custom, AndroidExternalToolsSettings, the supplied
        /// environment variable name, Unity-bundled, or empty when unresolved.
        /// </summary>
        internal static string ResolveAndroidToolchain(
            AndroidToolchain toolchain,
            string customPath,
            string editorSettingsPath,
            string envVarName,
            out string source)
        {
            source = "";

            // 1. custom
            if (!string.IsNullOrEmpty(customPath) && Directory.Exists(customPath))
            {
                source = "custom";
                return customPath;
            }

            // 2. Unity External Tools
            if (!string.IsNullOrEmpty(editorSettingsPath) && Directory.Exists(editorSettingsPath))
            {
                source = "AndroidExternalToolsSettings";
                return editorSettingsPath;
            }

            // 3. env var
            string envVal = Environment.GetEnvironmentVariable(envVarName);
            if (!string.IsNullOrEmpty(envVal) && Directory.Exists(envVal))
            {
                source = envVarName;
                return envVal;
            }

            // 4. Unity-bundled
            string bundledRoot = GetUnityBundledAndroidPlayerDir();
            if (!string.IsNullOrEmpty(bundledRoot))
            {
                string bundled = GetUnityBundledToolchainDirectory(bundledRoot, toolchain);
                if (Directory.Exists(bundled))
                {
                    source = "Unity-bundled";
                    return bundled;
                }
            }

            return "";
        }

        /// <summary>
        /// 解析 JDK 根目录，3 级 fallback：
        ///   1. AndroidExternalToolsSettings.jdkRootPath (Preferences → External Tools → JDK)
        ///   2. 环境变量 JAVA_HOME
        ///   3. Unity 自带 AndroidPlayer/OpenJDK
        /// source  : 命中的来源名称（"AndroidExternalToolsSettings" / "JAVA_HOME" / "Unity-bundled"）。
        /// missLog : 命中前被跳过的候选及原因（可用于调用方补充打印）。
        /// 找不到返回 ""，source=""，missLog 包含全部失败原因。
        /// </summary>
        internal static string ResolveJdkRoot(out string source, out string missLog)
        {
            source = "";
            var sb = new System.Text.StringBuilder();

            // 1. AndroidExternalToolsSettings (Preferences → External Tools → JDK)
            string editorJdk = AndroidToolsSettingsProxy.JdkRootPath;
            if (!string.IsNullOrEmpty(editorJdk))
            {
                if (Directory.Exists(editorJdk))
                {
                    source  = "AndroidExternalToolsSettings";
                    missLog = sb.ToString();
                    Debug.Log("[AHPPathUtils] JDK [1/3] AndroidExternalToolsSettings hit: " + editorJdk);
                    return editorJdk;
                }
                sb.Append("AndroidExternalToolsSettings='" + editorJdk + "' (not found)");
                Debug.LogWarning("[AHPPathUtils] JDK [1/3] AndroidExternalToolsSettings miss: directory not found: " + editorJdk);
            }
            else
            {
                sb.Append("AndroidExternalToolsSettings=(not set)");
                Debug.Log("[AHPPathUtils] JDK [1/3] AndroidExternalToolsSettings miss: not set");
            }

            // 2. env JAVA_HOME
            string envVal = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrEmpty(envVal))
            {
                if (Directory.Exists(envVal))
                {
                    source  = "JAVA_HOME";
                    missLog = sb.ToString();
                    Debug.Log("[AHPPathUtils] JDK [2/3] JAVA_HOME hit: " + envVal);
                    return envVal;
                }
                sb.Append(", JAVA_HOME='" + envVal + "' (not found)");
                Debug.LogWarning("[AHPPathUtils] JDK [2/3] JAVA_HOME miss: directory not found: " + envVal);
            }
            else
            {
                sb.Append(", JAVA_HOME=(not set)");
                Debug.Log("[AHPPathUtils] JDK [2/3] JAVA_HOME miss: not set");
            }

            // 3. Unity 自带 AndroidPlayer/OpenJDK
            string bundledRoot = GetUnityBundledAndroidPlayerDir();
            if (!string.IsNullOrEmpty(bundledRoot))
            {
                string bundled = GetUnityBundledToolchainDirectory(
                    bundledRoot, AndroidToolchain.OpenJDK);
                if (Directory.Exists(bundled))
                {
                    source  = "Unity-bundled";
                    missLog = sb.ToString();
                    Debug.Log("[AHPPathUtils] JDK [3/3] Unity-bundled hit: " + bundled);
                    return bundled;
                }
                sb.Append(", bundled='" + bundled + "' (not found)");
                Debug.LogWarning("[AHPPathUtils] JDK [3/3] Unity-bundled miss: directory not found: " + bundled);
            }
            else
            {
                sb.Append(", bundled=(AndroidPlayer not found)");
                Debug.LogWarning("[AHPPathUtils] JDK [3/3] Unity-bundled miss: AndroidPlayer directory not found");
            }

            source  = "";
            missLog = sb.ToString();
            Debug.LogError("[AHPPathUtils] JDK resolution failed. All candidates exhausted: " + missLog);
            return "";
        }

        /// <summary>
        /// 解析 JDK 根目录（custom 条件优先 + 原 3 级 fallback）：
        ///   0. customPath（若存在）
        ///   1. AndroidExternalToolsSettings.jdkRootPath
        ///   2. 环境变量 JAVA_HOME
        ///   3. Unity 自带 AndroidPlayer/OpenJDK
        /// custom 生效条件：
        ///   - customPath 为有效 JDK（目录存在且包含 java 可执行文件）；
        ///   - 且 customPath 与 Unity Android 环境解析结果不同。
        /// source  : 命中的来源名称（"custom" / "AndroidExternalToolsSettings" / "JAVA_HOME" / "Unity-bundled"）。
        /// missLog : 命中前被跳过的候选及原因（包含 custom 失效/同路径原因）。
        /// </summary>
        internal static string ResolveJdkRootWithCustom(string customPath, out string source, out string missLog)
        {
            source = "";
            var misses = new List<string>();

            string custom = (customPath ?? "").Trim();
            if (!string.IsNullOrEmpty(custom))
            {
                if (IsValidJdkRoot(custom))
                {
                    string unityBaseline = ResolveAndroidToolchain(
                        AndroidToolchain.OpenJDK,
                        null,
                        AndroidToolsSettingsProxy.JdkRootPath,
                        "JAVA_HOME");
                    if (string.IsNullOrEmpty(unityBaseline) || IsEffectiveCustomJdk(custom, unityBaseline))
                    {
                        source = "custom";
                        missLog = "";
                        return custom;
                    }

                    misses.Add("custom='" + custom + "' (same as unity fallback)");
                }
                else
                {
                    string reason = Directory.Exists(custom)
                        ? "invalid jdk (java not found)"
                        : "not found";
                    misses.Add("custom='" + custom + "' (" + reason + ")");
                }
            }

            string unityFallback = ResolveJdkRoot(out string fallbackSource, out string fallbackMissLog);
            if (!string.IsNullOrEmpty(unityFallback))
            {
                source = fallbackSource;
                if (!string.IsNullOrEmpty(fallbackMissLog))
                    misses.Add(fallbackMissLog);
                missLog = string.Join(", ", misses.ToArray());
                return unityFallback;
            }

            if (!string.IsNullOrEmpty(fallbackMissLog))
                misses.Add(fallbackMissLog);
            missLog = string.Join(", ", misses.ToArray());
            return "";
        }

        internal static string GetADBPath()
        {
            string envSdkRoot = Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
            string editorSdkRoot = EditorPrefs.GetString("AndroidSdkRoot");

            string adbName = Application.platform == RuntimePlatform.WindowsEditor
                ? "adb.exe" : "adb";

            var candidateRoots = new List<string>();
            if (!string.IsNullOrEmpty(envSdkRoot))
                candidateRoots.Add(envSdkRoot);
            if (!string.IsNullOrEmpty(editorSdkRoot))
                candidateRoots.Add(editorSdkRoot);

            string editorAppRoot = Application.platform == RuntimePlatform.WindowsEditor
                ? EditorApplication.applicationContentsPath
                : Path.GetDirectoryName(EditorApplication.applicationPath);
            candidateRoots.Add(Path.Combine(
                editorAppRoot, PlaybackEnginesDirectoryName, AndroidPlayerDirectoryName,
                AndroidSdkDirectoryName));

            string home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                    string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    candidateRoots.Add(Path.Combine(
                        localAppData, AndroidDirectoryName, AndroidSdkLowercaseDirectoryName));
                    break;
                case RuntimePlatform.OSXEditor:
                    candidateRoots.Add(Path.Combine(
                        home, MacLibraryDirectoryName, AndroidDirectoryName,
                        AndroidSdkLowercaseDirectoryName));
                    break;
                case RuntimePlatform.LinuxEditor:
                    candidateRoots.Add(Path.Combine(
                        home, AndroidDirectoryName, AndroidSdkLowercaseDirectoryName));
                    break;
            }

            foreach (string sdkRoot in candidateRoots)
            {
                if (string.IsNullOrEmpty(sdkRoot)) continue;
                string candidate = Path.Combine(sdkRoot, PlatformToolsDirectoryName, adbName);
                if (File.Exists(candidate)) return candidate;
            }

            return adbName;
        }

        internal static void CopyDirectoryRecursive(string srcDir, string destDir, string[] skipExtensions = null)
        {
            if (!Directory.Exists(srcDir))
                throw new DirectoryNotFoundException("[AHPPathUtils] Source directory not found: " + srcDir);

            Directory.CreateDirectory(destDir);

            foreach (string file in Directory.GetFiles(srcDir))
            {
                if (skipExtensions != null)
                {
                    string ext = Path.GetExtension(file);
                    bool skip = false;
                    foreach (string se in skipExtensions)
                    {
                        if (string.Equals(ext, se, StringComparison.OrdinalIgnoreCase))
                        {
                            skip = true;
                            break;
                        }
                    }
                    if (skip) continue;
                }
                string destFile = Path.Combine(destDir, Path.GetFileName(file));
                File.Copy(file, destFile, true);
            }

            foreach (string subDir in Directory.GetDirectories(srcDir))
            {
                string dirName = Path.GetFileName(subDir);
                CopyDirectoryRecursive(subDir, Path.Combine(destDir, dirName), skipExtensions);
            }
        }
    }
}
