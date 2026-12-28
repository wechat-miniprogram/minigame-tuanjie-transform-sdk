#if UNITY_WEBGL || WEIXINMINIGAME || UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.EventSystems;
using UnityEngine.UI;
#endif

namespace WeChatWASM
{
    /// <summary>
    /// PC 微信小游戏侧屏（分屏渲染）API（wxweb/design#13422）。
    /// 游戏侧屏相机输出 RT，本 API 绑定后由基础库登记给内核持续拷贝，绑定成功主动展开副屏。
    /// 输入与模式/尺寸事件经隐藏驱动每帧轮询并经静态事件分发，游戏侧零组件零轮询。
    ///
    /// 使用：
    /// <code>
    /// WXSideScreen.Bind(sideRT);                          // 一行绑定（Editor 自动挂预览替身）
    /// WXSideScreen.TouchDown += (x, y) => { /* 命中/拾取 */ };
    /// </code>
    ///
    /// 事件坐标统一为 RT 像素（左上原点、y 向下），Editor 预览与真机语义完全一致。
    /// 订阅建议成对解除（OnEnable/OnDisable），防悬挂。
    /// 底层 <see cref="PollTouch"/> 保留给自定义驱动/合帧策略的高级用法，日常接入不碰。
    /// </summary>
    public static class WXSideScreen
    {
        const float EditorPreviewWidth = 300f;

#if UNITY_WEBGL || WEIXINMINIGAME
        [DllImport("__Internal")] static extern int WX_SideScreen_IsSupported();
        [DllImport("__Internal")] static extern void WX_SideScreen_Create(int w, int h);
        [DllImport("__Internal")] static extern int WX_SideScreen_GetSize(int[] outSize);
        [DllImport("__Internal")] static extern void WX_SideScreen_Resize(int w, int h);
        [DllImport("__Internal")] static extern void WX_SideScreen_Bind(int texId, int flipY, int premultipliedAlpha, int opaque, int clearOnUnbind);
        [DllImport("__Internal")] static extern void WX_SideScreen_Show();
        [DllImport("__Internal")] static extern void WX_SideScreen_Hide();
        [DllImport("__Internal")] static extern void WX_SideScreen_Unbind();
        [DllImport("__Internal")] static extern void WX_SideScreen_Destroy();
        [DllImport("__Internal")] static extern int WX_SideScreen_PollEvent(float[] outEvent);
        [DllImport("__Internal")] static extern int WX_SideScreen_PollKey(byte[] outKey, int capacity);
#endif

        static readonly float[] eventBuf = new float[5];
        static readonly byte[] keyBuf = new byte[256];
        static readonly int[] sizeBuf = new int[2];
        static Action<float, float> _touchDown, _touchMove, _touchUp, _hover;
        static Action<float, float, float, float> _wheel;
        static Action<string, string> _keyDown, _keyUp;
        static Action<int, int> _sizeChanged;
        static Action<bool> _modeChanged;
        internal static RenderTexture boundRT;
        internal static int boundPtr;
        static bool created;
        static int createdWidth, createdHeight;
        static bool unsupportedWarned;
        static WXSideScreenRunner runner;

        /// <summary>平台建议的 RT 像素尺寸，随 SizeChanged 更新；未创建时为 0</summary>
        public static int SuggestedWidth { get; private set; }
        public static int SuggestedHeight { get; private set; }

        /// <summary>副屏是否处于 external 展开态</summary>
        public static bool IsExpanded { get; private set; }

        /// <summary>
        /// 侧屏能力探测。Editor 恒 true（预览替身）；真机读 wx.env.isSupportSideScreen 能力位
        /// （PC 看内核桥，iOS 调试链路，基础库 onReady 后生效）。
        /// </summary>
        public static bool IsSupported
        {
            get
            {
#if UNITY_EDITOR
                return true;
#elif UNITY_WEBGL || WEIXINMINIGAME
                return WX_SideScreen_IsSupported() == 1;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// 绑定侧屏 RT（幂等：首次内部 create，尺寸变化内部 resize）。
        /// bind 后默认 inline 不展开，需主动 <see cref="Open"/> 才显示副屏。
        /// attributes 透传基础库纹理属性：flipY 默认 true（Unity RT 为 bottom-up）。
        /// Editor 下自动挂预览替身（Game 视图右侧 RawImage，三相输入语义与真机一致）。
        /// RT 重建后无需手动重绑：SDK 每帧检测 native 纹理指针变化自动重绑。
        /// </summary>
        public static void Bind(RenderTexture rt, bool flipY = true, bool premultipliedAlpha = false, bool opaque = false, bool clearOnUnbind = false)
        {
            if (rt == null)
            {
                Debug.LogError("[WXSideScreen] Bind: rt is null");
                return;
            }
            boundRT = rt;
#if UNITY_EDITOR
            AttachEditorPreview(rt);
#elif UNITY_WEBGL || WEIXINMINIGAME
            if (!IsSupported)
            {
                // 能力位 onReady 前默认为 false，Runner 会周期重试直到生效；警告只打一次防刷屏
                if (!unsupportedWarned)
                {
                    unsupportedWarned = true;
                    Debug.LogWarning("[WXSideScreen] 当前环境不支持侧屏（非 PC 微信或基础库版本过低），侧屏 API 静默降级");
                }
                return;
            }
            if (!created)
            {
                WX_SideScreen_Create(rt.width, rt.height);
                created = true;
                RefreshSuggestedSize();
            }
            else if (rt.width != createdWidth || rt.height != createdHeight)
            {
                // 尺寸变化通常伴随 RT 重建：底层 resize 后清空纹理绑定，下方重新 bind
                WX_SideScreen_Resize(rt.width, rt.height);
            }
            createdWidth = rt.width;
            createdHeight = rt.height;
            // WebGL 上 GetNativeTexturePtr 返回 Emscripten GL.textures 下标（真机实证）
            boundPtr = (int)rt.GetNativeTexturePtr();
            WX_SideScreen_Bind(boundPtr, flipY ? 1 : 0, premultipliedAlpha ? 1 : 0, opaque ? 1 : 0, clearOnUnbind ? 1 : 0);
#endif
            EnsureRunner();
        }

        /// <summary>调整副屏尺寸档（需在已绑定后调用，调用方随后重建 RT 并重新 Bind）</summary>
        public static void Resize(int width, int height)
        {
#if !UNITY_EDITOR && (UNITY_WEBGL || WEIXINMINIGAME)
            if (!created || width <= 0 || height <= 0) return;
            createdWidth = width;
            createdHeight = height;
            WX_SideScreen_Resize(width, height);
#endif
        }

        static void RefreshSuggestedSize()
        {
#if !UNITY_EDITOR && (UNITY_WEBGL || WEIXINMINIGAME)
            if (WX_SideScreen_GetSize(sizeBuf) != 1) return;
            SuggestedWidth = sizeBuf[0];
            SuggestedHeight = sizeBuf[1];
#endif
        }

        /// <summary>展开副屏（external）；Bind 后默认收起，需主动调用</summary>
        public static void Open()
        {
#if UNITY_EDITOR
            if (editorPreview != null) editorPreview.gameObject.SetActive(true);
#elif UNITY_WEBGL || WEIXINMINIGAME
            WX_SideScreen_Show();
#endif
        }

        /// <summary>收起副屏（inline，保留 RT 与实例）</summary>
        public static void Close()
        {
#if UNITY_EDITOR
            if (editorPreview != null) editorPreview.gameObject.SetActive(false);
#elif UNITY_WEBGL || WEIXINMINIGAME
            WX_SideScreen_Hide();
#endif
        }

        /// <summary>Open 的别名，对齐基础库 show() 命名</summary>
        public static void Show()
        {
            Open();
        }

        /// <summary>Close 的别名，对齐基础库 hide() 命名</summary>
        public static void Hide()
        {
            Close();
        }

        /// <summary>解绑（侧屏保留最后一帧画面）</summary>
        public static void Unbind()
        {
#if !UNITY_EDITOR && (UNITY_WEBGL || WEIXINMINIGAME)
            WX_SideScreen_Unbind();
#endif
        }

        /// <summary>销毁侧屏（释放 FBO、移除 canvas、解绑输入事件、恢复窗口）</summary>
        public static void Destroy()
        {
#if !UNITY_EDITOR && (UNITY_WEBGL || WEIXINMINIGAME)
            WX_SideScreen_Destroy();
            created = false;
#endif
            boundRT = null;
            boundPtr = 0;
            createdWidth = createdHeight = 0;
            SuggestedWidth = SuggestedHeight = 0;
            IsExpanded = false;
            unsupportedWarned = false;
#if UNITY_EDITOR
            if (editorPreview != null)
            {
                UnityEngine.Object.Destroy(editorPreview.canvas.gameObject);
                editorPreview = null;
            }
#endif
        }

        /// <summary>侧屏按下（RT 像素坐标，左上原点、y 向下）</summary>
        public static event Action<float, float> TouchDown
        {
            add { _touchDown += value; EnsureRunner(); }
            remove { _touchDown -= value; }
        }

        /// <summary>侧屏拖拽移动（仅按住期间上报）</summary>
        public static event Action<float, float> TouchMove
        {
            add { _touchMove += value; EnsureRunner(); }
            remove { _touchMove -= value; }
        }

        /// <summary>侧屏抬起</summary>
        public static event Action<float, float> TouchUp
        {
            add { _touchUp += value; EnsureRunner(); }
            remove { _touchUp -= value; }
        }

        /// <summary>平台建议 RT 尺寸档变化（窗口拖动停下后触发），游戏据此重建 RT 再 Bind</summary>
        public static event Action<int, int> SizeChanged
        {
            add { _sizeChanged += value; EnsureRunner(); }
            remove { _sizeChanged -= value; }
        }

        /// <summary>显示模式切换（true=external 展开，false=inline 收起）</summary>
        public static event Action<bool> ModeChanged
        {
            add { _modeChanged += value; EnsureRunner(); }
            remove { _modeChanged -= value; }
        }

        /// <summary>副屏滚轮（RT 像素坐标 + deltaX/deltaY）</summary>
        public static event Action<float, float, float, float> Wheel
        {
            add { _wheel += value; EnsureRunner(); }
            remove { _wheel -= value; }
        }

        /// <summary>副屏悬停（RT 像素坐标，非拖拽移动）</summary>
        public static event Action<float, float> Hover
        {
            add { _hover += value; EnsureRunner(); }
            remove { _hover -= value; }
        }

        /// <summary>键盘按下（window 全局捕获，key 与 code）</summary>
        public static event Action<string, string> KeyDown
        {
            add { _keyDown += value; EnsureRunner(); }
            remove { _keyDown -= value; }
        }

        /// <summary>键盘抬起（window 全局捕获，key 与 code）</summary>
        public static event Action<string, string> KeyUp
        {
            add { _keyUp += value; EnsureRunner(); }
            remove { _keyUp -= value; }
        }

        /// <summary>
        /// 轮询侧屏输入事件，每次调用出队一条（高级用法：自定义驱动/合帧策略时直接消费）。
        /// 队列空返回 false；同帧多条（如 down+up）循环调用直至 false 全部取走。
        /// 日常接入用静态事件即可，勿与事件混用（两处消费互抢队列，事件会缺条）。
        /// phase：0=down 1=move 2=up；其余事件在轮询时顺带分发。
        /// </summary>
        public static bool PollTouch(out float x, out float y, out int phase)
        {
            x = 0f;
            y = 0f;
            phase = 0;
#if !UNITY_EDITOR && (UNITY_WEBGL || WEIXINMINIGAME)
            while (WX_SideScreen_PollEvent(eventBuf) == 1)
            {
                var type = (int)eventBuf[0];
                if (type <= 2)
                {
                    x = eventBuf[1];
                    y = eventBuf[2];
                    phase = type;
                    return true;
                }
                DispatchNonTouch(type, eventBuf[1], eventBuf[2], eventBuf[3], eventBuf[4]);
            }
#endif
            return false;
        }

        internal static void DispatchTouch(float x, float y, int phase)
        {
            switch (phase)
            {
                case 0: _touchDown?.Invoke(x, y); break;
                case 1: _touchMove?.Invoke(x, y); break;
                case 2: _touchUp?.Invoke(x, y); break;
            }
        }

        static void DispatchNonTouch(int type, float a, float b, float c, float d)
        {
            if (type == 3)
            {
                SuggestedWidth = (int)a;
                SuggestedHeight = (int)b;
                _sizeChanged?.Invoke(SuggestedWidth, SuggestedHeight);
            }
            else if (type == 4)
            {
                IsExpanded = a > 0.5f;
                _modeChanged?.Invoke(IsExpanded);
            }
            else if (type == 5)
            {
                _wheel?.Invoke(a, b, c, d);
            }
            else if (type == 6)
            {
                _hover?.Invoke(a, b);
            }
            else if (type == 7 || type == 8)
            {
                DispatchKey(type);
            }
        }

        static void DispatchKey(int type)
        {
#if !UNITY_EDITOR && (UNITY_WEBGL || WEIXINMINIGAME)
            var len = WX_SideScreen_PollKey(keyBuf, keyBuf.Length);
            if (len <= 1) return;
            var sep = Array.IndexOf(keyBuf, (byte)0, 0, len - 1);
            if (sep < 0) return;
            var key = Encoding.UTF8.GetString(keyBuf, 0, sep);
            var code = Encoding.UTF8.GetString(keyBuf, sep + 1, len - sep - 2);
            if (type == 7) _keyDown?.Invoke(key, code);
            else _keyUp?.Invoke(key, code);
#endif
        }

        static void EnsureRunner()
        {
            if (runner != null) return;
            var go = new GameObject("WXSideScreenRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            runner = go.AddComponent<WXSideScreenRunner>();
        }

#if UNITY_EDITOR
        static RawImage editorPreview;

        /// <summary>
        /// Editor 预览替身：Screen Space - Overlay Canvas 上的 RawImage 挂 RT，
        /// 三相输入经 <see cref="WXSideScreenPreviewHandler"/> 模拟并走与真机相同的
        /// DispatchTouch——同一套事件处理代码通吃 Editor/真机。
        /// </summary>
        static void AttachEditorPreview(RenderTexture rt)
        {
            if (editorPreview != null)
            {
                // 幂等：仅刷新纹理与比例（RT 尺寸变化场景）
                editorPreview.texture = rt;
                var r = editorPreview.rectTransform;
                r.sizeDelta = new Vector2(EditorPreviewWidth, EditorPreviewWidth * rt.height / rt.width);
                return;
            }

            var canvasGo = new GameObject("WXSideScreenEditorPreviewCanvas");
            UnityEngine.Object.DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            // GraphicRaycaster 是 UI 点击判定执行者，缺它 EventSystem 空转（真机实锤）
            canvasGo.AddComponent<GraphicRaycaster>();

            var imgGo = new GameObject("SideScreenPreview");
            imgGo.transform.SetParent(canvasGo.transform, false);
            var img = imgGo.AddComponent<RawImage>();
            img.texture = rt;

            var rect = img.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-24f, 0f);
            rect.sizeDelta = new Vector2(EditorPreviewWidth, EditorPreviewWidth * rt.height / rt.width);

            // UGUI 事件分发依赖 EventSystem，空场景没人建则点击零反应（真机实锤）
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<StandaloneInputModule>();
            }

            var handler = imgGo.AddComponent<WXSideScreenPreviewHandler>();
            handler.onSideTouch = DispatchTouch;
            editorPreview = img;
            Debug.Log("[WXSideScreen] Editor 预览替身已挂载（Game 视图右侧，三相输入语义与真机一致）");
        }
#endif
    }

    /// <summary>
    /// 隐藏驱动（DontDestroyOnLoad，首个事件订阅或首次 Bind 时创建）：
    /// 每帧拉干事件队列并经静态事件分发；同时检测 RT 重建自动重绑（游戏无感）。
    /// </summary>
    internal class WXSideScreenRunner : MonoBehaviour
    {
        void Update()
        {
#if !UNITY_EDITOR && (UNITY_WEBGL || WEIXINMINIGAME)
            // RT 重建自动重绑：native 纹理指针变化即重绑
            var rt = WXSideScreen.boundRT;
            if (rt != null && rt.IsCreated())
            {
                var ptr = (int)rt.GetNativeTexturePtr();
                if (ptr != 0 && ptr != WXSideScreen.boundPtr)
                {
                    var oldPtr = WXSideScreen.boundPtr;
                    WXSideScreen.Bind(rt);
                    // oldPtr=0 表示上次绑定未生效仍在等能力位，不算 RT 重建
                    if (oldPtr != 0) Debug.Log($"[WXSideScreen] RT 重建，已自动重绑（ptr {oldPtr} → {ptr}）");
                }
            }
#endif
            // 拉干队列：同帧多条 touch 与 size/mode 事件均需消费
            while (WXSideScreen.PollTouch(out var x, out var y, out var phase))
            {
                WXSideScreen.DispatchTouch(x, y, phase);
            }
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// Editor 预览三相流处理器。接口实现而非 EventTrigger：
    /// EventTrigger 每次事件遍历 trigger 列表并匹配 eventID，纯重量级；
    /// 预览替身为代码构建，无「免写脚本类」诉求。
    /// UGUI 自带按压跟踪（pointerPress），拖出预览区松手也能收到 up，无 DOM capture 问题。
    /// </summary>
    internal class WXSideScreenPreviewHandler : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        internal Action<float, float, int> onSideTouch;
        RawImage img;
        Canvas canvas;

        void Awake()
        {
            img = GetComponent<RawImage>();
            canvas = GetComponentInParent<Canvas>();
        }

        public void OnPointerDown(PointerEventData e) => Emit(e, 0);
        public void OnDrag(PointerEventData e) => Emit(e, 1);
        public void OnPointerUp(PointerEventData e) => Emit(e, 2);

        // 屏幕点 → RawImage 局部点（相对 pivot）→ RT 像素（左上原点、y 向下）。
        // 与真机换算数学结构一致：clientX/Y − canvas 视口偏移 × (rt尺寸/canvas CSS尺寸)。
        // pivot 必须参与换算（预览 pivot=(1,0.5)，写死 0.5 会系统性偏移 rectW/2，真机实锤）
        void Emit(PointerEventData e, int phase)
        {
            if (onSideTouch == null || img == null || img.texture == null) return;
            var rect = img.rectTransform;
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, e.position, cam, out var local)) return;
            var w = rect.rect.width;
            var h = rect.rect.height;
            var rt = (RenderTexture)img.texture;
            onSideTouch(
                (local.x + w * rect.pivot.x) * rt.width / w,
                (h * rect.pivot.y - local.y) * rt.height / h,
                phase);
        }
    }
#endif
}
#endif
