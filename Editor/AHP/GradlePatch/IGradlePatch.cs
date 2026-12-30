using System;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// 对单个 Gradle 文件内容做一项原子修改。Apply() 必须是纯函数。
    /// </summary>
    internal interface IGradlePatch
    {
        string Name { get; }
        string Apply(string content, GradlePatchContext ctx);
        /// <summary>验证 Apply() 输出。返回 null=通过，非空=失败原因。</summary>
        string Verify(string content, GradlePatchContext ctx);
    }

    internal sealed class GradlePatchContext
    {
        public UnityVersionId Version     { get; }
        public string         ProjectPath { get; }

        private string _detectedSdkVersion;
        private string _detectedGradleVersion;
        private bool   _gradleVersionResolved;
        private string _kotlinVersion;
        private string _detectedAgp;

        // 只认数字版本号，拒绝 x.x.x 占位符，允许 -alpha/-rc 等后缀
        internal const string DependencyVersionPattern =
            @"[0-9]+(?:\.[0-9]+)+(?:[-+][0-9A-Za-z][0-9A-Za-z.-]*)?";

        // 从行首匹配，前缀遇到 // 或 /* 就停，跳过被注释掉的声明
        internal const string GradleDeclarationPrefix =
            @"(?m)^(?:(?!/[/*])[^\r\n])*?";

        internal static readonly Regex AgpPluginsRegex = new Regex(
            GradleDeclarationPrefix +
            @"\bid\s*(?:\(\s*)?['""]com\.android\.(?:application|library)['""]\s*\)?\s+" +
            @"version\s*(?:\(\s*)?['""](" + DependencyVersionPattern + @")['""]\s*\)?");

        internal static readonly Regex AgpLegacyRegex = new Regex(
            GradleDeclarationPrefix +
            @"\bclasspath\s*(?:\(\s*)?['""]com\.android\.tools\.build:gradle:(" +
            DependencyVersionPattern + @")['""]\s*\)?");

        public string SdkPluginVersion
        {
            get
            {
                if (_detectedSdkVersion == null)
                    _detectedSdkVersion = DetectSdkPluginVersion();
                return _detectedSdkVersion;
            }
        }

        /// <summary>Kotlin 版本，从 localAar gradle-plugin pom 动态探测。</summary>
        public string KotlinVersion
        {
            get
            {
                if (_kotlinVersion != null) return _kotlinVersion;

                string sdkVer = SdkPluginVersion;
                string[] searchDirs = new string[]
                {
                    AHPPathUtils.GetSdkAhpLocalAarDir(),
                    AHPPathUtils.GetProjectAhpLocalAarDirectory(ProjectPath),
                };

                foreach (string localAarDir in searchDirs)
                {
                    string pomPath = AHPPathUtils.GetGradlePluginPomPath(localAarDir, sdkVer);
                    if (!System.IO.File.Exists(pomPath))
                        continue;

                    string xml = System.IO.File.ReadAllText(pomPath);
                    // Match: <groupId>org.jetbrains.kotlin</groupId> ... <version>X.Y.Z</version>
                    // within the same <dependency> block
                    var m = Regex.Match(xml,
                        @"<dependency>\s*<groupId>org\.jetbrains\.kotlin</groupId>\s*" +
                        @"<artifactId>[^<]+</artifactId>\s*<version>([^<]+)</version>",
                        RegexOptions.Singleline);
                    if (!m.Success || string.IsNullOrEmpty(m.Groups[1].Value))
                        throw new InvalidOperationException(
                            "[GradlePatchContext] org.jetbrains.kotlin version not found in " + pomPath);

                    _kotlinVersion = m.Groups[1].Value.Trim();
                    Debug.Log("[GradlePatchContext] Kotlin version from pom: " + _kotlinVersion
                        + " (from " + localAarDir + ")");
                    return _kotlinVersion;
                }

                throw new InvalidOperationException(
                    "[GradlePatchContext] gradle-plugin pom not found. Searched: "
                    + string.Join(", ", searchDirs));
            }
        }

        /// <summary>
        /// AGP 版本号，从工程 build.gradle 探测（classpath 或 plugins DSL）。
        /// </summary>
        public string DetectedAgpVersion
        {
            get
            {
                if (_detectedAgp != null) return _detectedAgp;

                string rootBuildGradle = AHPPathUtils.GetGradleRootBuildFile(ProjectPath);
                if (System.IO.File.Exists(rootBuildGradle))
                {
                    string content = System.IO.File.ReadAllText(rootBuildGradle);

                    var m = AgpPluginsRegex.Match(content);
                    if (m.Success)
                    {
                        _detectedAgp = m.Groups[1].Value;
                        Debug.Log("[GradlePatchContext] AGP version from plugins DSL: " + _detectedAgp);
                        return _detectedAgp;
                    }

                    m = AgpLegacyRegex.Match(content);
                    if (m.Success)
                    {
                        _detectedAgp = m.Groups[1].Value;
                        Debug.Log("[GradlePatchContext] AGP version from build.gradle: " + _detectedAgp);
                        return _detectedAgp;
                    }
                }
                throw new InvalidOperationException(
                    "[GradlePatchContext] AGP version not detectable from " + rootBuildGradle);
            }
        }

        // 从版本派生的便捷属性
        public string LibraryDirName => GradleProjectVersion.GetLibraryDirName(Version);
        public bool   IsTuanjie      => Version.Engine == "tuanjie";

        private int _compileSdk = -2; // -2=未探测, -1=探测失败, >=0=探测到的最大 compileSdk

        /// <summary>
        /// 工程的 compileSdk 版本（取所有模块 build.gradle 中 compileSdk / compileSdkVersion 的最大值）。
        /// 探测失败返回 -1。用于 aapt2 兼容性判定：compileSdk >= 33（android-33+）的资源表格式
        /// 需要较新的 aapt2，AGP 7.x 自带的旧 aapt2 读 android-34/35 的 android.jar 会失败
        /// （RES_TABLE_TYPE_TYPE entry offsets overlap），需改用 SDK build-tools 里的新版 aapt2。
        /// </summary>
        public int CompileSdkVersion
        {
            get
            {
                if (_compileSdk != -2) return _compileSdk;

                int max = -1;
                try
                {
                    foreach (string bg in System.IO.Directory.GetFiles(
                        ProjectPath, AHPPathUtils.RootBuildGradleFileName,
                        System.IO.SearchOption.AllDirectories))
                    {
                        // 跳过 ahp-build 自身模板（非 Android 业务模块）
                        if (bg.Replace('\\', '/').Contains("/ahp-build/")) continue;
                        string txt = System.IO.File.ReadAllText(bg);
                        foreach (Match m in Regex.Matches(txt,
                            @"compileSdk(?:Version)?\s+(\d+)"))
                        {
                            if (int.TryParse(m.Groups[1].Value, out int v) && v > max)
                                max = v;
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[GradlePatchContext] CompileSdkVersion detection failed: " + e.Message);
                }

                _compileSdk = max;
                Debug.Log("[GradlePatchContext] CompileSdkVersion=" + max + " (ProjectPath=" + ProjectPath + ")");
                return _compileSdk;
            }
        }

        private int _isFlatAppRoot = -1; // -1=未探测, 0=false, 1=true

        /// <summary>
        /// Flat 单模块工程判定：根目录本身就是 Android application 模块，没有独立的
        /// launcher / unityLibrary(tuanjieLibrary) 子模块（典型来自 FromExistingAndroidProject
        /// 的自定义业务工程，见 wjhy 类工程）。
        ///
        /// 判据（全部满足）：
        ///   1. 无 launcher/ 子目录；
        ///   2. 无 unityLibrary/ 与 tuanjieLibrary/ 子目录；
        ///   3. root build.gradle 声明了 com.android.application（根即 app 模块）。
        ///
        /// 命中后走 flat 分支：root 只注入 ahp-module，不 rewrite；不打 launcher/library patch。
        /// </summary>
        public bool IsFlatAppRoot
        {
            get
            {
                if (_isFlatAppRoot >= 0) return _isFlatAppRoot == 1;

                bool result = false;
                try
                {
                    bool hasLauncher = System.IO.Directory.Exists(
                        AHPPathUtils.GetGradleModuleDirectory(ProjectPath, AHPPathUtils.LauncherModuleName));
                    bool hasUnityLib = System.IO.Directory.Exists(
                        AHPPathUtils.GetGradleModuleDirectory(ProjectPath, AHPPathUtils.UnityLibraryModuleName));
                    bool hasTuanjieLib = System.IO.Directory.Exists(
                        AHPPathUtils.GetGradleModuleDirectory(ProjectPath, AHPPathUtils.TuanjieLibraryModuleName));

                    string rootBuild = AHPPathUtils.GetGradleRootBuildFile(ProjectPath);
                    bool rootIsApp = false;
                    if (System.IO.File.Exists(rootBuild))
                    {
                        string rootContent = System.IO.File.ReadAllText(rootBuild);
                        // 匹配真实的 application 插件声明，排除注释行与 `apply false`：
                        //   apply plugin: 'com.android.application'
                        //   id 'com.android.application'            (plugins {} DSL，可带 version，但不带 apply false)
                        bool applyForm = Regex.IsMatch(rootContent,
                            @"(?m)^\s*apply\s+plugin\s*:\s*['""]com\.android\.application['""]");
                        bool idForm = Regex.IsMatch(rootContent,
                            @"(?m)^\s*id\s+['""]com\.android\.application['""](?![^\n]*\bapply\s+false\b)");
                        rootIsApp = applyForm || idForm;
                    }

                    result = !hasLauncher && !hasUnityLib && !hasTuanjieLib && rootIsApp;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[GradlePatchContext] IsFlatAppRoot detection failed: " + e.Message);
                }

                _isFlatAppRoot = result ? 1 : 0;
                Debug.Log("[GradlePatchContext] IsFlatAppRoot=" + result + " (ProjectPath=" + ProjectPath + ")");
                return result;
            }
        }

        /// <summary>
        /// Gradle 版本号。优先从导出工程的 gradle-wrapper.properties distributionUrl 探测；
        /// 若不可用，从当前 Unity Editor 安装的 AndroidPlayer 内置 Gradle 发行版探测。
        /// </summary>
        public string GradleVersion
        {
            get
            {
                if (!_gradleVersionResolved)
                {
                    _detectedGradleVersion = DetectGradleVersion();
                    _gradleVersionResolved = true;
                }
                return _detectedGradleVersion;
            }
        }

        private string DetectGradleVersion()
        {
            string propsPath = AHPPathUtils.GetGradleWrapperFile(
                ProjectPath, AHPPathUtils.GradleWrapperPropertiesFileName);
            if (System.IO.File.Exists(propsPath))
            {
                try
                {
                    string content = System.IO.File.ReadAllText(propsPath);
                    var lineMatch = Regex.Match(content,
                        @"(?m)^[ \t]*distributionUrl[ \t]*=[ \t]*(.+)$");
                    if (lineMatch.Success)
                    {
                        string urlValue = lineMatch.Groups[1].Value.Trim();
                        var versionMatch = Regex.Match(urlValue,
                            @"gradle-(\d+\.\d+(?:\.\d+)?)-(?:bin|all)\.zip");
                        if (versionMatch.Success)
                        {
                            string ver = versionMatch.Groups[1].Value;
                            Debug.Log("[GradlePatchContext] Gradle version from project wrapper: "
                                + ver + " (url=" + urlValue + ")");
                            return ver;
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[GradlePatchContext] Failed to read " + propsPath + ": " + e.Message);
                }
            }

            // Fallback: detect from Unity Editor's configured Gradle installation
            // (AndroidExternalToolsSettings.gradlePath → lib/gradle-core-X.Y.Z.jar).
            string bundledVersion = DetectGradleVersionFromEditorSettings();
            if (bundledVersion != null)
            {
                Debug.LogWarning("[GradlePatchContext] gradle-wrapper.properties not parseable"
                    + " (path=" + propsPath + "), using Unity Editor configured Gradle version: "
                    + bundledVersion);
                return bundledVersion;
            }

            throw new InvalidOperationException(
                "[GradlePatchContext] Gradle version not detectable from project ("
                + propsPath + ") nor from AndroidExternalToolsSettings.gradlePath. "
                + "Ensure Android Build Support module is installed and Gradle path is configured.");
        }

        /// <summary>
        /// 通过 Unity Editor 官方 API (AndroidExternalToolsSettings.gradlePath) 获取
        /// 当前配置的 Gradle 安装目录，从 lib/gradle-core-X.Y.Z.jar 探测版本号。
        /// 若 API 返回空（使用内置 Gradle 时），则通过 EditorApplication 路径手动定位。
        /// </summary>
        private static string DetectGradleVersionFromEditorSettings()
        {
            // 1) 优先使用官方 API
            string gradleRoot = AndroidToolsSettingsProxy.GradlePath;
            string ver = TryDetectVersionFromGradleDir(gradleRoot);
            if (ver != null)
            {
                Debug.Log("[GradlePatchContext] Gradle version from AndroidExternalToolsSettings: "
                    + ver + " (gradlePath=" + gradleRoot + ")");
                return ver;
            }

            // 2) API 为空时（使用 "Gradle installed with Unity" 默认选项），
            //    从 Editor 安装目录探测 PlaybackEngines/AndroidPlayer/Tools/gradle/
            string bundledAndroidPlayer = AHPPathUtils.GetUnityBundledAndroidPlayerDir();
            string candidate = AHPPathUtils.GetUnityGradleDirectory(bundledAndroidPlayer ?? "");
            ver = TryDetectVersionFromGradleDir(candidate);
            if (ver != null)
            {
                Debug.Log("[GradlePatchContext] Gradle version from Editor bundled: "
                    + ver + " (path=" + candidate + ")");
                return ver;
            }

            return null;
        }

        /// <summary>
        /// Detects the Gradle version bundled with the current Unity Editor.
        /// This intentionally ignores AndroidExternalToolsSettings.gradlePath,
        /// which may point to a user custom Gradle installation.
        /// </summary>
        internal static string DetectUnityGradleVersionForSettings()
        {
            string bundledAndroidPlayer = AHPPathUtils.GetUnityBundledAndroidPlayerDir();
            string bundledGradleDir = AHPPathUtils.GetUnityGradleDirectory(
                bundledAndroidPlayer ?? "");
            string version = TryDetectVersionFromGradleDir(bundledGradleDir);
            if (version != null)
            {
                Debug.Log("[GradlePatchContext] Gradle version from Unity bundled installation: "
                    + version + " (path=" + bundledGradleDir + ")");
            }
            return version;
        }

        /// <summary>
        /// 从 Gradle 安装目录的 lib/gradle-core-X.Y.Z.jar 提取版本号。
        /// </summary>
        private static string TryDetectVersionFromGradleDir(string gradleRoot)
        {
            if (string.IsNullOrEmpty(gradleRoot) || !System.IO.Directory.Exists(gradleRoot))
                return null;

            string libDir = AHPPathUtils.GetGradleLibDirectory(gradleRoot);
            if (!System.IO.Directory.Exists(libDir))
                return null;

            try
            {
                foreach (string file in System.IO.Directory.GetFiles(libDir, "gradle-core-*.jar"))
                {
                    string fileName = System.IO.Path.GetFileNameWithoutExtension(file);
                    var m = Regex.Match(fileName, @"^gradle-core-(\d+\.\d+(?:\.\d+)?)$");
                    if (m.Success)
                        return m.Groups[1].Value;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GradlePatchContext] Error scanning " + libDir + ": " + e.Message);
            }

            return null;
        }

        /// <summary>
        /// SDK 内置 Gradle Wrapper 模板目录（GradleDist/gradlew-9.4.1/）。
        /// distributionUrl 会被重写为 ctx.GradleVersion，模板版本号仅用于目录索引。
        /// </summary>
        public string GradleWrapperTemplateDir
        {
            get
            {
                string sdkRoot = UnityUtil.GetWxSDKRootPath();
                string dir = AHPPathUtils.GetSdkGradleWrapperTemplate(
                    sdkRoot, AHPPathUtils.GradleWrapperTemplateDirectoryName);
                return System.IO.Directory.Exists(dir) ? dir : null;
            }
        }

        private string _sdkDir;
        private string _ndkDir;
        private bool   _localPropsRead;

        /// <summary>Android SDK path from local.properties (sdk.dir).</summary>
        public string SdkDir
        {
            get { EnsureLocalPropsRead(); return _sdkDir; }
        }

        /// <summary>Android NDK path from local.properties (ndk.dir).</summary>
        public string NdkDir
        {
            get { EnsureLocalPropsRead(); return _ndkDir; }
        }

        private void EnsureLocalPropsRead()
        {
            if (_localPropsRead) return;
            _localPropsRead = true;
            _sdkDir = "";
            _ndkDir = "";
            string path = AHPPathUtils.GetGradleLocalPropertiesFile(ProjectPath);
            if (!System.IO.File.Exists(path)) return;
            foreach (string raw in System.IO.File.ReadAllText(path).Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("#")) continue;
                string[] parts = line.Split(new char[] { '=' }, 2);
                if (parts.Length < 2) continue;
                string key = parts[0].Trim().ToLowerInvariant();
                string val = parts[1].Trim();
                if      (key == "sdk.dir") _sdkDir = val;
                else if (key == "ndk.dir") _ndkDir = val;
                if (_sdkDir.Length > 0 && _ndkDir.Length > 0) break;
            }
        }

        public GradlePatchContext(UnityVersionId version, string projectPath)
        {
            Version     = version;
            ProjectPath = projectPath;
        }

        /// <summary>从 localAar maven-metadata.xml 探测 SDK 版本号。</summary>
        private string DetectSdkPluginVersion()
        {
            string[] searchDirs = new string[]
            {
                // 1. SDK 源路径（PackageCache 或 Assets），优先保证版本一致性
                AHPPathUtils.GetSdkAhpLocalAarDir(),
                // 2. 工程目录（WXConvertCore 拷贝的 localAar），作为 CI 环境 fallback
                AHPPathUtils.GetProjectAhpLocalAarDirectory(ProjectPath),
            };

            foreach (string localAarDir in searchDirs)
            {
                string metadataPath = AHPPathUtils.GetGradlePluginMetadataPath(localAarDir);
                if (!System.IO.File.Exists(metadataPath))
                    continue;

                string xml = System.IO.File.ReadAllText(metadataPath);
                var m = Regex.Match(xml, @"<release>([^<]+)</release>");
                if (m.Success && !string.IsNullOrEmpty(m.Groups[1].Value))
                {
                    string sdkVer = m.Groups[1].Value.Trim();
                    Debug.Log("[GradlePatchContext] Detected AHP SDK version: " + sdkVer
                        + " (from " + localAarDir + ")");
                    return sdkVer;
                }
            }

            throw new InvalidOperationException(
                "[GradlePatchContext] maven-metadata.xml not found. Searched: "
                + string.Join(", ", searchDirs));
        }
    }
}
