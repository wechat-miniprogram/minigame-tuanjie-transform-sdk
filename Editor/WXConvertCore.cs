using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using LitJson;
using UnityEditor.Build;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using static WeChatWASM.LifeCycleEvent;
using Debug = UnityEngine.Debug;

namespace WeChatWASM
{
    public class WXConvertCore
    {

        static WXConvertCore()
        {

        }

        public static void Init()
        {
            string templateHeader = "PROJECT:";
#if TUANJIE_2022_3_OR_NEWER
            PlayerSettings.WeixinMiniGame.threadsSupport = WXConvertCore.EnableRenderThread;
            PlayerSettings.runInBackground = false;
            PlayerSettings.WeixinMiniGame.compressionFormat = WeixinMiniGameCompressionFormat.Disabled;
            if(UnityUtil.GetEngineVersion() == UnityUtil.EngineVersion.Tuanjie)
            {
                var absolutePath = Path.GetFullPath("Packages/com.qq.weixin.minigame/WebGLTemplates/WXTemplate2022TJ");
                if (!Directory.Exists(absolutePath))
                {
                    PlayerSettings.WeixinMiniGame.template = $"{templateHeader}WXTemplate2022TJ";
                }
                else
                {
                    PlayerSettings.WeixinMiniGame.template = $"PATH:{absolutePath}";
                }
            }
            else
            {
                PlayerSettings.WeixinMiniGame.template = $"{templateHeader}WXTemplate2022TJ";
            }
            PlayerSettings.WeixinMiniGame.linkerTarget = WeixinMiniGameLinkerTarget.Wasm;
            PlayerSettings.WeixinMiniGame.dataCaching = false;
            PlayerSettings.WeixinMiniGame.debugSymbolMode = WeixinMiniGameDebugSymbolMode.External;
#else
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.runInBackground = false;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
#if UNITY_2022_3_OR_NEWER
        PlayerSettings.WebGL.template = $"{templateHeader}WXTemplate2022";
#elif UNITY_2020_1_OR_NEWER
            PlayerSettings.WebGL.template = $"{templateHeader}WXTemplate2020";
#else
            PlayerSettings.WebGL.template = $"{templateHeader}WXTemplate";
#endif
            PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
            PlayerSettings.WebGL.dataCaching = false;
#if UNITY_2021_2_OR_NEWER
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.External;
#else
            PlayerSettings.WebGL.debugSymbols = true;
#endif
#endif
        }

        public enum WXExportError
        {
            SUCCEED = 0,
            NODE_NOT_FOUND = 1,
            BUILD_WEBGL_FAILED = 2,
            AHP_EXPORT_FAILED = 3,
        }

        public static WXEditorScriptObject config => isPlayableBuild ? WXPlayableConvertCore.GetFakeScriptObject() : UnityUtil.GetEditorConf();

        public static string defaultTemplateDir => isPlayableBuild ? "playable-default" : "wechat-default";
        public static string webglDir = "webgl"; // 导出的webgl目录
        public static string miniGameDir = "minigame"; // 生成小游戏的目录
        public static string audioDir = "Assets"; // 音频资源目录
        public static string frameworkDir = "framework";
        public static string frameworkFilename = "webgl.wasm.framework.unityweb.js";
        public static string wasmWorkerIndexFilename = "webgl.worker.js";
        public static string dataFileSize = string.Empty;
        public static string codeMd5 = string.Empty;
        public static string dataMd5 = string.Empty;
        public static string defaultImgSrc = "Assets/WX-WASM-SDK-V3/Runtime/wechat-default/wx-game-kit/images/background.jpg";

        [Serializable]
        private sealed class AhpExportReport
        {
            // JsonUtility serializes fields, not anonymous-object members or properties.
            public bool success;
            public string exportMode;
            public string buildOutput;
            public string artifactPath;
            public string mainActivityExpectedClassName;
            public string mainActivityClassName;
            public string mainActivityPath;
            public string mainActivityError;
            public float elapsedSeconds;
            public string timestamp;
        }

        /// <summary>
        /// 旧版本插件使用过的默认封面图路径。
        /// 升级到新版本后这些资源的位置已经调整，历史配置里保存的旧路径会失效。
        /// </summary>
        private static readonly string[] legacyDefaultImgSrcs = new string[]
        {
            "Assets/WX-WASM-SDK/wechat-default/images/background.jpg",
            "Assets/WX-WASM-SDK-V2/Runtime/wechat-default/images/background.jpg",
            "Assets/WX-WASM-SDK-V2/Runtime/wechat-default/wx-game-kit/images/background.jpg",
        };
        /// <summary>
        /// 是否在构建试玩，构建开始前修改值，构建结束后恢复值
        /// </summary>
        public static bool isPlayableBuild = false;

        private static bool lastBrotliType = false;
        private static string lastMainActivityClassName = string.Empty;
        private static string lastMainActivityExpectedClassName = string.Empty;
        private static string lastMainActivityPath = string.Empty;
        private static string lastMainActivityError = string.Empty;
        public static bool UseIL2CPP
        {
            get
            {
#if TUANJIE_2022_3_OR_NEWER
                return PlayerSettings.GetScriptingBackend(BuildTargetGroup.WeixinMiniGame) == ScriptingImplementation.IL2CPP;
#else
                return true;
#endif
            }
        }
        // 是否使用 iOS Metal 渲染
        public static bool UseiOSMetal
        {
            get
            {
                return config.CompileOptions.enableiOSMetal;
            }
        }
        // 用于replaceRules判断是否需要注入相关的修改
        public static bool UseEmscriptenGLX
        {
            get
            {
                return config.CompileOptions.enableEmscriptenGLX;
            }
        }
        public static bool EnableRenderThread
        {
            get
            {
#if TUANJIE_1_9_OR_NEWER
                return config.CompileOptions.enableRenderThread;
#else
                return config.CompileOptions.enableRenderThread;
#endif
            }
        }

        private static bool EnableWasmException
        {
            get
            {
#if PLATFORM_WEIXINMINIGAME
                return IsWasmExceptionSupport(PlayerSettings.WeixinMiniGame.exceptionSupport);
#else
                return IsWasmExceptionSupport(PlayerSettings.WebGL.exceptionSupport);
#endif
            }
        }

        private static bool IsWasmExceptionSupport(object exceptionSupport)
        {
            string exceptionSupportName = exceptionSupport.ToString();
            return exceptionSupportName.IndexOf("Wasm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                exceptionSupportName.IndexOf("WebAssembly", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// 刷新 enableRenderThread 配置。有 buildProfile 时从 BuildProfile 读取，否则从全局 PlayerSettings 读取。
        /// 在 DoExport 前调用，确保 EnableRenderThread 属性返回正确值。
        /// </summary>
        public static void RefreshEnableRenderThread(
#if TUANJIE_1_9_OR_NEWER
            UnityEditor.Build.Profile.BuildProfile buildProfile = null
#endif
        )
        {
#if TUANJIE_1_9_OR_NEWER
            if (buildProfile != null)
            {
                bool val = BuildPipeline.IsMiniGameBuildThreadedFromBuildProfile(buildProfile);
                UnityEngine.Debug.LogFormat("[WX] RefreshEnableRenderThread: from BuildProfile, enableRenderThread = {0}", val);
                config.CompileOptions.enableRenderThread = val;
            }
            else
            {
                bool val = BuildPipeline.IsMiniGameBuildThreadedFromPlayerSettings();
                UnityEngine.Debug.LogFormat("[WX] RefreshEnableRenderThread: from PlayerSettings, enableRenderThread = {0}", val);
                config.CompileOptions.enableRenderThread = val;
            }
#else
            UnityEngine.Debug.Log("[WX] RefreshEnableRenderThread: TUANJIE_1_9_OR_NEWER not defined, skipped (using config value: " + config.CompileOptions.enableRenderThread + ")");
#endif
        }
        // public static void SetPlayableEnabled(bool enabled)
        // {
        //     isPlayableBuild = enabled;
        // }
        /// <summary>
        /// 导出前的初始配置
        /// 小游戏模式和试玩模式都会使用这个函数，如果要在这个函数加新方法，建议都以不兼容试玩模式看待
        /// </summary>
        public static void PreInit()
        {
            CheckBuildTarget();
            Init();
            // 可能有顺序要求？如果没要求，可挪到此函数外
            if (!isPlayableBuild)
            {
                ProcessWxPerfBinaries();
                ProcessGameDataReporterPlugin();
            }
            // iOS metal 的相关特性
            ProcessWxiOSMetalBinaries();
            // emscriptenglx的相关特性
            ProcessWxEmscriptenGLXBinaries();
            MakeEnvForLuaAdaptor();
            // JSLib
            SettingWXTextureMinJSLib();
            UpdateGraphicAPI();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
        }
        public static WXExportError PreCheck()
        {
            if (!CheckSDK())
            {
                Debug.LogError("若游戏曾使用旧版本微信SDK，需删除 Assets/WX-WASM-SDK 文件夹后再导入最新工具包。");
                return WXExportError.BUILD_WEBGL_FAILED;
            }
            if (!isPlayableBuild && !CheckBuildTemplate())
            {
                Debug.LogError("因构建模板检查失败终止导出。");
                return WXExportError.BUILD_WEBGL_FAILED;
            }
            if (!isPlayableBuild && CheckInvalidPerfIntegration())
            {
                Debug.LogError("性能分析工具只能用于Development Build, 终止导出!");
                return WXExportError.BUILD_WEBGL_FAILED;
            }
            // 兼容 Unity 2019.4（C# 7.3 无目标类型条件表达式）：显式转 dynamic，让条件表达式结果为 dynamic
            dynamic config = isPlayableBuild ? (dynamic)UnityUtil.GetPlayableEditorConf() : UnityUtil.GetEditorConf();
            if (config.ProjectConf.relativeDST == string.Empty)
            {
                Debug.LogError("请先配置游戏导出路径");
                return WXExportError.BUILD_WEBGL_FAILED;
            }
            return WXExportError.SUCCEED;
        }
        // 可以调用这个来集成
        public static WXExportError DoExport(bool buildWebGL = true)
        {
            LifeCycleEvent.Init();
            Emit(LifeCycle.beforeExport);
            var preCheckResult = PreCheck();
            if (preCheckResult != WXExportError.SUCCEED)
            {
                return preCheckResult;
            }

            PreInit();

            // 根据当前工程路径重新解析 DST，避免序列化的绝对路径在其他机器上失效
            if (!string.IsNullOrEmpty(config.ProjectConf.relativeDST))
            {
                config.ProjectConf.DST = WXSettingsHelper.GetAbsolutePath(config.ProjectConf.relativeDST);
            }

            // 记录上次导出的brotliType
            {
                var filePath = Path.Combine(config.ProjectConf.DST, miniGameDir, "wx-game-kit", "config.json");
                string content = string.Empty;
                if (File.Exists(filePath))
                {
                    content = File.ReadAllText(filePath, Encoding.UTF8);
                }
                Regex regex = new Regex("\"useBrotliMT\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                Match match = regex.Match(content);
                if (match.Success)
                {
                    lastBrotliType = match.Groups[1].Value == "true";
                }
            }

            {
                // 仅删除StreamingAssets目录
                if (config.CompileOptions.DeleteStreamingAssets)
                {
                    UnityUtil.DelectDir(Path.Combine(config.ProjectConf.DST, webglDir + "/StreamingAssets"));
                }

                if (buildWebGL && Build() != 0)
                {
                    return WXExportError.BUILD_WEBGL_FAILED;
                }

                if (WXExtEnvDef.GETDEF("UNITY_2021_2_OR_NEWER") && !config.CompileOptions.DevelopBuild)
                {
                    // 如果是2021版本，官方symbols产生有BUG，这里需要用工具将函数名提取出来
                    var symFile1 = "";
                    if (!UseIL2CPP)
                    {
                        symFile1 = Path.Combine(config.ProjectConf.DST, webglDir, "Code", "wwwroot", "_framework", "dotnet.native.js.symbols");
                    }
                    else
                    {
                        var rootPath = Directory.GetParent(Application.dataPath).FullName;
                        string webglDir = WXExtEnvDef.GETDEF("WEIXINMINIGAME") ? "WeixinMiniGame" : "WebGL";
#if PLATFORM_PLAYABLEADS
                        webglDir = "PlayableAds";
#endif
                        symFile1 = Path.Combine(rootPath, "Library", "Bee", "artifacts", webglDir, "build", config.CompileOptions.enableRenderThread ? "debug_WebGL_wasm_mt" : "debug_WebGL_wasm", "build.js.symbols");
                    }
                    WeChatWASM.UnityUtil.preprocessSymbols(symFile1, GetWebGLSymbolPath());
                    // WeChatWASM.UnityUtil.preprocessSymbols(GetWebGLSymbolPath());
                }

                ConvertCode();
                if (!UseIL2CPP)
                {
                    ConvertDotnetCode();
                }
                string dataFilePath = GetWebGLDataPath();
                string wxTextDataDir = WXAssetsTextTools.GetTextMinDataDir();
                string dataFilePathBackupDir = $"{wxTextDataDir}{WXAssetsTextTools.DS}slim";
                string dataFilePathBackupPath = $"{dataFilePathBackupDir}{WXAssetsTextTools.DS}backup.txt";
                if (!Directory.Exists(dataFilePathBackupDir))
                {
                    Directory.CreateDirectory(dataFilePathBackupDir);
                }
                if (File.Exists(dataFilePathBackupPath))
                {
                    File.Delete(dataFilePathBackupPath);
                }
                File.Copy(dataFilePath, dataFilePathBackupPath);

                if (UnityUtil.GetEngineVersion() == 0 && config.CompileOptions.fbslim && !IsInstantGameAutoStreaming())
                {
                    WXAssetsTextTools.FirstBundleSlim(dataFilePath, (result, info) =>
                    {
                        if (!result)
                        {
                            Debug.LogWarning("[首资源包跳过优化]：因处理失败自动跳过" + info);
                        }

                        finishExport();
                    });
                }
                else
                {
                    finishExport();
                }
            }
            // WASM 导出成功后，如果启用了 AHP，追加 AHP 导出
            if (config.ProjectConf.ahpEnableExport)
            {
                Debug.Log("[AHP] ahpEnableExport=true, starting AHP export...");
                string ahpResult = ExportAHP();
                if (string.IsNullOrEmpty(ahpResult))
                {
                    Debug.LogError("[AHP] AHP export failed.");
                    return WXExportError.AHP_EXPORT_FAILED;
                }
                Debug.Log("[AHP] AHP export succeeded: " + ahpResult);
            }
            return WXExportError.SUCCEED;
        }

        /// <summary>AHP 导出总入口，负责保存 / 还原 EditorUserBuildSettings.exportAsGoogleAndroidProject。</summary>
        public static string ExportAHP()
        {
            if (!CheckAndroidBuildSupport())
                return string.Empty;

            bool savedExportAsGoogleAndroidProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            try
            {
                return ExportAHPInternal();
            }
            finally
            {
                EditorUserBuildSettings.exportAsGoogleAndroidProject = savedExportAsGoogleAndroidProject;
                Debug.Log("[AHP] restored EditorUserBuildSettings.exportAsGoogleAndroidProject = "
                    + savedExportAsGoogleAndroidProject);
            }
        }

        /// <summary>AHP 导出前置检测：Android Build Support 模块，缺失时提示安装。</summary>
        private static bool CheckAndroidBuildSupport()
        {
            bool moduleInstalled = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android);
            bool settingsApiAvailable = AndroidToolsSettingsProxy.IsAvailable;
            if (moduleInstalled && settingsApiAvailable)
                return true;

            string detail = "（检测结果：IsBuildTargetSupported(Android)=" + moduleInstalled
                + ", AndroidExternalToolsSettings 可用=" + settingsApiAvailable + "）";
            string message = "未检测到 Android Build Support 模块，AHP 导出无法进行。\n\n"
                + "请在 Unity Hub → Installs → 当前 Editor → Add modules 中勾选 “Android Build Support”"
                + "（含 SDK & NDK Tools），安装完成后重启 Unity 再重新执行 AHP 导出。\n\n"
                + detail;

            var projConf = config.ProjectConf;
            bool useExistingProject = projConf != null
                && projConf.ahpExportMode == AHPExportMode.FromExistingAndroidProject;
            if (useExistingProject)
            {
                Debug.LogWarning("[AHP] 未检测到 Android Build Support 模块；当前为「从已有 Android 工程导出」模式，"
                    + "不执行 BuildPlayer，将继续尝试使用自定义 SDK/JDK/Gradle 路径。" + detail);
                return true;
            }

            Debug.LogError("[AHP] " + message);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("缺少 Android Build Support", message, "确定");
            return false;
        }

        private static string ExportAHPInternal()
        {
            Debug.Log("[AHP] SDK version: " + WXPluginVersion.pluginVersion);
            ResetLastMainActivityResult();
            EditorWindow notificationWindow =
                Application.isBatchMode ? null : EditorWindow.focusedWindow;

            bool cancelBuild = false;
            string outputPath = string.Empty;

            // read directly from ProjectConf — single source of truth (same pattern as WASM path).
            var projConf = config.ProjectConf;
            lastMainActivityExpectedClassName = projConf.ahpExpectedMainActivityClassName ?? string.Empty;

            // FromExistingAndroidProject 模式：跳过 Phase 1 (BuildPlayer / Android 工程导出),
            // 把用户提供的工程拷贝到缓存目录后, Phase 2 在缓存副本上严格执行所有 patcher.
            bool useExistingProject =
                projConf.ahpExportMode == AHPExportMode.FromExistingAndroidProject;

            // 该 flag 控制 BuildPlayer 是否输出 Gradle 工程而非 APK; 同时被 GetApkOutputPath
            // 用来决定缓存路径是否带 .apk 后缀. 两种模式下都需要为 true (FromExistingAndroidProject
            // 模式不会触发 BuildPlayer, 但仍要保证缓存路径形态与 FromUnityProject 一致).
            // 还原由外层 ExportAHP() 的 finally 负责.
            EditorUserBuildSettings.exportAsGoogleAndroidProject = true;

            // 根据当前工程路径重新解析 DST，避免序列化的绝对路径在其他机器上失效
            if (!string.IsNullOrEmpty(projConf.relativeDST))
            {
                projConf.DST = WXSettingsHelper.GetAbsolutePath(projConf.relativeDST);
            }

            string exportPath = projConf.DST;
            bool cacheAndroidProject = projConf.ahpCacheAndroidProject;
            Debug.Log("[AHP] ahpExportMode=" + projConf.ahpExportMode
                + ", ahpCacheAndroidProject=" + cacheAndroidProject
                + ", exportPath=" + exportPath);

            if (useExistingProject)
            {
                // 校验用户在 UI 中选择的现有 Android 工程路径
                string sourceProjectPath = string.IsNullOrEmpty(projConf.ahpExistingAndroidProjectPath)
                    ? string.Empty
                    : projConf.ahpExistingAndroidProjectPath.Trim();

                if (string.IsNullOrEmpty(sourceProjectPath) || !Directory.Exists(sourceProjectPath))
                {
                    Debug.LogError("[AHP] FromExistingAndroidProject 模式下路径无效: '" + sourceProjectPath + "'");
                    if (!Application.isBatchMode)
                        EditorUtility.DisplayDialog("错误",
                            "已有 Android 工程路径无效，请在面板中选择有效的 Gradle 工程根目录",
                            "确定");
                    return string.Empty;
                }

                // FromExistingAndroidProject 不做结构预设——用户工程的模块布局各异（组合式/引用式/自定义）。
                // 仅报告检测到的事实，由 Phase 2 的开放检测决定每个模块的 patch/built 成败。
                bool hasSettings = File.Exists(AHPPathUtils.GetGradleSettingsFile(sourceProjectPath));
                bool hasLauncher = Directory.Exists(AHPPathUtils.GetGradleModuleDirectory(
                    sourceProjectPath, AHPPathUtils.LauncherModuleName));
                bool hasUnityLib = Directory.Exists(AHPPathUtils.GetGradleModuleDirectory(
                                    sourceProjectPath, AHPPathUtils.UnityLibraryModuleName))
                                || Directory.Exists(AHPPathUtils.GetGradleModuleDirectory(
                                    sourceProjectPath, AHPPathUtils.TuanjieLibraryModuleName));
                Debug.Log("[AHP] FromExistingAndroidProject source structure: settings.gradle=" + hasSettings
                    + ", launcher=" + hasLauncher
                    + ", unity/tuanjieLibrary=" + hasUnityLib);

                // 把整个 android 工程拷贝到与 BuildPlayer 输出一致的缓存目录;
                // patcher 在缓存副本上工作, 用户原工程保持只读. Phase 2 完全不感知模式.
                outputPath = AHPProjectExporter.GetApkOutputPath();
                UnityUtil.DelectDir(outputPath);
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

                // 排除常见无需拷贝的目录/文件:
                //   .git/.idea/.vscode  - 版本控制 / IDE 元数据
                //   .DS_Store/Thumbs.db - 操作系统垃圾文件
                //
                // 注意: build 目录不能放在 excludedDirs 中!
                //   excludedDirs 按目录名匹配（Path.GetFileName），会误伤所有层级的 build/ 目录，
                //   包括 tuanjieLibrary/src/main/Il2CppOutputProject/IL2CPP/build/deploy/il2cpp.exe。
                //   改为在 copy 完成后显式删除根目录下的 build/。
                var excludedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    ".git", ".idea", ".vscode",
                };
                var excludedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    ".DS_Store", "Thumbs.db",
                };

                Debug.Log("[AHP] FromExistingAndroidProject: copy " + sourceProjectPath + " => " + outputPath);
                CopyDirectoryRecursive(sourceProjectPath, outputPath, excludedDirs, excludedFiles);

                // 显式删除根目录的 build/ (Gradle 构建产物，新缓存路径用不上)。
                // 不能在 excludedDirs 中通过名称排除，因为会误伤
                // tuanjieLibrary/src/main/Il2CppOutputProject/IL2CPP/build/deploy/il2cpp.exe。
                string rootBuildDir = AHPPathUtils.GetGradleBuildDirectory(outputPath);
                if (Directory.Exists(rootBuildDir))
                {
                    Debug.Log("[AHP] FromExistingAndroidProject: removing root build/ dir: " + rootBuildDir);
                    Directory.Delete(rootBuildDir, true);
                }

                // 移除用户原工程中跨机器硬编码的 JAVA_HOME 路径 (Tuanjie BuildPlayer 在 gradlew.bat
                // 顶部塞了 set JAVA_HOME=..., 跨机器导入会指向不存在的目录, 覆盖 SDK 注入的 env var).
                // FromExistingAndroidProject 同样需要清理——不信任外部工程的手动配置。
                AHPProjectExporter.ScrubMachineSpecificPaths(outputPath);
            }
            else
            {
                bool ok = AHPProjectExporter.ExportAndroidProjectFolder(out cancelBuild, out outputPath);
                if (!ok && !cancelBuild && !Application.isBatchMode)
                    EditorUtility.DisplayDialog("错误", "导出失败, 请在控制台查看详细日志", "确定");

                if (!ok)
                {
                    Debug.Log("取消构建");
                    AHPProjectExporter.RestoreBuildTarget(false);
                    return string.Empty;
                }
            }

            // Phase 2: Gradle patching + build — wrapped in try-finally to guarantee
            // RestoreBuildTarget is called even if an unexpected exception occurs.
            bool pipelineSuccess = false;
            try
            {
                string sdkRoot = UnityUtil.GetWxSDKRootPath();
                bool preferCommonLocalAar = UnityUtil.GetEngineVersion() != UnityUtil.EngineVersion.Unity;
                string localAarFirstTryDir;
                string localAarSecondTryDir;
                string localAarSrcDir = AHPPathUtils.ResolveAhpLocalAarDir(
                    preferCommonLocalAar,
                    out localAarFirstTryDir,
                    out localAarSecondTryDir);
                string localAarDestDir = AHPPathUtils.GetProjectAhpLocalAarDirectory(outputPath);

                if (Directory.Exists(localAarSrcDir))
                {
                    // Direct directory copy (faster, no System.IO.Compression dependency)
                    CopyDirectoryRecursive(localAarSrcDir, localAarDestDir);
                    // Debug.Log("[AHP] localAar copied from directory: " + localAarSrcDir);
                }
                else
                {
                    Debug.LogError("[AHP] localAar source not found. Checked directories: "
                        + localAarFirstTryDir + " | " + localAarSecondTryDir);
                }

                // copy AHP plugin
                // ahp-product 作为完整小游戏插件目录，结构对齐 ahp-minigame-startdemo：
                //   ahp-product/
                //     pkgcode/plugin-debug.wxapkg   ← gradle 直出的主产物
                //     biz-jslib/                    ← jslib 转换器输出的 JS 函数表（本轮稍后拷入）
                string ahpProductDir = AHPPathUtils.GetAhpOutputDirectory(exportPath);
                if (Directory.Exists(ahpProductDir))
                {
                    Directory.Delete(ahpProductDir, true);
                }
                Directory.CreateDirectory(ahpProductDir);
                string ahpPluginDir = Path.Combine(
                    ahpProductDir, AHPPathUtils.AhpPackageCodeDirectoryName);
                Directory.CreateDirectory(ahpPluginDir);
                Debug.Log("[AHP] Build input: projectPath=" + outputPath + ", ahpPluginDir=" + ahpPluginDir + ", cleanupProjectDir=" + (!cacheAndroidProject));
                AHPProjectBuilder.AHPBuildResult buildResult = AHPProjectBuilder.Build(
                    outputPath,
                    ahpPluginDir,
                    projConf.ahpExpectedMainActivityClassName,
                    !cacheAndroidProject);
                lastMainActivityClassName = buildResult.mainActivityClassName ?? string.Empty;
                lastMainActivityExpectedClassName = buildResult.mainActivityExpectedClassName ?? string.Empty;
                lastMainActivityPath = buildResult.mainActivityPath ?? string.Empty;
                lastMainActivityError = buildResult.mainActivityError ?? string.Empty;
                Debug.Log("[AHP] Build result: success=" + buildResult.success + ", zipPath=" + (buildResult.zipPath ?? "(null)"));
                if (!buildResult.success)
                {
                    // 构建失败时整体清理 ahp-product/（含 pkgcode 子目录）
                    if (Directory.Exists(ahpProductDir))
                        Directory.Delete(ahpProductDir, true);
                    Debug.LogError("build failed");
                    return string.Empty;
                }

                // Copy configured SDK directories together with the generated
                // AHP artifact. Every entry uses the same cleanup + recursive
                // copy flow; artifact destinations are configurable and may
                // contain multiple paths.
                var artifactDestinationDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var ahpOutputDirs = new List<string>();
                foreach (AHPPathUtils.AhpOutputCopyConfig copyConfig
                    in AHPPathUtils.GetAhpOutputCopyConfigs())
                {
                    string sourceDir = AHPPathUtils.GetSdkAhpDirectory(
                        sdkRoot, copyConfig.SourceRelativeDirectory);
                    string destinationDir = AHPPathUtils.GetOutputRelativeDirectory(
                        exportPath, copyConfig.SourceRelativeDirectory);
                    ahpOutputDirs.Add(destinationDir);

                    if (IsSameOrNestedDirectory(sourceDir, destinationDir))
                    {
                        Debug.LogWarning("[AHP] Skipping supplemental directory copy because source and "
                            + "destination overlap: source='" + sourceDir + "', destination='"
                            + destinationDir + "'");
                        continue;
                    }

                    if (Directory.Exists(destinationDir))
                    {
                        Directory.Delete(destinationDir, true);
                    }

                    if (Directory.Exists(sourceDir))
                    {
                        foreach (string artifactDestinationDirectory
                            in copyConfig.ArtifactDestinationRelativeDirectories)
                        {
                            if (!string.IsNullOrEmpty(artifactDestinationDirectory))
                            {
                                artifactDestinationDirs.Add(AHPPathUtils.GetOutputRelativeDirectory(
                                    exportPath, artifactDestinationDirectory));
                            }
                        }

                        CopyDirectoryRecursive(sourceDir, destinationDir);
                        Debug.Log("[AHP] " + copyConfig.SourceRelativeDirectory + " copied: "
                            + sourceDir + " => " + destinationDir);
                    }
                    else
                    {
                        Debug.LogWarning("[AHP] " + copyConfig.SourceRelativeDirectory
                            + " source not found: " + sourceDir);
                    }
                }

                // startdemo 模板里的 AppID 占位符替换为工程配置的 AppID
                try
                {
                    string configuredAppId = config.ProjectConf != null ? config.ProjectConf.Appid : null;
                    string startDemoDir = Path.Combine(exportPath, AHPPathUtils.AhpStartDemoDirectoryName);
                    foreach (string relativeFile in new[] { "config.js", "project.config.json" })
                    {
                        string targetFile = Path.Combine(startDemoDir, relativeFile);
                        if (!File.Exists(targetFile))
                            continue;

                        string text = File.ReadAllText(targetFile);
                        if (!text.Contains(AHPPathUtils.AhpAppIdPlaceholder))
                            continue;

                        if (string.IsNullOrEmpty(configuredAppId))
                        {
                            Debug.LogWarning("[AHP] 未配置 AppID，" + relativeFile + " 中的占位符 "
                                + AHPPathUtils.AhpAppIdPlaceholder + " 未替换，请手动填写。");
                            continue;
                        }

                        File.WriteAllText(targetFile,
                            text.Replace(AHPPathUtils.AhpAppIdPlaceholder, configuredAppId));
                        Debug.Log("[AHP] " + relativeFile + " AppID placeholder replaced: " + configuredAppId);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[AHP] startdemo AppID 占位符替换失败（不阻断导出）: " + ex.Message);
                }

                // 业务 jslib 自动转换为 biz-jslib JS 模块并注入 game.js（永不阻断导出）
                try
                {
                    string demoDir = Path.Combine(exportPath, "ahp-minigame-startdemo");
                    if (Directory.Exists(demoDir))
                    {
                        string assetsDir = Application.dataPath;
                        var jslibCfg = AHPJslibConfig.Load();
                        AHPJslibTranspiler.TranspileForExport(
                            assetsDir,
                            demoDir,
                            jslibCfg.excludedJslibs,
                            out var jslibReport);
                        Debug.Log("[AHP][jslib] transpile done. " +
                            "green=" + jslibReport.Green +
                            " yellow=" + jslibReport.Yellow +
                            " red=" + jslibReport.Red +
                            " skipped=" + jslibReport.Skipped +
                            (string.IsNullOrEmpty(jslibReport.SkipReason) ? "" : " reason=" + jslibReport.SkipReason));

                        // 将生成的 biz-jslib/ 同步拷贝一份到 ahp-product/biz-jslib/，
                        // 使 ahp-product 作为「完整小游戏插件目录」可以被 game.js 直接 require
                        try
                        {
                            string demoBizJslibDir = Path.Combine(demoDir, "biz-jslib");
                            string productBizJslibDir = Path.Combine(ahpProductDir, "biz-jslib");
                            if (Directory.Exists(demoBizJslibDir))
                            {
                                if (Directory.Exists(productBizJslibDir))
                                    Directory.Delete(productBizJslibDir, true);
                                CopyDirectoryRecursive(demoBizJslibDir, productBizJslibDir);
                                Debug.Log("[AHP][jslib] biz-jslib mirrored to ahp-product: " + productBizJslibDir);
                            }
                            else
                            {
                                Debug.LogWarning("[AHP][jslib] biz-jslib source dir not found, skip mirror: " + demoBizJslibDir);
                            }
                        }
                        catch (Exception mirrorEx)
                        {
                            Debug.LogWarning("[AHP][jslib] 镜像 biz-jslib 到 ahp-product 失败（已忽略，不阻断导出）: " + mirrorEx.Message);
                        }

                        // 把扫描结果写回 ProjectSettings/WXAHPJslibManifest.jsonc 供业务方查看/维护
                        try
                        {
                            var jslibScan = AHPJslibConfig.ScanAllJslibs(jslibCfg.excludedJslibs);
                            jslibCfg.WriteManifestAfterExport(jslibScan);
                            Debug.Log("[AHP][jslib] manifest written: " + AHPJslibConfig.GetManifestAbsolutePath());
                        }
                        catch (Exception manifestEx)
                        {
                            Debug.LogWarning("[AHP][jslib] manifest 写入失败（已忽略，不阻断导出）：" + manifestEx.Message);
                        }
                    }
                }
                catch (Exception jslibEx)
                {
                    Debug.LogWarning("[AHP][jslib] 转换器顶层异常（已忽略，不阻断导出）: " + jslibEx.Message);
                }

                // Copy the built artifact into every configured destination directory.
                if (artifactDestinationDirs.Count == 0)
                {
                    Debug.LogWarning("[AHP] No configured output directory accepts the build artifact copy.");
                }
                else if (string.IsNullOrEmpty(buildResult.zipPath)
                    || !File.Exists(buildResult.zipPath))
                {
                    Debug.LogWarning("[AHP] Build artifact not found, skipping artifact destination copies. zipPath="
                        + (buildResult.zipPath ?? "(null)"));
                }
                else
                {
                    foreach (string artifactDestinationDir in artifactDestinationDirs)
                    {
                        if (!Directory.Exists(artifactDestinationDir))
                            Directory.CreateDirectory(artifactDestinationDir);
                        string artifactCopyPath = AHPPathUtils.GetOutputFilePath(
                            artifactDestinationDir, Path.GetFileName(buildResult.zipPath));
                        File.Copy(buildResult.zipPath, artifactCopyPath, true);
                        Debug.Log("[AHP] build artifact copied to destination: "
                            + buildResult.zipPath + " => " + artifactCopyPath);
                    }
                }

                // Cleanup is now handled by AHPProjectBuilder.Build (via cleanupProjectDir flag).
                // When cacheAndroidProject=true, the intermediate project is preserved.
                if (cacheAndroidProject)
                {
                    bool cacheExists = Directory.Exists(outputPath);
                    long cacheBytes = 0;
                    int cacheFileCount = 0;
                    if (cacheExists)
                    {
                        try
                        {
                            foreach (var f in Directory.EnumerateFiles(outputPath, "*", SearchOption.AllDirectories))
                            {
                                cacheFileCount++;
                                try { cacheBytes += new FileInfo(f).Length; } catch { }
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.LogWarning("[AHP] Cache stat failed: " + ex.Message);
                        }
                    }
                    Debug.Log("[AHP] Android cache preserved: path=" + outputPath
                        + ", exists=" + cacheExists
                        + ", files=" + cacheFileCount
                        + ", size=" + (cacheBytes / 1024.0 / 1024.0).ToString("F2") + " MiB");
                }
                else
                {
                    Debug.Log("[AHP] Android cache discarded (ahpCacheAndroidProject=false), path=" + outputPath
                        + ", stillExists=" + Directory.Exists(outputPath));
                }

                // Summarize final AHP outputs under exportPath:
                //   <exportPath>/ahp-product/pkgcode/plugin-debug.wxapkg   ← main artifact（gradle 直出）
                //   <exportPath>/ahp-product/biz-jslib/                   ← AHP jslib 转换器输出（镜像自 demo）
                //   <exportPath>/<configured SDK output dirs>/            ← recursively copied SDK assets
                //   <outputPath>/                                         ← cached Gradle project (only if cacheAndroidProject)
                {
                string artifactPath = AHPPathUtils.GetAhpArtifactPath(
                    ahpPluginDir, AHPPathUtils.AhpWxapkgFileName);
                    bool artifactExists = File.Exists(artifactPath);
                    long artifactBytes = 0;
                    if (artifactExists)
                    {
                        try { artifactBytes = new FileInfo(artifactPath).Length; } catch { }
                    }
                    Debug.Log("[AHP] ========== Export complete ==========");
                    Debug.Log("[AHP] exportPath      = " + exportPath);
                    Debug.Log("[AHP] wxapkg          = " + artifactPath
                        + " (exists=" + artifactExists
                        + ", size=" + (artifactBytes / 1024.0 / 1024.0).ToString("F2") + " MiB)");
                    Debug.Log("[AHP] supplementalDirs = " + string.Join(", ", ahpOutputDirs.ToArray()));
                    Debug.Log("[AHP] gradleProject   = " + outputPath
                        + " (cached=" + cacheAndroidProject
                        + ", exists=" + Directory.Exists(outputPath) + ")");
                    Debug.Log("[AHP] buildResult     = success=" + buildResult.success + ", zipPath=" + buildResult.zipPath);
                }

                if (!Application.isBatchMode)
                    UnityUtil.ShowInExplorer(outputPath);
                pipelineSuccess = true;
                return buildResult.zipPath;
            }
            finally
            {
                LogAHPActivityResult(notificationWindow);
                AHPProjectExporter.RestoreBuildTarget(pipelineSuccess);
            }
        }

        private static void ResetLastMainActivityResult()
        {
            lastMainActivityClassName = string.Empty;
            lastMainActivityExpectedClassName = string.Empty;
            lastMainActivityPath = string.Empty;
            lastMainActivityError = string.Empty;
        }

        private static void LogAHPActivityResult(EditorWindow notificationWindow)
        {
            // Build may fail before AHPProjectBuilder reaches the post-build
            // MainActivity.txt check. Do not report that case as an Activity
            // mismatch with empty path/className.
            if (string.IsNullOrEmpty(lastMainActivityPath))
                return;

            string expectedClassName = lastMainActivityExpectedClassName ?? string.Empty;
            string expectedClassNameForMessage = string.IsNullOrEmpty(expectedClassName)
                ? "(empty)"
                : expectedClassName;
            bool hasClassName = !string.IsNullOrEmpty(lastMainActivityClassName);
            bool passed = string.IsNullOrEmpty(lastMainActivityError)
                && hasClassName
                && string.Equals(
                    lastMainActivityClassName,
                    expectedClassName,
                    StringComparison.Ordinal);

            string checkMessage = !string.IsNullOrEmpty(lastMainActivityError)
                ? lastMainActivityError
                : (passed
                    ? "入口 Activity 与预期一致"
                    : "当前插件入口 Activity 为 " + lastMainActivityClassName
                        + " 而非 " + expectedClassNameForMessage
                        + "，请确认插件只启动一个 Activity 且运行时不会切换");
            string checkLog = "[AHP] MainActivity check: status="
                + (passed ? "Passed" : "Warning")
                + ", className=" + (hasClassName ? lastMainActivityClassName : "(empty)")
                + ", expected=" + expectedClassNameForMessage
                + ", path=" + (lastMainActivityPath ?? "(null)")
                + ", message=" + checkMessage;

            if (passed)
            {
                Debug.Log(checkLog);
                return;
            }

            if (Application.isBatchMode)
            {
                // CLI/batchmode: keep the failed check as a warning log only.
                Debug.LogWarning(checkLog);
                return;
            }

            Debug.Log(checkLog);
            Debug.LogWarning("[AHP] " + checkMessage
                + ", path=" + (lastMainActivityPath ?? "(null)"));
            if (notificationWindow != null)
                notificationWindow.ShowNotification(new GUIContent(checkMessage));
        }

        private static bool IsSameOrNestedDirectory(string sourceDir, string destinationDir)
        {
            if (string.IsNullOrEmpty(sourceDir) || string.IsNullOrEmpty(destinationDir))
                return false;

            string source = NormalizeDirectoryPath(sourceDir);
            string destination = NormalizeDirectoryPath(destinationDir);
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(destination))
                return false;

            return IsDirectoryOrDescendant(source, destination)
                || IsDirectoryOrDescendant(destination, source);
        }

        private static bool IsDirectoryOrDescendant(string parent, string child)
        {
            if (string.Equals(parent, child, StringComparison.OrdinalIgnoreCase))
                return true;

            string separator = parent.EndsWith(Path.DirectorySeparatorChar.ToString(),
                StringComparison.Ordinal)
                || parent.EndsWith(Path.AltDirectorySeparatorChar.ToString(),
                    StringComparison.Ordinal)
                ? ""
                : Path.DirectorySeparatorChar.ToString();
            return child.StartsWith(parent + separator, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeDirectoryPath(string path)
        {
            string normalized;
            try
            {
                normalized = Path.GetFullPath(path);
            }
            catch
            {
                normalized = path;
            }

            if (normalized.Length > 1)
            {
                normalized = normalized.TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar);
            }
            return normalized;
        }

        /// <summary>
        /// AHP 独立 batchmode 入口，与 DoExport（WASM）对齐。
        /// 调用方式: -executeMethod WeChatWASM.WXConvertCore.DoExportAHP -- --export-mode ... --build-output ...
        /// 
        /// 支持参数（-- 分隔符后）：
        ///   --export-mode       FromUnityProject | FromExistingAndroidProject
        ///   --build-output      Wxapkg | Bundle
        ///   --existing-project  /path/to/project (FromExistingAndroidProject 时需)
        ///   --report            /path/to/report.json
        /// </summary>
        public static void DoExportAHP()
        {
            int code = 1;
            string reportPath = null;
            var startTime = DateTime.Now;

            try
            {
                var projConf = config.ProjectConf;
                var args = ParseCliArgs();

                string modeStr = GetArg(args, "--export-mode");
                string outputStr = GetArg(args, "--build-output");
                string existingProj = GetArg(args, "--existing-project");
                reportPath = GetArg(args, "--report");

                if (modeStr != null)
                {
                    if (Enum.TryParse<AHPExportMode>(modeStr, out var em))
                        projConf.ahpExportMode = em;
                    else
                        Debug.LogWarning($"[AHP] Invalid --export-mode '{modeStr}', using default");
                }
                if (outputStr != null)
                {
                    if (Enum.TryParse<AHPBuildOutput>(outputStr, out var bo))
                        projConf.ahpBuildOutput = bo;
                    else
                        Debug.LogWarning($"[AHP] Invalid --build-output '{outputStr}', using default");
                }
                if (existingProj != null)
                    projConf.ahpExistingAndroidProjectPath = existingProj;

                if (string.IsNullOrEmpty(projConf.Appid))
                {
                    Debug.LogError("[AHP] AppId 未配置，请在 MiniGameConfig.asset 中设置");
                    return;
                }

                string modeLabel = modeStr ?? projConf.ahpExportMode.ToString();
                string outputLabel = outputStr ?? projConf.ahpBuildOutput.ToString();
                Debug.Log($"[AHP] DoExportAHP {modeLabel} × {outputLabel} starting...");

                string result = ExportAHP();

                bool success = !string.IsNullOrEmpty(result);
                if (success) { Debug.Log("[AHP] DoExportAHP succeeded: " + result); code = 0; }
                else Debug.LogError("[AHP] DoExportAHP failed");

                if (!string.IsNullOrEmpty(reportPath))
                {
                    var dir = Path.GetDirectoryName(reportPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    var report = new AhpExportReport
                    {
                        success = success,
                        exportMode = modeLabel,
                        buildOutput = outputLabel,
                        artifactPath = result ?? "",
                        mainActivityExpectedClassName = lastMainActivityExpectedClassName,
                        mainActivityClassName = lastMainActivityClassName,
                        mainActivityPath = lastMainActivityPath,
                        mainActivityError = lastMainActivityError,
                        elapsedSeconds = (float)(DateTime.Now - startTime).TotalSeconds,
                        timestamp = DateTime.Now.ToString("o")
                    };
                    File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[AHP] Exception: " + ex);
            }
            finally
            {
                EditorApplication.Exit(code);
            }
        }

        /// <summary>
        /// 轻量 CLI 参数解析。扫描 `--` 分隔符后的 `--key value` 对。
        /// 不依赖任何外部库，适合 Unity batchmode。
        /// </summary>
        private static Dictionary<string, string> ParseCliArgs()
        {
            var result = new Dictionary<string, string>();
            var all = Environment.GetCommandLineArgs();
            bool afterSeparator = false;

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == "--") { afterSeparator = true; continue; }
                if (!afterSeparator) continue;
                if (all[i].StartsWith("--") && i + 1 < all.Length && !all[i + 1].StartsWith("--"))
                    result[all[i]] = all[++i];
            }
            return result;
        }

        private static string GetArg(Dictionary<string, string> args, string key)
        {
            args.TryGetValue(key, out var value);
            return value; // null if not found
        }

        private static int GetEnabledFlagStringIndex(string inAllText, string inTagStr)
        {
            try
            {
                int tagStrIdx = inAllText.IndexOf(inTagStr);
                if (tagStrIdx == -1) throw new Exception($"Tag string '{inTagStr}' not found.");

                int enabledStrIdx = inAllText.IndexOf("enabled: ", tagStrIdx);
                if (enabledStrIdx == -1) throw new Exception("'enabled: ' string not found after tag.");

                // inAllText[enabledStrIdx] == 'e'
                // And that is to say, inAllText[enabledStrIdx + 9] should be 0 or 1
                return enabledStrIdx + 9;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"Failed to get enabled flag string index: {ex.Message}");
                return -1; // -1 means failed
            }
        }

        private static void SetPluginCompatibilityByModifyingMetadataFile(string inAssetPath, bool inEnabled)
        {
            try
            {
                string metaPath = AssetDatabase.GetTextMetaFilePathFromAssetPath(inAssetPath); // 获取.meta文件的路径
                string enableFlagStr = inEnabled ? "1" : "0";

                // 读取.meta文件
                // 处理WebGL
                string metaContent = File.ReadAllText(metaPath);
                int idxWebGLEnableFlag = GetEnabledFlagStringIndex(metaContent, "WebGL: WebGL");

                metaContent = metaContent.Remove(idxWebGLEnableFlag, 1).Insert(idxWebGLEnableFlag, enableFlagStr);
                // WeixinMiniGame
                int idxWeixinMiniGameEnableFlag = GetEnabledFlagStringIndex(metaContent, "WeixinMiniGame: WeixinMiniGame");

                metaContent = metaContent.Remove(idxWeixinMiniGameEnableFlag, 1).Insert(idxWeixinMiniGameEnableFlag, enableFlagStr);

                // 写回.meta文件

                File.WriteAllText(metaPath, metaContent);
                AssetDatabase.ImportAsset(inAssetPath, ImportAssetOptions.ForceUpdate);
            }
            catch (Exception ex)
            {
                // 避免 Error 日志阻塞打包流程
                UnityEngine.Debug.LogWarning($"Failed to enable plugin asset: {ex.Message}");
            }
        }

        private static void ProcessWxPerfBinaries()
        {
            string[] wxPerfPlugins;
            string DS = WXAssetsTextTools.DS;
            if (UnityUtil.GetSDKMode() == UnityUtil.SDKMode.Package)
            {
                wxPerfPlugins = new string[]
                {
                    $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}WxPerfJsBridge.jslib",
                    $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}wx_perf_2022.a",
                    $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}wx_perf_2021.a",
                };
            }
            else
            {
                string jsLibRootDir = $"Assets{DS}WX-WASM-SDK-V3{DS}Runtime{DS}Plugins{DS}";

                // 下方顺序不可变动
                wxPerfPlugins = new string[]
                {
                     $"{jsLibRootDir}WxPerfJsBridge.jslib",
                     $"{jsLibRootDir}wx_perf_2022.a",
                     $"{jsLibRootDir}wx_perf_2021.a",
                };
            }

            {
                // WxPerfJsBridge.jslib
                var wxPerfJSBridgeImporter = AssetImporter.GetAtPath(wxPerfPlugins[0]) as PluginImporter;
#if PLATFORM_PLAYABLEADS
				wxPerfJSBridgeImporter.SetCompatibleWithPlatform(BuildTarget.PlayableAds, config.CompileOptions.enablePerfAnalysis);
#elif PLATFORM_WEIXINMINIGAME
                wxPerfJSBridgeImporter.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, config.CompileOptions.enablePerfAnalysis);
#else
                wxPerfJSBridgeImporter.SetCompatibleWithPlatform(BuildTarget.WebGL, config.CompileOptions.enablePerfAnalysis);
#endif
                SetPluginCompatibilityByModifyingMetadataFile(wxPerfPlugins[0], config.CompileOptions.enablePerfAnalysis);
            }

            {
                // wx_perf_2022.a
                bool bShouldEnablePerf2022Plugin = config.CompileOptions.enablePerfAnalysis && IsCompatibleWithUnity202203OrNewer();

                var wxPerf2022Importer = AssetImporter.GetAtPath(wxPerfPlugins[1]) as PluginImporter;

#if PLATFORM_PLAYABLEADS
				wxPerf2022Importer.SetCompatibleWithPlatform(BuildTarget.PlayableAds, bShouldEnablePerf2022Plugin);
#elif PLATFORM_WEIXINMINIGAME
                wxPerf2022Importer.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, bShouldEnablePerf2022Plugin);
#else
                wxPerf2022Importer.SetCompatibleWithPlatform(BuildTarget.WebGL, bShouldEnablePerf2022Plugin);
#endif
                SetPluginCompatibilityByModifyingMetadataFile(wxPerfPlugins[1], bShouldEnablePerf2022Plugin);
            }

            {
                // wx_perf_2021.a
                bool bShouldEnablePerf2021Plugin = config.CompileOptions.enablePerfAnalysis && IsCompatibleWithUnity202102To202203();

                var wxPerf2021Importer = AssetImporter.GetAtPath(wxPerfPlugins[2]) as PluginImporter;
#if PLATFORM_PLAYABLEADS
                wxPerf2021Importer.SetCompatibleWithPlatform(BuildTarget.PlayableAds, bShouldEnablePerf2021Plugin);
#elif PLATFORM_WEIXINMINIGAME
                wxPerf2021Importer.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, bShouldEnablePerf2021Plugin);
#else
                wxPerf2021Importer.SetCompatibleWithPlatform(BuildTarget.WebGL, bShouldEnablePerf2021Plugin);
#endif
                SetPluginCompatibilityByModifyingMetadataFile(wxPerfPlugins[2], bShouldEnablePerf2021Plugin);
            }
            AssetDatabase.Refresh();
        }

        private static void ProcessGameDataReporterPlugin()
        {
            string DS = WXAssetsTextTools.DS;
            string jsLibPath = UnityUtil.GetSDKMode() == UnityUtil.SDKMode.Package
                ? $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}GameDataReporter.jslib"
                : $"Assets{DS}WX-WASM-SDK-V3{DS}Runtime{DS}Plugins{DS}GameDataReporter.jslib";

            var importer = AssetImporter.GetAtPath(jsLibPath) as PluginImporter;
            if (importer == null)
            {
                return;
            }
            bool enable = config.CompileOptions.enableGameDataReporter;
#if PLATFORM_PLAYABLEADS
            importer.SetCompatibleWithPlatform(BuildTarget.PlayableAds, enable);
#elif PLATFORM_WEIXINMINIGAME
            importer.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, enable);
#else
            importer.SetCompatibleWithPlatform(BuildTarget.WebGL, enable);
#endif
            SetPluginCompatibilityByModifyingMetadataFile(jsLibPath, enable);
        }

        private static void ProcessWxEmscriptenGLXBinaries()
        {
            string[] glLibs;
            string DS = WXAssetsTextTools.DS;
            if (UnityUtil.GetSDKMode() == UnityUtil.SDKMode.Package)
            {
                glLibs = new string[]
                {
                    $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}libemscriptenglx.a",
                    $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}libemscriptenglx_2021.a",
                    $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}libemscriptenglx-mt.a",
                    $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}libemscriptenglx-mt-wasmex.a",
                };
            }
            else
            {
                string glLibRootDir = $"Assets{DS}WX-WASM-SDK-V3{DS}Runtime{DS}Plugins{DS}";

                // 下方顺序不要变动
                glLibs = new string[]
                {
                    $"{glLibRootDir}libemscriptenglx.a",
                    $"{glLibRootDir}libemscriptenglx_2021.a",
                    $"{glLibRootDir}libemscriptenglx-mt.a",
                    $"{glLibRootDir}libemscriptenglx-mt-wasmex.a",
                };
            }

            bool enableGLX = config.CompileOptions.enableEmscriptenGLX;
            bool enableRenderThread = EnableRenderThread;
            bool enableWasmException = EnableWasmException;
            bool enableGLXMTPlugin = enableGLX && enableRenderThread && !enableWasmException;
            bool enableGLXMTWasmExceptionPlugin = enableGLX && enableRenderThread && enableWasmException;

            {
                // unity2022, tuanjie lib引入
                bool showEnableGLX2022Plugin = enableGLX && !enableRenderThread && IsCompatibleWithUnity202203OrNewer();

                var glx2022Importer = AssetImporter.GetAtPath(glLibs[0]) as PluginImporter;
#if PLATFORM_WEIXINMINIGAME
                    glx2022Importer.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, showEnableGLX2022Plugin);
#else
                glx2022Importer.SetCompatibleWithPlatform(BuildTarget.WebGL, showEnableGLX2022Plugin);
#endif
                SetPluginCompatibilityByModifyingMetadataFile(glLibs[0], showEnableGLX2022Plugin);
            }

            {
                // unity2021 lib引入
                bool showEnableGLX2021Plugin = enableGLX && !enableRenderThread && IsCompatibleWithUnity202102To202203();

                var glx2021Importer = AssetImporter.GetAtPath(glLibs[1]) as PluginImporter;
#if PLATFORM_WEIXINMINIGAME
                    glx2021Importer.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, showEnableGLX2021Plugin);
#else
                glx2021Importer.SetCompatibleWithPlatform(BuildTarget.WebGL, showEnableGLX2021Plugin);
#endif
                SetPluginCompatibilityByModifyingMetadataFile(glLibs[1], showEnableGLX2021Plugin);
            }

            {
                // 渲染线程 lib 引入
                var glxMTImporter = AssetImporter.GetAtPath(glLibs[2]) as PluginImporter;
#if PLATFORM_WEIXINMINIGAME
                    glxMTImporter.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, enableGLXMTPlugin);
#else
                glxMTImporter.SetCompatibleWithPlatform(BuildTarget.WebGL, enableGLXMTPlugin);
#endif
                SetPluginCompatibilityByModifyingMetadataFile(glLibs[2], enableGLXMTPlugin);
            }

            {
                // 渲染线程 + Wasm Exception lib 引入
                var glxMTWasmExceptionImporter = AssetImporter.GetAtPath(glLibs[3]) as PluginImporter;
#if PLATFORM_WEIXINMINIGAME
                    glxMTWasmExceptionImporter.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, enableGLXMTWasmExceptionPlugin);
#else
                glxMTWasmExceptionImporter.SetCompatibleWithPlatform(BuildTarget.WebGL, enableGLXMTWasmExceptionPlugin);
#endif
                SetPluginCompatibilityByModifyingMetadataFile(glLibs[3], enableGLXMTWasmExceptionPlugin);
            }

            AssetDatabase.Refresh();
        }

        /**
         * Lua Adaptor Settings.
         */

        private static bool GetRequiredLuaHeaderFiles(out Dictionary<string, string> luaPaths)
        {
            luaPaths = new Dictionary<string, string>()
            {
                {"lua.h", null},
                {"lobject.h", null},
                {"lstate.h", null},
                {"lfunc.h", null},
                {"lapi.h", null},
                {"lstring.h", null},
                {"ltable.h", null},
                {"lauxlib.h", null},
            };

            string rootPath = Directory.GetParent(Application.dataPath).ToString();
            string[] paths = Directory.GetFiles(rootPath, "*.h", SearchOption.AllDirectories);
            foreach (var path in paths)
            {
                string filename = Path.GetFileName(path);
                if (luaPaths.ContainsKey(Path.GetFileName(path)))
                {
                    luaPaths[filename] = path;
                }
            }

            foreach (var expectFile in luaPaths)
            {
                if (expectFile.Value == null)
                {
                    return false;
                }
            }

            return true;
        }

        private static void ProcessWxiOSMetalBinaries()
        {
            string[] glLibs;
            string DS = WXAssetsTextTools.DS;
            if (UnityUtil.GetSDKMode() == UnityUtil.SDKMode.Package)
            {
                glLibs = new string[]
                {
                $"Packages{DS}com.qq.weixin.minigame{DS}Editor{DS}BuildProfile{DS}lib{DS}libwx-metal-cpp.bc",
                $"Packages{DS}com.qq.weixin.minigame{DS}Editor{DS}BuildProfile{DS}lib{DS}mtl_library.jslib",
                };
            }
            else
            {
                string glLibRootDir = $"Assets{DS}WX-WASM-SDK-V3{DS}Editor{DS}BuildProfile{DS}lib{DS}";
                glLibs = new string[]
                {
                    $"{glLibRootDir}libwx-metal-cpp.bc",
                    $"{glLibRootDir}mtl_library.jslib",
                };
            }
            for (int i = 0; i < glLibs.Length; i++)
            {
                var importer = AssetImporter.GetAtPath(glLibs[i]) as PluginImporter;
#if PLATFORM_WEIXINMINIGAME
                    importer.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, config.CompileOptions.enableiOSMetal);
#else
                importer.SetCompatibleWithPlatform(BuildTarget.WebGL, config.CompileOptions.enableiOSMetal);
#endif
                // importer.SaveAndReimport();
                SetPluginCompatibilityByModifyingMetadataFile(glLibs[i], config.CompileOptions.enableiOSMetal);
            }
            AssetDatabase.Refresh();
        }

        private static string GetLuaAdaptorPath(string filename)
        {
            string DS = WXAssetsTextTools.DS;
            if (UnityUtil.GetSDKMode() == UnityUtil.SDKMode.Package)
            {
                return $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}LuaAdaptor{DS}{filename}";
            }

            return $"Assets{DS}WX-WASM-SDK-V3{DS}Runtime{DS}Plugins{DS}LuaAdaptor{DS}{filename}";
        }

        private static void MakeLuaImport(Dictionary<string, string> luaPaths)
        {
            string luaAdaptorImportHeaderPath = GetLuaAdaptorPath("lua_adaptor_import.h");
            if (!File.Exists(luaAdaptorImportHeaderPath))
            {
                Debug.LogError("Lua Adaptor File Not Found: " + luaAdaptorImportHeaderPath);
                return;
            }

            string includeLuaContent = "//EMSCRIPTEN_ENV_LUA_IMPORT_LOGIC_START";
            foreach (var luaPath in luaPaths)
            {
                includeLuaContent += $"\n#include \"{luaPath.Value.Replace("\\", "\\\\")}\"";
            }
            includeLuaContent += "\n//EMSCRIPTEN_ENV_LUA_IMPORT_LOGIC_END";

            string importHeaderContent = File.ReadAllText(luaAdaptorImportHeaderPath);
            importHeaderContent = Regex.Replace(
                importHeaderContent,
                "//EMSCRIPTEN_ENV_LUA_IMPORT_LOGIC_START([\\s\\S]*?)//EMSCRIPTEN_ENV_LUA_IMPORT_LOGIC_END",
                includeLuaContent
            );

            File.WriteAllText(luaAdaptorImportHeaderPath, importHeaderContent);
        }

        private static void ManageLuaAdaptorBuildOptions(bool shouldBuild)
        {
            string[] maybeBuildFiles = new string[]
            {
                "lua_adaptor_501.c",
                "lua_adaptor_503.c",
                "lua_adaptor_comm.c",
                "lua_adaptor_import.h",
            };

            foreach (var maybeBuildFile in maybeBuildFiles)
            {
                string path = GetLuaAdaptorPath(maybeBuildFile);
                if (!File.Exists(path) && shouldBuild)
                {
                    Debug.LogError("Lua Adaptor File Not Found: " + maybeBuildFile);
                    continue;
                }

                var wxPerfJSBridgeImporter = AssetImporter.GetAtPath(path) as PluginImporter;
                if (wxPerfJSBridgeImporter == null)
                {
                    Debug.LogError("Lua Adaptor Importer Not Found: " + maybeBuildFile);
                    continue;
                }
#if PLATFORM_PLAYABLEADS
                wxPerfJSBridgeImporter.SetCompatibleWithPlatform(BuildTarget.PlayableAds, shouldBuild);
#elif PLATFORM_WEIXINMINIGAME
                wxPerfJSBridgeImporter.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, shouldBuild);
#else
                wxPerfJSBridgeImporter.SetCompatibleWithPlatform(BuildTarget.WebGL, shouldBuild);
#endif
                SetPluginCompatibilityByModifyingMetadataFile(path, shouldBuild);
            }
        }

        private static void MakeEnvForLuaAdaptor()
        {
            bool hasLuaEnv = GetRequiredLuaHeaderFiles(out var luaPaths);
            if (hasLuaEnv)
            {
                MakeLuaImport(luaPaths);
            }

            ManageLuaAdaptorBuildOptions(hasLuaEnv && config.CompileOptions.enablePerfAnalysis);
        }

        private static bool IsCompatibleWithUnity202203OrNewer()
        {
#if UNITY_2022_3_OR_NEWER
            return true;
#else
            return false;
#endif
        }

        static bool IsCompatibleWithUnity202102To202203()
        {
#if UNITY_2022_3_OR_NEWER
            return false;
#elif !UNITY_2021_2_OR_NEWER
            return false;
#else
            return true;
#endif
        }

        private static void CheckBuildTarget()
        {
            Emit(LifeCycle.beforeSwitchActiveBuildTarget);
            if (UnityUtil.GetEngineVersion() == UnityUtil.EngineVersion.Unity)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            }
            else
            {
#if TUANJIE_2022_3_OR_NEWER
                if(EditorUserBuildSettings.activeBuildTarget != BuildTarget.WeixinMiniGame 
#if PLATFORM_PLAYABLEADS
                    && EditorUserBuildSettings.activeBuildTarget != BuildTarget.PlayableAds
#endif
                    )
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WeixinMiniGame, BuildTarget.WeixinMiniGame);
#endif
            }
            Emit(LifeCycle.afterSwitchActiveBuildTarget);
        }

        public static void UpdateGraphicAPI()
        {
            GraphicsDeviceType[] targets = new GraphicsDeviceType[] { };
#if PLATFORM_WEIXINMINIGAME
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WeixinMiniGame, false);
            // 启用 iOS Metal 渲染
            if (UseiOSMetal)
            {
                if (config.CompileOptions.Webgl2)
                {
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.WeixinMiniGame, new GraphicsDeviceType[] { GraphicsDeviceType.Metal, GraphicsDeviceType.OpenGLES3 });
                }
                else
                {
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.WeixinMiniGame, new GraphicsDeviceType[] { GraphicsDeviceType.Metal, GraphicsDeviceType.OpenGLES2 });
                }
            }
            else
            {
                if (config.CompileOptions.Webgl2)
                {
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.WeixinMiniGame, new GraphicsDeviceType[] { GraphicsDeviceType.OpenGLES3 });
                }
                else
                {
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.WeixinMiniGame, new GraphicsDeviceType[] { GraphicsDeviceType.OpenGLES2 });
                }
            }
#else
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            if (config.CompileOptions.Webgl2)
            {
                PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new GraphicsDeviceType[] { GraphicsDeviceType.OpenGLES3 });
            }
            else
            {
                PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new GraphicsDeviceType[] { GraphicsDeviceType.OpenGLES2 });
            }
#endif
        }

        public static int SeekFunctionEnd(string input, int lastIndex)
        {
            int braceCount = 0;
            while (input[lastIndex] != '{')
            {
                lastIndex++;
            }

            braceCount = 1;
            ++lastIndex;

            while (lastIndex < input.Length && braceCount > 0)
            {
                if (input[lastIndex] == '{')
                {
                    ++braceCount;
                }
                else if (input[lastIndex] == '}')
                {
                    --braceCount;
                }
                ++lastIndex;
            }
            return lastIndex;
        }
        /// <summary>
        /// 扫一遍代码，把带删除前缀的函数删除，把带替换前缀的替换成调sdk的接口，function与函数名之间仅允许有一个空格
        /// </summary>
        /// <param name="input">输入字符串</param>
        /// <param name="removePrefix">要删除函数的名字前缀</param
        /// <param name="replacePrefix">要替换函数的前缀</param>>
        /// <returns>处理后的字符串</returns>
        public static string ReplaceOrRemoveFunctionsWithPrefix(string input, string[] removePrefixes, string[] replacePrefixes)
        {
            StringBuilder output = new StringBuilder();
            int lastIndex = 0;
            int index = input.IndexOf("function ");

            while (index != -1)
            {
                output.Append(input, lastIndex, index - lastIndex);
                lastIndex = index;
                index = input.IndexOf("(", lastIndex);
                if (index == -1)
                {
                    break;
                }
                bool shouldRemove = false;
                bool shouldReplace = false;
                string funcName = input.Substring(lastIndex + 9, index - lastIndex - 9).TrimStart();
                for (int i = 0; i < removePrefixes.Length; ++i)
                {
                    if (funcName.Contains(removePrefixes[i]))
                    {
                        shouldRemove = true;
                        break;
                    }
                }
                if (shouldRemove)
                {
                    lastIndex = SeekFunctionEnd(input, index);
                    index = lastIndex < input.Length ? input.IndexOf("function ", lastIndex) : -1;
                    continue;
                }
                for (int i = 0; i < replacePrefixes.Length; ++i)
                {
                    if (funcName.Contains(replacePrefixes[i]))
                    {
                        shouldReplace = true;
                        break;
                    }
                }
                if (shouldReplace)
                {
                    lastIndex = SeekFunctionEnd(input, index);
                    index = lastIndex < input.Length ? input.IndexOf("function ", lastIndex) : -1;
                    output.Append("var " + funcName + " = window.WXWASMSDK." + funcName + " ? window.WXWASMSDK." + funcName + " : () => console.warn(\"unimplemented:" + funcName + "\", jsStackTrace());");
                    continue;
                }
                index = input.IndexOf("function ", index);
            }
            if (lastIndex < input.Length)
            {
                output.Append(input, lastIndex, input.Length - lastIndex);
            }

            return output.ToString();
        }


        private static bool CheckBuildTemplate()
        {
            string[] res = BuildTemplate.CheckCustomCoverBaseConflict(
                Path.Combine(UnityUtil.GetWxSDKRootPath(), "Runtime", defaultTemplateDir),
                Path.Combine(Application.dataPath, "WX-WASM-SDK-V3", "Editor", "template"),
                new string[] { @"\.(js|ts|json)$" }
                );
            if (res.Length != 0)
            {
                Debug.LogError("系统发现自定义构建模板中存在以下文件对应的基础模板已被更新，为确保游戏导出正常工作请自行解决可能存在的冲突：");
                for (int i = 0; i < res.Length; i++)
                {
                    Debug.LogError($"自定义模板文件 [{i}]: [ {res[i]} ]");
                }
                Debug.LogError("有关上述警告产生原因及处理办法请阅读：https://wechat-miniprogram.github.io/minigame-unity-webgl-transform/Design/BuildTemplate.html#%E6%96%B0%E7%89%88%E6%9C%ACsdk%E5%BC%95%E8%B5%B7%E7%9A%84%E5%86%B2%E7%AA%81%E6%8F%90%E9%86%92");
                return false;
            }
            return true;
        }


        // Assert when release + Perf-feature
        private static bool CheckInvalidPerfIntegration()
        {
            const string MACRO_ENABLE_WX_PERF_FEATURE = "ENABLE_WX_PERF_FEATURE";
            string defineSymbols = PlayerSettings.GetScriptingDefineSymbolsForGroup(EditorUserBuildSettings.selectedBuildTargetGroup);

            return (!config.CompileOptions.DevelopBuild) && (defineSymbols.IndexOf(MACRO_ENABLE_WX_PERF_FEATURE) != -1);
        }

        private static void ConvertDotnetCode()
        {
            // dotnet runtime 场景下胶水层需写入 framework/ 子目录（仅此场景需要创建）
            var dotnetFrameworkOut = Path.Combine(config.ProjectConf.DST, miniGameDir, frameworkDir);
            if (!Directory.Exists(dotnetFrameworkOut))
            {
                Directory.CreateDirectory(dotnetFrameworkOut);
            }

            CompressAssemblyBrotli();
            ConvertDotnetRuntimeCode();
            ConvertDotnetFrameworkCode();
        }

        private static void ConvertDotnetRuntimeCode()
        {
            var runtimePath = GetWeixinMiniGameFilePath("jsModuleRuntime")[0];
            var dotnetJs = File.ReadAllText(runtimePath, Encoding.UTF8);

            Rule[] rules =
            {
                new Rule()
                {
                    old = "await *WebAssembly\\.instantiate\\(\\w*,",
                    newStr = $"await WebAssembly.instantiate(Module[\"wasmPath\"],",
                },
                new Rule()
                {
                    old = "['\"]Expected methodFullName if trace is instrumented['\"]\\);?",
                    newStr = "'Expected methodFullName if trace is instrumented'); return;",
                }
            };
            foreach (var rule in rules)
            {
                if (ShowMatchFailedWarning(dotnetJs, rule.old, "runtime") == false)
                {
                    dotnetJs = Regex.Replace(dotnetJs, rule.old, rule.newStr);
                }
            }

            File.WriteAllText(Path.Combine(config.ProjectConf.DST, miniGameDir, frameworkDir, Path.GetFileName(runtimePath)), dotnetJs, new UTF8Encoding(false));
        }

        private static void CompressAssemblyBrotli()
        {
            GetWeixinMiniGameFilePath("assembly").ToList().ForEach(assembly => UnityUtil.brotli(assembly, assembly + ".br", "8"));
        }

        private static void ConvertDotnetFrameworkCode()
        {
            var target = frameworkFilename;
            var dotnetJsPath =
                Path.Combine(config.ProjectConf.DST, webglDir, "Code", "wwwroot", "_framework", "dotnet.js");
            var dotnetJs = File.ReadAllText(dotnetJsPath, Encoding.UTF8);
            // todo: handle dotnet js
            foreach (var rule in ReplaceRules.DoenetRules(new string[] { frameworkDir,
                Path.GetFileName(GetWeixinMiniGameFilePath("jsModuleRuntime")[0]),
                Path.GetFileName(GetWeixinMiniGameFilePath("jsModuleNative")[0]),
            }))
            {
                if (ShowMatchFailedWarning(dotnetJs, rule.old, "dotnet") == false)
                {
                    dotnetJs = Regex.Replace(dotnetJs, rule.old, rule.newStr);
                }
            }
            File.WriteAllText(Path.Combine(config.ProjectConf.DST, miniGameDir, frameworkDir, target), ReplaceRules.DotnetHeader + dotnetJs + ReplaceRules.DotnetFooter, new UTF8Encoding(false));
        }

        private static void ConvertCode()
        {
            // 试玩转换保留老版处理逻辑，不走通用适配
            if (isPlayableBuild)
            {
                ConvertCodeForPlayable();
                return;
            }

            UnityEngine.Debug.LogFormat("[Converter] Starting to adapt framework. Dst: " + config.ProjectConf.DST);

            UnityUtil.DelectDir(Path.Combine(config.ProjectConf.DST, miniGameDir));
            string text = String.Empty;
            var target = frameworkFilename;
            if (WXExtEnvDef.GETDEF("UNITY_2020_1_OR_NEWER"))
            {
                if (UseIL2CPP)
                {
                    text = File.ReadAllText(Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.framework.js"), Encoding.UTF8);
                }
                else
                {
                    var frameworkPath = GetWeixinMiniGameFilePath("jsModuleNative")[0];
                    target = Path.GetFileName(frameworkPath);
                    text = File.ReadAllText(frameworkPath, Encoding.UTF8);
                }
            }
            else
            {
                text = File.ReadAllText(Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.wasm.framework.unityweb"), Encoding.UTF8);
            }

            // Unity 2019 适配
            if (text.Contains("delete http;"))
            {
                text = text.Replace("delete http;", "http = null;");
            }

            // Unity 2019 适配
            bool needUnityLoaderShim = text.Contains("UnityLoader.");

            string[] removePrefixes = new string[] {
                "jsAudio",
            };
            string[] replacePrefixes = new string[] {
                "_JS_Video_",
                "_JS_Sound_",
                "_JS_MobileKeyboard_",
                "_JS_MobileKeybard_"
            };
            text = ReplaceOrRemoveFunctionsWithPrefix(text, removePrefixes, replacePrefixes);
            int i;
            for (i = 0; i < ReplaceRules.rules.Length; i++)
            {
                var current = i + 1;
                var total = ReplaceRules.rules.Length;
                EditorUtility.DisplayProgressBar($"Converting...，{current}/{total}", "Replace holder...", current * 1.0f / total);
                var rule = ReplaceRules.rules[i];
                // text = Regex.Replace(text, rule.old, rule.newStr);
                if (ShowMatchFailedWarning(text, rule.old, "WXReplaceRules") == false)
                {
                    text = Regex.Replace(text, rule.old, rule.newStr);
                }
            }
            EditorUtility.ClearProgressBar();

#if PLATFORM_WEIXINMINIGAME
            if (PlayerSettings.WeixinMiniGame.exceptionSupport == WeixinMiniGameExceptionSupport.None)
#else
            if (PlayerSettings.WebGL.exceptionSupport == WebGLExceptionSupport.None)
#endif
            {
                Rule[] rules =
                {
                    new Rule()
                    {
                        old = "console.log\\(\"Exception at",
                        newStr = "if(Module.IsWxGame);console.log(\"Exception at",
                    },
                    new Rule()
                    {
                        old = "throw ptr",
                        newStr = "if(Module.IsWxGame)window.WXWASMSDK.WXUncaughtException(true);else throw ptr",
                    },
                };
                foreach (var rule in rules)
                {
                    text = Regex.Replace(text, rule.old, rule.newStr);
                }
            }

            if (text.Contains("UnityModule"))
            {
                text += ";WXGameKit.gameInstance.UnityModule = UnityModule; UnityModule(Module);";
            }
            else if (text.Contains("unityFramework"))
            {
                text += ";WXGameKit.gameInstance.UnityModule = unityFramework; unityFramework(Module);";
            }
            else if (text.Contains("tuanjieFramework"))
            {
                text += ";WXGameKit.gameInstance.UnityModule = tuanjieFramework; tuanjieFramework(Module);";
            }
            else if (UseIL2CPP)
            {
                if (text.StartsWith("(") && text.EndsWith(")"))
                {
                    text = text.Substring(1, text.Length - 2);
                }

                text = "WXGameKit.gameInstance.UnityModule = " + text;
            }

            if (!Directory.Exists(Path.Combine(config.ProjectConf.DST, miniGameDir)))
            {
                Directory.CreateDirectory(Path.Combine(config.ProjectConf.DST, miniGameDir));
            }

            var header = "var OriginalAudioContext = window.AudioContext || window.webkitAudioContext;window.AudioContext = function() {if (this instanceof window.AudioContext) {return wx.createWebAudioContext();} else {return new OriginalAudioContext();}};";

            if (config.CompileOptions.DevelopBuild && config.CompileOptions.enablePerfAnalysis)
            {
                header = header + RenderAnalysisRules.header;
                for (i = 0; i < RenderAnalysisRules.rules.Length; i++)
                {
                    var rule = RenderAnalysisRules.rules[i];
                    text = Regex.Replace(text, rule.old, rule.newStr);
                }
            }

            // Unity 2019 适配：注入 UnityLoader shim
            if (needUnityLoaderShim)
            {
                UnityEngine.Debug.Log("[Converter] 注入 UnityLoader shim（Unity 2019 胶水层依赖全局 UnityLoader）");
                header = header + @"
var UnityLoader = (function () {
  var __sysInfoCache = null;
  function __wxSysInfo() {
    if (__sysInfoCache) return __sysInfoCache;
    var info = null;
    try {
      if (typeof wx !== 'undefined' && wx && typeof wx.getSystemInfoSync === 'function') {
        info = wx.getSystemInfoSync() || null;
      }
    } catch (e) {}
    if (!info) return {};
    __sysInfoCache = info;
    return __sysInfoCache;
  }
  return {
    SystemInfo: {
      get browser() { return 'wx'; },
      get browserVersion() { return '0.0'; },
      get language() { var l = __wxSysInfo().language; return (typeof l === 'string' && l) ? l.replace('-', '_') : 'zh_CN'; },
      get gpu() { return 'unknown'; },
      get os() { return __wxSysInfo().platform || 'wx'; },
      get osVersion() { return __wxSysInfo().system || ''; },
      get width() { var i = __wxSysInfo(); return i.screenWidth || i.windowWidth || 0; },
      get height() { var i = __wxSysInfo(); return i.screenHeight || i.windowHeight || 0; },
      get hasCursorLock() { return false; },
      get hasFullscreen() { return false; },
      get hasWebGL() {
          try {
              var ct = GameGlobal.WXGameKit && GameGlobal.WXGameKit.config && GameGlobal.WXGameKit.config.runtime &&
                  GameGlobal.WXGameKit.config.runtime.contextConfig && GameGlobal.WXGameKit.config.runtime.contextConfig.contextType;
              if (ct === 1) return 1;
              if (ct) return 2;
          } catch (e) {}
          return 1;
      },
      get mobile() {
          var p = (__wxSysInfo().platform || '').toLowerCase();
          return p === 'ios' || p === 'android' || p === 'ohos' || p === 'harmonyos';
      }
    },
    UnityCache: {
      XMLHttpRequest: function () {
        return new WXGameKit.network.XMLHttpRequest();
      }
    }
  };
})();
";
            }

            // OriginalAudioContext + AudioContext 头对齐通用模板 preJs 结构
            // 通用适配统一包装为 framework.js，默认导出 commFrameWork 工厂函数
            var targetPath = Path.Combine(config.ProjectConf.DST, miniGameDir, "framework.js");

            if (!UseIL2CPP)
            {
                foreach (var rule in ReplaceRules.NativeRules)
                {
                    if (ShowMatchFailedWarning(text, rule.old, "native") == false)
                    {
                        text = Regex.Replace(text, rule.old, rule.newStr);
                    }
                }
            }

            {
                Rule[] rules =
                {
                    new Rule()
                    {
                        old = "if (GameGlobal.WXGameKit.gameInstance.enableProfileStats)",
                        newStr = "if (GameGlobal.WXGameKit.gameInstance.enableProfileStats || (typeof WXGameKit.extra?.getWXAppCheatMonitor === 'function' && WXGameKit.extra.getWXAppCheatMonitor().shouldForceShowPerfMonitor()))"
                    }
                };
                foreach (var rule in rules)
                {
                    text = text.Replace(rule.old, rule.newStr);
                }
            }

            // 胶水层外层包装为 commFrameWork 工厂函数（与通用转换工具 transformer.js 一致）
            var frameworkPreJs = "var commFrameWork = (() => {\n" +
                "  var _scriptDir = typeof document !== 'undefined' && document.currentScript ? document.currentScript.src : undefined;\n" +
                "  if (typeof __filename !== 'undefined') _scriptDir = _scriptDir || __filename;\n" +
                "  return (\n" +
                "    function (commFrameWork) {\n" +
                "      commFrameWork = commFrameWork || {};\n" +
                "      var Module = typeof commFrameWork != 'undefined' ? commFrameWork : {};\n" +
                "      var readyPromiseResolve, readyPromiseReject;\n" +
                "      Module['ready'] = new Promise(function (resolve, reject) { readyPromiseResolve = resolve; readyPromiseReject = reject });\n";
            var frameworkPostJs = "\n      return commFrameWork.ready;\n" +
                "    }\n" +
                "  );\n" +
                "})();\n" +
                "\n" +
                "if (typeof exports === 'object' && typeof module === 'object')\n" +
                "  module.exports = commFrameWork;\n" +
                "else if (typeof define === 'function' && define['amd'])\n" +
                "  define([], function () { return commFrameWork; });\n" +
                "else if (typeof exports === 'object')\n" +
                "  exports[\"commFrameWork\"] = commFrameWork;\n";

            text = frameworkPreJs + text + frameworkPostJs;

            // header 前置到文件顶部，对齐通用模板 preJs 结构
            text = header + text;

            // MainThreadRules 在 IIFE 包装后应用，对齐 wxgame-em-sdk
            if (EnableRenderThread)
            {
                UnityEngine.Debug.Log("[WX] EnableRenderThread=true, applying MainThreadRules after IIFE wrap");
                text = ReplaceByRegex(text, ReplaceRules.MainThreadRules(), "MainThreadReplaceRules");
            }
            else
            {
                UnityEngine.Debug.Log("[WX] EnableRenderThread=false, skipping MainThreadRules");
            }

            File.WriteAllText(targetPath, text, new UTF8Encoding(false));

            UnityEngine.Debug.LogFormat("[Converter]  adapt framework done! ");
        }

        /// 试玩独立 framework 处理逻辑
        private static void ConvertCodeForPlayable()
        {
            UnityEngine.Debug.LogFormat("[Converter/Playable] Starting to adapt framework. Dst: " + config.ProjectConf.DST);

            UnityUtil.DelectDir(Path.Combine(config.ProjectConf.DST, miniGameDir));
            string text = String.Empty;
            var target = frameworkFilename;
            if (WXExtEnvDef.GETDEF("UNITY_2020_1_OR_NEWER"))
            {
                if (UseIL2CPP)
                {
                    text = File.ReadAllText(Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.framework.js"), Encoding.UTF8);
                }
                else
                {
                    var frameworkPath = GetWeixinMiniGameFilePath("jsModuleNative")[0];
                    target = Path.GetFileName(frameworkPath);
                    text = File.ReadAllText(frameworkPath, Encoding.UTF8);
                }
            }
            else
            {
                text = File.ReadAllText(Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.wasm.framework.unityweb"), Encoding.UTF8);
            }
            string[] removePrefixes = new string[] {
                "jsAudio",
            };
            string[] replacePrefixes = new string[] {
                "_JS_Video_",
                "_JS_Sound_",
                "_JS_MobileKeyboard_",
                "_JS_MobileKeybard_"
            };
            text = ReplaceOrRemoveFunctionsWithPrefix(text, removePrefixes, replacePrefixes);
            int i;
            for (i = 0; i < ReplaceRulesLegacy.rules.Length; i++)
            {
                var current = i + 1;
                var total = ReplaceRulesLegacy.rules.Length;
                EditorUtility.DisplayProgressBar($"Converting...，{current}/{total}", "Replace holder...", current * 1.0f / total);
                var rule = ReplaceRulesLegacy.rules[i];
                if (ShowMatchFailedWarning(text, rule.old, "WXReplaceRulesLegacy") == false)
                {
                    text = Regex.Replace(text, rule.old, rule.newStr);
                }
            }
            if (EnableRenderThread)
            {
                UnityEngine.Debug.Log("[WX/Playable] EnableRenderThread=true, applying MainThreadRules (legacy)");
                text = ReplaceByRegex(text, ReplaceRulesLegacy.MainThreadRules(), "MainThreadReplaceRulesLegacy");
            }
            else
            {
                UnityEngine.Debug.Log("[WX/Playable] EnableRenderThread=false, skipping MainThreadRules");
            }
            EditorUtility.ClearProgressBar();

#if PLATFORM_WEIXINMINIGAME
            if (PlayerSettings.WeixinMiniGame.exceptionSupport == WeixinMiniGameExceptionSupport.None)
#else
            if (PlayerSettings.WebGL.exceptionSupport == WebGLExceptionSupport.None)
#endif
            {
                Rule[] rules =
                {
                    new Rule()
                    {
                        old = "console.log\\(\"Exception at",
                        newStr = "if(Module.IsWxGame);console.log(\"Exception at",
                    },
                    new Rule()
                    {
                        old = "throw ptr",
                        newStr = "if(Module.IsWxGame)window.WXWASMSDK.WXUncaughtException(true);else throw ptr",
                    },
                };
                foreach (var rule in rules)
                {
                    text = Regex.Replace(text, rule.old, rule.newStr);
                }
            }

            // Playable 老启动内核挂载到 GameGlobal.unityNamespace（而非 WXGameKit.gameInstance）
            if (text.Contains("UnityModule"))
            {
                text += ";GameGlobal.unityNamespace.UnityModule = UnityModule;";
            }
            else if (text.Contains("unityFramework"))
            {
                text += ";GameGlobal.unityNamespace.UnityModule = unityFramework;";
            }
            else if (text.Contains("tuanjieFramework"))
            {
                text += ";GameGlobal.unityNamespace.UnityModule = tuanjieFramework;";
            }
            else if (UseIL2CPP)
            {
                if (text.StartsWith("(") && text.EndsWith(")"))
                {
                    text = text.Substring(1, text.Length - 2);
                }

                text = "GameGlobal.unityNamespace.UnityModule = " + text;
            }

            if (!Directory.Exists(Path.Combine(config.ProjectConf.DST, miniGameDir)))
            {
                Directory.CreateDirectory(Path.Combine(config.ProjectConf.DST, miniGameDir));
            }

            if (!Directory.Exists(Path.Combine(config.ProjectConf.DST, miniGameDir, frameworkDir)))
            {
                Directory.CreateDirectory(Path.Combine(config.ProjectConf.DST, miniGameDir, frameworkDir));
            }

            var header = "var OriginalAudioContext = window.AudioContext || window.webkitAudioContext;window.AudioContext = function() {if (this instanceof window.AudioContext) {return wx.createWebAudioContext();} else {return new OriginalAudioContext();}};";

            if (config.CompileOptions.DevelopBuild && config.CompileOptions.enablePerfAnalysis)
            {
                header = header + RenderAnalysisRules.header;
                for (i = 0; i < RenderAnalysisRules.rules.Length; i++)
                {
                    var rule = RenderAnalysisRules.rules[i];
                    text = Regex.Replace(text, rule.old, rule.newStr);
                }
            }

            text = header + text;

            // Playable 老路径：IL2CPP 直接写到 miniGameDir 根目录；非 IL2CPP 写到 framework/ 子目录
            var targetPath = Path.Combine(config.ProjectConf.DST, miniGameDir, target);
            if (!UseIL2CPP)
            {
                targetPath = Path.Combine(config.ProjectConf.DST, miniGameDir, frameworkDir, target);

                foreach (var rule in ReplaceRulesLegacy.NativeRules)
                {
                    if (ShowMatchFailedWarning(text, rule.old, "nativeLegacy") == false)
                    {
                        text = Regex.Replace(text, rule.old, rule.newStr);
                    }
                }
            }

            {
                Rule[] rules =
                {
                    new Rule()
                    {
                        old = "if (GameGlobal.unityNamespace.enableProfileStats)",
                        newStr = "if (GameGlobal.unityNamespace.enableProfileStats || (typeof GameGlobal.manager.getWXAppCheatMonitor === 'function' && GameGlobal.manager.getWXAppCheatMonitor().shouldForceShowPerfMonitor()))"
                    }
                };
                foreach (var rule in rules)
                {
                    text = text.Replace(rule.old, rule.newStr);
                }
            }

            File.WriteAllText(targetPath, text, new UTF8Encoding(false));

            UnityEngine.Debug.LogFormat("[Converter/Playable]  adapt framework done! ");
        }

        private static int Build()
        {
#if PLATFORM_WEIXINMINIGAME
            PlayerSettings.WeixinMiniGame.emscriptenArgs = string.Empty;
            if (WXExtEnvDef.GETDEF("UNITY_2021_2_OR_NEWER"))
            {
                PlayerSettings.WeixinMiniGame.emscriptenArgs += " -s EXPORTED_FUNCTIONS=_main,_sbrk,_emscripten_stack_get_base,_emscripten_stack_get_end";
                if (config.CompileOptions.enablePerfAnalysis)
                {
                    PlayerSettings.WeixinMiniGame.emscriptenArgs += ",_WxPerfFrameIntervalCallback";
                }
                PlayerSettings.WeixinMiniGame.emscriptenArgs += " -s ERROR_ON_UNDEFINED_SYMBOLS=0";
                WXMetadataEncryptor.ConfigureProtectedWeixinMiniGameBuild();
            }

#else
            PlayerSettings.WebGL.emscriptenArgs = string.Empty;
            if (WXExtEnvDef.GETDEF("UNITY_2021_2_OR_NEWER"))
            {
                PlayerSettings.WebGL.emscriptenArgs += " -s EXPORTED_FUNCTIONS=_sbrk,_emscripten_stack_get_base,_emscripten_stack_get_end";
                if (config.CompileOptions.enablePerfAnalysis)
                {
                    PlayerSettings.WebGL.emscriptenArgs += ",_WxPerfFrameIntervalCallback";
                }
#if UNITY_2021_2_5
                PlayerSettings.WebGL.emscriptenArgs += ",_main";
#endif
                PlayerSettings.WebGL.emscriptenArgs += " -s ERROR_ON_UNDEFINED_SYMBOLS=0";
                WXMetadataEncryptor.ConfigureProtectedWebGLBuild();
            }
#endif
            PlayerSettings.runInBackground = false;
            if (config.ProjectConf.MemorySize != 0)
            {
                if (config.ProjectConf.MemorySize >= 1024)
                {
                    UnityEngine.Debug.LogErrorFormat($"UnityHeap必须小于1024，请查看GIT文档<a href=\"https://github.com/wechat-miniprogram/minigame-unity-webgl-transform/blob/main/Design/OptimizationMemory.md\">优化Unity WebGL的内存</a>");
                    return -1;
                }
                else if (config.ProjectConf.MemorySize >= 500)
                {
                    UnityEngine.Debug.LogWarningFormat($"UnityHeap大于500M时，32位Android与iOS普通模式较大概率启动失败，中轻度游戏建议小于该值。请查看GIT文档<a href=\"https://github.com/wechat-miniprogram/minigame-unity-webgl-transform/blob/main/Design/OptimizationMemory.md\">优化Unity WebGL的内存</a>");
                }
#if PLATFORM_WEIXINMINIGAME
                PlayerSettings.WeixinMiniGame.emscriptenArgs += $" -s TOTAL_MEMORY={config.ProjectConf.MemorySize}MB";
#else
                PlayerSettings.WebGL.emscriptenArgs += $" -s TOTAL_MEMORY={config.ProjectConf.MemorySize}MB";
#endif
            }

            string original_EXPORTED_RUNTIME_METHODS = "\"ccall\",\"cwrap\",\"stackTrace\",\"addRunDependency\",\"removeRunDependency\",\"FS_createPath\",\"FS_createDataFile\",\"stackTrace\",\"writeStackCookie\",\"checkStackCookie\"";
            // 添加额外的EXPORTED_RUNTIME_METHODS
            string additional_EXPORTED_RUNTIME_METHODS = ",\"lengthBytesUTF8\",\"stringToUTF8\"";

#if PLATFORM_WEIXINMINIGAME
            PlayerSettings.WeixinMiniGame.emscriptenArgs += " -s EXPORTED_RUNTIME_METHODS='[" + original_EXPORTED_RUNTIME_METHODS + additional_EXPORTED_RUNTIME_METHODS + "]'";

            if (config.CompileOptions.ProfilingMemory)
            {
                PlayerSettings.WeixinMiniGame.emscriptenArgs += " --memoryprofiler ";
            }

            if (config.CompileOptions.profilingFuncs)
            {
                PlayerSettings.WeixinMiniGame.emscriptenArgs += " --profiling-funcs ";
            }

#if UNITY_2021_2_OR_NEWER
#if UNITY_2022_1_OR_NEWER
            // 默认更改为OptimizeSize，减少代码包体积
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WeixinMiniGame, config.CompileOptions.Il2CppOptimizeSize ? Il2CppCodeGeneration.OptimizeSize : Il2CppCodeGeneration.OptimizeSpeed);
#else
            EditorUserBuildSettings.il2CppCodeGeneration = config.CompileOptions.Il2CppOptimizeSize ? Il2CppCodeGeneration.OptimizeSize : Il2CppCodeGeneration.OptimizeSpeed;
#endif
#endif
            UnityEngine.Debug.Log("[Builder] Starting to build WeixinMiniGame project ... ");
            UnityEngine.Debug.Log("PlayerSettings.WeixinMiniGame.emscriptenArgs : " + PlayerSettings.WeixinMiniGame.emscriptenArgs);
#else
            PlayerSettings.WebGL.emscriptenArgs += " -s EXPORTED_RUNTIME_METHODS='[" + original_EXPORTED_RUNTIME_METHODS + additional_EXPORTED_RUNTIME_METHODS + "]'";

            if (config.CompileOptions.ProfilingMemory)
            {
                PlayerSettings.WebGL.emscriptenArgs += " --memoryprofiler ";
            }

            if (config.CompileOptions.profilingFuncs)
            {
                PlayerSettings.WebGL.emscriptenArgs += " --profiling-funcs ";
            }

#if UNITY_6000_0_OR_NEWER
            // 从小游戏转换工具里无法直接开启wasm2023特性 会导致转出的webgl异常，所以强制关闭
           	PlayerSettings.WebGL.wasm2023 = false;
#endif

#if UNITY_2021_2_OR_NEWER
#if UNITY_2022_1_OR_NEWER
                // 默认更改为OptimizeSize，减少代码包体积
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, config.CompileOptions.Il2CppOptimizeSize ? Il2CppCodeGeneration.OptimizeSize : Il2CppCodeGeneration.OptimizeSpeed);
#else
            EditorUserBuildSettings.il2CppCodeGeneration = config.CompileOptions.Il2CppOptimizeSize ? Il2CppCodeGeneration.OptimizeSize : Il2CppCodeGeneration.OptimizeSpeed;
#endif
#endif
            UnityEngine.Debug.Log("[Builder] Starting to build WebGL project ... ");
            UnityEngine.Debug.Log("PlayerSettings.WebGL.emscriptenArgs : " + PlayerSettings.WebGL.emscriptenArgs);
#endif


            // PlayerSettings.WebGL.memorySize = memorySize;
            BuildOptions option = BuildOptions.None;

            if (config.CompileOptions.DevelopBuild)
            {
                option |= BuildOptions.Development;
            }

            if (config.CompileOptions.AutoProfile)
            {
                option |= BuildOptions.ConnectWithProfiler;
            }

            if (config.CompileOptions.ScriptOnly)
            {
                option |= BuildOptions.BuildScriptsOnly;
            }
#if UNITY_2021_2_OR_NEWER
            if (config.CompileOptions.CleanBuild)
            {
                option |= BuildOptions.CleanBuildCache;
            }
#endif
#if TUANJIE_2022_3_OR_NEWER
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WeixinMiniGame
#if PLATFORM_PLAYABLEADS
                && EditorUserBuildSettings.activeBuildTarget != BuildTarget.PlayableAds
#endif
                )
            {
                UnityEngine.Debug.LogFormat("[Builder] Current target is: {0}, switching to: {1}", EditorUserBuildSettings.activeBuildTarget, BuildTarget.WeixinMiniGame);
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WeixinMiniGame, BuildTarget.WeixinMiniGame))
                {
                    UnityEngine.Debug.LogFormat("[Builder] Switching to {0}/{1} failed!", BuildTargetGroup.WeixinMiniGame, BuildTarget.WeixinMiniGame);
                    return -1;
                }
            }

            var projDir = Path.Combine(config.ProjectConf.DST, webglDir);
#if PLATFORM_PLAYABLEADS
            var result = BuildPipeline.BuildPlayer(GetScenePaths(), projDir, BuildTarget.PlayableAds, option);
#else
            var result = BuildPipeline.BuildPlayer(GetScenePaths(), projDir, BuildTarget.WeixinMiniGame, option);
#endif
            if (result.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                UnityEngine.Debug.LogFormat("[Builder] BuildPlayer failed. emscriptenArgs:{0}", PlayerSettings.WeixinMiniGame.emscriptenArgs);
                return -1;
            }
#else
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            {
                UnityEngine.Debug.LogFormat("[Builder] Current target is: {0}, switching to: {1}", EditorUserBuildSettings.activeBuildTarget, BuildTarget.WebGL);
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                {
                    UnityEngine.Debug.LogFormat("[Builder] Switching to {0}/{1} failed!", BuildTargetGroup.WebGL, BuildTarget.WebGL);
                    return -1;
                }
            }

            var projDir = Path.Combine(config.ProjectConf.DST, webglDir);

            var result = BuildPipeline.BuildPlayer(GetScenePaths(), projDir, BuildTarget.WebGL, option);
            if (result.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                UnityEngine.Debug.LogFormat("[Builder] BuildPlayer failed. emscriptenArgs:{0}", PlayerSettings.WebGL.emscriptenArgs);
                return -1;
            }
#endif
            UnityEngine.Debug.LogFormat("[Builder] Done: " + projDir);
            return 0;
        }

        private static string GetWebGLDataPath()
        {
            if (WXExtEnvDef.GETDEF("UNITY_2020_1_OR_NEWER"))
            {
                return Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.data");
            }
            else
            {
                return Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.data.unityweb");
            }
        }

        private static string[] GetWeixinMiniGameFilePath(string key)
        {
            var bootJson = Path.Combine(config.ProjectConf.DST, webglDir, "Code", "wwwroot", "_framework", "blazor.boot.json");
            var boot = JsonMapper.ToObject(File.ReadAllText(bootJson, Encoding.UTF8));
            // Disable jiterpreter if haven't set
            if (!boot.ContainsKey("environmentVariables"))
            {
                var jd = new JsonData();
                jd["INTERP_OPTS"] = "-jiterp";
                boot["environmentVariables"] = jd;
                JsonWriter writer = new JsonWriter();
                boot.ToJson(writer);
                File.WriteAllText(bootJson, writer.TextWriter.ToString());
                Debug.Log("Env INTERP_OPTS added to blazor.boot.json");
            }
            else if (!boot["environmentVariables"].ContainsKey("INTERP_OPTS"))
            {
                boot["environmentVariables"]["INTERP_OPTS"] = "-jiterp";
                JsonWriter writer = new JsonWriter();
                boot.ToJson(writer);
                File.WriteAllText(bootJson, writer.TextWriter.ToString());
                Debug.Log("Env INTERP_OPTS added to blazor.boot.json");
            }
            return boot["resources"][key].Keys.Select(file => Path.Combine(config.ProjectConf.DST, webglDir, "Code", "wwwroot", "_framework", file)).ToArray();
        }

        [DllImport("newstatehooker.dll", EntryPoint = "add_lua_newstate_hook")]
        private static extern int add_lua_newstate_hook_win(string filename);

        [DllImport("newstatehooker", EntryPoint = "add_lua_newstate_hook")]
        private static extern int add_lua_newstate_hook_osx(string filename);

        private static int add_lua_newstate_hook(string filename)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return add_lua_newstate_hook_win(filename);
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return add_lua_newstate_hook_osx(filename);
            }

            throw new System.NotSupportedException($"add_lua_newstate_hook not supported on: {RuntimeInformation.OSDescription}");
        }

        private static void MaybeInstallLuaNewStateHook()
        {
            // 当前版本仅支持 win & mac, 不满足时直接跳过.
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                Debug.LogWarning($"MaybeInstallLuaNewStateHook:: Cannot install lua runtime on {RuntimeInformation.OSDescription}");
                return;
            }

            // 没有开启 perf tools, 不引入 newstate hook.
            if (!config.CompileOptions.enablePerfAnalysis)
            {
                return;
            }

            string codePath = GetWebGLCodePath();
            try
            {
                var ret = add_lua_newstate_hook(codePath);
                if (ret != 0)
                {
                    Debug.LogWarning($"cannot add lua new state hook: {ret}");
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"cannot add lua new state hook: {e}");
            }
        }

        private static void finishExport()
        {
            MaybeInstallLuaNewStateHook();

            int code = GenerateBinFile();
            if (code == 0)
            {
                if (EnableRenderThread && !isPlayableBuild)
                {
                    UnityEngine.Debug.Log("[WX] EnableRenderThread=true, calling ConvertForThread");
                    ConvertForThread();
                }
                else if (EnableRenderThread && isPlayableBuild)
                {
                    UnityEngine.Debug.Log("[WX/Playable] EnableRenderThread=true, but Playable does not support multi-thread worker framework, skipping ConvertForThread");
                }
                else
                {
                    UnityEngine.Debug.Log("[WX] EnableRenderThread=false, skipping ConvertForThread");
                }
                convertDataPackage(false);
                UnityEngine.Debug.LogFormat("[Converter] 提示：V3 与 V2 转换差异较大，若从 V2 升级，请先按迁移文档实施 V2 到 V3 的迁移：{0}",
                    Path.Combine(UnityUtil.GetWxSDKRootPath(), "MIGRATION_FROM_V2.md"));
                UnityEngine.Debug.LogFormat("[Converter] All done!");
                //ShowNotification(new GUIContent("转换完成"));
                Emit(LifeCycle.exportDone);
            }
            else
            {
                convertDataPackage(true);
            }
        }
        /// <summary>
        /// 等brotli之后，统计下资源包加brotli压缩后代码包是否超过了30M（小游戏代码分包总大小限制）
        /// </summary>
        private static void convertDataPackage(bool brotliError)
        {
            // 试玩保留老命名 <MD5>.webgl.data.unityweb.bin(.txt/.br)
            var baseDataFilename = isPlayableBuild
                ? dataMd5 + ".webgl.data.unityweb.bin"
                : dataMd5 + ".data.bin";
            var webglDirPath = Path.Combine(config.ProjectConf.DST, webglDir);
            var minigameDirPath = Path.Combine(config.ProjectConf.DST, miniGameDir);
            var minigameDataPath = Path.Combine(minigameDirPath, "data-package");
            // 未压缩的包名：
            //   Playable：<MD5>.webgl.data.unityweb.bin.txt
            //   通用：<MD5>.data.bin
            var originDataFilename = isPlayableBuild ? baseDataFilename + ".txt" : baseDataFilename;
            var originMinigameDataPath = Path.Combine(minigameDataPath, originDataFilename);
            var originTempDataPath = Path.Combine(webglDirPath, originDataFilename);
            // brotli 压缩的产物名：
            //   Playable：<MD5>.webgl.data.unityweb.bin.br
            //   通用：<MD5>.data.bin
            var brDataFilename = isPlayableBuild ? baseDataFilename + ".br" : originDataFilename;
            var brMinigameDataPath = Path.Combine(minigameDataPath, isPlayableBuild ? brDataFilename : originDataFilename);
            var tempDataBrPath = isPlayableBuild ? Path.Combine(webglDirPath, brDataFilename) : originTempDataPath;

            // 资源文件名（供日志/InstantGame 上传使用）
            var dataFilename = originDataFilename;
            // 原始webgl的资源路径，即webgl/build目录下的资源名
            var sourceDataPath = GetWebGLDataPath();
            // webgl目录下的资源路径
            var tempDataPath = originTempDataPath;
            var dataPackageBrotliRet = 0;
            // 如果brotli失败，使用CDN加载
            if (brotliError)
            {
                // brotli失败后，因为无法知道wasmcode大小，则得不到最终小游戏总包体大小。不能使用小游戏分包加载资源，还原成cdn的方式。
                if (config.ProjectConf.assetLoadType == 1)
                {
                    UnityEngine.Debug.LogWarning("brotli失败，无法检测文件大小，请上传资源文件到CDN");
                    config.ProjectConf.assetLoadType = 0;
                }

                // ShowNotification(new GUIContent("Brotli压缩失败，请到转出目录手动压缩！！！"));
                Debug.LogError("Brotli压缩失败，请到转出目录手动压缩！");
            }
            // 需要压缩资源包
            if (!!config.ProjectConf.compressDataPackage)
            {
                dataFilename = brDataFilename;
                tempDataPath = tempDataBrPath;
                UnityEngine.Debug.LogFormat("[Compressing] Starting to compress datapackage");
                dataPackageBrotliRet = Brotlib(dataFilename, sourceDataPath, tempDataPath);
                Debug.Log("[Compressing] compress ret = " + dataPackageBrotliRet);
                // 若压缩资源包失败，回退未压缩状态
                if (dataPackageBrotliRet != 0)
                {
                    config.ProjectConf.compressDataPackage = false;
                    dataFilename = originDataFilename;
                    tempDataPath = originTempDataPath;
                }
            }

            // 不需要压缩资源包或压缩失败
            if (!config.ProjectConf.compressDataPackage || dataPackageBrotliRet != 0)
            {
                // 将资源包从Build目录复制一份作为未压缩资源
                File.Copy(sourceDataPath, tempDataPath, true);
            }

            // 用小游戏分包加载时，需要计算是否未超过20M
            if (config.ProjectConf.assetLoadType == 1)
            {
                // 计算wasm包大小
                // 试玩保留老命名 <MD5>.webgl.wasm.code.unityweb.wasm.br
                var brcodeFilename = isPlayableBuild
                    ? codeMd5 + ".webgl.wasm.code.unityweb.wasm.br"
                    : codeMd5 + ".wasm.br";
                var brcodePath = Path.Combine(minigameDirPath, "wasmcode", brcodeFilename);
                var brcodeInfo = new FileInfo(brcodePath);
                var brcodeSize = brcodeInfo.Length;
                // 计算首资源包大小
                var tempDataInfo = new FileInfo(tempDataPath);
                var tempFileSize = tempDataInfo.Length.ToString();
                // 胶水层及sdk可能占一定大小，粗略按照1M来算，则剩余29M
                if (brcodeSize + int.Parse(tempFileSize) > (30 - 1) * 1024 * 1024)
                {
                    config.ProjectConf.assetLoadType = 0;
                    Debug.LogError("资源文件过大，不适宜用放小游戏包内加载，请上传资源文件到CDN");
                }
                else
                {
                    // 小游戏分包加载时，将 webgl 目录下的临时产物（压缩/未压缩）统一以 <MD5>.data.bin 命名拷贝到 minigame/data-package/
                    File.Copy(tempDataPath, config.ProjectConf.compressDataPackage ? brMinigameDataPath : originMinigameDataPath, true);
                }
            }
            // 设置InstantGame的首资源包路径，上传用
            FirstBundlePath = tempDataPath;

            // 回写 optFileSize（压缩后大小）
            WriteBackOptFileSize(tempDataPath);

            convertDataPackageJS();
        }

        private static void WriteBackOptFileSize(string tempDataPath)
        {
            // Playable 模板不含 wx-game-kit/config.json
            if (isPlayableBuild)
            {
                return;
            }

            string dstDir = WXRuntimeExtEnvDef.IsPreviewing
                ? WXRuntimeExtEnvDef.PreviewDst
                : Path.Combine(config.ProjectConf.DST, miniGameDir);
            string configPath = Path.Combine(dstDir, "wx-game-kit", "config.json");
            if (!File.Exists(configPath))
            {
                return;
            }

            long optSize = File.Exists(tempDataPath) ? new FileInfo(tempDataPath).Length : 0;
            // 未压缩时与 fileSize 保持一致
            string optSizeStr = (config.ProjectConf.compressDataPackage && optSize > 0)
                ? optSize.ToString()
                : dataFileSize;

            string content = File.ReadAllText(configPath, Encoding.UTF8);
            // 正则替换，避免整文件重写
            string newContent = Regex.Replace(content, "(\"optFileSize\"\\s*:\\s*)-?\\d+", "${1}" + optSizeStr);
            if (newContent != content)
            {
                File.WriteAllText(configPath, newContent, new UTF8Encoding(false));
                UnityEngine.Debug.LogFormat("[Converter] optFileSize 回写: {0} -> {1} (isCompressed={2})",
                    dataFileSize, optSizeStr, config.ProjectConf.compressDataPackage ? "true" : "false");
            }
        }

        public static void convertDataPackageJS()
        {
            if (!isPlayableBuild)
            {
                checkNeedRmovePackageParallelPreload();
            }

            var loadDataFromCdn = config.ProjectConf.assetLoadType == 0;
            Rule[] rules =
            {
                new Rule()
                {
                    old = "$DEPLOY_URL",
                    newStr = config.ProjectConf.CDN,
                },
                new Rule()
                {
                    old = "$LOAD_DATA_FROM_SUBPACKAGE",
                    newStr = loadDataFromCdn ? "false" : "true",
                },
                new Rule()
                {
                    old = "$COMPRESS_DATA_PACKAGE",
                    newStr = config.ProjectConf.compressDataPackage ? "true" : "false",
                }
            };
            // Playable 模板暂未同步改造通用适配架构，保留旧的扁平目录结构
            string[] files = isPlayableBuild
                ? new[] { "game.js", "game.json", "project.config.json", "check-version.js" }
                : new[] { "game.js", "game.json", "project.config.json", "wx-game-kit/check-version.js", "wx-game-kit/config.json" };
            if (WXRuntimeExtEnvDef.IsPreviewing)
            {
                ReplaceFileContent(files, rules, WXRuntimeExtEnvDef.PreviewDst);
            }
            else
            {
                ReplaceFileContent(files, rules);
            }
        }

        private static void checkNeedRmovePackageParallelPreload()
        {
            string dst;
            if (WXRuntimeExtEnvDef.IsPreviewing)
            {
                dst = WXRuntimeExtEnvDef.PreviewDst;
            }
            else
            {
                dst = Path.Combine(config.ProjectConf.DST, miniGameDir);
            }
            // cdn下载时不需要填写并行下载配置
            if (config.ProjectConf.assetLoadType == 0)
            {
                var filePath = Path.Combine(dst, "game.json");

                string content = File.ReadAllText(filePath, Encoding.UTF8);
                JsonData gameJson = JsonMapper.ToObject(content);
                JsonWriter writer = new JsonWriter();
                writer.IndentValue = 2;
                writer.PrettyPrint = true;
                gameJson["parallelPreloadSubpackages"].Remove(gameJson["parallelPreloadSubpackages"][1]);

                // 将配置写回到文件夹
                gameJson.ToJson(writer);
                File.WriteAllText(filePath, writer.TextWriter.ToString());
            }
        }

        /// <summary>
        /// 对文件做内容替换
        /// </summary>
        /// <param name="files"></param>
        /// <param name="replaceList"></param>
        public static void ReplaceFileContent(string[] files, Rule[] replaceList, string fileDir = null)
        {
            if (files.Length != 0 && replaceList.Length != 0)
            {
                var dstPath = fileDir != null ? fileDir : Path.Combine(config.ProjectConf.DST, miniGameDir);
                for (int i = 0; i < files.Length; i++)
                {
                    var filePath = Path.Combine(dstPath, files[i]);
                    string text = File.ReadAllText(filePath, Encoding.UTF8);
                    for (int j = 0; j < replaceList.Length; j++)
                    {
                        var rule = replaceList[j];
                        text = text.Replace(rule.old, rule.newStr);
                    }

                    File.WriteAllText(filePath, text, new UTF8Encoding(false));
                }
            }
        }

        private static string GetWebGLCodePath()
        {
            if (WXExtEnvDef.GETDEF("UNITY_2020_1_OR_NEWER"))
            {
                if (UseIL2CPP)
                {
                    return Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.wasm");
                }
                else
                {
                    return GetWeixinMiniGameFilePath("wasmNative")[0];
                }
            }
            else
            {
                return Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.wasm.code.unityweb");
            }
        }

        public static string FirstBundlePath = "";
        public static int GenerateBinFile(bool isFromConvert = false)
        {
            UnityEngine.Debug.LogFormat("[Converter] Starting to genarate md5 and copy files");

            var codePath = GetWebGLCodePath();
            codeMd5 = UnityUtil.BuildFileMd5(codePath);
            var dataPath = GetWebGLDataPath();
            dataMd5 = UnityUtil.BuildFileMd5(dataPath);
            var symbolPath = GetWebGLSymbolPath();

            RemoveOldAssetPackage(Path.Combine(config.ProjectConf.DST, webglDir));
            RemoveOldAssetPackage(Path.Combine(config.ProjectConf.DST, webglDir + "-min"));
            var buildTemplate = new BuildTemplate(
                Path.Combine(UnityUtil.GetWxSDKRootPath(), "Runtime", defaultTemplateDir),
                Path.Combine(Application.dataPath, "WX-WASM-SDK-V3", "Editor", "template"),
                Path.Combine(config.ProjectConf.DST, miniGameDir)
                );
            buildTemplate.start();
            // FIX: 2021.2版本生成symbol有bug，导出时生成symbol报错，有symbol才copy
            // 代码分包需要symbol文件以进行增量更新
            if (File.Exists(symbolPath))
            {
                File.Copy(symbolPath, Path.Combine(config.ProjectConf.DST, miniGameDir, "webgl.wasm.symbols.unityweb"), true);
                // gen symbols.br
                Brotlib("webgl.wasm.symbols.unityweb.br", symbolPath, Path.Combine(config.ProjectConf.DST, miniGameDir, "webgl.wasm.symbols.unityweb.br"));
            }

            var info = new FileInfo(dataPath);
            dataFileSize = info.Length.ToString();
            UnityEngine.Debug.LogFormat("[Converter] that to genarate md5 and copy files ended");
            // 若APPID为快适配小游戏示例，则插入预览盒子
            if (config.ProjectConf.Appid == "wx7c792ca878775717")
            {
                InsertPreviewCode();
            }
            ModifyWeChatConfigs(isFromConvert);
            ModifySDKFile();
            ClearFriendRelationCode();
            GameJsPlugins();
            InjectGameDataReporter();

            // 如果没有StreamingAssets目录，默认生成
            if (!Directory.Exists(Path.Combine(config.ProjectConf.DST, webglDir, "StreamingAssets")))
            {
                Directory.CreateDirectory(Path.Combine(config.ProjectConf.DST, webglDir, "StreamingAssets"));
            }
            // 试玩保留老命名 <MD5>.webgl.wasm.code.unityweb.wasm.br
            var codeBrFilename = isPlayableBuild
                ? codeMd5 + ".webgl.wasm.code.unityweb.wasm.br"
                : codeMd5 + ".wasm.br";
            return Brotlib(codeBrFilename, codePath, Path.Combine(config.ProjectConf.DST, miniGameDir, "wasmcode", codeBrFilename));
        }

        private static void InsertPreviewCode()
        {
            Debug.LogWarning("[WeChat Preview] InsertPreviewCode Start");
            Rule[] rules =
            {
                // game.json 引入预览插件
                new Rule()
                {
                    old = "\"plugins\": {",
                    newStr = "\"plugins\": {\n" +
                    "    \"MiniGamePreviewPlugin\": {\n" +
                    "      \"version\": \"latest\",\n" + // 这里更改版本号
                    "      \"provider\": \"wx7c792ca878775717\",\n" +
                    "      \"contexts\": [\n" +
                    "        {\n" +
                    "          \"type\": \"isolatedContext\"\n" +
                    "        }\n" +
                    "      ]\n" +
                    "    },"
                }, 
                new Rule()
                {
                    old = "import commFrameWork from \"./framework\";",
                    newStr =
                    "import commFrameWork from \"./framework\";\n" +
                    "\n" +
                    "// ==================== MiniGame Preview Injection START ====================\n" +
                    "export let minigamePreview;\n" +
                    "let isStarted = false;\n" +
                    "\n" +
                    "function startPreview(url) {\n" +
                    "  wx.setEnableDebug({ enableDebug: true });\n" +
                    "  const [ip, port] = url.split(':');\n" +
                    "  let MiniGamePreview;\n" +
                    "  try {\n" +
                    "    MiniGamePreview = requirePlugin('MiniGamePreviewPlugin', {\n" +
                    "      enableRequireHostModule: true,\n" +
                    "      customEnv: {\n" +
                    "        wx,\n" +
                    "        canvas,\n" +
                    "        gameGlobal: { ...GameGlobal },\n" +
                    "      },\n" +
                    "    }).default;\n" +
                    "  } catch (e) {\n" +
                    "    console.error('[Preview] requirePlugin failed:', e);\n" +
                    "    return;\n" +
                    "  }\n" +
                    "  minigamePreview = new MiniGamePreview({ ip, port });\n" +
                    "  minigamePreview.initStartPage();\n" +
                    "}\n" +
                    "\n" +
                    "function startGame() {\n" +
                    "  if (GameGlobal.canUseiOSAutoGC && WXGameKit.gameInstance.iOSAutoGCInterval !== 0) {\n" +
                    "    setInterval(() => {\n" +
                    "      wx.triggerGC();\n" +
                    "    }, WXGameKit.gameInstance.iOSAutoGCInterval);\n" +
                    "  }\n" +
                    "  if (typeof WXGameKit.loader !== 'undefined') {\n" +
                    "    WXGameKit.loader.setModuleFunctionHandler(commFrameWork);\n" +
                    "    WXGameKit.loader.start().then(() => {\n" +
                    "      console.log('start success');\n" +
                    "    }).catch((err) => {\n" +
                    "      console.error('start fail', err);\n" +
                    "    });\n" +
                    "  }\n" +
                    "}\n" +
                    "\n" +
                    "// 冷启动入口：读取启动参数决定走预览还是正常启动\n" +
                    "const launchOpts = wx.getLaunchOptionsSync();\n" +
                    "if (launchOpts && launchOpts.query && launchOpts.query.url) {\n" +
                    "  isStarted = true;\n" +
                    "  startPreview(launchOpts.query.url);\n" +
                    "} else {\n" +
                    "  isStarted = true;\n" +
                    "  startGame();\n" +
                    "}\n" +
                    "\n" +
                    "// 热启动/扫码进入兜底：已启动且扫码带 url，重启小程序进入预览\n" +
                    "wx.onShow((res) => {\n" +
                    "  console.warn('onShow: ' + JSON.stringify(res));\n" +
                    "  if (isStarted && res.query && res.query.url) {\n" +
                    "    wx.restartMiniProgram({\n" +
                    "      path: `/?url=${res.query.url}`\n" +
                    "    });\n" +
                    "  }\n" +
                    "});\n" +
                    "// ==================== MiniGame Preview Injection END ======================\n"
                },
                // 屏蔽原 game.ts 里的启动逻辑：把 setInterval 那一大段注释掉（已被 startGame 接管）
                new Rule()
                {
                    old = "if (GameGlobal.canUseiOSAutoGC && WXGameKit.gameInstance.iOSAutoGCInterval !== 0)",
                    newStr = "if (false && GameGlobal.canUseiOSAutoGC && WXGameKit.gameInstance.iOSAutoGCInterval !== 0)"
                },
                new Rule()
                {
                    old = "if (typeof WXGameKit.loader !== 'undefined')",
                    newStr = "if (false && typeof WXGameKit.loader !== 'undefined')"
                },
                // wx-game-kit/wx-wasm-sdk/module-helper.js 引入预览插件（保留 minigamePreview 引用）
                new Rule()
                {
                    old = "import { MODULE_NAME } from './conf';",
                    newStr = "import { MODULE_NAME } from './conf';\n" +
                    "import { minigamePreview } from '../../game';",
                },
                // wx-game-kit/wx-wasm-sdk/module-helper.js 预览环境下 hook SendMessage
                new Rule()
                {
                    old = "this._send = WXGameKit.loader.module.SendMessage;",
                    newStr = "if (minigamePreview) {\n" +
                    "            this._send = minigamePreview.getPreviewSend();\n" +
                    "        } else {\n" +
                    "            this._send = WXGameKit.loader.module.SendMessage;\n" +
                    "        }",
                }
            };
            string[] files = { "game.js", "game.json", "wx-game-kit/wx-wasm-sdk/module-helper.js" };
            ReplaceFileContent(files, rules);
            Debug.LogWarning("[WeChat Preview] InsertPreviewCode End");
        }

        private static int Brotlib(string filename, string sourcePath, string targetPath)
        {
            UnityEngine.Debug.LogFormat("[Converter] Starting to generate Brotlib file");
            var cachePath = Path.Combine(config.ProjectConf.DST, webglDir, filename);
            var shortFilename = filename.Substring(filename.IndexOf('.') + 1);

            // 如果code没有发生过变化，且压缩方式不变，则不再进行br压缩
            if (cachePath.Contains("wasm.code") && File.Exists(cachePath) && lastBrotliType == config.CompileOptions.brotliMT)
            {
                File.Copy(cachePath, targetPath, true);
                return 0;
            }
            // 删除旧的br压缩文件
            if (Directory.Exists(Path.Combine(config.ProjectConf.DST, webglDir)))
            {
                foreach (string path in Directory.GetFiles(Path.Combine(config.ProjectConf.DST, webglDir)))
                {
                    FileInfo fileInfo = new FileInfo(path);
                    if (fileInfo.Name.Contains(shortFilename))
                    {
                        File.Delete(fileInfo.FullName);
                    }
                }
            }
            if (config.CompileOptions.brotliMT)
            {
                MultiThreadBrotliCompress(sourcePath, targetPath);
            }
            else
            {
                UnityUtil.brotli(sourcePath, targetPath);
            }

            if (targetPath != cachePath)
            {
                File.Copy(targetPath, cachePath, true);
            }
            return 0;
        }

        public static bool MultiThreadBrotliCompress(string sourcePath, string dstPath, int quality = 11, int window = 21, int maxCpuThreads = 0)
        {
            if (maxCpuThreads == 0) maxCpuThreads = Environment.ProcessorCount;
            var sourceBuffer = File.ReadAllBytes(sourcePath);
            byte[] outputBuffer = new byte[0];
            int ret = 0;
            if (sourceBuffer.Length > 50 * 1024 * 1024 && Path.GetExtension(sourcePath) == ".wasm") // 50MB以上的wasm压缩率低了可能导致小游戏包超过20MB，需提高压缩率
            {
                ret = BrotliEnc.CompressWasmMT(sourceBuffer, ref outputBuffer, quality, window, maxCpuThreads);
            }
            else
            {
                ret = BrotliEnc.CompressBufferMT(sourceBuffer, ref outputBuffer, quality, window, maxCpuThreads);
            }

            if (ret == 0)
            {
                using (FileStream fileStream = new FileStream(dstPath, FileMode.Create, FileAccess.Write))
                {
                    fileStream.Write(outputBuffer, 0, outputBuffer.Length);
                }
                return true;
            }
            else
            {
                Debug.LogError("CompressWasmMT failed");
                return false;
            }
        }


        /// <summary>
        /// 更新game.json
        /// </summary>
        public static void ClearFriendRelationCode()
        {
            string dst;
            if (WXRuntimeExtEnvDef.IsPreviewing)
            {
                dst = WXRuntimeExtEnvDef.PreviewDst;
            }
            else
            {
                dst = Path.Combine(config.ProjectConf.DST, miniGameDir);
            }
            var filePath = Path.Combine(dst, "game.json");

            string content = File.ReadAllText(filePath, Encoding.UTF8);
            JsonData gameJson = JsonMapper.ToObject(content);

            if (!config.SDKOptions.UseFriendRelation || !config.SDKOptions.UseMiniGameChat || config.CompileOptions.autoAdaptScreen)
            {
                JsonWriter writer = new JsonWriter();
                writer.IndentValue = 2;
                writer.PrettyPrint = true;

                // 将 game.json 里面关系链相关的配置删除
                // 试玩 game.json 中不含其他配置
                if (!config.SDKOptions.UseFriendRelation && gameJson.ContainsKey("openDataContext") && gameJson.ContainsKey("plugins"))
                {
                    gameJson.Remove("openDataContext");
                    gameJson["plugins"].Remove("Layout");

                    // 删除 open-data 相应的文件夹
                    string openDataDir = Path.Combine(dst, "open-data");
                    UnityUtil.DelectDir(openDataDir);
                    Directory.Delete(openDataDir, true);
                }

                if (!config.SDKOptions.UseMiniGameChat && gameJson.ContainsKey("plugins"))
                {
                    gameJson["plugins"].Remove("MiniGameChat");
                    UnityEngine.Debug.Log(gameJson["plugins"]);
                }

                if (config.CompileOptions.autoAdaptScreen)
                {
                    gameJson["displayMode"] = "desktop";
                }

                // 将配置写回到文件夹
                gameJson.ToJson(writer);
                File.WriteAllText(filePath, writer.TextWriter.ToString());
            }
        }

        /// <summary>
        /// 更新game.js
        /// </summary>
        public static void GameJsPlugins()
        {
            string dst;
            if (WXRuntimeExtEnvDef.IsPreviewing)
            {
                dst = WXRuntimeExtEnvDef.PreviewDst;
            }
            else
            {
                dst = Path.Combine(config.ProjectConf.DST, miniGameDir);
            }
            var filePath = Path.Combine(dst, "game.js");

            string content = File.ReadAllText(filePath, Encoding.UTF8);

            Regex regex = new Regex(@"^import .*;$", RegexOptions.Multiline);
            MatchCollection matches = regex.Matches(content);

            int lastIndex = 0;
            if (matches.Count > 0)
            {
                lastIndex = matches[matches.Count - 1].Index + matches[matches.Count - 1].Length;
            }

            bool changed = false;
            StringBuilder sb = new StringBuilder(content);
            if (config.ProjectConf.needCheckUpdate)
            {
                sb.Insert(lastIndex, Environment.NewLine + "import './plugins/check-update';");
                changed = true;
            }
            else
            {
                File.Delete(Path.Combine(dst, "plugins", "check-update.js"));
            }
            if (config.CompileOptions.autoAdaptScreen)
            {
                sb.Insert(lastIndex, Environment.NewLine + "import './plugins/screen-adapter';");
                changed = true;
            }
            else
            {
                File.Delete(Path.Combine(dst, "plugins", "screen-adapter.js"));
            }

            if (changed)
            {
                File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
            }
            else
            {
                Directory.Delete(Path.Combine(dst, "plugins"), true);
            }
        }

        private static void InjectGameDataReporter()
        {
            if (isPlayableBuild)
            {
                return;
            }

            string outputDir = Path.Combine(config.ProjectConf.DST, miniGameDir);

            // 构建期门控：仅开启选项时注入 game.json 插件声明 + game.js 的 requirePlugin
            if (config.CompileOptions.enableGameDataReporter)
            {
                string filePath = Path.Combine(outputDir, "game.json");
                try
                {
                    JsonData gameJson = JsonMapper.ToObject(File.ReadAllText(filePath));
                    if (!gameJson.ContainsKey("plugins"))
                        gameJson["plugins"] = JsonMapper.ToObject("{}");

                    JsonData plugins = gameJson["plugins"];
                    if (!plugins.ContainsKey("GameDataReporter"))
                        plugins["GameDataReporter"] = JsonMapper.ToObject("{}");

                    plugins["GameDataReporter"]["version"] = "latest";
                    plugins["GameDataReporter"]["provider"] = "wxa84b15a713147fdd";
                    var writer = new JsonWriter { PrettyPrint = true, IndentValue = 2 };
                    gameJson.ToJson(writer);
                    File.WriteAllText(filePath, writer.TextWriter.ToString(), new UTF8Encoding(false));

                    filePath = Path.Combine(outputDir, "game.js");
                    string text = File.ReadAllText(filePath);
                    const string anchor = "import commFrameWork from \"./framework\";";
                    const string load = "GameGlobal.GameDataReporter = requirePlugin('GameDataReporter');";
                    if (!text.Contains(load))
                    {
                        if (text.IndexOf(anchor, StringComparison.Ordinal) >= 0 &&
                            text.IndexOf(anchor, StringComparison.Ordinal) ==
                            text.LastIndexOf(anchor, StringComparison.Ordinal))
                        {
                            text = text.Replace(anchor,
                                anchor + "\ntry {\n    " + load + "\n"
                                + "} catch (error) {\n"
                                + "    console.warn('[GameDataReporter] 插件加载失败，继续启动游戏', error);\n"
                                + "}");
                            File.WriteAllText(filePath, text, new UTF8Encoding(false));
                        }
                        else
                        {
                            Debug.LogWarning(
                                "[GameDataReporter] game.js 未找到唯一的 framework import，跳过插件加载注入。");
                        }
                    }
                }
                catch (Exception error)
                {
                    Debug.LogWarning(
                        $"[GameDataReporter] 接入失败：{filePath}；{error.Message}。继续导出。");
                }
            }

            try
            {
                string frameworkPath = Path.Combine(outputDir, "framework.js");
                string framework = File.ReadAllText(frameworkPath);
                const string marker = "SendMessage('WXSDKManagerHandler', 'OnGameDataReporterTick');";
                if (framework.Contains(marker))
                {
                    // 已注入，跳过
                }
                else
                {
                    var pattern = new Regex(
                        @"\breturn[ \t]+unityFramework[ \t]*\.[ \t]*ready[ \t]*;?(?=\s*\})");

                    if (pattern.Matches(framework).Count != 1)
                    {
                        Debug.LogWarning(
                            "[GameDataReporter] 未找到唯一的 Unity 返回位置，跳过定时器注入。");
                    }
                    else
                    {
                        string timer = "setInterval(function () {" +
                                       "  if (typeof WXGameKit === 'undefined' ||" +
                                       "      !WXGameKit.gameInstance ||" +
                                       "      !WXGameKit.gameInstance.enableGameDataReporter) return;" +
                                       "  " + marker +
                                       "}, 1000);";
                        framework = pattern.Replace(framework, match => timer + "\n" + match.Value, 1);
                        File.WriteAllText(frameworkPath, framework, new UTF8Encoding(false));
                    }
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning(
                    $"[GameDataReporter] framework.js 注入失败：{error.Message}。继续导出。");
            }
        }


        public static void ModifySDKFile()
        {
            string dst;
            if (WXRuntimeExtEnvDef.IsPreviewing)
            {
                dst = WXRuntimeExtEnvDef.PreviewDst;
            }
            else
            {
                dst = Path.Combine(config.ProjectConf.DST, miniGameDir);
            }
            
            if (isPlayableBuild)
            {
                string indexJsSrc = Path.Combine(UnityUtil.GetWxSDKRootPath(), "Runtime", defaultTemplateDir, "unity-sdk", "index.js");
                string indexJsDst = Path.Combine(dst, "unity-sdk", "index.js");
                if (File.Exists(indexJsSrc))
                {
                    string content = File.ReadAllText(indexJsSrc, Encoding.UTF8);
                    content = content.Replace("$unityVersion$", Application.unityVersion);
                    File.WriteAllText(indexJsDst, content, Encoding.UTF8);
                }
                else
                {
                    UnityEngine.Debug.LogWarningFormat("[Playable] unity-sdk/index.js 模板不存在：{0}", indexJsSrc);
                }
            }

            // storage.js 需要替换 $PreLoadKeys 占位符
            if (!isPlayableBuild)
            {
                string content = File.ReadAllText(Path.Combine(UnityUtil.GetWxSDKRootPath(), "Runtime", defaultTemplateDir, "wx-game-kit", "wx-wasm-sdk", "storage.js"), Encoding.UTF8);
                var PreLoadKeys = config.PlayerPrefsKeys.Count > 0 ? JsonMapper.ToJson(config.PlayerPrefsKeys) : "[]";
                content = content.Replace("'$PreLoadKeys'", PreLoadKeys);
                File.WriteAllText(Path.Combine(dst, "wx-game-kit", "wx-wasm-sdk", "storage.js"), content, Encoding.UTF8);
            }
        }

        public static string HandleLoadingImage()
        {
            var bgImageSrc = config.ProjectConf.bgImageSrc;
            var info = string.IsNullOrEmpty(bgImageSrc) ? null : AssetDatabase.LoadAssetAtPath<Texture>(bgImageSrc);
            var defaultImgName = Path.GetFileName(defaultImgSrc);

            // 旧版本插件升级后，配置中可能仍保存着旧目录下的封面图路径（如 WX-WASM-SDK-V2），
            // 该路径对应的资源已经不存在，LoadAssetAtPath 会返回 null，直接访问会抛 NullReferenceException
            if (info == null)
            {
                if (!string.IsNullOrEmpty(bgImageSrc) && bgImageSrc != defaultImgSrc)
                {
                    UnityEngine.Debug.LogWarningFormat(
                        "[Converter] 启动背景图 {0} 不存在，将使用默认背景图 {1}。如果使用的是自定义图片，请在导出设置中重新指定。",
                        bgImageSrc, defaultImgSrc);
                }

                // 旧版本的默认封面图路径可以直接迁移到新版本的默认路径
                if (string.IsNullOrEmpty(bgImageSrc) || legacyDefaultImgSrcs.Any(src => string.Equals(src, bgImageSrc, StringComparison.OrdinalIgnoreCase)))
                {
                    config.ProjectConf.bgImageSrc = defaultImgSrc;
                    EditorUtility.SetDirty(config);
                    AssetDatabase.SaveAssets();
                }

                bgImageSrc = defaultImgSrc;
                info = AssetDatabase.LoadAssetAtPath<Texture>(bgImageSrc);
                if (info == null)
                {
                    UnityEngine.Debug.LogWarningFormat("[Converter] 默认背景图 {0} 不存在，跳过封面图处理。", defaultImgSrc);
                    return "wx-game-kit/images/" + defaultImgName;
                }
            }

            var oldFilename = defaultImgName;
            var newFilename = Path.GetFileName(bgImageSrc);
            if (bgImageSrc != defaultImgSrc)
            {
                // 图片宽高不能超过2048
                if (info.width > 2048 || info.height > 2048)
                {
                    throw new Exception("封面图宽高不可超过2048");
                }

                File.Delete(Path.Combine(config.ProjectConf.DST, miniGameDir, "wx-game-kit", "images", oldFilename));
                File.Copy(bgImageSrc, Path.Combine(config.ProjectConf.DST, miniGameDir, "wx-game-kit", "images", newFilename), true);
                return "wx-game-kit/images/" + newFilename;
            }
            else
            {
                return "wx-game-kit/images/" + defaultImgName;
            }
        }
        /// <summary>
        /// 按;分隔字符串，将分隔后每一项作为字符串用,连接
        /// eg: input "i1;i2;i3" => output: `"i1", "i2", "i3"`
        /// </summary>
        /// <param name="inp"></param>
        /// <returns></returns>
        public static string GetArrayString(string inp)
        {
            var result = string.Empty;
            var iterms = new List<string>(inp.Split(new char[] { ';' }));
            iterms.ForEach((iterm) =>
            {
                if (!string.IsNullOrEmpty(iterm.Trim()))
                {
                    result += "\"" + iterm.Trim() + "\", ";
                }
            });
            if (!string.IsNullOrEmpty(result))
            {
                result = result.Substring(0, result.Length - 2);
            }

            return result;
        }
        private class PreloadFile
        {
            public PreloadFile(string fn, string rp)
            {
                fileName = fn;
                relativePath = rp;
            }

            public string fileName;
            public string relativePath;
        }

        /// <summary>
        /// 从webgl目录模糊搜索preloadfiles中的文件，作为预下载的列表
        /// </summary>
        private static string GetPreloadList(string strPreloadfiles)
        {
            if (strPreloadfiles == string.Empty)
            {
                return string.Empty;
            }

            string preloadList = string.Empty;
            var streamingAssetsPath = Path.Combine(config.ProjectConf.DST, webglDir + "/StreamingAssets");
            var fileNames = strPreloadfiles.Split(new char[] { ';' });
            List<PreloadFile> preloadFiles = new List<PreloadFile>();
            foreach (var fileName in fileNames)
            {
                if (fileName.Trim() == string.Empty)
                {
                    continue;
                }

                preloadFiles.Add(new PreloadFile(fileName, string.Empty));
            }

            if (Directory.Exists(streamingAssetsPath))
            {
                foreach (string path in Directory.GetFiles(streamingAssetsPath, "*", SearchOption.AllDirectories))
                {
                    FileInfo fileInfo = new FileInfo(path);
                    foreach (var preloadFile in preloadFiles)
                    {
                        if (fileInfo.Name.Contains(preloadFile.fileName))
                        {
                            // 相对于StreamingAssets的路径
                            var relativePath = path.Substring(streamingAssetsPath.Length + 1).Replace('\\', '/');
                            preloadFile.relativePath = relativePath;
                            break;
                        }
                    }
                }
            }
            else
            {
                UnityEngine.Debug.LogError("没有找到StreamingAssets目录， 无法生成预下载列表");
            }

            foreach (var preloadFile in preloadFiles)
            {
                if (preloadFile.relativePath == string.Empty)
                {
                    UnityEngine.Debug.LogError($"并非所有预下载的文件都被找到，剩余：{preloadFile.fileName}");
                    continue;
                }

                preloadList += "\"" + preloadFile.relativePath + "\", \r";
            }

            return preloadList;
        }

        private static string GetCustomUnicodeRange(string customUnicode)
        {
            if (customUnicode == string.Empty)
            {
                return "[]";
            }

            List<int> unicodeCodes = new List<int>();
            // 将字符串中的每个字符转换为Unicode编码并存储在数组中
            foreach (char c in customUnicode)
            {
                unicodeCodes.Add(char.ConvertToUtf32(c.ToString(), 0));
            }

            // 对数组进行排序
            unicodeCodes.Sort();

            // 将连续的编码合并为范围
            List<Tuple<int, int>> ranges = new List<Tuple<int, int>>();
            int startRange = unicodeCodes[0];
            int endRange = unicodeCodes[0];

            for (int i = 1; i < unicodeCodes.Count; i++)
            {
                if (unicodeCodes[i] == endRange)
                {
                    continue;
                }
                else if (unicodeCodes[i] == endRange + 1)
                {
                    endRange = unicodeCodes[i];
                }
                else
                {
                    ranges.Add(Tuple.Create(startRange, endRange));
                    startRange = endRange = unicodeCodes[i];
                }
            }
            ranges.Add(Tuple.Create(startRange, endRange));

            StringBuilder ret = new StringBuilder();
            // 输出范围
            foreach (var range in ranges)
            {
                ret.AppendFormat("[0x{0:X}, 0x{1:X}], ", range.Item1, range.Item2);
            }
            // 移除字符串末尾的多余", "
            ret.Length -= 2;
            ret.Insert(0, "[");
            ret.Append("]");

            return ret.ToString();
        }

        /// <summary>
        /// 生成Unitynamespace下的bootconfig
        /// </summary>
        private static string GenerateBootInfo()
        {
            StringBuilder sb = new StringBuilder();
            // 添加player-connection-ip信息
            try
            {
                var ips = Dns.GetHostEntry("").AddressList
                    .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork)
                    .Select(ip => ip.ToString())
                    .ToList();

                // 优先选择局域网IP（192.168.x.x, 10.x.x.x, 172.16.x.x）
                var localNetworkIps = ips.Where(ip =>
                    ip.StartsWith("192.168.") ||
                    ip.StartsWith("10.") ||
                    (ip.StartsWith("172.") && int.Parse(ip.Split('.')[1]) >= 16 && int.Parse(ip.Split('.')[1]) <= 31))
                    .ToList();

                // 如果有局域网IP则使用，否则使用其他IP，最后回退到127.0.0.1
                var selectedIp = localNetworkIps.Any() ? localNetworkIps.First() :
                               ips.Any() ? ips.First() : "127.0.0.1";

                sb.Append($"player-connection-ip={selectedIp}");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[可选]生成Boot info 失败！错误：" + e.Message);
            }


            return sb.ToString();
        }

        public static void ModifyWeChatConfigs(bool isFromConvert = false)
        {
            UnityEngine.Debug.LogFormat("[Converter] Starting to modify configs");

            var PRELOAD_LIST = GetPreloadList(config.ProjectConf.preloadFiles);
            // 试玩不存在封面图
            var imgSrc = isPlayableBuild ? "" : HandleLoadingImage();

            var bundlePathIdentifierStr = GetArrayString(config.ProjectConf.bundlePathIdentifier);
            var excludeFileExtensionsStr = GetArrayString(config.ProjectConf.bundleExcludeExtensions);

            var screenOrientation = new List<string>() { "portrait", "landscape", "landscapeLeft", "landscapeRight" }[(int)config.ProjectConf.Orientation];
            // 试玩不支持系统字体
            var customUnicodeRange = isPlayableBuild ? "[]" : GetCustomUnicodeRange(config.FontOptions.CustomUnicode);
            Debug.Log("[Converter] customUnicodeRange: " + customUnicodeRange);

            var boolConfigInfo = GenerateBootInfo();

            Rule[] replaceArrayList = ReplaceRules.GenRules(new string[] {
                config.ProjectConf.projectName == string.Empty ? "webgl" : config.ProjectConf.projectName,
                config.ProjectConf.Appid,
                screenOrientation,
                config.CompileOptions.enableIOSPerformancePlus ? "true" : "false",
                config.ProjectConf.VideoUrl,
                codeMd5,
                dataMd5,
                config.ProjectConf.StreamCDN,
                config.ProjectConf.CDN + "/Assets",
                PRELOAD_LIST,
                imgSrc,
                config.ProjectConf.HideAfterCallMain ? "true" : "false",
                config.ProjectConf.bundleHashLength.ToString(),
                bundlePathIdentifierStr,
                excludeFileExtensionsStr,
                config.CompileOptions.Webgl2 ? "2" : "1",
                Application.unityVersion,
                WXExtEnvDef.pluginVersion,
                config.ProjectConf.dataFileSubPrefix,
                config.ProjectConf.maxStorage.ToString(),
                config.ProjectConf.defaultReleaseSize.ToString(),
                config.ProjectConf.texturesHashLength.ToString(),
                config.ProjectConf.texturesPath,
                config.ProjectConf.needCacheTextures ? "true" : "false",
                config.ProjectConf.loadingBarWidth.ToString(),
                GetColorSpace(),
                config.ProjectConf.disableHighPerformanceFallback ? "true" : "false",
                config.SDKOptions.PreloadWXFont ? "true" : "false",
                config.CompileOptions.showMonitorSuggestModal ? "true" : "false",
                config.CompileOptions.enableProfileStats ? "true" : "false",
                config.CompileOptions.enableGameDataReporter ? "true" : "false",
                config.CompileOptions.iOSAutoGCInterval.ToString(),
                dataFileSize,
                dataFileSize,
                IsInstantGameAutoStreaming() ? "true" : "false",
                (config.CompileOptions.DevelopBuild && config.CompileOptions.enableRenderAnalysis) ? "true" : "false",
                config.ProjectConf.IOSDevicePixelRatio.ToString(),
                UseIL2CPP ? "" : "/framework",
                UseIL2CPP ? "false" : "true",
                config.CompileOptions.brotliMT ? "true" : "false",
                // FontOptions
                config.FontOptions.CJK_Unified_Ideographs ? "true" : "false",
                config.FontOptions.C0_Controls_and_Basic_Latin ? "true" : "false",
                config.FontOptions.CJK_Symbols_and_Punctuation ? "true" : "false",
                config.FontOptions.General_Punctuation ? "true" : "false",
                config.FontOptions.Enclosed_CJK_Letters_and_Months ? "true" : "false",
                config.FontOptions.Vertical_Forms ? "true" : "false",
                config.FontOptions.CJK_Compatibility_Forms ? "true" : "false",
                config.FontOptions.Miscellaneous_Symbols ? "true" : "false",
                config.FontOptions.CJK_Compatibility ? "true" : "false",
                config.FontOptions.Halfwidth_and_Fullwidth_Forms ? "true" : "false",
                config.FontOptions.Dingbats ? "true" : "false",
                config.FontOptions.Letterlike_Symbols ? "true" : "false",
                config.FontOptions.Enclosed_Alphanumerics ? "true" : "false",
                config.FontOptions.Number_Forms ? "true" : "false",
                config.FontOptions.Currency_Symbols ? "true" : "false",
                config.FontOptions.Arrows ? "true" : "false",
                config.FontOptions.Geometric_Shapes ? "true" : "false",
                config.FontOptions.Mathematical_Operators ? "true" : "false",
                customUnicodeRange,
                boolConfigInfo,
                config.CompileOptions.DevelopBuild ? "true" : "false",
                config.CompileOptions.enablePerfAnalysis ? "true" : "false",
                config.ProjectConf.MemorySize.ToString(),
                config.SDKOptions.disableMultiTouch ? "true" : "false",
                // Perfstream，暂时设为false
                "false",
                config.CompileOptions.enableEmscriptenGLX ? "true" : "false",
                config.CompileOptions.enableiOSMetal ? "true" : "false",
                // unity common adapt: $FEATURE_JSON
                EnableRenderThread
                    ? "{ \"useOffscreenCanvas\": true, \"preferThreads\": true }"
                    : "{}",
                // $RENDER_STATS_JSON
                WXRenderStats.BuildPayloadJson()
            });

            List<Rule> replaceList = new List<Rule>(replaceArrayList);
            List<string> files = new List<string> {
                "game.js",
                "game.json",
                "project.config.json",
                "wx-game-kit/config.json",
                "wx-game-kit/check-version.js",
                "wx-game-kit/init.js",
                "wx-game-kit/custom/custom-instance.js",
                "wx-game-kit/custom/handlers.js",
                "wx-game-kit/wx-wasm-sdk/font/index.js"
            };
            if (isPlayableBuild)
            {
                // Playable 模板暂未同步改造，保留旧路径
                files = new List<string> { "game.js", "game.json", "project.config.json", "unity-namespace.js", "check-version.js" };
            }

            if (WXRuntimeExtEnvDef.IsPreviewing)
            {
                ReplaceFileContent(files.ToArray(), replaceList.ToArray(), WXRuntimeExtEnvDef.PreviewDst);
                BuildTemplate.mergeJSON(
                    Path.Combine(Application.dataPath, "WX-WASM-SDK-V3", "Editor", "template", "minigame"),
                    WXRuntimeExtEnvDef.PreviewDst
                );
            }
            else
            {
                ReplaceFileContent(files.ToArray(), replaceList.ToArray());
                BuildTemplate.mergeJSON(
                    Path.Combine(Application.dataPath, "WX-WASM-SDK-V3", "Editor", "template", "minigame"),
                    Path.Combine(config.ProjectConf.DST, miniGameDir)
                );
            }

            // 试玩（Playable）构建不产出小游戏包，跳过多线程配置与分发文件的生成，
            // 避免在导出目录里凭空创建 workers/ 等目录与文件
            if (!isPlayableBuild)
            {
                // 写入多线程配置文件（audio / TCP / UDP 开关 + SAB 池参数）
                GenerateMultithreadConfig();

                // 按开关覆盖 audio / TCPSocket / UDPSocket 的 index.js 分发版
                GenerateAudioDispatchIndex();
                GenerateTcpDispatchIndex();
                GenerateUdpDispatchIndex();

                // 清理未启用 worker 时不需要的文件，减小包体
                CleanupMultithreadWorkerFiles();
            }

            Emit(LifeCycle.afterBuildTemplate);

            UnityEngine.Debug.LogFormat("[Converter] that to modify configs ended");
        }

        /// <summary>
        /// 生成 multithread-config.js（audio / net 开关 + SAB 池参数）
        /// </summary>
        private static void GenerateMultithreadConfig()
        {
            var opt = config.CompileOptions;
            bool netEnabled = opt.enableNetworkWorker;
            bool tcpEnabled = netEnabled && opt.enableTCPWorker;
            bool udpEnabled = netEnabled && opt.enableUDPWorker;
            bool wsEnabled  = false; // WebSocket worker 未实现，强制关闭

            var sb = new StringBuilder();
            sb.AppendLine("// Auto-generated by WXConverter. DO NOT edit by hand.");
            sb.AppendLine("// 多线程插件配置默认值：音频 / TCP / UDP / WebSocket worker 开关 + SAB 池参数");
            sb.AppendLine("// 挂载到 WXGameKit.multithreadConfig，运行时业务可通过 WXGameKit.setMultithreadConfig(partial) 覆盖");
            sb.AppendLine("if (typeof WXGameKit !== 'undefined') {");
            sb.AppendLine("  // 默认值表：保留业务在更早脚本里预设的配置，避免覆盖 setMultithreadConfig 的先行设置");
            sb.AppendLine("  var __mtcDefaults = {");
            sb.AppendLine("    audio: {");
            sb.AppendLine("      enabled: " + (opt.enableAudioWorker ? "true" : "false"));
            sb.AppendLine("    },");
            sb.AppendLine("    net: {");
            sb.AppendLine("      enabled: " + (netEnabled ? "true" : "false") + ",");
            sb.AppendLine("      tcp: {");
            sb.AppendLine("        enabled: " + (tcpEnabled ? "true" : "false") + ",");
            sb.AppendLine("        sabMaxIdle: " + opt.tcpSabMaxIdle + ",");
            sb.AppendLine("        sendRingBytes: " + (opt.tcpSendRingKB * 1024) + ",");
            sb.AppendLine("        recvRingBytes: " + (opt.tcpRecvRingKB * 1024));
            sb.AppendLine("      },");
            sb.AppendLine("      udp: {");
            sb.AppendLine("        enabled: " + (udpEnabled ? "true" : "false") + ",");
            sb.AppendLine("        sabMaxIdle: " + opt.udpSabMaxIdle + ",");
            sb.AppendLine("        sendRingBytes: " + (opt.udpSendRingKB * 1024) + ",");
            sb.AppendLine("        recvRingBytes: " + (opt.udpRecvRingKB * 1024));
            sb.AppendLine("      },");
            sb.AppendLine("      ws: {");
            sb.AppendLine("        enabled: " + (wsEnabled ? "true" : "false") + ",");
            sb.AppendLine("        sabMaxIdle: " + opt.wsSabMaxIdle + ",");
            sb.AppendLine("        sendRingBytes: " + (opt.wsSendRingKB * 1024) + ",");
            sb.AppendLine("        recvRingBytes: " + (opt.wsRecvRingKB * 1024));
            sb.AppendLine("      }");
            sb.AppendLine("    }");
            sb.AppendLine("  };");
            sb.AppendLine("  function __mtcDeepAssign(dst, src) {");
            sb.AppendLine("    if (!src || typeof src !== 'object') return dst;");
            sb.AppendLine("    Object.keys(src).forEach(function (k) {");
            sb.AppendLine("      var v = src[k];");
            sb.AppendLine("      if (v && typeof v === 'object' && !Array.isArray(v)) {");
            sb.AppendLine("        if (!dst[k] || typeof dst[k] !== 'object') dst[k] = {};");
            sb.AppendLine("        __mtcDeepAssign(dst[k], v);");
            sb.AppendLine("      } else {");
            sb.AppendLine("        dst[k] = v;");
            sb.AppendLine("      }");
            sb.AppendLine("    });");
            sb.AppendLine("    return dst;");
            sb.AppendLine("  }");
            sb.AppendLine("  if (!WXGameKit.multithreadConfig) WXGameKit.multithreadConfig = {};");
            sb.AppendLine("  __mtcDeepAssign(WXGameKit.multithreadConfig, __mtcDefaults);");
            sb.AppendLine("  // 父开关为准：net.enabled 关闭时强制关闭 tcp / udp / ws 子开关，");
            sb.AppendLine("  // 避免运行时覆盖把子开关单独打开而导致网络多线程被启动");
            sb.AppendLine("  function __mtcNormalize() {");
            sb.AppendLine("    var c = WXGameKit.multithreadConfig;");
            sb.AppendLine("    if (!c || !c.net || c.net.enabled) return;");
            sb.AppendLine("    if (c.net.tcp) c.net.tcp.enabled = false;");
            sb.AppendLine("    if (c.net.udp) c.net.udp.enabled = false;");
            sb.AppendLine("    if (c.net.ws) c.net.ws.enabled = false;");
            sb.AppendLine("  }");
            sb.AppendLine("  __mtcNormalize();");
            sb.AppendLine("  // 运行时不支持标准 Worker 时强制关闭所有 worker 开关（降级到主线程实现）");
            sb.AppendLine("  WXGameKit.isSupportStandardWorker = function () {");
            sb.AppendLine("    try {");
            sb.AppendLine("      if (typeof wx === 'undefined') return false;");
            sb.AppendLine("      if (!wx.env) return false;");
            sb.AppendLine("      if (typeof wx.env.isSupportStandardWorker === 'undefined') return false;");
            sb.AppendLine("      return !!wx.env.isSupportStandardWorker;");
            sb.AppendLine("    } catch (e) {");
            sb.AppendLine("      return false;");
            sb.AppendLine("    }");
            sb.AppendLine("  };");
            sb.AppendLine("  if (!WXGameKit.isSupportStandardWorker()) {");
            sb.AppendLine("    var __mtc = WXGameKit.multithreadConfig;");
            sb.AppendLine("    if (__mtc.audio) __mtc.audio.enabled = false;");
            sb.AppendLine("    if (__mtc.net) {");
            sb.AppendLine("      __mtc.net.enabled = false;");
            sb.AppendLine("      if (__mtc.net.tcp) __mtc.net.tcp.enabled = false;");
            sb.AppendLine("      if (__mtc.net.udp) __mtc.net.udp.enabled = false;");
            sb.AppendLine("      if (__mtc.net.ws) __mtc.net.ws.enabled = false;");
            sb.AppendLine("    }");
            sb.AppendLine("    console.warn('[multithread-config] wx.env.isSupportStandardWorker unsupported, worker switches forced to false');");
            sb.AppendLine("  }");
            sb.AppendLine("  // 运行时覆盖配置（部分覆盖）。只对后续新建实例生效，建议启动前调用。");
            sb.AppendLine("  WXGameKit.setMultithreadConfig = function (partial) {");
            sb.AppendLine("    if (!partial || typeof partial !== 'object') return WXGameKit.multithreadConfig;");
            sb.AppendLine("    __mtcDeepAssign(WXGameKit.multithreadConfig, partial);");
            sb.AppendLine("    __mtcNormalize();");
            sb.AppendLine("    if (!WXGameKit.isSupportStandardWorker()) {");
            sb.AppendLine("      var __c = WXGameKit.multithreadConfig;");
            sb.AppendLine("      if (__c.audio) __c.audio.enabled = false;");
            sb.AppendLine("      if (__c.net) {");
            sb.AppendLine("        __c.net.enabled = false;");
            sb.AppendLine("        if (__c.net.tcp) __c.net.tcp.enabled = false;");
            sb.AppendLine("        if (__c.net.udp) __c.net.udp.enabled = false;");
            sb.AppendLine("        if (__c.net.ws) __c.net.ws.enabled = false;");
            sb.AppendLine("      }");
            sb.AppendLine("      console.warn('[multithread-config] setMultithreadConfig: standard worker unsupported, switches forced to false');");
            sb.AppendLine("    }");
            sb.AppendLine("    return WXGameKit.multithreadConfig;");
            sb.AppendLine("  };");
            sb.AppendLine("}");

            string dstDir = WXRuntimeExtEnvDef.IsPreviewing
                ? Path.Combine(WXRuntimeExtEnvDef.PreviewDst, "wx-game-kit")
                : Path.Combine(config.ProjectConf.DST, miniGameDir, "wx-game-kit");
            if (!Directory.Exists(dstDir))
            {
                Directory.CreateDirectory(dstDir);
            }
            string dstPath = Path.Combine(dstDir, "multithread-config.js");
            File.WriteAllText(dstPath, sb.ToString(), new UTF8Encoding(false));
            UnityEngine.Debug.LogFormat("[Converter] multithread config written: audio={0}, tcp={1}, udp={2}, ws={3}",
                opt.enableAudioWorker, tcpEnabled, udpEnabled, wsEnabled);
        }

        /// <summary>
        /// 清理未启用 worker 时不需要的文件，减小包体
        /// </summary>
        private static void CleanupMultithreadWorkerFiles()
        {
            var opt = config.CompileOptions;
            // 有效开关：网络侧一律以父开关 enableNetworkWorker 为准，
            // 父开关关闭时即使 TCP / UDP 子开关仍是勾选状态，也不视为启用。
            bool audioEnabled = opt.enableAudioWorker;
            bool netEnabled = opt.enableNetworkWorker;
            bool tcpEnabled = netEnabled && opt.enableTCPWorker;
            bool udpEnabled = netEnabled && opt.enableUDPWorker;
            // 有效 worker 全关 → 按单线程导出处理，连 shared/ 基础设施一起清理
            bool anyWorkerEnabled = audioEnabled || tcpEnabled || udpEnabled;

            string dstRoot = WXRuntimeExtEnvDef.IsPreviewing
                ? WXRuntimeExtEnvDef.PreviewDst
                : Path.Combine(config.ProjectConf.DST, miniGameDir);
            string workersDir = Path.Combine(dstRoot, "workers");
            string sdkDir = Path.Combine(dstRoot, "wx-game-kit", "wx-wasm-sdk");

            if (Directory.Exists(workersDir))
            {
                if (!audioEnabled)
                {
                    string f = Path.Combine(workersDir, "audio-worker.js");
                    if (File.Exists(f))
                    {
                        File.Delete(f);
                        UnityEngine.Debug.Log("[Converter] removed workers/audio-worker.js (audio worker disabled)");
                    }
                }
                // net-worker.js 由 TCP / UDP 共用：任一有效子开关开启就需要保留
                if (!tcpEnabled && !udpEnabled)
                {
                    string f = Path.Combine(workersDir, "net-worker.js");
                    if (File.Exists(f))
                    {
                        File.Delete(f);
                        UnityEngine.Debug.Log("[Converter] removed workers/net-worker.js (network worker disabled)");
                    }
                }
            }

            // SDK 内 audio 侧 worker 独占文件：enableAudioWorker=false 时清理（6 个文件）
            // 保留：inner-audio.js / unity-audio.js / common.js / index.js / store.js / const.js / utils.js / download.js（主线程版也依赖）
            if (!audioEnabled)
            {
                string audioDir = Path.Combine(sdkDir, "audio");
                string[] audioWorkerOnlyFiles = new string[] {
                    "inner-audio-worker.js",
                    "unity-audio-worker.js",
                    "common-worker.js",
                    "audio-worker-manager.js",
                    "sound-clip-cache.js",
                    "pcm-to-wav.js",
                };
                foreach (var name in audioWorkerOnlyFiles)
                {
                    string f = Path.Combine(audioDir, name);
                    if (File.Exists(f))
                    {
                        File.Delete(f);
                        UnityEngine.Debug.Log("[Converter] removed wx-wasm-sdk/audio/" + name + " (audio worker disabled)");
                    }
                }
            }

            // SDK 内 TCPSocket/proxy.js：父开关或 TCP 子开关关闭时清理
            if (!tcpEnabled)
            {
                string f = Path.Combine(sdkDir, "TCPSocket", "proxy.js");
                if (File.Exists(f))
                {
                    File.Delete(f);
                    UnityEngine.Debug.Log("[Converter] removed wx-wasm-sdk/TCPSocket/proxy.js (TCP worker disabled)");
                }
            }

            // SDK 内 UDPSocket/proxy.js：父开关或 UDP 子开关关闭时清理
            if (!udpEnabled)
            {
                string f = Path.Combine(sdkDir, "UDPSocket", "proxy.js");
                if (File.Exists(f))
                {
                    File.Delete(f);
                    UnityEngine.Debug.Log("[Converter] removed wx-wasm-sdk/UDPSocket/proxy.js (UDP worker disabled)");
                }
            }

            // SDK 内 net/ 目录（net-worker-manager.js + send-record-pool.js）：
            // 只被 TCP / UDP 的 proxy.js 引用，proxy.js 已按有效开关清理，故有效子开关全关即可整体清理
            if (!tcpEnabled && !udpEnabled)
            {
                string netSdkDir = Path.Combine(sdkDir, "net");
                if (Directory.Exists(netSdkDir))
                {
                    UnityUtil.DelectDir(netSdkDir);
                    UnityEngine.Debug.Log("[Converter] removed wx-wasm-sdk/net/ (network worker disabled)");
                }
            }

            // 任一有效 worker 开启时保留 shared/ 基础设施；全部关闭则连 shared/ 一起清理（单线程导出）
            if (!anyWorkerEnabled)
            {
                string sharedWorkerDir = Path.Combine(workersDir, "shared");
                if (Directory.Exists(sharedWorkerDir))
                {
                    UnityUtil.DelectDir(sharedWorkerDir);
                    UnityEngine.Debug.Log("[Converter] removed workers/shared/ (no multithread worker enabled)");
                }
                string sharedSdkDir = Path.Combine(dstRoot, "wx-game-kit", "shared");
                if (Directory.Exists(sharedSdkDir))
                {
                    UnityUtil.DelectDir(sharedSdkDir);
                    UnityEngine.Debug.Log("[Converter] removed wx-game-kit/shared/ (no multithread worker enabled)");
                }
            }

            UnityEngine.Debug.LogFormat("[Converter] multithread cleanup done: audio={0}, net={1}, tcp={2}, udp={3}, singleThread={4}",
                audioEnabled, netEnabled, tcpEnabled, udpEnabled, !anyWorkerEnabled);
        }

        /// <summary>
        /// 按 enableAudioWorker 覆盖写入 audio/index.js 的分发版
        /// </summary>
        private static void GenerateAudioDispatchIndex()
        {
            var opt = config.CompileOptions;
            if (!opt.enableAudioWorker) return;

            var sb = new StringBuilder();
            sb.AppendLine("// Auto-generated by WXConverter. DO NOT edit by hand.");
            sb.AppendLine("import innerAudio from './inner-audio';");
            sb.AppendLine("import unityAudio from './unity-audio';");
            sb.AppendLine("import common from './common';");
            sb.AppendLine("import innerAudioWorker from './inner-audio-worker';");
            sb.AppendLine("import unityAudioWorker from './unity-audio-worker';");
            sb.AppendLine("import commonWorker from './common-worker';");
            sb.AppendLine();
            sb.AppendLine("function isStandardWorkerSupported() {");
            sb.AppendLine("  try {");
            sb.AppendLine("    if (typeof wx === 'undefined') return false;");
            sb.AppendLine("    if (!wx.env) return false;");
            sb.AppendLine("    if (typeof wx.env.isSupportStandardWorker === 'undefined') return false;");
            sb.AppendLine("    return !!wx.env.isSupportStandardWorker;");
            sb.AppendLine("  } catch (e) {");
            sb.AppendLine("    return false;");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("function isAudioWorkerEnabled() {");
            sb.AppendLine("  if (!isStandardWorkerSupported()) return false;");
            sb.AppendLine("  return !!(typeof WXGameKit !== 'undefined'");
            sb.AppendLine("    && WXGameKit.multithreadConfig");
            sb.AppendLine("    && WXGameKit.multithreadConfig.audio");
            sb.AppendLine("    && WXGameKit.multithreadConfig.audio.enabled);");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("function buildDispatchProxy(mainImpl, workerImpl) {");
            sb.AppendLine("  const proxy = {};");
            sb.AppendLine("  for (const key of Object.keys(mainImpl)) {");
            sb.AppendLine("    const mainFn = mainImpl[key];");
            sb.AppendLine("    const workerFn = workerImpl[key];");
            sb.AppendLine("    if (typeof mainFn !== 'function') continue;");
            sb.AppendLine("    proxy[key] = function (...args) {");
            sb.AppendLine("      if (isAudioWorkerEnabled() && typeof workerFn === 'function') {");
            sb.AppendLine("        return workerFn.apply(workerImpl, args);");
            sb.AppendLine("      }");
            sb.AppendLine("      return mainFn.apply(mainImpl, args);");
            sb.AppendLine("    };");
            sb.AppendLine("  }");
            sb.AppendLine("  return proxy;");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("const innerDispatch = buildDispatchProxy(innerAudio, innerAudioWorker);");
            sb.AppendLine("const unityDispatch = buildDispatchProxy(unityAudio, unityAudioWorker);");
            sb.AppendLine("const commonDispatch = buildDispatchProxy(common, commonWorker);");
            sb.AppendLine();
            sb.AppendLine("export default {");
            sb.AppendLine("  ...innerDispatch,");
            sb.AppendLine("  ...unityDispatch,");
            sb.AppendLine("  ...commonDispatch,");
            sb.AppendLine("};");

            string dstRoot = WXRuntimeExtEnvDef.IsPreviewing
                ? WXRuntimeExtEnvDef.PreviewDst
                : Path.Combine(config.ProjectConf.DST, miniGameDir);
            string dstPath = Path.Combine(dstRoot, "wx-game-kit", "wx-wasm-sdk", "audio", "index.js");
            if (!File.Exists(dstPath))
            {
                UnityEngine.Debug.LogWarning("[Converter] audio/index.js not found, skip dispatch overwrite: " + dstPath);
                return;
            }
            File.WriteAllText(dstPath, sb.ToString(), new UTF8Encoding(false));
            UnityEngine.Debug.Log("[Converter] wx-wasm-sdk/audio/index.js overwritten with dispatch version (audio worker enabled)");
        }

        /// <summary>
        /// 按 TCP 开关覆盖写入 TCPSocket/index.js 的分发版
        /// </summary>
        private static void GenerateTcpDispatchIndex()
        {
            var opt = config.CompileOptions;
            if (!opt.enableNetworkWorker || !opt.enableTCPWorker) return;

            var sb = new StringBuilder();
            sb.AppendLine("/* eslint-disable @typescript-eslint/naming-convention */");
            sb.AppendLine("// Auto-generated by WXConverter. DO NOT edit by hand.");
            sb.AppendLine("import main from './main';");
            sb.AppendLine("import proxy from './proxy';");
            sb.AppendLine();
            sb.AppendLine("function isStandardWorkerSupported() {");
            sb.AppendLine("  try {");
            sb.AppendLine("    if (typeof wx === 'undefined') return false;");
            sb.AppendLine("    if (!wx.env) return false;");
            sb.AppendLine("    if (typeof wx.env.isSupportStandardWorker === 'undefined') return false;");
            sb.AppendLine("    return !!wx.env.isSupportStandardWorker;");
            sb.AppendLine("  } catch (e) {");
            sb.AppendLine("    return false;");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("function isTcpWorkerEnabled() {");
            sb.AppendLine("  if (!isStandardWorkerSupported()) return false;");
            sb.AppendLine("  return !!(typeof WXGameKit !== 'undefined'");
            sb.AppendLine("    && WXGameKit.multithreadConfig");
            sb.AppendLine("    && WXGameKit.multithreadConfig.net");
            // 父开关为准：net.enabled 关闭时，即使 tcp.enabled 被运行时覆盖成 true 也不启用
            sb.AppendLine("    && WXGameKit.multithreadConfig.net.enabled");
            sb.AppendLine("    && WXGameKit.multithreadConfig.net.tcp");
            sb.AppendLine("    && WXGameKit.multithreadConfig.net.tcp.enabled);");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("function buildDispatchProxy(mainImpl, proxyImpl) {");
            sb.AppendLine("  const out = {};");
            sb.AppendLine("  for (const key of Object.keys(mainImpl)) {");
            sb.AppendLine("    const mainFn = mainImpl[key];");
            sb.AppendLine("    const proxyFn = proxyImpl[key];");
            sb.AppendLine("    if (typeof mainFn !== 'function') continue;");
            sb.AppendLine("    out[key] = function (...args) {");
            sb.AppendLine("      if (isTcpWorkerEnabled() && typeof proxyFn === 'function') {");
            sb.AppendLine("        return proxyFn.apply(proxyImpl, args);");
            sb.AppendLine("      }");
            sb.AppendLine("      return mainFn.apply(mainImpl, args);");
            sb.AppendLine("    };");
            sb.AppendLine("  }");
            sb.AppendLine("  return out;");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("export default buildDispatchProxy(main, proxy);");

            string dstRoot = WXRuntimeExtEnvDef.IsPreviewing
                ? WXRuntimeExtEnvDef.PreviewDst
                : Path.Combine(config.ProjectConf.DST, miniGameDir);
            string dstPath = Path.Combine(dstRoot, "wx-game-kit", "wx-wasm-sdk", "TCPSocket", "index.js");
            if (!File.Exists(dstPath))
            {
                UnityEngine.Debug.LogWarning("[Converter] TCPSocket/index.js not found, skip dispatch overwrite: " + dstPath);
                return;
            }
            File.WriteAllText(dstPath, sb.ToString(), new UTF8Encoding(false));
            UnityEngine.Debug.Log("[Converter] wx-wasm-sdk/TCPSocket/index.js overwritten with dispatch version (TCP worker enabled)");
        }

        /// <summary>
        /// 按 UDP 开关覆盖写入 UDPSocket/index.js 的分发版
        /// </summary>
        private static void GenerateUdpDispatchIndex()
        {
            var opt = config.CompileOptions;
            if (!opt.enableNetworkWorker || !opt.enableUDPWorker) return;

            var sb = new StringBuilder();
            sb.AppendLine("/* eslint-disable @typescript-eslint/naming-convention */");
            sb.AppendLine("// Auto-generated by WXConverter. DO NOT edit by hand.");
            sb.AppendLine("import main from './main';");
            sb.AppendLine("import proxy from './proxy';");
            sb.AppendLine();
            sb.AppendLine("function isStandardWorkerSupported() {");
            sb.AppendLine("  try {");
            sb.AppendLine("    if (typeof wx === 'undefined') return false;");
            sb.AppendLine("    if (!wx.env) return false;");
            sb.AppendLine("    if (typeof wx.env.isSupportStandardWorker === 'undefined') return false;");
            sb.AppendLine("    return !!wx.env.isSupportStandardWorker;");
            sb.AppendLine("  } catch (e) {");
            sb.AppendLine("    return false;");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("function isUdpWorkerEnabled() {");
            sb.AppendLine("  if (!isStandardWorkerSupported()) return false;");
            sb.AppendLine("  return !!(typeof WXGameKit !== 'undefined'");
            sb.AppendLine("    && WXGameKit.multithreadConfig");
            sb.AppendLine("    && WXGameKit.multithreadConfig.net");
            // 父开关为准：net.enabled 关闭时，即使 udp.enabled 被运行时覆盖成 true 也不启用
            sb.AppendLine("    && WXGameKit.multithreadConfig.net.enabled");
            sb.AppendLine("    && WXGameKit.multithreadConfig.net.udp");
            sb.AppendLine("    && WXGameKit.multithreadConfig.net.udp.enabled);");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("function buildDispatchProxy(mainImpl, proxyImpl) {");
            sb.AppendLine("  const out = {};");
            sb.AppendLine("  for (const key of Object.keys(mainImpl)) {");
            sb.AppendLine("    const mainFn = mainImpl[key];");
            sb.AppendLine("    const proxyFn = proxyImpl[key];");
            sb.AppendLine("    if (typeof mainFn !== 'function') continue;");
            sb.AppendLine("    out[key] = function (...args) {");
            sb.AppendLine("      if (isUdpWorkerEnabled() && typeof proxyFn === 'function') {");
            sb.AppendLine("        return proxyFn.apply(proxyImpl, args);");
            sb.AppendLine("      }");
            sb.AppendLine("      return mainFn.apply(mainImpl, args);");
            sb.AppendLine("    };");
            sb.AppendLine("  }");
            sb.AppendLine("  return out;");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("export default buildDispatchProxy(main, proxy);");

            string dstRoot = WXRuntimeExtEnvDef.IsPreviewing
                ? WXRuntimeExtEnvDef.PreviewDst
                : Path.Combine(config.ProjectConf.DST, miniGameDir);
            string dstPath = Path.Combine(dstRoot, "wx-game-kit", "wx-wasm-sdk", "UDPSocket", "index.js");
            if (!File.Exists(dstPath))
            {
                UnityEngine.Debug.LogWarning("[Converter] UDPSocket/index.js not found, skip dispatch overwrite: " + dstPath);
                return;
            }
            File.WriteAllText(dstPath, sb.ToString(), new UTF8Encoding(false));
            UnityEngine.Debug.Log("[Converter] wx-wasm-sdk/UDPSocket/index.js overwritten with dispatch version (UDP worker enabled)");
        }

        /// <summary>
        /// 获取当前工程颜色空间
        /// </summary>
        /// <returns></returns>
        private static string GetColorSpace()
        {
            switch (PlayerSettings.colorSpace)
            {
                case ColorSpace.Gamma:
                    return "Gamma";
                case ColorSpace.Linear:
                    return "Linear";
                case ColorSpace.Uninitialized:
                    return "Uninitialized";
                default:
                    return "Unknow";
            }
        }

        /// <summary>
        /// 删掉导出目录webgl目录下旧资源包
        /// </summary>
        private static void RemoveOldAssetPackage(string dstDir)
        {
            try
            {
                if (Directory.Exists(dstDir))
                {
                    foreach (string path in Directory.GetFiles(dstDir))
                    {
                        FileInfo fileInfo = new FileInfo(path);
                        // 兼容清理：通用模板新命名（.data.bin / .data.bin.br）及历史老命名（.webgl.data.unityweb.bin.txt / .bin.br）
                        if (fileInfo.Name.EndsWith(".data.bin")
                            || fileInfo.Name.EndsWith(".data.bin.br")
                            || fileInfo.Name.Contains("webgl.data.unityweb.bin.txt")
                            || fileInfo.Name.Contains("webgl.data.unityweb.bin.br"))
                        {
                            File.Delete(fileInfo.FullName);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError(ex);
            }
        }

        private static string GetWebGLSymbolPath()
        {
            if (WXExtEnvDef.GETDEF("UNITY_2020_1_OR_NEWER"))
            {
                return Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.symbols.json");
            }
            else
            {
                return Path.Combine(config.ProjectConf.DST, webglDir, "Build", "webgl.wasm.symbols.unityweb");
            }
        }

        private static string[] GetScenePaths()
        {
            List<string> scenes = new List<string>();
            for (int i = 0; i < EditorBuildSettings.scenes.Length; i++)
            {
                var scene = EditorBuildSettings.scenes[i];
                UnityEngine.Debug.LogFormat("[Builder] Scenes [{0}]: {1}, [{2}]", i, scene.path, scene.enabled ? "x" : " ");

                if (scene.enabled)
                {
                    scenes.Add(scene.path);
                }
            }

            return scenes.ToArray();
        }

        /// <summary>
        /// 兼容 WebGL1 WebGL2 Linear Gamma 配置 Assets/WX-WASM-SDK/Plugins
        /// </summary>
        private static void SettingWXTextureMinJSLib()
        {
            string[] jsLibs;
            string DS = WXAssetsTextTools.DS;
            if (UnityUtil.GetSDKMode() == UnityUtil.SDKMode.Package)
            {
                jsLibs = new string[]
                {
                $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}SDK-WX-TextureMin-JS-WEBGL1.jslib",
                $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}SDK-WX-TextureMin-JS-WEBGL2.jslib",
                $"Packages{DS}com.qq.weixin.minigame{DS}Runtime{DS}Plugins{DS}SDK-WX-TextureMin-JS-WEBGL2-Linear.jslib",
                };
            }
            else
            {
                string jsLibRootDir = $"Assets{DS}WX-WASM-SDK-V3{DS}Runtime{DS}Plugins{DS}";

                // 下方顺序不可变动
                jsLibs = new string[]
                {
                     $"{jsLibRootDir}SDK-WX-TextureMin-JS-WEBGL1.jslib",
                     $"{jsLibRootDir}SDK-WX-TextureMin-JS-WEBGL2.jslib",
                     $"{jsLibRootDir}SDK-WX-TextureMin-JS-WEBGL2-Linear.jslib",
                };
            }
            int index = 0;
            if (config.CompileOptions.Webgl2)
            {
                if (PlayerSettings.colorSpace == ColorSpace.Linear)
                {
                    index = 2;
                }
                else
                {
                    index = 1;
                }
            }

            for (int i = 0; i < jsLibs.Length; i++)
            {
                var importer = AssetImporter.GetAtPath(jsLibs[i]) as PluginImporter;
                bool value = i == index;
#if PLATFORM_PLAYABLEADS
                importer.SetCompatibleWithPlatform(BuildTarget.PlayableAds, value);
#elif PLATFORM_WEIXINMINIGAME
                importer.SetCompatibleWithPlatform(BuildTarget.WeixinMiniGame, value);
#else
                importer.SetCompatibleWithPlatform(BuildTarget.WebGL, value);
#endif
                importer.SaveAndReimport();
            }
        }

        public static bool IsInstantGameAutoStreaming()
        {
            if (string.IsNullOrEmpty(GetInstantGameAutoStreamingCDN()))
            {
                return false;
            }
            return true;
        }

        public static bool CheckSDK()
        {
            string dir = Path.Combine(Application.dataPath, "WX-WASM-SDK");
            if (Directory.Exists(dir))
            {
                return false;
            }
            return true;
        }

        public static string GetInstantGameAutoStreamingCDN()
        {
#if UNITY_INSTANTGAME
            string cdn = Unity.InstantGame.IGBuildPipeline.GetInstantGameCDNRoot();
            return cdn;
#else
            return "";
#endif
        }
        public static string ReplaceByRegex(string text, Rule[] rules, string file)
        {
            for (int i = 0; i < rules.Length; i++)
            {
                var rule = rules[i];
                if (ShowMatchFailedWarning(text, rule.old, file) == false)
                {
                    text = Regex.Replace(text, rule.old, rule.newStr);
                }
            }
            return text;
        }
        public static bool ShowMatchFailedWarning(string text, string rule, string file)
        {
            if (Regex.IsMatch(text, rule) == false)
            {
                Debug.Log($"UnMatched {file} rule: {rule}");
                return true;
            }
            return false;
        }
        public static void ConvertForThread()
        {
            // 对齐通用模板多线程产物结构：
            //   minigame/framework.js            主线程 framework
            //   minigame/workers/framework.js    worker framework 副本
            //   minigame/workers/webgl.worker.js pthread worker 入口
            string workerDir = Path.Combine(config.ProjectConf.DST, miniGameDir, "workers");
            Directory.CreateDirectory(workerDir);

            string workerFrameworkPath = Path.Combine(workerDir, "framework.js");
            string workerIndexPath = Path.Combine(workerDir, wasmWorkerIndexFilename);

            // 1) worker framework 副本，复制主线程 framework.js ，再应用 WorkerThread 规则
            string mainFrameworkPath = Path.Combine(config.ProjectConf.DST, miniGameDir, "framework.js");
            if (!File.Exists(mainFrameworkPath))
            {
                UnityEngine.Debug.LogError("[Converter] ConvertForThread failed: main framework not found at " + mainFrameworkPath);
                return;
            }
            File.Copy(mainFrameworkPath, workerFrameworkPath, overwrite: true);
            string text = File.ReadAllText(workerFrameworkPath, Encoding.UTF8);
            text = ReplaceRules.WorkerThreadHeader + text;
            text = ReplaceByRegex(text, ReplaceRules.WorkerThreadRules(), "WorkerThreadReplaceRules");
            // 不追加 WorkerThreadFooter
            File.WriteAllText(workerFrameworkPath, text, new UTF8Encoding(false));
            UnityEngine.Debug.Log("[Converter] worker framework generated: " + workerFrameworkPath);

            // 2) worker 入口，基于团结引擎导出的 /webgl/Build/webgl.worker.js 应用 WorkerIndex 规则
            string sourceWorkerJs = Path.Combine(config.ProjectConf.DST, webglDir, "Build", wasmWorkerIndexFilename);
            if (!File.Exists(sourceWorkerJs))
            {
                UnityEngine.Debug.LogError("[Converter] ConvertForThread failed: pthread worker entry not found at " + sourceWorkerJs);
                return;
            }
            File.Copy(sourceWorkerJs, workerIndexPath, overwrite: true);
            text = File.ReadAllText(workerIndexPath, Encoding.UTF8);
            text = ReplaceByRegex(text, ReplaceRules.WorkerIndexRules(), "WorkerIndexReplaceRules");
            text += ReplaceRules.WorkerIndexFooter;
            File.WriteAllText(workerIndexPath, text, new UTF8Encoding(false));
            UnityEngine.Debug.Log("[Converter] worker entry generated: " + workerIndexPath);
        }

        /// <summary>
        /// Recursively copies all files and subdirectories from srcDir to destDir.
        /// Creates destDir if it does not exist. Overwrites existing files.
        /// When <paramref name="skipUnityMeta"/> is true (default), Unity-specific
        /// artifacts that are meaningless outside the AssetDatabase are skipped:
        ///   - "*.meta" sidecar files
        ///   - sub-directories literally named "Editor" are still copied; we only
        ///     filter on file/directory NAME patterns, not semantics
        /// </summary>
        private static void CopyDirectoryRecursive(string srcDir, string destDir)
        {
            CopyDirectoryRecursive(srcDir, destDir, null, null);
        }

        /// <summary>
        /// Recursively copies with optional exclude lists. Directory exclusion matches
        /// by directory NAME at any depth (e.g. ".git" excludes all .git anywhere in the tree).
        /// File exclusion matches by file name. Both are case-insensitive.
        /// Counts of skipped entries are logged once at the top-level call.
        /// </summary>
        private static void CopyDirectoryRecursive(
            string srcDir,
            string destDir,
            HashSet<string> excludedDirNames,
            HashSet<string> excludedFileNames)
        {
            int skippedDirs  = 0;
            int skippedFiles = 0;
            CopyDirectoryRecursiveImpl(srcDir, destDir, excludedDirNames, excludedFileNames,
                ref skippedDirs, ref skippedFiles);
            if (skippedDirs > 0 || skippedFiles > 0)
            {
                Debug.Log("[AHP] Copy skipped " + skippedDirs + " dirs + " + skippedFiles + " files"
                    + " (excludedDirs=[" + (excludedDirNames == null ? "" : string.Join(",", excludedDirNames)) + "]"
                    + ", excludedFiles=[" + (excludedFileNames == null ? "" : string.Join(",", excludedFileNames)) + "])");
            }
        }

        private static void CopyDirectoryRecursiveImpl(
            string srcDir,
            string destDir,
            HashSet<string> excludedDirNames,
            HashSet<string> excludedFileNames,
            ref int skippedDirs,
            ref int skippedFiles)
        {
            if (!Directory.Exists(destDir))
                Directory.CreateDirectory(destDir);

            foreach (string file in Directory.GetFiles(srcDir))
            {
                string fileName = Path.GetFileName(file);
                // Skip Unity ".meta" sidecar files: 它们仅在 Unity 工程 AssetDatabase 内有意义，
                // 复制到最终产物（小游戏/Android/iOS 工程）会污染目录结构。
                // 与文件头 CopyDirectoryRecursive 的文档注释保持一致。
                if (fileName.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    skippedFiles++;
                    continue;
                }
                if (excludedFileNames != null && excludedFileNames.Contains(fileName))
                {
                    skippedFiles++;
                    continue;
                }
                string destFile = Path.Combine(destDir, fileName);
                File.Copy(file, destFile, true);
            }

            foreach (string subDir in Directory.GetDirectories(srcDir))
            {
                string subDirName = Path.GetFileName(subDir);
                if (excludedDirNames != null && excludedDirNames.Contains(subDirName))
                {
                    skippedDirs++;
                    continue;
                }
                string destSubDir = Path.Combine(destDir, subDirName);
                CopyDirectoryRecursiveImpl(subDir, destSubDir, excludedDirNames, excludedFileNames,
                    ref skippedDirs, ref skippedFiles);
            }
        }
    }

}
