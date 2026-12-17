// 与 WX.cs 保持一致的平台保护：wx-runtime*.dll 在 iOS / Standalone 下被禁用
#if UNITY_WEBGL || WEIXINMINIGAME || UNITY_EDITOR || UNITY_ANDROID
namespace WeChatWASM
{
    /// <summary>
    /// WX 类 AHP 相关静态门面
    /// AHP（UNITY_ANDROID && !UNITY_EDITOR）下方能真正发请求；其他平台直接返回 null 并输出一次警告。
    /// </summary>
    public partial class WX
    {
#if !(UNITY_ANDROID && !UNITY_EDITOR)
        private static bool _ahpHintShown = false;
        private static void EnvHint()
        {
            if (_ahpHintShown) return;
            _ahpHintShown = true;
            UnityEngine.Debug.LogWarning("[WXAhp] 该接口仅在 Android AHP 运行环境下有效，其他平台将直接返回 null。");
        }
#endif


        /// <summary>
        /// 创建 WxUnityWebRequest（对齐 UnityEngine.Networking.UnityWebRequest 用法子集）。
        /// </summary>
        public static WxUnityWebRequest CreateUnityWebRequest(string url)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new WxUnityWebRequest(url);
#else
            EnvHint();
            return null;
#endif
        }

        /// <summary>
        /// 创建 WxUnityWebRequest，指定 HTTP 方法。
        /// </summary>
        public static WxUnityWebRequest CreateUnityWebRequest(string url, string method)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new WxUnityWebRequest(url, method);
#else
            EnvHint();
            return null;
#endif
        }

        /// <summary>
        /// 创建一个 POST 上传用的 WxUnityWebRequest（自动挂 UploadHandlerRaw + DownloadHandlerBuffer，
        /// 并把 Content-Type 默认设为 application/x-www-form-urlencoded）。
        /// 对齐 UnityEngine.Networking.UnityWebRequest.Post(url, "data") 写法。
        /// </summary>
        public static WxUnityWebRequest CreateUnityWebRequestPost(string url, string postData)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return WxUnityWebRequest.Post(url, postData);
#else
            EnvHint();
            return null;
#endif
        }

        /// <summary>
        /// 创建一个 POST 上传用的 WxUnityWebRequest（二进制版：自动挂 UploadHandlerRaw(bytes)
        /// + DownloadHandlerBuffer，不自动设 Content-Type，业务侧按需自行 SetRequestHeader）。
        /// 对齐 UnityEngine.Networking.UnityWebRequest.Post(url, bytes) 写法。
        /// </summary>
        public static WxUnityWebRequest CreateUnityWebRequestPost(string url, byte[] postData)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return WxUnityWebRequest.Post(url, postData);
#else
            EnvHint();
            return null;
#endif
        }

        /// <summary>
        /// 创建 AB 下载专用 WxUnityWebRequest（自动挂 DownloadHandlerWxAhpAssetBundle 且强制落盘）。
        /// 对齐 UnityWebRequestAssetBundle.GetAssetBundle 用法。
        /// </summary>
        public static WxUnityWebRequest CreateUnityWebRequestAssetBundle(string url)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return WxUnityWebRequest.GetAssetBundle(url);
#else
            EnvHint();
            return null;
#endif
        }

        /// <summary>
        /// 创建 AB 下载专用 WxUnityWebRequest，指定 crc 校验。
        /// </summary>
        public static WxUnityWebRequest CreateUnityWebRequestAssetBundle(string url, uint crc)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return WxUnityWebRequest.GetAssetBundle(url, crc);
#else
            EnvHint();
            return null;
#endif
        }

        /// <summary>
        /// 创建 WxWebSocket（对齐 WebSocketSharp 常用 API 子集）。
        /// </summary>
        public static WxWebSocket CreateWebSocket(string url)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new WxWebSocket(url);
#else
            EnvHint();
            return null;
#endif
        }
    }
}
#endif
