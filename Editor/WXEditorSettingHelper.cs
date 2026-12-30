using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using System.IO;
using static WeChatWASM.WXConvertCore;
using System;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Debug = UnityEngine.Debug;

namespace WeChatWASM
{

    [InitializeOnLoad]
    public class WXSettingsHelperInterface
    {
        public static WXSettingsHelper helper = new WXSettingsHelper();
    }

    public class WXSettingsHelper
    {
        public static string projectRootPath;

        public WXSettingsHelper()
        {
            Type weixinMiniGamePackageHelpersType = Type.GetType("UnityEditor.WeixinPackageHelpers,UnityEditor");
            if (weixinMiniGamePackageHelpersType != null)
            {
                EventInfo onSettingsGUIEvent = weixinMiniGamePackageHelpersType.GetEvent("OnPackageSettingsGUI");
                EventInfo onPackageFocusEvent = weixinMiniGamePackageHelpersType.GetEvent("OnPackageFocus");
                EventInfo onPackageLostFocusEvent = weixinMiniGamePackageHelpersType.GetEvent("OnPackageLostFocus");
                EventInfo onBuildButtonGUIEvent = weixinMiniGamePackageHelpersType.GetEvent("OnPackageBuildButtonGUI");

                if (onPackageFocusEvent != null)
                {
                    onPackageFocusEvent.AddEventHandler(null, new Action(OnFocus));
                }

                if (onPackageLostFocusEvent != null)
                {
                    onPackageLostFocusEvent.AddEventHandler(null, new Action(OnLostFocus));
                }
                if (onSettingsGUIEvent != null)
                {
                    onSettingsGUIEvent.AddEventHandler(null, new Action<EditorWindow>(OnSettingsGUI));
                }
                if (onBuildButtonGUIEvent != null)
                {
                    onBuildButtonGUIEvent.AddEventHandler(null, new Action<EditorWindow>(OnBuildButtonGUI));
                }

            }

            //loadData();
            // 不能在构造函数（反序列化期间）调用 WXConvertCore.IsInstantGameAutoStreaming()，
            // 其内部链路会读 PlayerSettings.autoStreaming，Unity 禁止在序列化期间访问该属性，
            // 会抛出 "get_autoStreaming is not allowed to be called during serialization" 异常。
            // 这个字段仅用于控制 Instant Game 折叠框的默认展开态，初始化为 false 不影响后续业务。
            foldInstantGame = false;

            projectRootPath = System.IO.Path.GetFullPath(Application.dataPath + "/../");

            // 首个 delayCall 在启动阶段（含窗口布局恢复）结束后才会派发，用于解除 OnFocus 的延后保护
            EditorApplication.delayCall += () =>
            {
                m_StartupCompleted = true;
            };
        }

        private static WXEditorScriptObject config;
        private static bool m_EnablePerfTool = false;
        private static bool m_StartupCompleted = false;
        private static bool m_LoadDataScheduled = false;

        public void OnFocus()
        {
            // 团结引擎恢复窗口布局（WindowLayout.LoadWindowLayout）期间，会通过
            // BuildPlayerWindow.OnFocus -> WeixinPackageHelpers.OnPackageFocus 同步回调到这里。
            // 若此时同步执行 loadData() -> UnityUtil.GetEditorConf() -> WxSDKEnvInit() -> AssetDatabase.Refresh()，
            // 会在布局反序列化中途重入资源刷新，导致布局加载失败（No windows found in layout，UUM-61195）。
            // 编辑器启动阶段先推迟到当前帧末执行；启动完成后的正常聚焦保持原有同步行为。
            if (!m_StartupCompleted)
            {
                if (m_LoadDataScheduled)
                {
                    return;
                }
                m_LoadDataScheduled = true;
                EditorApplication.delayCall += () =>
                {
                    m_LoadDataScheduled = false;
                    loadData();
                };
                return;
            }
            loadData();
        }

        public void OnLostFocus()
        {
            if (config == null)
            {
                return;
            }
            saveData();
        }

        public void OnDisable()
        {
            if (config != null)
            {
                EditorUtility.SetDirty(config);
            }
        }

        public Texture tex;
        public void OnSettingsGUI(EditorWindow window)
        {
            PluginUpdateManager.CheckUpdateOnce();
            scrollRoot = EditorGUILayout.BeginScrollView(scrollRoot);

            GUIStyle linkStyle = GetLinkStyle();

            foldBaseInfo = EditorGUILayout.Foldout(foldBaseInfo, "基本信息");
            if (foldBaseInfo)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                OnSettingBaseInfo();
                OnSettingChooseFolder();
                EditorGUILayout.EndVertical();
            }

            foldLoadingConfig = EditorGUILayout.Foldout(foldLoadingConfig, "启动Loading配置");
            if (foldLoadingConfig)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));

                GUILayout.BeginHorizontal();
                string targetBg = "bgImageSrc";
                EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
                tex = (Texture)EditorGUILayout.ObjectField("启动背景图/视频封面", tex, typeof(Texture2D), false);
                var currentBgSrc = AssetDatabase.GetAssetPath(tex);
                if (!string.IsNullOrEmpty(currentBgSrc) && currentBgSrc != this.formInputData[targetBg])
                {
                    this.formInputData[targetBg] = currentBgSrc;
                    this.saveData();
                }
                GUILayout.EndHorizontal();

                OnSettingLoadingConfig();

                EditorGUILayout.EndVertical();
            }

            foldSDKOptions = EditorGUILayout.Foldout(foldSDKOptions, "SDK功能选项");
            if (foldSDKOptions)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                OnSettingSDKOptions();
                EditorGUILayout.EndVertical();
            }

            foldDebugOptions = EditorGUILayout.Foldout(foldDebugOptions, "调试编译选项");
            if (foldDebugOptions)
            {
                OnSettingDebugOptions(true);
            }

            foldMultithread = EditorGUILayout.Foldout(foldMultithread, "多线程设置");
            if (foldMultithread)
            {
                OnSettingMultithreadOptions();
            }


#if UNITY_INSTANTGAME
            foldInstantGame = EditorGUILayout.Foldout(foldInstantGame, "Instant Game - AutoStreaming");
            if (foldInstantGame)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                this.formInput("bundlePathIdentifier", "Bundle Path Identifier");
                this.formInput("dataFileSubPrefix", "Data File Sub Prefix");

                EditorGUI.BeginDisabledGroup(true);
                this.formCheckbox("autoUploadFirstBundle", "构建后自动上传首包(?)", "仅在开启AutoStreaming生效", true);
                EditorGUI.EndDisabledGroup();

                GUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
                GUILayout.Label(new GUIContent("清理AS配置(?)", "如需关闭AutoStreaming选用默认发布方案则需要清理AS配置项目。"), GUILayout.Width(140));
                EditorGUI.BeginDisabledGroup(WXConvertCore.IsInstantGameAutoStreaming());
                if(GUILayout.Button(new GUIContent("恢复"),GUILayout.Width(60))){
                    string identifier = config.ProjectConf.bundlePathIdentifier;
                    // 兼容 Unity 2019.4（.NET Standard 2.0 无 string.Split(string) 重载），用 char 重载在 2021.3 下同样合法
                    string[] identifiers = identifier.Split(';');
                    string idStr = "";
                    foreach (string id in identifiers)
                    {
                        if (id != "AS" && id != "CUS/CustomAB")
                        {
                            idStr += id + ";";
                        }
                    }
                    config.ProjectConf.bundlePathIdentifier = idStr.Trim(';');
                    if (config.ProjectConf.dataFileSubPrefix == "CUS")
                    {
                        config.ProjectConf.dataFileSubPrefix = "";
                    }
                    this.loadData();
                }
                EditorGUI.EndDisabledGroup();
                GUILayout.EndHorizontal();

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(string.Empty);
                if (GUILayout.Button(new GUIContent("了解Instant Game AutoStreaming", ""), linkStyle))
                {
                    Application.OpenURL("https://github.com/wechat-miniprogram/minigame-unity-webgl-transform/blob/main/Design/InstantGameGuide.md");
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
#endif
            foldFontOptions = EditorGUILayout.Foldout(foldFontOptions, "字体配置");
            if (foldFontOptions)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                OnSettingFontOptions();
                EditorGUILayout.EndVertical();
            }

            if (AHPFeatureGate.IsEnabled() || IsAHPExportEnabledGlobal())
            {
                foldAHPOptions = EditorGUILayout.Foldout(foldAHPOptions, "Android High Performance", true);
                if (foldAHPOptions)
                {
                    EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                    // legacy 面板：读写全局 config.ProjectConf
                    OnSettingAHPOptions(AHPSettingsProxy.ForGlobal());
                    EditorGUILayout.EndVertical();
                }
            }

            EditorGUILayout.EndScrollView();
        }

        public void OnSettingsGUI(SerializedObject serializedObject, SerializedProperty miniGameProperty)
        {
            loadData(serializedObject, miniGameProperty);

            scrollRoot = EditorGUILayout.BeginScrollView(scrollRoot);

            GUIStyle linkStyle = GetLinkStyle();

            foldBaseInfo = EditorGUILayout.Foldout(foldBaseInfo, "基本信息");
            if (foldBaseInfo)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                OnSettingBaseInfo();
                EditorGUILayout.EndVertical();
            }

            foldLoadingConfig = EditorGUILayout.Foldout(foldLoadingConfig, "启动Loading配置");
            if (foldLoadingConfig)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));

                // Call saveData(serializedObject, miniGameProperty) not saveData()
                GUILayout.BeginHorizontal();
                string targetBg = "bgImageSrc";
                EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
                tex = (Texture)EditorGUILayout.ObjectField("启动背景图/视频封面", tex, typeof(Texture2D), false);
                var currentBgSrc = AssetDatabase.GetAssetPath(tex);
                if (!string.IsNullOrEmpty(currentBgSrc) && currentBgSrc != formInputData[targetBg])
                {
                    formInputData[targetBg] = currentBgSrc;
                    saveData(serializedObject, miniGameProperty);
                }
                GUILayout.EndHorizontal();

                OnSettingLoadingConfig();

                EditorGUILayout.EndVertical();
            }

            foldSDKOptions = EditorGUILayout.Foldout(foldSDKOptions, "SDK功能选项");
            if (foldSDKOptions)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                OnSettingSDKOptions();
                EditorGUILayout.EndVertical();
            }

            foldDebugOptions = EditorGUILayout.Foldout(foldDebugOptions, "调试编译选项");
            if (foldDebugOptions)
            {
                OnSettingDebugOptions(false);
            }

            foldMultithread = EditorGUILayout.Foldout(foldMultithread, "多线程设置");
            if (foldMultithread)
            {
                OnSettingMultithreadOptions();
            }

            if (WXConvertCore.IsInstantGameAutoStreaming())
            {
                foldInstantGame = EditorGUILayout.Foldout(foldInstantGame, "Instant Game - AutoStreaming");
                if (foldInstantGame)
                {
                    EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                    formInput("bundlePathIdentifier", "Bundle Path Identifier");
                    formInput("dataFileSubPrefix", "Data File Sub Prefix");

                    EditorGUI.BeginDisabledGroup(true);
                    formCheckbox("autoUploadFirstBundle", "构建后自动上传首包(?)", "仅在开启AutoStreaming生效", true);
                    EditorGUI.EndDisabledGroup();

                    GUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
                    GUILayout.Label(new GUIContent("清理AS配置(?)", "如需关闭AutoStreaming选用默认发布方案则需要清理AS配置项目。"), GUILayout.Width(140));
                    EditorGUI.BeginDisabledGroup(WXConvertCore.IsInstantGameAutoStreaming());
                    // It is not same as OnSettingsGUI(EditorWindow)
                    if (GUILayout.Button(new GUIContent("恢复"), GUILayout.Width(60)))
                    {
                        var ProjectConf = miniGameProperty.FindPropertyRelative("ProjectConf");
                        string identifier = ProjectConf.FindPropertyRelative("bundlePathIdentifier").stringValue;
                        // 兼容 Unity 2019.4（.NET Standard 2.0 无 string.Split(string) 重载），用 char 重载在 2021.3 下同样合法
                        string[] identifiers = identifier.Split(';');
                        string idStr = "";
                        foreach (string id in identifiers)
                        {
                            if (id != "AS" && id != "CUS/CustomAB")
                            {
                                idStr += id + ";";
                            }
                        }
                        ProjectConf.FindPropertyRelative("bundlePathIdentifier").stringValue = idStr.Trim(';');

                        if (ProjectConf.FindPropertyRelative("dataFileSubPrefix").stringValue == "CUS")
                        {
                            ProjectConf.FindPropertyRelative("dataFileSubPrefix").stringValue = "";
                        }
                        loadData(serializedObject, miniGameProperty);
                    }
                    EditorGUI.EndDisabledGroup();
                    GUILayout.EndHorizontal();

                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(string.Empty);
                    if (GUILayout.Button(new GUIContent("了解Instant Game AutoStreaming", ""), linkStyle))
                    {
                        Application.OpenURL("https://github.com/wechat-miniprogram/minigame-unity-webgl-transform/blob/main/Design/InstantGameGuide.md");
                    }
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                }
            }

            foldFontOptions = EditorGUILayout.Foldout(foldFontOptions, "字体配置");
            if (foldFontOptions)
            {
                EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                OnSettingFontOptions();
                EditorGUILayout.EndVertical();
            }

            if (AHPFeatureGate.IsEnabled() || IsAHPExportEnabledProfile(serializedObject, miniGameProperty))
            {
                foldAHPOptions = EditorGUILayout.Foldout(foldAHPOptions, "Android High Performance", true);
                if (foldAHPOptions)
                {
                    EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));
                    // BuildProfile 面板：读写当前 profile 自己的 ProjectConf
                    OnSettingAHPOptions(AHPSettingsProxy.ForProfile(serializedObject, miniGameProperty));
                    EditorGUILayout.EndVertical();
                }
            }

            EditorGUILayout.EndScrollView();
            saveData(serializedObject, miniGameProperty);
        }

        private GUIStyle GetLinkStyle()
        {
            GUIStyle linkStyle = new GUIStyle(GUI.skin.label);
            linkStyle.normal.textColor = Color.yellow;
            linkStyle.hover.textColor = Color.yellow;
            linkStyle.stretchWidth = false;
            linkStyle.alignment = TextAnchor.UpperLeft;
            linkStyle.wordWrap = true;
            return linkStyle;
        }

        private void OnSettingBaseInfo()
        {
            this.formInput("appid", "游戏AppID");
            this.formInput("cdn", "游戏资源CDN");
            this.formInput("projectName", "小游戏项目名");
            this.formIntPopup("orientation", "游戏方向", new[] { "Portrait", "Landscape", "LandscapeLeft", "LandscapeRight" }, new[] { 0, 1, 2, 3 });
            this.formInput("memorySize", "UnityHeap预留内存(?)", "单位MB，预分配内存值，超休闲游戏256/中轻度496/重度游戏768，需预估游戏最大UnityHeap值以防止内存自动扩容带来的峰值尖刺。预估方法请查看GIT文档《优化Unity WebGL的内存》");
        }

        private void OnSettingChooseFolder()
        {
            GUILayout.BeginHorizontal();
            string targetDst = "dst";
            if (!formInputData.ContainsKey(targetDst))
            {
                formInputData[targetDst] = "";
            }
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.Label(new GUIContent("导出路径(?)", "支持输入相对于项目根目录的相对路径，如：wxbuild"), GUILayout.Width(140));
            formInputData[targetDst] = GUILayout.TextField(formInputData[targetDst], GUILayout.MaxWidth(EditorGUIUtility.currentViewWidth - 270));
            if (GUILayout.Button(new GUIContent("打开"), GUILayout.Width(40)))
            {
                if (!formInputData[targetDst].Trim().Equals(string.Empty))
                {
                    EditorUtility.RevealInFinder(GetAbsolutePath(formInputData[targetDst]));
                }
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button(new GUIContent("选择"), GUILayout.Width(40)))
            {
                var dstPath = EditorUtility.SaveFolderPanel("选择你的游戏导出目录", string.Empty, string.Empty);
                if (dstPath != string.Empty)
                {
                    formInputData[targetDst] = dstPath;
                    this.saveData();
                }
                GUIUtility.ExitGUI();
            }
            GUILayout.EndHorizontal();
        }

        private void OnSettingLoadingConfig()
        {
            this.formInput("videoUrl", "加载阶段视频URL");
            this.formIntPopup("assetLoadType", "首包资源加载方式", new[] { "CDN", "小游戏包内" }, new[] { 0, 1 });
            this.formCheckbox("compressDataPackage", "压缩首包资源(?)", "将首包资源Brotli压缩, 降低资源大小. 注意: 首次启动耗时可能会增加200ms, 仅推荐使用小游戏分包加载时节省包体大小使用");
            this.formInput("bundleExcludeExtensions", "不自动缓存文件类型(?)", "(使用;分割)当请求url包含资源'cdn+StreamingAssets'时会自动缓存，但StreamingAssets目录下不是所有文件都需缓存，此选项配置不需要自动缓存的文件拓展名。默认值json");
            this.formInput("bundleHashLength", "Bundle名称Hash长度(?)", "自定义Bundle文件名中hash部分长度，默认值32，用于缓存控制。");
            this.formInput("preloadFiles", "预下载文件列表(?)", "使用;间隔，支持模糊匹配");
        }

        private void OnSettingSDKOptions()
        {
            formCheckbox("useFriendRelation", "使用好友关系链");
            formCheckbox("useMiniGameChat", "使用社交组件");
            formCheckbox("preloadWXFont", "预加载微信字体(?)", "在game.js执行开始时预载微信系统字体，运行期间可使用WX.GetWXFont获取微信字体");
            formCheckbox("disableMultiTouch", "禁止多点触控");
        }

        private void OnSettingDebugOptions(bool showDevBuild)
        {
            EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));

            if (showDevBuild)
            {
                this.formCheckbox("developBuild", "Development Build", "", false, null, OnDevelopmentBuildToggleChanged);
            }
            this.formCheckbox("autoProfile", "Auto connect Profiler");
            this.formCheckbox("scriptOnly", "Scripts Only Build");
            this.formCheckbox("il2CppOptimizeSize", "Il2Cpp Optimize Size(?)", "对应于Il2CppCodeGeneration选项，勾选时使用OptimizeSize(默认推荐)，生成代码小15%左右，取消勾选则使用OptimizeSpeed。游戏中大量泛型集合的高频访问建议OptimizeSpeed，在使用HybridCLR等第三方组件时只能用OptimizeSpeed。(Dotnet Runtime模式下该选项无效)", !UseIL2CPP);
            this.formCheckbox("profilingFuncs", "Profiling Funcs");
            this.formCheckbox("profilingMemory", "Profiling Memory");
            this.formCheckbox("webgl2", "WebGL2.0");
            this.formCheckbox("iOSPerformancePlus", "iOSPerformancePlus(?)", "是否使用iOS高性能+渲染方案，有助于提升渲染兼容性、降低WebContent进程内存");
            this.formCheckbox("EmscriptenGLX", "EmscriptenGLX(?)", "是否使用EmscriptenGLX渲染方案");
            this.formCheckbox("iOSMetal", "iOSMetal(?)", "使用iOSMetal渲染，需开启iOS高性能+模式，降低功耗、提升性能，仅支持团结引擎，不支持Unity，有引擎源码可自行适配");
            this.formCheckbox("deleteStreamingAssets", "Clear Streaming Assets");
            this.formCheckbox("cleanBuild", "Clean WebGL Build");
            // this.formCheckbox("cleanCloudDev", "Clean Cloud Dev");
            this.formCheckbox("fbslim", "首包资源优化(?)", "导出时自动清理UnityEditor默认打包但游戏项目从未使用的资源，瘦身首包资源体积。（团结引擎已无需开启该能力）", UnityUtil.GetEngineVersion() > 0, (res) =>
            {
                var fbWin = EditorWindow.GetWindow(typeof(WXFbSettingWindow), false, "首包资源优化配置面板", true);
                fbWin.minSize = new Vector2(680, 350);
                fbWin.Show();
            });
            this.formCheckbox("autoAdaptScreen", "自适应屏幕尺寸(?)", "移动端旋转屏幕和PC端拉伸窗口时，自动调整画布尺寸");
            this.formCheckbox("needCheckUpdate", "启动时检查更新(?)", "小游戏启动时自动调用 wx.getUpdateManager() 检查版本更新，有新版本时弹框提示重启应用");
            this.formCheckbox("showMonitorSuggestModal", "显示优化建议弹窗");
            this.formCheckbox("enableProfileStats", "显示性能面板");
            this.formCheckbox("enableGameDataReporter", "集成Perfstream", "开启此选项后，引入小游戏调试插件，可以在Perfstream App内进行小游戏连接");
            this.formCheckbox("enableRenderAnalysis", "显示渲染日志(dev only)");
            this.formCheckbox("brotliMT", "brotli多线程压缩(?)", "开启多线程压缩可以提高出包速度，但会降低压缩率。如若不使用wasm代码分包请勿用多线程出包上线");
#if UNITY_6000_0_OR_NEWER
            this.formCheckbox("enableWasm2023", "WebAssembly 2023(?)", "WebAssembly 2023包括对WebAssembly.Table和BigInt的支持。（Android (Android 10 or later recommended), iOS (iOS 15 or later recommended)）");
#endif

            if (m_EnablePerfTool)
            {
                this.formCheckbox("enablePerfAnalysis", "集成性能分析工具", "将性能分析工具集成入Development Build包中", false, null, OnPerfAnalysisFeatureToggleChanged);
            }

            EditorGUILayout.EndVertical();
        }

        /// <summary>
        /// 多线程设置分组：音频 Worker + 网络 Worker（TCP/UDP/WebSocket）
        /// 配套 SAB 池上限 + 环形缓冲容量的高级设置
        /// </summary>
        private void OnSettingMultithreadOptions()
        {
            EditorGUILayout.BeginVertical("frameBox", GUILayout.ExpandWidth(true));

            this.formCheckbox("enableAudioWorker", "启用音频多线程(?)", "将 InnerAudioContext 迁移到独立 audio-worker，用户 C# 代码无需修改。开启后运行期自动判断当前环境是否支持标准 Worker，不支持则自动回退主线程实现。");

            this.formCheckbox("enableNetworkWorker", "启用网络多线程(?)", "父开关。开启后方可勾选下方 TCP / UDP / WebSocket 子项。开启后运行期自动判断当前环境是否支持标准 Worker，不支持则自动回退主线程实现。");

            // 父子联动：父开关关闭时子项禁用
            bool netEnabled = this.getDataCheckbox("enableNetworkWorker");
            EditorGUI.BeginDisabledGroup(!netEnabled);
            // 子项左侧额外缩进，和主开关区分
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(20));
            EditorGUILayout.BeginVertical();
            this.formCheckbox("enableTCPWorker", "TCP 多线程(?)", "将 wx.createTCPSocket 迁移到 net-worker");
            this.formCheckbox("enableUDPWorker", "UDP 多线程(?)", "将 wx.createUDPSocket 迁移到 net-worker");
            // WebSocket worker 尚未实现，先固定为不可选中状态
            this.formCheckbox("enableWebSocketWorker", "WebSocket 多线程(?)", "WebSocket 多线程尚未实现，暂不可选", true);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
            EditorGUI.EndDisabledGroup();

            // 父开关为准：父开关关闭时子项的勾选值会被保留（便于重新开启时恢复），
            // 但导出时一律按未开启处理，这里给出明确提示避免误解
            if (!netEnabled && (this.getDataCheckbox("enableTCPWorker") || this.getDataCheckbox("enableUDPWorker")))
            {
                EditorGUILayout.HelpBox("「启用网络多线程」已关闭：TCP / UDP 的勾选不会生效，导出时按未开启处理（不会启动 net-worker）。", MessageType.Warning);
            }

            EditorGUILayout.Space();
            foldMultithreadAdvanced = EditorGUILayout.Foldout(foldMultithreadAdvanced, "高级设置（SAB 池容量，默认即可）");
            if (foldMultithreadAdvanced)
            {
                EditorGUILayout.HelpBox("SAB 池：每种协议各一个独立池，用于缓存空闲 SharedArrayBuffer 以减少频繁分配开销。\n池上限 = 保留多少个空闲 SAB，超过上限的连接关闭时直接丢弃 SAB 让 GC 回收。\nSend/Recv Ring = 每条连接独享的环形缓冲容量。payload 突发超容量时不会阻塞业务层：该条记录会被丢弃并打印告警；TCP 因丢中间分片会破坏字节流完整性，会额外触发一次 onError 回调通知业务层（UDP 仅告警）。如需更高吞吐请调大 Ring 容量。", MessageType.Info);

                EditorGUILayout.LabelField("TCP", EditorStyles.boldLabel);
                this.formInput("tcpSabMaxIdle", "SAB 池上限(?)", "池内可保留的空闲 SAB 对数，默认 3");
                this.formInput("tcpSendRingKB", "Send Ring (KB)(?)", "每条连接 send 环形缓冲容量，默认 1024");
                this.formInput("tcpRecvRingKB", "Recv Ring (KB)(?)", "每条连接 recv 环形缓冲容量，默认 1024");

                EditorGUILayout.LabelField("UDP", EditorStyles.boldLabel);
                this.formInput("udpSabMaxIdle", "SAB 池上限(?)", "池内可保留的空闲 SAB 对数，默认 3");
                this.formInput("udpSendRingKB", "Send Ring (KB)(?)", "每条连接 send 环形缓冲容量，默认 256");
                this.formInput("udpRecvRingKB", "Recv Ring (KB)(?)", "每条连接 recv 环形缓冲容量，默认 256");

                EditorGUILayout.LabelField("WebSocket", EditorStyles.boldLabel);
                this.formInput("wsSabMaxIdle", "SAB 池上限(?)", "池内可保留的空闲 SAB 对数，默认 3");
                this.formInput("wsSendRingKB", "Send Ring (KB)(?)", "每条连接 send 环形缓冲容量，默认 512");
                this.formInput("wsRecvRingKB", "Recv Ring (KB)(?)", "每条连接 recv 环形缓冲容量，默认 512");

                if (GUILayout.Button("重置为默认值", GUILayout.Width(120)))
                {
                    this.setData("tcpSabMaxIdle", "3");
                    this.setData("tcpSendRingKB", "1024");
                    this.setData("tcpRecvRingKB", "1024");
                    this.setData("udpSabMaxIdle", "3");
                    this.setData("udpSendRingKB", "256");
                    this.setData("udpRecvRingKB", "256");
                    this.setData("wsSabMaxIdle", "3");
                    this.setData("wsSendRingKB", "512");
                    this.setData("wsRecvRingKB", "512");
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void OnSettingFontOptions()
        {
            formCheckbox("CJK_Unified_Ideographs", "基本汉字(?)", "Unicode [0x4e00, 0x9fff]");
            formCheckbox("C0_Controls_and_Basic_Latin", "基本拉丁语（英文大小写、数字、英文标点）(?)", "Unicode [0x0, 0x7f]");
            formCheckbox("CJK_Symbols_and_Punctuation", "中文标点符号(?)", "Unicode [0x3000, 0x303f]");
            formCheckbox("General_Punctuation", "通用标点符号(?)", "Unicode [0x2000, 0x206f]");
            formCheckbox("Enclosed_CJK_Letters_and_Months", "CJK字母及月份(?)", "Unicode [0x3200, 0x32ff]");
            formCheckbox("Vertical_Forms", "中文竖排标点(?)", "Unicode [0xfe10, 0xfe1f]");
            formCheckbox("CJK_Compatibility_Forms", "CJK兼容符号(?)", "Unicode [0xfe30, 0xfe4f]");
            formCheckbox("Miscellaneous_Symbols", "杂项符号(?)", "Unicode [0x2600, 0x26ff]");
            formCheckbox("CJK_Compatibility", "CJK特殊符号(?)", "Unicode [0x3300, 0x33ff]");
            formCheckbox("Halfwidth_and_Fullwidth_Forms", "全角ASCII、全角中英文标点、半宽片假名、半宽平假名、半宽韩文字母(?)", "Unicode [0xff00, 0xffef]");
            formCheckbox("Dingbats", "装饰符号(?)", "Unicode [0x2700, 0x27bf]");
            formCheckbox("Letterlike_Symbols", "字母式符号(?)", "Unicode [0x2100, 0x214f]");
            formCheckbox("Enclosed_Alphanumerics", "带圈或括号的字母数字(?)", "Unicode [0x2460, 0x24ff]");
            formCheckbox("Number_Forms", "数字形式(?)", "Unicode [0x2150, 0x218f]");
            formCheckbox("Currency_Symbols", "货币符号(?)", "Unicode [0x20a0, 0x20cf]");
            formCheckbox("Arrows", "箭头(?)", "Unicode [0x2190, 0x21ff]");
            formCheckbox("Geometric_Shapes", "几何图形(?)", "Unicode [0x25a0, 0x25ff]");
            formCheckbox("Mathematical_Operators", "数学运算符号(?)", "Unicode [0x2200, 0x22ff]");
            formInput("CustomUnicode", "自定义Unicode(?)", "将填入的所有字符强制加入字体预加载列表");
        }


        public void OnBuildButtonGUI(EditorWindow window)
        {
            GUIStyle linkStyle = new GUIStyle(GUI.skin.label);
            linkStyle.normal.textColor = Color.yellow;
            linkStyle.hover.textColor = Color.yellow;
            linkStyle.stretchWidth = false;
            linkStyle.alignment = TextAnchor.UpperLeft;
            linkStyle.wordWrap = true;
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("更多配置项"), GUILayout.Width(100), GUILayout.Height(25)))
            {
                var minigameConfig = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/WX-WASM-SDK-V3/Editor/MiniGameConfig.asset");
                Selection.activeObject = minigameConfig;
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button(new GUIContent("WebGL转小游戏(不常用)"), GUILayout.Width(150), GUILayout.Height(25)))
            {
                this.saveData();
#if TUANJIE_1_9_OR_NEWER
                WXConvertCore.RefreshEnableRenderThread();
#endif
                if (WXConvertCore.DoExport(false) == WXConvertCore.WXExportError.SUCCEED)
                {
                    window.ShowNotification(new GUIContent("转换完成"));
                }

                GUIUtility.ExitGUI();
            }
            EditorGUILayout.LabelField(string.Empty, GUILayout.MinWidth(10));
            if (GUILayout.Button(new GUIContent("生成并转换"), GUILayout.Width(100), GUILayout.Height(25)))
            {
                this.saveData();
#if TUANJIE_1_9_OR_NEWER
                WXConvertCore.RefreshEnableRenderThread();
#endif
                if (WXConvertCore.DoExport() == WXConvertCore.WXExportError.SUCCEED)
                {
                    if (!WXConvertCore.IsInstantGameAutoStreaming())
                        window.ShowNotification(new GUIContent("转换完成"));
                    else
                    {
#if (UNITY_WEBGL || WEIXINMINIGAME) && UNITY_INSTANTGAME
                        // 上传首包资源
                        if (!string.IsNullOrEmpty(WXConvertCore.FirstBundlePath) && File.Exists(WXConvertCore.FirstBundlePath))
                        {
                            if (Unity.InstantGame.IGBuildPipeline.UploadWeChatDataFile(WXConvertCore.FirstBundlePath))
                            {
                                Debug.Log("转换完成并成功上传首包资源");
                                window.ShowNotification(new GUIContent("转换完成并成功上传"));
                            }
                            else
                            {
                                Debug.LogError("首包资源上传失败，请检查网络以及Auto Streaming配置是否正确。");
                                window.ShowNotification(new GUIContent("上传失败"));
                            }
                        }
                        else
                        {
                            Debug.LogError("转换失败");
                            window.ShowNotification(new GUIContent("转换失败"));
                        }
#else
                        window.ShowNotification(new GUIContent("转换完成"));
#endif
                    }
                }
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty);
            if (GUILayout.Button(new GUIContent("了解如何实现自定义构建", ""), linkStyle))
            {
                Application.OpenURL("https://wechat-miniprogram.github.io/minigame-unity-webgl-transform/Design/DevelopmentQAList.html#_13-%E5%A6%82%E4%BD%95%E8%87%AA%E5%AE%9A%E4%B9%89%E6%8E%A5%E5%85%A5%E6%9E%84%E5%BB%BA%E6%B5%81%E7%A8%8B");
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.EndHorizontal();
        }

        private Vector2 scrollRoot;
        private bool foldBaseInfo = true;
        private bool foldLoadingConfig = true;
        private bool foldSDKOptions = true;
        private bool foldDebugOptions = true;
        private bool foldMultithread = false;
        private bool foldMultithreadAdvanced = false;
        private bool foldInstantGame = false;
        private bool foldFontOptions = false;

        // AHP 区域状态
        private bool foldAHPOptions = true;

        // AHP 部署区
        private bool ahpShowDeployOptions = false;
        private List<string> ahpDeviceIds = null;
        private int ahpSelectedIndex = 0;
        private string ahpSelectedDeviceId = "";
        private string ahpLocalWxapkgPath = "";

        // AHP 初始化
        private bool ahpInitialized = false;
        private string ahpJavaPath = "";
        private string ahpJavaVersion = "";
        private string ahpLastJdkRootPath = "";
        private string ahpLastEnvSnapshot = "";

        // AHP Android SDK env validation status
        private bool ahpSdkValid = false;
        private bool ahpGradleValid = false;
        private bool ahpBuildToolsFound = false;
        private string ahpBuildToolsVersion = "";
        private bool ahpPlatformsFound = false;
        private string ahpPlatformsVersion = "";

        // Resolved paths/sources (may differ from displayed custom/ExternalTools path).
        // JDK/SDK 走 4-tier fallback；Gradle 走 custom > Unity 内置 gradle > AHP SDK offline dist。
        private string ahpResolvedJdkPath   = "";
        private string ahpResolvedSdkPath   = "";
        private string ahpResolvedGradleSource = "";

        // Unity Android 环境基线（用于 custom 默认值与“是否有效覆盖”判断）
        private string ahpUnityJdkPath = "";
        private string ahpUnitySdkPath = "";
        private string ahpUnityGradlePath = "";

        // custom 是否为“有效覆盖”（需存在且与 Unity 基线不同）
        private bool ahpCustomJdkEffective = false;
        private bool ahpCustomSdkEffective = false;
        private bool ahpCustomGradleEffective = false;
        private string ahpCustomGradleSkipReason = "";

        private Dictionary<string, string> formInputData = new Dictionary<string, string>();
        private Dictionary<string, int> formIntPopupData = new Dictionary<string, int>();
        private Dictionary<string, bool> formCheckboxData = new Dictionary<string, bool>();

        private string SDKFilePath;

        private void addBundlePathIdentifier(string value)
        {
            string identifier = config.ProjectConf.bundlePathIdentifier;
            if (identifier[identifier.Length - 1] != ';')
            {
                identifier += ";";
            }
            identifier += value;
            config.ProjectConf.bundlePathIdentifier = identifier;
        }
        private void loadData()
        {
            // SDKFilePath = Path.Combine(Application.dataPath, "WX-WASM-SDK-V3", "Runtime", "wechat-default", "unity-sdk", "index.js");
            SDKFilePath = Path.Combine(UnityUtil.GetWxSDKRootPath(), "Runtime", "wechat-default", "wx-game-kit", "wx-wasm-sdk", "index.js");
            config = UnityUtil.GetEditorConf();

            // Instant Game
            if (WXConvertCore.IsInstantGameAutoStreaming())
            {
                config.ProjectConf.CDN = WXConvertCore.GetInstantGameAutoStreamingCDN();
                string identifier = config.ProjectConf.bundlePathIdentifier;
                string[] identifiers = identifier.Split(';');
                bool AS = false;
                bool CUS = false;
                foreach (string id in identifiers)
                {
                    if (id == "AS")
                    {
                        AS = true;
                    }
                    if (id == "CUS/CustomAB")
                    {
                        CUS = true;
                    }
                }
                if (!AS)
                {
                    this.addBundlePathIdentifier("AS");
                }
                if (!CUS)
                {
                    this.addBundlePathIdentifier("CUS/CustomAB");
                }
                if (config.ProjectConf.dataFileSubPrefix != "CUS")
                {
                    config.ProjectConf.dataFileSubPrefix = "CUS";
                }
            }

            this.setData("autoUploadFirstBundle", true);
            loadProjectConfData(config.ProjectConf);
            loadSDKOptionsData(config.SDKOptions);
            loadCompileOptionsData(config.CompileOptions);
            loadFontOptionsData(config.FontOptions);
        }

        private void loadData(SerializedObject serializedObject, SerializedProperty miniGameProperty)
        {
            serializedObject.UpdateIfRequiredOrScript();
            var ProjectConf = miniGameProperty.FindPropertyRelative("ProjectConf");

            // Instant Game: BP 面板 UI 未暴露 m_AutomaticFillInstantGame 勾选框，用户无法手动控制该字段。
            // 为保证 AutoStreaming 启用后 CDN 一定能自动同步，这里不再依赖 m_AutomaticFillInstantGame.boolValue：
            //   1) IsInstantGameAutoStreaming()=true（意味着 Instant Game Package 已启用且 CDN 可取）时无条件兜底填 CDN；
            //   2) 同步把 m_AutomaticFillInstantGame 强置为 true 并写入勾选框缓存，避免 saveData 把 false 回写导致下一帧守卫失败；
            //   3) 老 BP 面板遗留的 m_AutomaticFillInstantGame=false 磁盘值被覆盖为 true，彻底解决导入旧 .asset 时 CDN 为空的问题。
            if (WXConvertCore.IsInstantGameAutoStreaming())
            {
                var automaticfillinstantgame = miniGameProperty.FindPropertyRelative("m_AutomaticFillInstantGame");
                automaticfillinstantgame.boolValue = true;

                ProjectConf.FindPropertyRelative("CDN").stringValue = WXConvertCore.GetInstantGameAutoStreamingCDN();
                if (!ProjectConf.FindPropertyRelative("bundlePathIdentifier").stringValue.Contains("AS;"))
                {
                    ProjectConf.FindPropertyRelative("bundlePathIdentifier").stringValue += "AS;";
                }
                if (!ProjectConf.FindPropertyRelative("bundlePathIdentifier").stringValue.Contains("CUS/CustomAB;"))
                {
                    ProjectConf.FindPropertyRelative("bundlePathIdentifier").stringValue += "CUS/CustomAB;";
                }
                ProjectConf.FindPropertyRelative("dataFileSubPrefix").stringValue = "CUS";
            }

            // 同步 m_AutomaticFillInstantGame 到勾选框缓存
            this.setData("m_AutomaticFillInstantGame", miniGameProperty.FindPropertyRelative("m_AutomaticFillInstantGame").boolValue);

            var _ProjectConf = new WXProjectConf();
            deserializeProjectConf(_ProjectConf, ProjectConf);
            loadProjectConfData(_ProjectConf);

            var SDKOptions = miniGameProperty.FindPropertyRelative("SDKOptions");
            var _SDKOptions = new SDKOptions();
            deserializeSDKOptions(_SDKOptions, SDKOptions);
            loadSDKOptionsData(_SDKOptions);

            var CompileOptions = miniGameProperty.FindPropertyRelative("CompileOptions");
            var _CompileOptions = new CompileOptions();
            deserializeCompileOptions(_CompileOptions, CompileOptions);
            loadCompileOptionsData(_CompileOptions);

            var FontOptions = miniGameProperty.FindPropertyRelative("FontOptions");
            var _FontOptions = new FontOptions();
            deserializeFontOptions(_FontOptions, FontOptions);
            loadFontOptionsData(_FontOptions);
        }

        private void loadProjectConfData(WXProjectConf ProjectConf)
        {
            this.setData("projectName", ProjectConf.projectName);
            this.setData("appid", ProjectConf.Appid);
            this.setData("cdn", ProjectConf.CDN);
            this.setData("assetLoadType", ProjectConf.assetLoadType);
            this.setData("compressDataPackage", ProjectConf.compressDataPackage);
            this.setData("videoUrl", ProjectConf.VideoUrl);
            this.setData("orientation", (int)ProjectConf.Orientation);
            this.setData("dst", ProjectConf.relativeDST);
            this.setData("bundleHashLength", ProjectConf.bundleHashLength.ToString());
            this.setData("bundlePathIdentifier", ProjectConf.bundlePathIdentifier);
            this.setData("bundleExcludeExtensions", ProjectConf.bundleExcludeExtensions);
            this.setData("preloadFiles", ProjectConf.preloadFiles);
            this.setData("bgImageSrc", ProjectConf.bgImageSrc);

            tex = AssetDatabase.LoadAssetAtPath<Texture>(ProjectConf.bgImageSrc);
            this.setData("memorySize", ProjectConf.MemorySize.ToString());
            this.setData("hideAfterCallMain", ProjectConf.HideAfterCallMain);

            this.setData("dataFileSubPrefix", ProjectConf.dataFileSubPrefix);
            this.setData("maxStorage", ProjectConf.maxStorage.ToString());
            this.setData("defaultReleaseSize", ProjectConf.defaultReleaseSize.ToString());
            this.setData("texturesHashLength", ProjectConf.texturesHashLength.ToString());
            this.setData("texturesPath", ProjectConf.texturesPath);
            this.setData("needCacheTextures", ProjectConf.needCacheTextures);
            this.setData("loadingBarWidth", ProjectConf.loadingBarWidth.ToString());
            this.setData("needCheckUpdate", ProjectConf.needCheckUpdate);
            this.setData("disableHighPerformanceFallback", ProjectConf.disableHighPerformanceFallback);
        }

        private void loadSDKOptionsData(SDKOptions SDKOptions)
        {
            this.setData("useFriendRelation", SDKOptions.UseFriendRelation);
            this.setData("useMiniGameChat", SDKOptions.UseMiniGameChat);
            this.setData("preloadWXFont", SDKOptions.PreloadWXFont);
            this.setData("disableMultiTouch", SDKOptions.disableMultiTouch);
        }

        private void loadCompileOptionsData(CompileOptions CompileOptions)
        {
            this.setData("developBuild", CompileOptions.DevelopBuild);
            this.setData("autoProfile", CompileOptions.AutoProfile);
            this.setData("scriptOnly", CompileOptions.ScriptOnly);
            this.setData("il2CppOptimizeSize", CompileOptions.Il2CppOptimizeSize);
            this.setData("profilingFuncs", CompileOptions.profilingFuncs);
            this.setData("profilingMemory", CompileOptions.ProfilingMemory);
            this.setData("deleteStreamingAssets", CompileOptions.DeleteStreamingAssets);
            this.setData("cleanBuild", CompileOptions.CleanBuild);
            this.setData("customNodePath", CompileOptions.CustomNodePath);
            this.setData("webgl2", CompileOptions.Webgl2);
            this.setData("iOSPerformancePlus", CompileOptions.enableIOSPerformancePlus);
            this.setData("iOSMetal", CompileOptions.enableiOSMetal);
            this.setData("EmscriptenGLX", CompileOptions.enableEmscriptenGLX);
            this.setData("fbslim", CompileOptions.fbslim);
#if !TUANJIE_1_9_OR_NEWER
            // #if TUANJIE_2022_3_OR_NEWER
            this.setData("enableRenderThread", CompileOptions.enableRenderThread);
            // #endif
#endif
            this.setData("autoAdaptScreen", CompileOptions.autoAdaptScreen);
            this.setData("showMonitorSuggestModal", CompileOptions.showMonitorSuggestModal);
            this.setData("enableProfileStats", CompileOptions.enableProfileStats);
            this.setData("enableGameDataReporter", CompileOptions.enableGameDataReporter);
            this.setData("enableRenderAnalysis", CompileOptions.enableRenderAnalysis);
            this.setData("brotliMT", CompileOptions.brotliMT);
#if UNITY_6000_0_OR_NEWER
            this.setData("enableWasm2023", CompileOptions.enableWasm2023);
#endif      
            this.setData("enablePerfAnalysis", CompileOptions.enablePerfAnalysis);

            // ===== 多线程设置 =====
            this.setData("enableAudioWorker", CompileOptions.enableAudioWorker);
            this.setData("enableNetworkWorker", CompileOptions.enableNetworkWorker);
            this.setData("enableTCPWorker", CompileOptions.enableTCPWorker);
            this.setData("enableUDPWorker", CompileOptions.enableUDPWorker);
            // WebSocket worker 尚未实现，UI 固定不可选且强制为 false（防止历史配置残留）
            this.setData("enableWebSocketWorker", false);
            this.setData("tcpSabMaxIdle", CompileOptions.tcpSabMaxIdle.ToString());
            this.setData("tcpSendRingKB", CompileOptions.tcpSendRingKB.ToString());
            this.setData("tcpRecvRingKB", CompileOptions.tcpRecvRingKB.ToString());
            this.setData("udpSabMaxIdle", CompileOptions.udpSabMaxIdle.ToString());
            this.setData("udpSendRingKB", CompileOptions.udpSendRingKB.ToString());
            this.setData("udpRecvRingKB", CompileOptions.udpRecvRingKB.ToString());
            this.setData("wsSabMaxIdle", CompileOptions.wsSabMaxIdle.ToString());
            this.setData("wsSendRingKB", CompileOptions.wsSendRingKB.ToString());
            this.setData("wsRecvRingKB", CompileOptions.wsRecvRingKB.ToString());
        }

        private void loadFontOptionsData(FontOptions FontOptions)
        {
            this.setData("CJK_Unified_Ideographs", FontOptions.CJK_Unified_Ideographs);
            this.setData("C0_Controls_and_Basic_Latin", FontOptions.C0_Controls_and_Basic_Latin);
            this.setData("CJK_Symbols_and_Punctuation", FontOptions.CJK_Symbols_and_Punctuation);
            this.setData("General_Punctuation", FontOptions.General_Punctuation);
            this.setData("Enclosed_CJK_Letters_and_Months", FontOptions.Enclosed_CJK_Letters_and_Months);
            this.setData("Vertical_Forms", FontOptions.Vertical_Forms);
            this.setData("CJK_Compatibility_Forms", FontOptions.CJK_Compatibility_Forms);
            this.setData("Miscellaneous_Symbols", FontOptions.Miscellaneous_Symbols);
            this.setData("CJK_Compatibility", FontOptions.CJK_Compatibility);
            this.setData("Halfwidth_and_Fullwidth_Forms", FontOptions.Halfwidth_and_Fullwidth_Forms);
            this.setData("Dingbats", FontOptions.Dingbats);
            this.setData("Letterlike_Symbols", FontOptions.Letterlike_Symbols);
            this.setData("Enclosed_Alphanumerics", FontOptions.Enclosed_Alphanumerics);
            this.setData("Number_Forms", FontOptions.Number_Forms);
            this.setData("Currency_Symbols", FontOptions.Currency_Symbols);
            this.setData("Arrows", FontOptions.Arrows);
            this.setData("Geometric_Shapes", FontOptions.Geometric_Shapes);
            this.setData("Mathematical_Operators", FontOptions.Mathematical_Operators);
            this.setData("CustomUnicode", FontOptions.CustomUnicode);
        }

        private void saveData()
        {
            saveProjectConfData(config.ProjectConf);
            saveSDKOptionsData(config.SDKOptions);
            saveCompileOptionsData(config.CompileOptions);
            saveFontOptionsData(config.FontOptions);

            ApplyPerfAnalysisSetting();
        }

        private void saveData(SerializedObject serializedObject, SerializedProperty miniGameProperty)
        {
            serializedObject.UpdateIfRequiredOrScript();

            var ProjectConf = miniGameProperty.FindPropertyRelative("ProjectConf");
            var _ProjectConf = new WXProjectConf();
            saveProjectConfData(_ProjectConf);
            serializeProjectConf(_ProjectConf, ProjectConf);

            var CompileOptions = miniGameProperty.FindPropertyRelative("CompileOptions");
            var _CompileOptions = new CompileOptions();
            saveCompileOptionsData(_CompileOptions);
            serializeCompileOptions(_CompileOptions, CompileOptions);

            var SDKOptions = miniGameProperty.FindPropertyRelative("SDKOptions");
            var _SDKOptions = new SDKOptions();
            saveSDKOptionsData(_SDKOptions);
            serializeSDKOptions(_SDKOptions, SDKOptions);

            var FontOptions = miniGameProperty.FindPropertyRelative("FontOptions");
            var _FontOptions = new FontOptions();
            saveFontOptionsData(_FontOptions);
            serializeFontOptions(_FontOptions, FontOptions);

            miniGameProperty.FindPropertyRelative("m_AutomaticFillInstantGame").boolValue = getDataCheckbox("m_AutomaticFillInstantGame");

            serializedObject.ApplyModifiedProperties();
        }

        private void saveProjectConfData(WXProjectConf ProjectConf)
        {
            ProjectConf.projectName = this.getDataInput("projectName");
            ProjectConf.Appid = this.getDataInput("appid");
            ProjectConf.CDN = this.getDataInput("cdn");
            ProjectConf.assetLoadType = this.getDataPop("assetLoadType");
            ProjectConf.compressDataPackage = this.getDataCheckbox("compressDataPackage");
            ProjectConf.VideoUrl = this.getDataInput("videoUrl");
            ProjectConf.Orientation = (WXScreenOritation)this.getDataPop("orientation");
            ProjectConf.relativeDST = this.getDataInput("dst");
            ProjectConf.DST = GetAbsolutePath(ProjectConf.relativeDST);
            ProjectConf.bundleHashLength = int.Parse(this.getDataInput("bundleHashLength"));
            ProjectConf.bundlePathIdentifier = this.getDataInput("bundlePathIdentifier");
            ProjectConf.bundleExcludeExtensions = this.getDataInput("bundleExcludeExtensions");
            ProjectConf.preloadFiles = this.getDataInput("preloadFiles");

            ProjectConf.bgImageSrc = this.getDataInput("bgImageSrc");
            ProjectConf.MemorySize = int.Parse(this.getDataInput("memorySize"));
            ProjectConf.HideAfterCallMain = this.getDataCheckbox("hideAfterCallMain");
            ProjectConf.dataFileSubPrefix = this.getDataInput("dataFileSubPrefix");
            ProjectConf.maxStorage = int.Parse(this.getDataInput("maxStorage"));
            ProjectConf.defaultReleaseSize = int.Parse(this.getDataInput("defaultReleaseSize"));
            ProjectConf.texturesHashLength = int.Parse(this.getDataInput("texturesHashLength"));
            ProjectConf.texturesPath = this.getDataInput("texturesPath");
            ProjectConf.needCacheTextures = this.getDataCheckbox("needCacheTextures");
            ProjectConf.loadingBarWidth = int.Parse(this.getDataInput("loadingBarWidth"));
            ProjectConf.needCheckUpdate = this.getDataCheckbox("needCheckUpdate");
            ProjectConf.disableHighPerformanceFallback = this.getDataCheckbox("disableHighPerformanceFallback");
        }

        private void saveSDKOptionsData(SDKOptions SDKOptions)
        {
            SDKOptions.UseFriendRelation = this.getDataCheckbox("useFriendRelation");
            SDKOptions.UseMiniGameChat = this.getDataCheckbox("useMiniGameChat");
            SDKOptions.PreloadWXFont = this.getDataCheckbox("preloadWXFont");
            SDKOptions.disableMultiTouch = this.getDataCheckbox("disableMultiTouch");
        }

        private void saveCompileOptionsData(CompileOptions CompileOptions)
        {
            CompileOptions.DevelopBuild = this.getDataCheckbox("developBuild");
            CompileOptions.AutoProfile = this.getDataCheckbox("autoProfile");
            CompileOptions.ScriptOnly = this.getDataCheckbox("scriptOnly");
            CompileOptions.Il2CppOptimizeSize = this.getDataCheckbox("il2CppOptimizeSize");
            CompileOptions.profilingFuncs = this.getDataCheckbox("profilingFuncs");
            CompileOptions.ProfilingMemory = this.getDataCheckbox("profilingMemory");
            CompileOptions.DeleteStreamingAssets = this.getDataCheckbox("deleteStreamingAssets");
            CompileOptions.CleanBuild = this.getDataCheckbox("cleanBuild");
            CompileOptions.CustomNodePath = this.getDataInput("customNodePath");
            CompileOptions.Webgl2 = this.getDataCheckbox("webgl2");
            CompileOptions.enableIOSPerformancePlus = this.getDataCheckbox("iOSPerformancePlus");
            CompileOptions.enableiOSMetal = this.getDataCheckbox("iOSMetal");
            CompileOptions.enableEmscriptenGLX = this.getDataCheckbox("EmscriptenGLX");
            CompileOptions.fbslim = this.getDataCheckbox("fbslim");
#if !TUANJIE_1_9_OR_NEWER
            // #if TUANJIE_2022_3_OR_NEWER
            CompileOptions.enableRenderThread = this.getDataCheckbox("enableRenderThread");
            // #endif
#endif

            CompileOptions.autoAdaptScreen = this.getDataCheckbox("autoAdaptScreen");
            CompileOptions.showMonitorSuggestModal = this.getDataCheckbox("showMonitorSuggestModal");
            CompileOptions.enableProfileStats = this.getDataCheckbox("enableProfileStats");
            CompileOptions.enableGameDataReporter = this.getDataCheckbox("enableGameDataReporter");
            CompileOptions.enableRenderAnalysis = this.getDataCheckbox("enableRenderAnalysis");
            CompileOptions.brotliMT = this.getDataCheckbox("brotliMT");
#if UNITY_6000_0_OR_NEWER
            CompileOptions.enableWasm2023 = this.getDataCheckbox("enableWasm2023");
#endif
            CompileOptions.enablePerfAnalysis = this.getDataCheckbox("enablePerfAnalysis");

            // ===== 多线程设置 =====
            CompileOptions.enableAudioWorker = this.getDataCheckbox("enableAudioWorker");
            CompileOptions.enableNetworkWorker = this.getDataCheckbox("enableNetworkWorker");
            CompileOptions.enableTCPWorker = this.getDataCheckbox("enableTCPWorker");
            CompileOptions.enableUDPWorker = this.getDataCheckbox("enableUDPWorker");
            CompileOptions.enableWebSocketWorker = this.getDataCheckbox("enableWebSocketWorker");
            // SAB 池上限 0~64；Ring 容量 16KB~16MB（过小无法容纳单条记录，过大浪费内存）
            CompileOptions.tcpSabMaxIdle = ParseIntOrDefault(this.getDataInput("tcpSabMaxIdle"), 3, 0, 64);
            CompileOptions.tcpSendRingKB = ParseIntOrDefault(this.getDataInput("tcpSendRingKB"), 1024, 16, 16384);
            CompileOptions.tcpRecvRingKB = ParseIntOrDefault(this.getDataInput("tcpRecvRingKB"), 1024, 16, 16384);
            CompileOptions.udpSabMaxIdle = ParseIntOrDefault(this.getDataInput("udpSabMaxIdle"), 3, 0, 64);
            CompileOptions.udpSendRingKB = ParseIntOrDefault(this.getDataInput("udpSendRingKB"), 256, 16, 16384);
            CompileOptions.udpRecvRingKB = ParseIntOrDefault(this.getDataInput("udpRecvRingKB"), 256, 16, 16384);
            CompileOptions.wsSabMaxIdle = ParseIntOrDefault(this.getDataInput("wsSabMaxIdle"), 3, 0, 64);
            CompileOptions.wsSendRingKB = ParseIntOrDefault(this.getDataInput("wsSendRingKB"), 512, 16, 16384);
            CompileOptions.wsRecvRingKB = ParseIntOrDefault(this.getDataInput("wsRecvRingKB"), 512, 16, 16384);
        }

        private static int ParseIntOrDefault(string s, int defaultValue, int minValue = int.MinValue, int maxValue = int.MaxValue)
        {
            if (string.IsNullOrEmpty(s)) return defaultValue;
            int v;
            if (!int.TryParse(s, out v)) return defaultValue;
            if (v < minValue) return minValue;
            if (v > maxValue) return maxValue;
            return v;
        }

        private void saveFontOptionsData(FontOptions FontOptions)
        {
            FontOptions.CJK_Unified_Ideographs = this.getDataCheckbox("CJK_Unified_Ideographs");
            FontOptions.C0_Controls_and_Basic_Latin = this.getDataCheckbox("C0_Controls_and_Basic_Latin");
            FontOptions.CJK_Symbols_and_Punctuation = this.getDataCheckbox("CJK_Symbols_and_Punctuation");
            FontOptions.General_Punctuation = this.getDataCheckbox("General_Punctuation");
            FontOptions.Enclosed_CJK_Letters_and_Months = this.getDataCheckbox("Enclosed_CJK_Letters_and_Months");
            FontOptions.Vertical_Forms = this.getDataCheckbox("Vertical_Forms");
            FontOptions.CJK_Compatibility_Forms = this.getDataCheckbox("CJK_Compatibility_Forms");
            FontOptions.Miscellaneous_Symbols = this.getDataCheckbox("Miscellaneous_Symbols");
            FontOptions.CJK_Compatibility = this.getDataCheckbox("CJK_Compatibility");
            FontOptions.Halfwidth_and_Fullwidth_Forms = this.getDataCheckbox("Halfwidth_and_Fullwidth_Forms");
            FontOptions.Dingbats = this.getDataCheckbox("Dingbats");
            FontOptions.Letterlike_Symbols = this.getDataCheckbox("Letterlike_Symbols");
            FontOptions.Enclosed_Alphanumerics = this.getDataCheckbox("Enclosed_Alphanumerics");
            FontOptions.Number_Forms = this.getDataCheckbox("Number_Forms");
            FontOptions.Currency_Symbols = this.getDataCheckbox("Currency_Symbols");
            FontOptions.Arrows = this.getDataCheckbox("Arrows");
            FontOptions.Geometric_Shapes = this.getDataCheckbox("Geometric_Shapes");
            FontOptions.Mathematical_Operators = this.getDataCheckbox("Mathematical_Operators");
            FontOptions.CustomUnicode = this.getDataInput("CustomUnicode");
        }

        private void deserializeProjectConf(WXProjectConf _ProjectConf, SerializedProperty ProjectConf)
        {
            _ProjectConf.projectName = ProjectConf.FindPropertyRelative("projectName").stringValue;
            _ProjectConf.Appid = ProjectConf.FindPropertyRelative("Appid").stringValue;
            _ProjectConf.CDN = ProjectConf.FindPropertyRelative("CDN").stringValue;
            _ProjectConf.assetLoadType = ProjectConf.FindPropertyRelative("assetLoadType").intValue;
            _ProjectConf.compressDataPackage = ProjectConf.FindPropertyRelative("compressDataPackage").boolValue;
            _ProjectConf.VideoUrl = ProjectConf.FindPropertyRelative("VideoUrl").stringValue;
            _ProjectConf.Orientation = (WXScreenOritation)ProjectConf.FindPropertyRelative("Orientation").enumValueIndex;
            _ProjectConf.relativeDST = ProjectConf.FindPropertyRelative("relativeDST").stringValue;
            _ProjectConf.DST = ProjectConf.FindPropertyRelative("DST").stringValue;

            _ProjectConf.bundleHashLength = ProjectConf.FindPropertyRelative("bundleHashLength").intValue;
            _ProjectConf.bundlePathIdentifier = ProjectConf.FindPropertyRelative("bundlePathIdentifier").stringValue;
            _ProjectConf.bundleExcludeExtensions = ProjectConf.FindPropertyRelative("bundleExcludeExtensions").stringValue;
            _ProjectConf.preloadFiles = ProjectConf.FindPropertyRelative("preloadFiles").stringValue;
            _ProjectConf.bgImageSrc = ProjectConf.FindPropertyRelative("bgImageSrc").stringValue;
            _ProjectConf.MemorySize = ProjectConf.FindPropertyRelative("MemorySize").intValue;
            _ProjectConf.HideAfterCallMain = ProjectConf.FindPropertyRelative("HideAfterCallMain").boolValue;
            _ProjectConf.dataFileSubPrefix = ProjectConf.FindPropertyRelative("dataFileSubPrefix").stringValue;
            _ProjectConf.maxStorage = ProjectConf.FindPropertyRelative("maxStorage").intValue;
            _ProjectConf.defaultReleaseSize = ProjectConf.FindPropertyRelative("defaultReleaseSize").intValue;
            _ProjectConf.texturesHashLength = ProjectConf.FindPropertyRelative("texturesHashLength").intValue;
            _ProjectConf.texturesPath = ProjectConf.FindPropertyRelative("texturesPath").stringValue;
            _ProjectConf.needCacheTextures = ProjectConf.FindPropertyRelative("needCacheTextures").boolValue;
            _ProjectConf.loadingBarWidth = ProjectConf.FindPropertyRelative("loadingBarWidth").intValue;
            _ProjectConf.needCheckUpdate = ProjectConf.FindPropertyRelative("needCheckUpdate").boolValue;
            _ProjectConf.disableHighPerformanceFallback = ProjectConf.FindPropertyRelative("disableHighPerformanceFallback").boolValue;
        }
        private void serializeProjectConf(WXProjectConf _ProjectConf, SerializedProperty ProjectConf)
        {
            ProjectConf.FindPropertyRelative("projectName").stringValue = _ProjectConf.projectName;
            ProjectConf.FindPropertyRelative("Appid").stringValue = _ProjectConf.Appid;
            ProjectConf.FindPropertyRelative("CDN").stringValue = _ProjectConf.CDN;
            ProjectConf.FindPropertyRelative("assetLoadType").intValue = _ProjectConf.assetLoadType;
            ProjectConf.FindPropertyRelative("compressDataPackage").boolValue = _ProjectConf.compressDataPackage;
            ProjectConf.FindPropertyRelative("VideoUrl").stringValue = _ProjectConf.VideoUrl;
            ProjectConf.FindPropertyRelative("Orientation").enumValueIndex = (int)_ProjectConf.Orientation;
            ProjectConf.FindPropertyRelative("relativeDST").stringValue = _ProjectConf.relativeDST;
            ProjectConf.FindPropertyRelative("DST").stringValue = _ProjectConf.DST;

            ProjectConf.FindPropertyRelative("bundleHashLength").intValue = _ProjectConf.bundleHashLength;
            ProjectConf.FindPropertyRelative("bundlePathIdentifier").stringValue = _ProjectConf.bundlePathIdentifier;
            ProjectConf.FindPropertyRelative("bundleExcludeExtensions").stringValue = _ProjectConf.bundleExcludeExtensions;
            ProjectConf.FindPropertyRelative("preloadFiles").stringValue = _ProjectConf.preloadFiles;
            ProjectConf.FindPropertyRelative("bgImageSrc").stringValue = _ProjectConf.bgImageSrc;
            ProjectConf.FindPropertyRelative("MemorySize").intValue = _ProjectConf.MemorySize;
            ProjectConf.FindPropertyRelative("HideAfterCallMain").boolValue = _ProjectConf.HideAfterCallMain;
            ProjectConf.FindPropertyRelative("dataFileSubPrefix").stringValue = _ProjectConf.dataFileSubPrefix;
            ProjectConf.FindPropertyRelative("maxStorage").intValue = _ProjectConf.maxStorage;
            ProjectConf.FindPropertyRelative("defaultReleaseSize").intValue = _ProjectConf.defaultReleaseSize;
            ProjectConf.FindPropertyRelative("texturesHashLength").intValue = _ProjectConf.texturesHashLength;
            ProjectConf.FindPropertyRelative("texturesPath").stringValue = _ProjectConf.texturesPath;
            ProjectConf.FindPropertyRelative("needCacheTextures").boolValue = _ProjectConf.needCacheTextures;
            ProjectConf.FindPropertyRelative("loadingBarWidth").intValue = _ProjectConf.loadingBarWidth;
            ProjectConf.FindPropertyRelative("needCheckUpdate").boolValue = _ProjectConf.needCheckUpdate;
            ProjectConf.FindPropertyRelative("disableHighPerformanceFallback").boolValue = _ProjectConf.disableHighPerformanceFallback;

            //miniGameProperty.FindPropertyRelative("m_AutomaticFillInstantGame").boolValue = getDataCheckbox("m_AutomaticFillInstantGame");

        }

        private void deserializeSDKOptions(SDKOptions _SDKOptions, SerializedProperty SDKOptions)
        {
            _SDKOptions.UseFriendRelation = SDKOptions.FindPropertyRelative("UseFriendRelation").boolValue;
            _SDKOptions.UseMiniGameChat = SDKOptions.FindPropertyRelative("UseMiniGameChat").boolValue;
            _SDKOptions.PreloadWXFont = SDKOptions.FindPropertyRelative("PreloadWXFont").boolValue;
            _SDKOptions.disableMultiTouch = SDKOptions.FindPropertyRelative("disableMultiTouch").boolValue;
        }
        private void serializeSDKOptions(SDKOptions _SDKOptionsf, SerializedProperty SDKOptions)
        {
            SDKOptions.FindPropertyRelative("UseFriendRelation").boolValue = _SDKOptionsf.UseFriendRelation;
            SDKOptions.FindPropertyRelative("UseMiniGameChat").boolValue = _SDKOptionsf.UseMiniGameChat;
            SDKOptions.FindPropertyRelative("PreloadWXFont").boolValue = _SDKOptionsf.PreloadWXFont;
            SDKOptions.FindPropertyRelative("disableMultiTouch").boolValue = _SDKOptionsf.disableMultiTouch;
        }

        private void deserializeCompileOptions(CompileOptions _CompileOptions, SerializedProperty CompileOptions)
        {
            //CompileOptions.FindPropertyRelative("DevelopBuild").boolValue = serializedObject.FindProperty("m_PlatformSettings").FindPropertyRelative("m_Development").boolValue;
            _CompileOptions.DevelopBuild = CompileOptions.FindPropertyRelative("DevelopBuild").boolValue;
            _CompileOptions.AutoProfile = CompileOptions.FindPropertyRelative("AutoProfile").boolValue;
            _CompileOptions.ScriptOnly = CompileOptions.FindPropertyRelative("ScriptOnly").boolValue;
            _CompileOptions.Il2CppOptimizeSize = CompileOptions.FindPropertyRelative("Il2CppOptimizeSize").boolValue;
            _CompileOptions.profilingFuncs = CompileOptions.FindPropertyRelative("profilingFuncs").boolValue;
            _CompileOptions.ProfilingMemory = CompileOptions.FindPropertyRelative("ProfilingMemory").boolValue;
            _CompileOptions.DeleteStreamingAssets = CompileOptions.FindPropertyRelative("DeleteStreamingAssets").boolValue;
            _CompileOptions.CleanBuild = CompileOptions.FindPropertyRelative("CleanBuild").boolValue;
            _CompileOptions.CustomNodePath = CompileOptions.FindPropertyRelative("CustomNodePath").stringValue;
            _CompileOptions.Webgl2 = CompileOptions.FindPropertyRelative("Webgl2").boolValue;
            _CompileOptions.enableIOSPerformancePlus = CompileOptions.FindPropertyRelative("enableIOSPerformancePlus").boolValue;
            _CompileOptions.enableiOSMetal = CompileOptions.FindPropertyRelative("enableiOSMetal").boolValue;
            _CompileOptions.enableEmscriptenGLX = CompileOptions.FindPropertyRelative("enableEmscriptenGLX").boolValue;
            _CompileOptions.fbslim = CompileOptions.FindPropertyRelative("fbslim").boolValue;

            _CompileOptions.autoAdaptScreen = CompileOptions.FindPropertyRelative("autoAdaptScreen").boolValue;
            _CompileOptions.showMonitorSuggestModal = CompileOptions.FindPropertyRelative("showMonitorSuggestModal").boolValue;
            _CompileOptions.enableProfileStats = CompileOptions.FindPropertyRelative("enableProfileStats").boolValue;
            _CompileOptions.enableGameDataReporter = CompileOptions.FindPropertyRelative("enableGameDataReporter").boolValue;
            _CompileOptions.enableRenderAnalysis = CompileOptions.FindPropertyRelative("enableRenderAnalysis").boolValue;
            _CompileOptions.brotliMT = CompileOptions.FindPropertyRelative("brotliMT").boolValue;
#if UNITY_6000_0_OR_NEWER
            _CompileOptions.enableWasm2023 = CompileOptions.FindPropertyRelative("enableWasm2023").boolValue;
#endif
            _CompileOptions.enablePerfAnalysis = CompileOptions.FindPropertyRelative("enablePerfAnalysis").boolValue;

            // ===== 多线程设置 =====
            _CompileOptions.enableAudioWorker = CompileOptions.FindPropertyRelative("enableAudioWorker").boolValue;
            _CompileOptions.enableNetworkWorker = CompileOptions.FindPropertyRelative("enableNetworkWorker").boolValue;
            _CompileOptions.enableTCPWorker = CompileOptions.FindPropertyRelative("enableTCPWorker").boolValue;
            _CompileOptions.enableUDPWorker = CompileOptions.FindPropertyRelative("enableUDPWorker").boolValue;
            _CompileOptions.enableWebSocketWorker = CompileOptions.FindPropertyRelative("enableWebSocketWorker").boolValue;
            _CompileOptions.tcpSabMaxIdle = CompileOptions.FindPropertyRelative("tcpSabMaxIdle").intValue;
            _CompileOptions.tcpSendRingKB = CompileOptions.FindPropertyRelative("tcpSendRingKB").intValue;
            _CompileOptions.tcpRecvRingKB = CompileOptions.FindPropertyRelative("tcpRecvRingKB").intValue;
            _CompileOptions.udpSabMaxIdle = CompileOptions.FindPropertyRelative("udpSabMaxIdle").intValue;
            _CompileOptions.udpSendRingKB = CompileOptions.FindPropertyRelative("udpSendRingKB").intValue;
            _CompileOptions.udpRecvRingKB = CompileOptions.FindPropertyRelative("udpRecvRingKB").intValue;
            _CompileOptions.wsSabMaxIdle = CompileOptions.FindPropertyRelative("wsSabMaxIdle").intValue;
            _CompileOptions.wsSendRingKB = CompileOptions.FindPropertyRelative("wsSendRingKB").intValue;
            _CompileOptions.wsRecvRingKB = CompileOptions.FindPropertyRelative("wsRecvRingKB").intValue;
        }
        private void serializeCompileOptions(CompileOptions _CompileOptions, SerializedProperty CompileOptions)
        {
            //CompileOptions.FindPropertyRelative("DevelopBuild").boolValue = serializedObject.FindProperty("m_PlatformSettings").FindPropertyRelative("m_Development").boolValue;
            CompileOptions.FindPropertyRelative("AutoProfile").boolValue = _CompileOptions.AutoProfile;
            CompileOptions.FindPropertyRelative("ScriptOnly").boolValue = _CompileOptions.ScriptOnly;
            CompileOptions.FindPropertyRelative("Il2CppOptimizeSize").boolValue = _CompileOptions.Il2CppOptimizeSize;
            CompileOptions.FindPropertyRelative("profilingFuncs").boolValue = _CompileOptions.profilingFuncs;
            CompileOptions.FindPropertyRelative("ProfilingMemory").boolValue = _CompileOptions.ProfilingMemory;
            CompileOptions.FindPropertyRelative("DeleteStreamingAssets").boolValue = _CompileOptions.DeleteStreamingAssets;
            CompileOptions.FindPropertyRelative("CleanBuild").boolValue = _CompileOptions.CleanBuild;
            CompileOptions.FindPropertyRelative("CustomNodePath").stringValue = _CompileOptions.CustomNodePath;
            CompileOptions.FindPropertyRelative("Webgl2").boolValue = _CompileOptions.Webgl2;
            CompileOptions.FindPropertyRelative("enableIOSPerformancePlus").boolValue = _CompileOptions.enableIOSPerformancePlus;
            CompileOptions.FindPropertyRelative("enableiOSMetal").boolValue = _CompileOptions.enableiOSMetal;
            CompileOptions.FindPropertyRelative("enableEmscriptenGLX").boolValue = _CompileOptions.enableEmscriptenGLX;
            CompileOptions.FindPropertyRelative("fbslim").boolValue = _CompileOptions.fbslim;

            CompileOptions.FindPropertyRelative("autoAdaptScreen").boolValue = _CompileOptions.autoAdaptScreen;
            CompileOptions.FindPropertyRelative("showMonitorSuggestModal").boolValue = _CompileOptions.showMonitorSuggestModal;
            CompileOptions.FindPropertyRelative("enableProfileStats").boolValue = _CompileOptions.enableProfileStats;
            CompileOptions.FindPropertyRelative("enableGameDataReporter").boolValue = _CompileOptions.enableGameDataReporter;
            CompileOptions.FindPropertyRelative("enableRenderAnalysis").boolValue = _CompileOptions.enableRenderAnalysis;
            CompileOptions.FindPropertyRelative("brotliMT").boolValue = _CompileOptions.brotliMT;

            // ===== 多线程设置 =====
            CompileOptions.FindPropertyRelative("enableAudioWorker").boolValue = _CompileOptions.enableAudioWorker;
            CompileOptions.FindPropertyRelative("enableNetworkWorker").boolValue = _CompileOptions.enableNetworkWorker;
            CompileOptions.FindPropertyRelative("enableTCPWorker").boolValue = _CompileOptions.enableTCPWorker;
            CompileOptions.FindPropertyRelative("enableUDPWorker").boolValue = _CompileOptions.enableUDPWorker;
            CompileOptions.FindPropertyRelative("enableWebSocketWorker").boolValue = _CompileOptions.enableWebSocketWorker;
            CompileOptions.FindPropertyRelative("tcpSabMaxIdle").intValue = _CompileOptions.tcpSabMaxIdle;
            CompileOptions.FindPropertyRelative("tcpSendRingKB").intValue = _CompileOptions.tcpSendRingKB;
            CompileOptions.FindPropertyRelative("tcpRecvRingKB").intValue = _CompileOptions.tcpRecvRingKB;
            CompileOptions.FindPropertyRelative("udpSabMaxIdle").intValue = _CompileOptions.udpSabMaxIdle;
            CompileOptions.FindPropertyRelative("udpSendRingKB").intValue = _CompileOptions.udpSendRingKB;
            CompileOptions.FindPropertyRelative("udpRecvRingKB").intValue = _CompileOptions.udpRecvRingKB;
            CompileOptions.FindPropertyRelative("wsSabMaxIdle").intValue = _CompileOptions.wsSabMaxIdle;
            CompileOptions.FindPropertyRelative("wsSendRingKB").intValue = _CompileOptions.wsSendRingKB;
            CompileOptions.FindPropertyRelative("wsRecvRingKB").intValue = _CompileOptions.wsRecvRingKB;

        }

        private void deserializeFontOptions(FontOptions _FontOptions, SerializedProperty FontOptions)
        {
            _FontOptions.CJK_Unified_Ideographs = FontOptions.FindPropertyRelative("CJK_Unified_Ideographs").boolValue;
            _FontOptions.C0_Controls_and_Basic_Latin = FontOptions.FindPropertyRelative("C0_Controls_and_Basic_Latin").boolValue;
            _FontOptions.CJK_Symbols_and_Punctuation = FontOptions.FindPropertyRelative("CJK_Symbols_and_Punctuation").boolValue;
            _FontOptions.General_Punctuation = FontOptions.FindPropertyRelative("General_Punctuation").boolValue;
            _FontOptions.Enclosed_CJK_Letters_and_Months = FontOptions.FindPropertyRelative("Enclosed_CJK_Letters_and_Months").boolValue;
            _FontOptions.Vertical_Forms = FontOptions.FindPropertyRelative("Vertical_Forms").boolValue;
            _FontOptions.CJK_Compatibility_Forms = FontOptions.FindPropertyRelative("CJK_Compatibility_Forms").boolValue;
            _FontOptions.Miscellaneous_Symbols = FontOptions.FindPropertyRelative("Miscellaneous_Symbols").boolValue;
            _FontOptions.CJK_Compatibility = FontOptions.FindPropertyRelative("CJK_Compatibility").boolValue;
            _FontOptions.Halfwidth_and_Fullwidth_Forms = FontOptions.FindPropertyRelative("Halfwidth_and_Fullwidth_Forms").boolValue;
            _FontOptions.Dingbats = FontOptions.FindPropertyRelative("Dingbats").boolValue;
            _FontOptions.Letterlike_Symbols = FontOptions.FindPropertyRelative("Letterlike_Symbols").boolValue;
            _FontOptions.Enclosed_Alphanumerics = FontOptions.FindPropertyRelative("Enclosed_Alphanumerics").boolValue;
            _FontOptions.Number_Forms = FontOptions.FindPropertyRelative("Number_Forms").boolValue;
            _FontOptions.Currency_Symbols = FontOptions.FindPropertyRelative("Currency_Symbols").boolValue;
            _FontOptions.Arrows = FontOptions.FindPropertyRelative("Arrows").boolValue;
            _FontOptions.Geometric_Shapes = FontOptions.FindPropertyRelative("Geometric_Shapes").boolValue;
            _FontOptions.Mathematical_Operators = FontOptions.FindPropertyRelative("Mathematical_Operators").boolValue;
            _FontOptions.CustomUnicode = FontOptions.FindPropertyRelative("CustomUnicode").stringValue;
        }
        private void serializeFontOptions(FontOptions _FontOptions, SerializedProperty FontOptions)
        {
            FontOptions.FindPropertyRelative("CJK_Unified_Ideographs").boolValue = _FontOptions.CJK_Unified_Ideographs;
            FontOptions.FindPropertyRelative("C0_Controls_and_Basic_Latin").boolValue = _FontOptions.C0_Controls_and_Basic_Latin;
            FontOptions.FindPropertyRelative("CJK_Symbols_and_Punctuation").boolValue = _FontOptions.CJK_Symbols_and_Punctuation;
            FontOptions.FindPropertyRelative("General_Punctuation").boolValue = _FontOptions.General_Punctuation;
            FontOptions.FindPropertyRelative("Enclosed_CJK_Letters_and_Months").boolValue = _FontOptions.Enclosed_CJK_Letters_and_Months;
            FontOptions.FindPropertyRelative("Vertical_Forms").boolValue = _FontOptions.Vertical_Forms;
            FontOptions.FindPropertyRelative("CJK_Compatibility_Forms").boolValue = _FontOptions.CJK_Compatibility_Forms;
            FontOptions.FindPropertyRelative("Miscellaneous_Symbols").boolValue = _FontOptions.Miscellaneous_Symbols;
            FontOptions.FindPropertyRelative("CJK_Compatibility").boolValue = _FontOptions.CJK_Compatibility;
            FontOptions.FindPropertyRelative("Halfwidth_and_Fullwidth_Forms").boolValue = _FontOptions.Halfwidth_and_Fullwidth_Forms;
            FontOptions.FindPropertyRelative("Dingbats").boolValue = _FontOptions.Dingbats;
            FontOptions.FindPropertyRelative("Letterlike_Symbols").boolValue = _FontOptions.Letterlike_Symbols;
            FontOptions.FindPropertyRelative("Enclosed_Alphanumerics").boolValue = _FontOptions.Enclosed_Alphanumerics;
            FontOptions.FindPropertyRelative("Number_Forms").boolValue = _FontOptions.Number_Forms;
            FontOptions.FindPropertyRelative("Currency_Symbols").boolValue = _FontOptions.Currency_Symbols;
            FontOptions.FindPropertyRelative("Arrows").boolValue = _FontOptions.Arrows;
            FontOptions.FindPropertyRelative("Geometric_Shapes").boolValue = _FontOptions.Geometric_Shapes;
            FontOptions.FindPropertyRelative("Mathematical_Operators").boolValue = _FontOptions.Mathematical_Operators;
            FontOptions.FindPropertyRelative("CustomUnicode").stringValue = _FontOptions.CustomUnicode;
            FontOptions.FindPropertyRelative("Arrows").boolValue = _FontOptions.Arrows;
            FontOptions.FindPropertyRelative("Geometric_Shapes").boolValue = _FontOptions.Geometric_Shapes;
            FontOptions.FindPropertyRelative("Mathematical_Operators").boolValue = _FontOptions.Mathematical_Operators;
            FontOptions.FindPropertyRelative("CustomUnicode").stringValue = _FontOptions.CustomUnicode;
        }


        private string getDataInput(string target)
        {
            if (this.formInputData.ContainsKey(target))
                return this.formInputData[target];
            return "";
        }
        private int getDataPop(string target)
        {
            if (this.formIntPopupData.ContainsKey(target))
                return this.formIntPopupData[target];
            return 0;
        }
        private bool getDataCheckbox(string target)
        {
            if (this.formCheckboxData.ContainsKey(target))
                return this.formCheckboxData[target];
            return false;
        }

        private void setData(string target, string value)
        {
            if (formInputData.ContainsKey(target))
            {
                formInputData[target] = value;
            }
            else
            {
                formInputData.Add(target, value);
            }
        }
        private void setData(string target, bool value)
        {
            if (formCheckboxData.ContainsKey(target))
            {
                formCheckboxData[target] = value;
            }
            else
            {
                formCheckboxData.Add(target, value);
            }
        }
        private void setData(string target, int value)
        {
            if (formIntPopupData.ContainsKey(target))
            {
                formIntPopupData[target] = value;
            }
            else
            {
                formIntPopupData.Add(target, value);
            }
        }
        private void formInput(string target, string label, string help = null)
        {
            if (!formInputData.ContainsKey(target))
            {
                formInputData[target] = "";
            }
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            if (help == null)
            {
                GUILayout.Label(label, GUILayout.Width(140));
            }
            else
            {
                GUILayout.Label(new GUIContent(label, help), GUILayout.Width(140));
            }
            formInputData[target] = GUILayout.TextField(formInputData[target], GUILayout.MaxWidth(EditorGUIUtility.currentViewWidth - 195));
            GUILayout.EndHorizontal();
        }

        private void formIntPopup(string target, string label, string[] options, int[] values)
        {
            if (!formIntPopupData.ContainsKey(target))
            {
                formIntPopupData[target] = 0;
            }
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.Label(label, GUILayout.Width(140));
            formIntPopupData[target] = EditorGUILayout.IntPopup(formIntPopupData[target], options, values, GUILayout.MaxWidth(EditorGUIUtility.currentViewWidth - 195));
            GUILayout.EndHorizontal();
        }

        private void formCheckbox(string target, string label, string help = null, bool disable = false, Action<bool> setting = null, Action<bool> onValueChanged = null)
        {
            if (!formCheckboxData.ContainsKey(target))
            {
                formCheckboxData[target] = false;
            }
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            if (help == null)
            {
                GUILayout.Label(label, GUILayout.Width(140));
            }
            else
            {
                GUILayout.Label(new GUIContent(label, help), GUILayout.Width(140));
            }
            EditorGUI.BeginDisabledGroup(disable);

            // Toggle the checkbox value based on the disable condition
            bool newValue = EditorGUILayout.Toggle(disable ? false : formCheckboxData[target]);
            // Update the checkbox data if the value has changed and invoke the onValueChanged action
            if (newValue != formCheckboxData[target])
            {
                formCheckboxData[target] = newValue;
                onValueChanged?.Invoke(newValue);
            }

            if (setting != null)
            {
                EditorGUILayout.LabelField("", GUILayout.Width(10));
                // 配置按钮
                if (GUILayout.Button(new GUIContent("设置"), GUILayout.Width(40), GUILayout.Height(18)))
                {
                    setting?.Invoke(true);
                }
                EditorGUILayout.LabelField("", GUILayout.MinWidth(10));
            }

            EditorGUI.EndDisabledGroup();

            if (setting == null)
                EditorGUILayout.LabelField(string.Empty);
            GUILayout.EndHorizontal();
        }

        private void OnDevelopmentBuildToggleChanged(bool InNewValue)
        {
            // 针对non-dev build，取消性能分析工具的集成
            if (!InNewValue)
            {
                this.setData("enablePerfAnalysis", false);
            }
        }

        private void OnPerfAnalysisFeatureToggleChanged(bool InNewValue)
        {
            // 针对non-dev build，取消性能分析工具的集成
            if (!formCheckboxData["developBuild"] && InNewValue)
            {
                this.setData("enablePerfAnalysis", false);
            }
        }

        private void ApplyPerfAnalysisSetting()
        {
            const string MACRO_ENABLE_WX_PERF_FEATURE = "ENABLE_WX_PERF_FEATURE";
            string defineSymbols = PlayerSettings.GetScriptingDefineSymbolsForGroup(EditorUserBuildSettings.selectedBuildTargetGroup);

            bool shouldAddSymbol = this.getDataCheckbox("enablePerfAnalysis") && this.getDataCheckbox("developBuild");

#if !UNITY_2021_2_OR_NEWER || UNITY_2023_2_OR_NEWER
            if (shouldAddSymbol)
            {
                shouldAddSymbol = false;
                EditorUtility.DisplayDialog("警告", $"当前Unity版本({Application.unityVersion})不在性能分析工具适配范围内(2021.2-2023.1), 性能分析工具将被禁用。", "确定");
                config.CompileOptions.enablePerfAnalysis = false;
                this.setData("enablePerfAnalysis", false);
            }
#endif

            if (shouldAddSymbol)
            {
                if (defineSymbols.IndexOf(MACRO_ENABLE_WX_PERF_FEATURE) == -1)
                {
                    PlayerSettings.SetScriptingDefineSymbolsForGroup(EditorUserBuildSettings.selectedBuildTargetGroup, MACRO_ENABLE_WX_PERF_FEATURE + $";{defineSymbols}");
                }
            }
            else
            {
                // 删除掉已有的ENABLE_WX_PERF_FEATURE
                if (defineSymbols.IndexOf(MACRO_ENABLE_WX_PERF_FEATURE) != -1)
                {
                    defineSymbols = defineSymbols.Replace(MACRO_ENABLE_WX_PERF_FEATURE, "").Replace(";;", ";").Trim(';');
                    PlayerSettings.SetScriptingDefineSymbolsForGroup(EditorUserBuildSettings.selectedBuildTargetGroup, defineSymbols);
                }
            }
        }

        public static bool IsAbsolutePath(string path)
        {
            // 检查是否为空或空白
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            // 在 Windows 上，检查驱动器字母或网络路径
            if (Application.platform == RuntimePlatform.WindowsEditor && Path.IsPathRooted(path))
            {
                return true;
            }

            // 在 Unix/Linux 和 macOS 上，检查是否以 '/' 开头
            if (Application.platform == RuntimePlatform.OSXEditor && path.StartsWith("/"))
            {
                return true;
            }

            return false; // 否则为相对路径
        }

        public static string GetAbsolutePath(string path)
        {
            if (IsAbsolutePath(path))
            {
                return path;
            }

            return Path.Combine(projectRootPath, path);
        }

        /// <summary>
        /// AHP 选项读写代理：legacy 面板读写全局 config.ProjectConf，BuildProfile 面板读写当前 profile 自己的 ProjectConf。
        /// </summary>
        private class AHPSettingsProxy
        {
            public readonly WXProjectConf Conf;
            public readonly UnityEngine.Object DirtyTarget;
            public readonly SerializedObject ProfileSerializedObject;
            public readonly SerializedProperty MiniGameProperty;
            private readonly SerializedProperty _projectConfProp;

            private AHPSettingsProxy(WXProjectConf conf, UnityEngine.Object dirtyTarget,
                SerializedObject profileSerializedObject, SerializedProperty miniGameProperty,
                SerializedProperty projectConfProp)
            {
                Conf = conf;
                DirtyTarget = dirtyTarget;
                ProfileSerializedObject = profileSerializedObject;
                MiniGameProperty = miniGameProperty;
                _projectConfProp = projectConfProp;
            }

            public bool IsProfileBound { get { return _projectConfProp != null; } }

            public static AHPSettingsProxy ForGlobal()
            {
                var globalConfig = config ?? UnityUtil.GetEditorConf();
                if (globalConfig == null || globalConfig.ProjectConf == null)
                    return new AHPSettingsProxy(null, globalConfig, null, null, null);
                return new AHPSettingsProxy(globalConfig.ProjectConf, globalConfig, null, null, null);
            }

            public static AHPSettingsProxy ForProfile(SerializedObject serializedObject, SerializedProperty miniGameProperty)
            {
                if (serializedObject == null || miniGameProperty == null)
                    return ForGlobal();

                var projectConfProp = miniGameProperty.FindPropertyRelative("ProjectConf");
                WXProjectConf profileConf = ResolveProfileProjectConf(serializedObject.targetObject);
                if (profileConf == null || projectConfProp == null)
                {
                    Debug.LogWarning("[AHPSettings] 未能定位当前 BuildProfile 的 ProjectConf，"
                        + "AHP 选项回退为读写全局 MiniGameConfig（多 BuildProfile 隔离失效）。");
                    return ForGlobal();
                }
                return new AHPSettingsProxy(profileConf, serializedObject.targetObject,
                    serializedObject, miniGameProperty, projectConfProp);
            }

            /// <summary>反射取 BuildProfile.miniGameSettings.ProjectConf。</summary>
            private static WXProjectConf ResolveProfileProjectConf(UnityEngine.Object target)
            {
                if (target == null) return null;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                object holder = target;
                var settingsProp = target.GetType().GetProperty("miniGameSettings", flags);
                if (settingsProp != null)
                {
                    var settings = settingsProp.GetValue(target);
                    if (settings != null) holder = settings;
                }
                var confField = holder.GetType().GetField("ProjectConf", flags);
                return confField != null ? confField.GetValue(holder) as WXProjectConf : null;
            }

            public void MarkDirty()
            {
                if (DirtyTarget != null) EditorUtility.SetDirty(DirtyTarget);
            }

            /// <summary>把内存中的 AHP 字段同步进序列化属性。</summary>
            public void SyncToSerialized()
            {
                if (_projectConfProp == null || Conf == null) return;
                SetBool("ahpEnableExport", Conf.ahpEnableExport);
                SetBool("ahpUseCustomEnv", Conf.ahpUseCustomEnv);
                SetString("ahpCustomJdkPath", Conf.ahpCustomJdkPath);
                SetString("ahpCustomSdkPath", Conf.ahpCustomSdkPath);
                SetString("ahpCustomGradlePath", Conf.ahpCustomGradlePath);
                SetEnum("ahpExportMode", (int)Conf.ahpExportMode);
                SetBool("ahpUseExistingAndroidProject", Conf.ahpUseExistingAndroidProject);
                SetEnum("ahpBuildOutput", (int)Conf.ahpBuildOutput);
                SetString("ahpExistingAndroidProjectPath", Conf.ahpExistingAndroidProjectPath);
                SetString("ahpExpectedMainActivityClassName", Conf.ahpExpectedMainActivityClassName);
                SetBool("ahpCacheAndroidProject", Conf.ahpCacheAndroidProject);
            }

            private void SetBool(string name, bool value)
            {
                var p = _projectConfProp.FindPropertyRelative(name);
                if (p != null) p.boolValue = value;
            }

            private void SetString(string name, string value)
            {
                var p = _projectConfProp.FindPropertyRelative(name);
                if (p != null) p.stringValue = value ?? "";
            }

            private void SetEnum(string name, int value)
            {
                var p = _projectConfProp.FindPropertyRelative(name);
                if (p != null) p.intValue = value;
            }
        }

        /// <summary>
        /// legacy 面板：全局 MiniGameConfig 中 AHP 导出开关是否已打开。
        /// </summary>
        private static bool IsAHPExportEnabledGlobal()
        {
            var globalConfig = config ?? UnityUtil.GetEditorConf();
            return globalConfig != null && globalConfig.ProjectConf != null && globalConfig.ProjectConf.ahpEnableExport;
        }

        /// <summary>
        /// BuildProfile 面板：当前 profile 的 ProjectConf 中 AHP 导出开关是否已打开。
        /// 读不到 profile 属性时回退到全局配置，避免误隐藏。
        /// </summary>
        private static bool IsAHPExportEnabledProfile(SerializedObject serializedObject, SerializedProperty miniGameProperty)
        {
            if (serializedObject == null || miniGameProperty == null) return IsAHPExportEnabledGlobal();

            var projectConfProp = miniGameProperty.FindPropertyRelative("ProjectConf");
            if (projectConfProp == null) return IsAHPExportEnabledGlobal();

            var enabledProp = projectConfProp.FindPropertyRelative("ahpEnableExport");
            if (enabledProp == null) return IsAHPExportEnabledGlobal();

            return enabledProp.boolValue;
        }

        private void OnSettingAHPOptions(AHPSettingsProxy ahp)
        {
            if (ahp == null || ahp.Conf == null)
            {
                EditorGUILayout.HelpBox("AHP 配置不可用：未能定位当前面板对应的 ProjectConf。", MessageType.Warning);
                return;
            }

            // 所有 AHP 字段读写都走 ahpConf，不直接触碰全局 config
            WXProjectConf ahpConf = ahp.Conf;

            // 启用 AHP 导出 checkbox
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.Label("启用 AHP 导出", GUILayout.Width(140));
            ahpConf.ahpEnableExport = EditorGUILayout.Toggle(ahpConf.ahpEnableExport);
            EditorGUILayout.LabelField(string.Empty);
            GUILayout.EndHorizontal();

            if (!ahpConf.ahpEnableExport)
            {
                ahp.MarkDirty();
                ahp.SyncToSerialized();
                return;
            }

            // 延迟初始化，检测环境配置是否变更。
            string currentJdkRoot = ahpResolvedJdkPath;
            if (ahpInitialized && currentJdkRoot != ahpLastJdkRootPath)
            {
                ahpInitialized = false;
            }
            if (ahpInitialized && ahpConf.ahpUseCustomEnv)
            {
                string snapshot = (ahpConf.ahpCustomJdkPath ?? "") + "|"
                    + (ahpConf.ahpCustomSdkPath ?? "") + "|"
                    + (ahpConf.ahpCustomGradlePath ?? "");
                if (snapshot != ahpLastEnvSnapshot)
                {
                    ahpInitialized = false;
                }
            }
            if (!ahpInitialized)
            {
                InitAHPSettings(ahp);
                ahpInitialized = true;
                ahpLastJdkRootPath = ahpResolvedJdkPath;
                ahpLastEnvSnapshot = ahpConf.ahpUseCustomEnv
                    ? (ahpConf.ahpCustomJdkPath ?? "") + "|"
                        + (ahpConf.ahpCustomSdkPath ?? "") + "|"
                        + (ahpConf.ahpCustomGradlePath ?? "")
                    : "";
            }

            EditorGUILayout.Space(5);

            // Android 环境信息切换（Unity / 自定义）
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            string[] ahpEnvModeLabels = new string[] { "Unity Android 环境信息", "自定义 Android 环境信息" };
            int prevEnvMode = ahpConf.ahpUseCustomEnv ? 1 : 0;
            int nextEnvMode = EditorGUILayout.Popup(prevEnvMode, ahpEnvModeLabels, GUILayout.Width(220));
            EditorGUILayout.LabelField(string.Empty);
            if (nextEnvMode != prevEnvMode)
            {
                ahpConf.ahpUseCustomEnv = nextEnvMode == 1;
                ahp.MarkDirty();
                ahpInitialized = false;
                InitAHPSettings(ahp);
                ahpInitialized = true;
                ahpLastJdkRootPath = ahpResolvedJdkPath;
                ahpLastEnvSnapshot = ahpConf.ahpUseCustomEnv
                    ? (ahpConf.ahpCustomJdkPath ?? "") + "|"
                        + (ahpConf.ahpCustomSdkPath ?? "") + "|"
                        + (ahpConf.ahpCustomGradlePath ?? "")
                    : "";
            }
            GUILayout.EndHorizontal();

            bool useCustomEnv = ahpConf.ahpUseCustomEnv;

            if (useCustomEnv)
            {
                string customJdkPath = (ahpConf.ahpCustomJdkPath ?? "").Trim();
                string jdkSummary;
                if (string.IsNullOrEmpty(customJdkPath))
                {
                    jdkSummary = "默认跟随 Unity Android 环境信息";
                }
                else if (!Directory.Exists(customJdkPath))
                {
                    jdkSummary = "路径无效，按 Unity 环境处理";
                }
                else if (!AHPPathUtils.IsValidJdkRoot(customJdkPath))
                {
                    jdkSummary = "路径无效，按 Unity 环境处理";
                }
                else if (!ahpCustomJdkEffective)
                {
                    jdkSummary = "";
                }
                else
                {
                    jdkSummary = string.IsNullOrEmpty(ahpJavaVersion)
                        ? "custom 已生效（最高优先级）"
                        : ahpJavaVersion;
                }

                DrawEnvPathRow("Java Home", ahpConf.ahpCustomJdkPath, true,
                    jdkSummary,
                    "选择 JDK 目录", (path) =>
                    {
                        ahpConf.ahpCustomJdkPath = path.Trim();
                        ahp.MarkDirty();
                        ahpInitialized = false;
                    });

                string customSdkPath = (ahpConf.ahpCustomSdkPath ?? "").Trim();
                string sdkSummary;
                if (string.IsNullOrEmpty(customSdkPath))
                {
                    sdkSummary = "默认跟随 Unity Android 环境信息";
                }
                else if (!Directory.Exists(customSdkPath))
                {
                    sdkSummary = "路径无效，按 Unity 环境处理";
                }
                else if (!ahpCustomSdkEffective)
                {
                    sdkSummary = "";
                }
                else if (ahpSdkValid)
                {
                    var parts = new List<string>();
                    if (ahpBuildToolsFound) parts.Add("build-tools: " + ahpBuildToolsVersion);
                    if (ahpPlatformsFound) parts.Add("target: " + ahpPlatformsVersion);
                    string detail = string.Join("  |  ", parts.ToArray());
                    sdkSummary = string.IsNullOrEmpty(detail)
                        ? "custom 已生效（最高优先级）"
                        : "custom 已生效（最高优先级） | " + detail;
                }
                else
                {
                    sdkSummary = "路径无效或未配置";
                }

                DrawEnvPathRow("Android SDK", ahpConf.ahpCustomSdkPath, true,
                    sdkSummary,
                    "选择 Android SDK 目录", (path) =>
                    {
                        ahpConf.ahpCustomSdkPath = path.Trim();
                        ahp.MarkDirty();
                        ahpInitialized = false;
                    });

                string customGradlePath = (ahpConf.ahpCustomGradlePath ?? "").Trim();
                string gradleSummary;
                if (string.IsNullOrEmpty(customGradlePath))
                {
                    gradleSummary = "默认跟随 Unity Android 环境信息";
                }
                else if (ahpCustomGradleEffective)
                {
                    gradleSummary = "custom 已生效（最高优先级）";
                }
                else if (ahpCustomGradleSkipReason == "same-as-unity")
                {
                    gradleSummary = "";
                }
                else if (ahpCustomGradleSkipReason == "invalid")
                {
                    gradleSummary = "路径无效，按 Unity 环境处理";
                }
                else
                {
                    gradleSummary = ahpGradleValid ? "已就绪（按 Unity 环境处理）" : "路径无效或未配置";
                }
                DrawEnvPathRow("Gradle", ahpConf.ahpCustomGradlePath, true,
                    gradleSummary,
                    "选择 Gradle 目录", (path) =>
                    {
                        ahpConf.ahpCustomGradlePath = path.Trim();
                        ahp.MarkDirty();
                        ahpInitialized = false;
                    });
            }
            else
            {
                // Unity 环境信息：只读展示，由 Unity Preferences → External Tools 统一配置。
                string displayJdkPath = ahpResolvedJdkPath;
                string displaySdkPath = ahpResolvedSdkPath;
                string displayGradlePath = ahpResolvedGradleSource;

                DrawEnvPathRow("Java Home", displayJdkPath, false,
                    ahpJavaVersion,
                    "选择 JDK 目录", null,
                    true,
                    () => RevealPathInFinder(displayJdkPath));

                string sdkSummary = "";
                if (ahpSdkValid)
                {
                    var parts = new List<string>();
                    if (ahpBuildToolsFound) parts.Add("build-tools: " + ahpBuildToolsVersion);
                    if (ahpPlatformsFound) parts.Add("target: " + ahpPlatformsVersion);
                    sdkSummary = string.Join("  |  ", parts.ToArray());
                }
                DrawEnvPathRow("Android SDK", displaySdkPath, false,
                    ahpSdkValid ? sdkSummary : "路径无效或未配置",
                    "选择 Android SDK 目录", null,
                    true,
                    () => RevealPathInFinder(displaySdkPath));

                DrawEnvPathRow("Gradle", displayGradlePath, false,
                    ahpGradleValid ? "已就绪" : "无可用 Gradle 来源（Unity 自带 / SDK 内置均未找到）",
                    "选择 Gradle 目录", null,
                    true,
                    () => RevealPathInFinder(ahpUnityGradlePath));
            }

            EditorGUILayout.Space(5);

            // ─── 导出模式下拉菜单 ───
            string[] ahpExportModeLabels = new string[] { "从 Unity 工程导出", "从已有 Android 工程导出" };
            GUILayout.BeginHorizontal();
            GUILayout.Space(10);
            GUILayout.Label("导出模式", GUILayout.Width(140));
            AHPExportMode prevExportMode = ahpConf.ahpExportMode;
            ahpConf.ahpExportMode = (AHPExportMode)EditorGUILayout.Popup(
                GUIContent.none, (int)ahpConf.ahpExportMode, ahpExportModeLabels);
            GUILayout.Space(10);
            GUILayout.EndHorizontal();

            // 同步 ahpUseExistingAndroidProject 以保持运行时逻辑兼容
            ahpConf.ahpUseExistingAndroidProject =
                ahpConf.ahpExportMode == AHPExportMode.FromExistingAndroidProject;

            if (prevExportMode != ahpConf.ahpExportMode)
            {
                ahp.MarkDirty();
            }

            // ─── 构建产物类型下拉菜单 ───
            string[] ahpBuildOutputLabels = new string[] { "wxapkg（微信插件包）", "AAB（Bundle，需自行解压出 apk 作为微信插件包）" };
            GUILayout.BeginHorizontal();
            GUILayout.Space(10);
            GUILayout.Label("构建产物", GUILayout.Width(140));
            AHPBuildOutput prevBuildOutput = ahpConf.ahpBuildOutput;
            ahpConf.ahpBuildOutput = (AHPBuildOutput)EditorGUILayout.Popup(
                GUIContent.none, (int)ahpConf.ahpBuildOutput, ahpBuildOutputLabels);
            GUILayout.Space(10);
            GUILayout.EndHorizontal();
            if (prevBuildOutput != ahpConf.ahpBuildOutput)
            {
                ahp.MarkDirty();
            }

            EditorGUILayout.Space(5);

            // ─── 切页内容：FromExistingAndroidProject 显示路径选择 ───
            if (ahpConf.ahpExportMode == AHPExportMode.FromExistingAndroidProject)
            {
                GUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
                GUILayout.Label("Android 工程路径", GUILayout.Width(140));
                var newPath = GUILayout.TextField(
                    ahpConf.ahpExistingAndroidProjectPath,
                    GUILayout.ExpandWidth(true));
                if (newPath != ahpConf.ahpExistingAndroidProjectPath)
                {
                    ahpConf.ahpExistingAndroidProjectPath = newPath.Trim();
                    ahp.MarkDirty();
                }
                if (GUILayout.Button("打开", GUILayout.Width(40)))
                {
                    if (!string.IsNullOrEmpty(ahpConf.ahpExistingAndroidProjectPath.Trim()))
                        EditorUtility.RevealInFinder(ahpConf.ahpExistingAndroidProjectPath);
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("选择", GUILayout.Width(40)))
                {
                    var path = EditorUtility.OpenFolderPanel("选择已有 Android 工程目录", "", "");
                    if (!string.IsNullOrEmpty(path))
                    {
                        ahpConf.ahpExistingAndroidProjectPath = path;
                        ahp.MarkDirty();
                    }
                    GUIUtility.ExitGUI();
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.Label("入口 Activity", GUILayout.Width(140));
            string expectedActivity = ahpConf.ahpExpectedMainActivityClassName ?? string.Empty;
            string nextExpectedActivity = EditorGUILayout.TextField(expectedActivity);
            if (!string.Equals(nextExpectedActivity, ahpConf.ahpExpectedMainActivityClassName,
                StringComparison.Ordinal))
            {
                ahpConf.ahpExpectedMainActivityClassName = nextExpectedActivity.Trim();
                ahp.MarkDirty();
            }
            GUILayout.EndHorizontal();

            EditorGUILayout.Space(10);

            // ─── 调试选项：缓存中间产物，便于排查问题 ───
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.Label("缓存 Gradle", GUILayout.Width(140));
            ahpConf.ahpCacheAndroidProject = EditorGUILayout.Toggle(ahpConf.ahpCacheAndroidProject);
            EditorGUILayout.LabelField("构建后保留 Gradle 中间工程，方便排错");
            GUILayout.EndHorizontal();

            EditorGUILayout.Space(10);

            // 仅导出 AHP 按钮（跳过 WebGL 构建，用于已有 WebGL 产物时单独重新构建 AHP 包）
            GUILayout.BeginHorizontal();
            GUILayout.Space(10);
            string ahpExportBtnLabel = ahpConf.ahpBuildOutput == AHPBuildOutput.Bundle
                ? "仅导出 AHP aab 包（跳过 WebGL）"
                : "仅导出 AHP wxapkg 包（跳过 WebGL）";
            if (GUILayout.Button(ahpExportBtnLabel, GUILayout.Height(25)))
            {
                ExportAHPGame(ahp);
                GUIUtility.ExitGUI();
            }
            GUILayout.Space(10);
            GUILayout.EndHorizontal();

            EditorGUILayout.Space(10);

            // 部署到真机折叠区（暂从 UI 屏蔽，保留实现待后续恢复）
            // OnSettingAHPDeploy();

            ahp.MarkDirty();
            ahp.SyncToSerialized();
        }

        private void InitAHPSettings(AHPSettingsProxy ahp)
        {
            if (ahp == null || ahp.Conf == null)
                return;

            WXProjectConf ahpConf = ahp.Conf;
            bool useCustomEnv = ahpConf.ahpUseCustomEnv;

            // 先解析 Unity Android 环境基线（用于 custom 默认值与有效覆盖判断）。
            ahpUnityJdkPath = AHPPathUtils.ResolveJdkRoot(
                out string unityJdkSource,
                out string unityJdkMissLog);
            ahpUnitySdkPath = AHPPathUtils.ResolveAndroidToolchain(
                AHPPathUtils.AndroidToolchain.SDK,
                null,
                AndroidToolsSettingsProxy.SdkRootPath,
                "ANDROID_SDK_ROOT",
                out string unitySdkSource);
            AHPProjectBuilder.TryResolveUnityGradleCommandForSettings(
                out ahpUnityGradlePath,
                out string unityGradleSource);

            // custom 默认值：跟随 Unity Android 环境信息（首次/空值场景）。
            if (useCustomEnv)
                EnsureAHPDefaultCustomPathsFromUnity(ahp);

            string customJdkPath = useCustomEnv ? (ahpConf.ahpCustomJdkPath ?? "").Trim() : "";
            string customSdkPath = useCustomEnv ? (ahpConf.ahpCustomSdkPath ?? "").Trim() : "";
            string customGradlePath = useCustomEnv ? (ahpConf.ahpCustomGradlePath ?? "").Trim() : "";

            // custom 有效判断：存在且不等于 Unity 环境信息。
            ahpCustomJdkEffective = useCustomEnv
                && AHPPathUtils.IsEffectiveCustomJdk(customJdkPath, ahpUnityJdkPath);
            ahpCustomSdkEffective = useCustomEnv
                && AHPPathUtils.IsEffectiveCustomDirectory(customSdkPath, ahpUnitySdkPath);

            ahpCustomGradleEffective = false;
            ahpCustomGradleSkipReason = "";

            // JDK：仅当 custom 有效时作为最高优先级，否则按 Unity 环境基线。
            string jdkRootPath = ahpCustomJdkEffective ? customJdkPath : ahpUnityJdkPath;
            ahpResolvedJdkPath = jdkRootPath ?? "";
            if (!string.IsNullOrEmpty(jdkRootPath) && Directory.Exists(jdkRootPath))
            {
                ahpJavaPath = AHPPathUtils.GetJavaExecutablePath(jdkRootPath);
                ahpJavaVersion = File.Exists(ahpJavaPath) ? "" : "未找到 java 可执行文件";
            }
            else
            {
                ahpJavaPath = "";
                ahpJavaVersion = useCustomEnv
                    ? "未找到 JDK（custom / AndroidExternalToolsSettings / env JAVA_HOME / Unity 自带 OpenJDK 均不可用）"
                    : "未找到 JDK（AndroidExternalToolsSettings / env JAVA_HOME / Unity 自带 OpenJDK 均不可用）";
            }

            // Validate SDK path and sub-directories
            string sdkPath = ahpCustomSdkEffective ? customSdkPath : ahpUnitySdkPath;
            ahpResolvedSdkPath = sdkPath ?? "";
            ahpSdkValid = !string.IsNullOrEmpty(sdkPath) && Directory.Exists(sdkPath);

            if (ahpSdkValid)
            {
                // Check build-tools (aapt, etc.)
                string buildToolsDir = Path.Combine(sdkPath, "build-tools");
                ahpBuildToolsFound = false;
                ahpBuildToolsVersion = "";
                if (Directory.Exists(buildToolsDir))
                {
                    var btDirs = Directory.GetDirectories(buildToolsDir);
                    if (btDirs.Length > 0)
                    {
                        ahpBuildToolsFound = true;
                        // Pick the latest version directory name
                        Array.Sort(btDirs);
                        ahpBuildToolsVersion = Path.GetFileName(btDirs[btDirs.Length - 1]);
                    }
                }

                // Check platforms/android-* (target API)
                string platformsDir = Path.Combine(sdkPath, "platforms");
                ahpPlatformsFound = false;
                ahpPlatformsVersion = "";
                if (Directory.Exists(platformsDir))
                {
                    var platDirs = Directory.GetDirectories(platformsDir, "android-*");
                    if (platDirs.Length > 0)
                    {
                        ahpPlatformsFound = true;
                        Array.Sort(platDirs);
                        ahpPlatformsVersion = Path.GetFileName(platDirs[platDirs.Length - 1]);
                    }
                }
            }
            else
            {
                ahpBuildToolsFound = false;
                ahpBuildToolsVersion = "";
                ahpPlatformsFound = false;
                ahpPlatformsVersion = "";
            }

            // Validate Gradle path.
            if (useCustomEnv)
            {
                ahpCustomGradleEffective = AHPProjectBuilder.TryResolveEffectiveCustomGradleForSettings(
                    customGradlePath,
                    ahpUnityGradlePath,
                    out string customGradleCommand,
                    out string customGradleSource,
                    out string skipReason);
                ahpCustomGradleSkipReason = skipReason ?? "";

                if (ahpCustomGradleEffective)
                {
                    ahpGradleValid = true;
                    ahpResolvedGradleSource = customGradleSource + ": " + customGradleCommand;
                }
                else
                {
                    ahpGradleValid = AHPProjectBuilder.IsGradleSourceAvailableForSettings(out string fallbackGradleSource);
                    ahpResolvedGradleSource = fallbackGradleSource ?? "";
                }
            }
            else
            {
                // Gradle 来源链：反映构建期真实来源（Unity 内置 gradle 可执行 / AHP SDK offline dist），
                // 而非仅 AndroidExternalToolsSettings.gradlePath——后者常为空但构建仍可成功。
                ahpGradleValid = AHPProjectBuilder.IsGradleSourceAvailableForSettings(out string gradleSource);
                ahpResolvedGradleSource = gradleSource ?? "";
            }

            string resolvedJdkSource = ahpCustomJdkEffective ? "custom" : unityJdkSource;
            string resolvedSdkSource = ahpCustomSdkEffective ? "custom" : unitySdkSource;
            Debug.Log("[AHPSettings][ENV] mode=" + (useCustomEnv ? "custom" : "unity")
                + ", JDK source=" + (string.IsNullOrEmpty(resolvedJdkSource) ? "none" : resolvedJdkSource)
                + ", root='" + ahpResolvedJdkPath
                + "', java='" + ahpJavaPath
                + "', valid=" + (!string.IsNullOrEmpty(ahpJavaPath) && File.Exists(ahpJavaPath))
                + (string.IsNullOrEmpty(unityJdkMissLog) ? "" : ", fallbackSkipped='" + unityJdkMissLog + "'"));
            Debug.Log("[AHPSettings][ENV] Android SDK source="
                + (string.IsNullOrEmpty(resolvedSdkSource) ? "none" : resolvedSdkSource)
                + ", root='" + ahpResolvedSdkPath
                + "', valid=" + ahpSdkValid
                + ", buildTools=" + (ahpBuildToolsFound ? ahpBuildToolsVersion : "none")
                + ", platform=" + (ahpPlatformsFound ? ahpPlatformsVersion : "none"));
            Debug.Log("[AHPSettings][ENV] Gradle source/path='"
                + (string.IsNullOrEmpty(ahpResolvedGradleSource) ? "none" : ahpResolvedGradleSource)
                + "', valid=" + ahpGradleValid
                + ", customEffective=" + ahpCustomGradleEffective
                + ", unityBaseline='" + (string.IsNullOrEmpty(unityGradleSource) ? "none" : unityGradleSource)
                + "'");

            // 异步扫描 ADB 设备（真机部署入口已从 UI 屏蔽，暂不扫描）
            // _ = AHPRefreshDevices();
        }

        private void EnsureAHPDefaultCustomPathsFromUnity(AHPSettingsProxy ahp)
        {
            if (ahp == null || ahp.Conf == null)
                return;

            WXProjectConf ahpConf = ahp.Conf;

            string unityJdk = ahpUnityJdkPath;
            if (string.IsNullOrEmpty(unityJdk))
                unityJdk = AHPPathUtils.ResolveJdkRoot(out _, out _);

            string unitySdk = ahpUnitySdkPath;
            if (string.IsNullOrEmpty(unitySdk))
            {
                unitySdk = AHPPathUtils.ResolveAndroidToolchain(
                    AHPPathUtils.AndroidToolchain.SDK,
                    null,
                    AndroidToolsSettingsProxy.SdkRootPath,
                    "ANDROID_SDK_ROOT");
            }

            string unityGradle = ahpUnityGradlePath;
            if (string.IsNullOrEmpty(unityGradle))
                AHPProjectBuilder.TryResolveUnityGradleCommandForSettings(out unityGradle, out _);

            bool changed = false;
            if (string.IsNullOrWhiteSpace(ahpConf.ahpCustomJdkPath) && !string.IsNullOrEmpty(unityJdk))
            {
                ahpConf.ahpCustomJdkPath = unityJdk;
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(ahpConf.ahpCustomSdkPath) && !string.IsNullOrEmpty(unitySdk))
            {
                ahpConf.ahpCustomSdkPath = unitySdk;
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(ahpConf.ahpCustomGradlePath) && !string.IsNullOrEmpty(unityGradle))
            {
                ahpConf.ahpCustomGradlePath = unityGradle;
                changed = true;
            }

            if (changed)
                ahp.MarkDirty();
        }

        /// <summary>
        /// Draw an environment path row: label + readonly path TextField + optional "..." picker button.
        /// Below the path, shows a summary info line (e.g. Java version, SDK tools version).
        /// </summary>
        private void DrawEnvPathRow(string label, string path, bool editable, string infoText,
            string folderPanelTitle, System.Action<string> onPathSelected,
            bool showBrowseButton = false, System.Action onReadonlyBrowse = null)
        {
            // Path row
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.Label(label, GUILayout.Width(140));
            GUI.enabled = false;
            bool hasBrowseButton = editable || showBrowseButton;
            float textFieldWidth = hasBrowseButton
                ? EditorGUIUtility.currentViewWidth - 245
                : EditorGUIUtility.currentViewWidth - 195;
            EditorGUILayout.TextField(path ?? "", GUILayout.MaxWidth(textFieldWidth));
            GUI.enabled = true;
            if (hasBrowseButton)
            {
                if (!editable && onReadonlyBrowse == null)
                {
                    GUI.enabled = false;
                }
                if (GUILayout.Button("...", GUILayout.Width(30)))
                {
                    if (editable)
                    {
                        string selected = EditorUtility.OpenFolderPanel(folderPanelTitle, path ?? "", "");
                        if (!string.IsNullOrEmpty(selected))
                        {
                            onPathSelected?.Invoke(selected);
                        }
                    }
                    else
                    {
                        onReadonlyBrowse?.Invoke();
                    }
                    GUIUtility.ExitGUI();
                }
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();

            // Info summary line (indented, smaller text)
            if (!string.IsNullOrEmpty(infoText))
            {
                GUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
                EditorGUILayout.LabelField(string.Empty, GUILayout.Width(140));
                GUIStyle infoStyle = new GUIStyle(EditorStyles.miniLabel);
                infoStyle.normal.textColor = Color.gray;
                GUILayout.Label(infoText, infoStyle);
                GUILayout.EndHorizontal();
            }
        }

        private void RevealPathInFinder(string rawPath)
        {
            string candidate = ExtractExistingPath(rawPath);
            if (!string.IsNullOrEmpty(candidate))
            {
                EditorUtility.RevealInFinder(candidate);
            }
        }

        private string ExtractExistingPath(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath))
                return null;

            string trimmed = rawPath.Trim();
            if (File.Exists(trimmed) || Directory.Exists(trimmed))
                return trimmed;

            int sourceSeparator = trimmed.IndexOf(": ");
            if (sourceSeparator >= 0 && sourceSeparator + 2 < trimmed.Length)
            {
                string suffixPath = trimmed.Substring(sourceSeparator + 2).Trim();
                if (File.Exists(suffixPath) || Directory.Exists(suffixPath))
                    return suffixPath;
            }

            string tokenPath = ExtractLeadingToken(trimmed);
            if (!string.IsNullOrEmpty(tokenPath)
                && (File.Exists(tokenPath) || Directory.Exists(tokenPath)))
            {
                return tokenPath;
            }

            return null;
        }

        private string ExtractLeadingToken(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;

            string trimmed = text.Trim();
            if (trimmed.Length == 0)
                return null;

            if (trimmed[0] == '"')
            {
                int quoteEnd = trimmed.IndexOf('"', 1);
                if (quoteEnd > 1)
                    return trimmed.Substring(1, quoteEnd - 1);
            }

            int spaceIndex = trimmed.IndexOf(' ');
            return spaceIndex > 0 ? trimmed.Substring(0, spaceIndex) : trimmed;
        }

        private void ExportAHPGame(AHPSettingsProxy ahp)
        {
            string appId = getDataInput("appid");
            if (string.IsNullOrEmpty(appId))
            {
                EditorUtility.DisplayDialog("错误", "请在基本信息中填写游戏 AppId", "确定");
                return;
            }

            if (string.IsNullOrEmpty(ahpJavaPath))
            {
                EditorUtility.DisplayDialog("错误", "未找到可用 JDK（请设置环境变量 JAVA_HOME，或确保当前 Unity 已安装 Android Build Support 自带的 OpenJDK）", "确定");
                return;
            }

            if (ahp != null && ahp.IsProfileBound && ahp.Conf != null)
            {
                // BuildProfile 面板：先落到当前 profile，再临时挂到全局 config 上执行导出，结束后还原
                ahp.SyncToSerialized();
                saveData(ahp.ProfileSerializedObject, ahp.MiniGameProperty);

                var globalConfig = UnityUtil.GetEditorConf();
                var savedProjectConf = globalConfig.ProjectConf;
                try
                {
                    globalConfig.ProjectConf = ahp.Conf;
                    string profileZipPath = WXConvertCore.ExportAHP();
                    if (!string.IsNullOrEmpty(profileZipPath))
                    {
                        ahpLocalWxapkgPath = profileZipPath;
                    }
                }
                finally
                {
                    globalConfig.ProjectConf = savedProjectConf;
                }
                return;
            }

            // legacy 面板：saveData() 把 UI 字段落到 config.ProjectConf，ExportAHP 直接读
            this.saveData();

            string zipPath = WXConvertCore.ExportAHP();
            if (!string.IsNullOrEmpty(zipPath))
            {
                ahpLocalWxapkgPath = zipPath;
            }
        }

        private void OnSettingAHPDeploy()
        {
            ahpShowDeployOptions = EditorGUILayout.Foldout(ahpShowDeployOptions, "部署到真机");
            if (!ahpShowDeployOptions)
            {
                return;
            }

            EditorGUILayout.Space(5);

            // 目标设备选择
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.Label("目标设备", GUILayout.Width(140));
            if (ahpDeviceIds != null && ahpDeviceIds.Count > 0)
            {
                ahpSelectedIndex = EditorGUILayout.Popup(ahpSelectedIndex, ahpDeviceIds.ToArray(), GUILayout.MaxWidth(EditorGUIUtility.currentViewWidth - 295));
                if (ahpSelectedIndex >= 0 && ahpSelectedIndex < ahpDeviceIds.Count)
                {
                    ahpSelectedDeviceId = ahpDeviceIds[ahpSelectedIndex];
                }
                else
                {
                    ahpSelectedIndex = 0;
                    ahpSelectedDeviceId = ahpDeviceIds[0];
                }
            }
            else
            {
                EditorGUILayout.Popup(0, new string[] { "未检测到安卓设备" }, GUILayout.MaxWidth(EditorGUIUtility.currentViewWidth - 295));
            }
            if (GUILayout.Button("刷新", GUILayout.Width(60)))
            {
                _ = AHPRefreshDevices();
            }
            GUILayout.EndHorizontal();

            EditorGUILayout.Space(5);

            // wxapkg 路径选择
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.Label("wxapkg 路径", GUILayout.Width(140));
            GUI.enabled = false;
            ahpLocalWxapkgPath = EditorGUILayout.TextField(ahpLocalWxapkgPath, GUILayout.MaxWidth(EditorGUIUtility.currentViewWidth - 245));
            GUI.enabled = true;
            if (GUILayout.Button("...", GUILayout.Width(30)))
            {
                string path = EditorUtility.OpenFilePanel("请选择 wxapkg 路径", ahpLocalWxapkgPath, "wxapkg");
                if (!string.IsNullOrEmpty(path))
                {
                    if (path.EndsWith(".wxapkg", StringComparison.OrdinalIgnoreCase))
                    {
                        ahpLocalWxapkgPath = path;
                    }
                    else
                    {
                        EditorUtility.DisplayDialog("错误", "请选择打包好的 wxapkg 文件", "确定");
                    }
                }
                GUIUtility.ExitGUI();
            }
            GUILayout.EndHorizontal();

            EditorGUILayout.Space(5);

            // push / 清除按钮
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            if (GUILayout.Button("push 游戏包到真机", GUILayout.Height(25)))
            {
                AHPPushWxapkg();
            }
            if (GUILayout.Button("清除旧游戏包", GUILayout.Height(25)))
            {
                AHPClearOldWxapkg();
            }
            EditorGUILayout.LabelField(string.Empty, GUILayout.Width(10));
            GUILayout.EndHorizontal();
        }

        private async Task AHPRefreshDevices()
        {
            ahpDeviceIds = await UnityUtil.GetConnectedDeviceIds(AHPPathUtils.GetADBPath());
        }

        private void AHPPushWxapkg()
        {
            if (string.IsNullOrEmpty(ahpLocalWxapkgPath))
            {
                EditorUtility.DisplayDialog("错误", "请选择安卓高性能小游戏路径 (plugin.wxapkg)", "确定");
                return;
            }

            if (string.IsNullOrEmpty(ahpSelectedDeviceId))
            {
                EditorUtility.DisplayDialog("错误", "请选择安卓设备", "确定");
                return;
            }

            string adbPath = AHPPathUtils.GetADBPath();
            UnityUtil.RunCmdWithCallback(adbPath, "-s " + ahpSelectedDeviceId + " push \"" + ahpLocalWxapkgPath + "\" /sdcard/Android/data/com.tencent.mm/cache/", "", (int code, string result) =>
            {
                if (code == 0)
                {
                    Debug.Log("小游戏包已推送到设备目录下: /sdcard/Android/data/com.tencent.mm/cache/");
                    UnityUtil.RunCmdWithCallback(adbPath, "-s " + ahpSelectedDeviceId + " shell am force-stop com.tencent.mm.minigame.host", "", (int innerCode, string innerResult) =>
                    {
                        // force-stop 后不再自动启动
                    });
                }
                else if (code == 1)
                {
                    Debug.LogError("推送小游戏包失败：" + result);
                }
                else if (code == 2)
                {
                    Debug.Log("推送小游戏包：" + result);
                }
            });
        }

        private void AHPClearOldWxapkg()
        {
            if (string.IsNullOrEmpty(ahpSelectedDeviceId))
            {
                EditorUtility.DisplayDialog("错误", "请选择安卓设备", "确定");
                return;
            }

            string adbPath = AHPPathUtils.GetADBPath();
            UnityUtil.RunCmdWithCallback(adbPath, "-s " + ahpSelectedDeviceId + " shell am force-stop com.tencent.mm.minigame.host", "", (int code, string result) =>
            {
                if (code == 0)
                {
                    UnityUtil.RunCmdWithCallback(adbPath, "-s " + ahpSelectedDeviceId + " shell rm -rf \"/data/local/tmp/*plugin*.wxapkg\"", "", (int innerCode, string innerResult) =>
                    {
                        if (innerCode == 1)
                        {
                            Debug.LogError("清除小游戏包失败：" + innerResult);
                        }
                        else if (innerCode == 0)
                        {
                            Debug.Log("清除小游戏包完成" + innerResult);
                        }
                    });
                }
            });
        }
    }
}
