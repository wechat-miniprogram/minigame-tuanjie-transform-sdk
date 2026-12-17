using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

// ═══════════════════════════════════════════════════════════════════════════
// 平滑迁移方案：用 C# `using` 类型别名让业务代码"零改造"复用官方 UnityWebRequest 写法
//
//   AHP 真机运行时（UNITY_ANDROID && !UNITY_EDITOR）：所有官方符号在编译期被重定向到
//   WeChatWASM.WxUnityWebRequest 及其嵌套类型；其他平台（WebGL / Editor / iOS 等）
//   走 UnityEngine.Networking 原生实现。
//
//   业务侧因此可以完全按官方文档接口写代码，无需按平台分叉调用入口，
//   也无需感知 SDK 内部类型名（WxUnityWebRequest / DownloadHandlerWxAhpAssetBundle 等）。
//
//   本 Demo 与同目录 UnityWebRequestDemo.cs 功能一一对齐，但完全按官方 UnityWebRequest 接口编写：
//   供已有大量官方 UnityWebRequest 代码的业务方作"迁移模板"参考。
// ═══════════════════════════════════════════════════════════════════════════
#if UNITY_ANDROID && !UNITY_EDITOR
    using UnityWebRequest              = WeChatWASM.WxUnityWebRequest;
    using UnityWebRequestAsyncOperation = WeChatWASM.WxUnityWebRequestAsyncOp;
    using UnityWebRequestAssetBundle   = WeChatWASM.WxUnityWebRequest;
    using DownloadHandlerBuffer        = WeChatWASM.WxUnityWebRequest.DownloadHandlerBuffer;
    using DownloadHandlerAssetBundle   = WeChatWASM.DownloadHandlerWxAhpAssetBundle;
    using UploadHandlerRaw             = WeChatWASM.WxUnityWebRequest.UploadHandlerRaw;
    using UploadHandlerFile            = WeChatWASM.WxUnityWebRequest.UploadHandlerFile;
#else
    using UnityEngine.Networking;
#endif

/// <summary>
/// wx-ahp-sdk · UnityWebRequest **官方 API 别名版**极简示例
///
/// 本 Demo 与同目录 <c>UnityWebRequestDemo.cs</c> 功能一一对齐（3 种下载 + 5 种上传），
/// 但**完全按官方 UnityWebRequest 接口编写**：
///   ・实例创建：<c>new UnityWebRequest(url)</c> / <c>UnityWebRequest.Get(url)</c> / <c>UnityWebRequest.Post(url, ...)</c>
///   ・上传：<c>new UploadHandlerRaw(bytes)</c> / <c>new UploadHandlerFile(path)</c>
///   ・下载：<c>new DownloadHandlerBuffer()</c> / <c>new DownloadHandlerAssetBundle(url, crc)</c>
///   ・结果：<c>UnityWebRequest.Result.Success</c> 枚举 + <c>result</c> 属性
///   ・异步：<c>SendWebRequest()</c> 返回 <c>UnityWebRequestAsyncOperation</c>，支持 <c>yield return</c> 与 <c>completed</c> 事件
///
/// 迁移方式：只需在源文件顶部加平台分叉的 <c>using</c> 类型别名（本文件顶部那一段），
/// 业务代码本体官方 Unity Scripting API 文档一致。
///
/// 前置条件：
///   1. 已在 game.json 声明 AHP 插件；game.js 里执行了 installAhp(...)
///   2. AHP 转换插件已安装到 Unity 工程（`Assets/WX-WASM-SDK-V2/`）
///   3. 上传用例需将业务后台域名加入小程序后台 request 合法域名
/// </summary>
public class UnityWebRequestAliasDemo : MonoBehaviour
{
    // 请替换为业务方自己的 CDN 地址
    private const string DEMO_URL = "https://your.cdn.com/path/to/example.ab";

    // 请替换为业务方自己的上传接口（需支持 POST），服务端建议回显 request headers/body
    private const string UPLOAD_URL = "https://your.api.com/upload";

    // 文件模式下载专用请求头（AHP 侧生效；WebGL / 原生侧会被忽略）
    private const string HEADER_USE_DOWNLOAD_FILE = "wechatminigame-downloadfile";

    // 上一次下载完成的请求（供 Bundle 加载示例复用）
    private UnityWebRequest _lastReq;
    private AssetBundle _bundle;

    // ---------------------------------------------------------------------
    // 用法 1：内存模式（arraybuffer）
    //   适用：JSON / 小图片 / 小 AB 等短数据
    //   AHP 侧底层走 base64 编解码，仅适合几百字节 ~ 几百 KB 的短数据
    // ---------------------------------------------------------------------
    public void RunDownloadInMemory()
    {
        StartCoroutine(CoDownloadInMemory());
    }

    private IEnumerator CoDownloadInMemory()
    {
        Debug.Log("[UWRAlias] 内存模式下载: " + DEMO_URL);

        // 完全官方接口：静态工厂
        var req = UnityWebRequest.Get(DEMO_URL);
        req.timeout = 60;

        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError("[UWRAlias] 下载失败: " + req.error);
            req.Dispose();
            yield break;
        }

        // 内存模式：downloadHandler.data 是完整二进制 byte[]
        byte[] bytes = req.downloadHandler.data;
        Debug.Log("[UWRAlias] 下载完成: " + (bytes == null ? 0 : bytes.Length) + " bytes, HTTP=" + req.responseCode);

        _lastReq = req;
    }

    // ---------------------------------------------------------------------
    // 用法 2：文件模式（AHP 侧独有）—— 大文件下载
    //   官方 API 无对等物；通过自定义请求头声明"走 wx.downloadFile 落盘"，
    //   下载完成后 downloadHandler 上会挂 nativeFilePath（AHP 侧特有属性），
    //   可直接 File.ReadAllBytes / AssetBundle.LoadFromFile 零拷贝加载。
    //   在非 AHP 平台该请求头会被忽略，退化为普通内存模式。
    // ---------------------------------------------------------------------
    public void RunDownloadAsFile()
    {
        StartCoroutine(CoDownloadAsFile());
    }

    private IEnumerator CoDownloadAsFile()
    {
        Debug.Log("[UWRAlias] 文件模式下载: " + DEMO_URL);

        var req = UnityWebRequest.Get(DEMO_URL);
        req.timeout = 60;
        req.SetRequestHeader(HEADER_USE_DOWNLOAD_FILE, "1");

        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError("[UWRAlias] 下载失败: " + req.error);
            req.Dispose();
            yield break;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // AHP 侧独有：DownloadHandlerBuffer 上有 nativeFilePath 扩展属性（宿主原生绝对路径）
        //   等价于官方无此属性，AHP 侧通过别名后仍可访问，因为 DownloadHandlerBuffer
        //   实际上是 WeChatWASM.WxUnityWebRequest.DownloadHandlerBuffer。
        string nativePath = req.downloadHandler.nativeFilePath;
        Debug.Log("[UWRAlias] 落盘成功: nativeFilePath = " + nativePath);

        AssetBundle ab = null;
        try
        {
            ab = AssetBundle.LoadFromFile(nativePath);
        }
        catch (Exception ex)
        {
            Debug.LogError("[UWRAlias] AssetBundle.LoadFromFile 失败: " + ex.Message);
        }
        if (ab != null)
        {
            Debug.Log("[UWRAlias] AssetBundle 加载成功，含 " + ab.GetAllAssetNames().Length + " 个资源");
            _bundle = ab;
        }
#else
        // 非 AHP 平台：文件模式请求头会被忽略，退化为内存模式；此处仅演示接口不同
        Debug.Log("[UWRAlias] 非 AHP 平台：文件模式已退化为内存模式，data.Length=" + (req.downloadHandler.data?.Length ?? 0));
#endif
        _lastReq = req;
    }

    // ---------------------------------------------------------------------
    // 用法 3：AB 一步式加载（完全对齐 Unity 原生 UnityWebRequestAssetBundle）
    //
    //   官方接口（借助 using 别名，AHP 侧自动分流到 DownloadHandlerWxAhpAssetBundle）：
    //     var www = new UnityWebRequest(url);
    //     www.downloadHandler = new DownloadHandlerAssetBundle(url, 0);
    //     yield return www.SendWebRequest();
    //     AssetBundle bundle = DownloadHandlerAssetBundle.GetContent(www);
    //
    //   ⚠️ 亦可用官方静态工厂等价写法（本文件顶部已把 UnityWebRequestAssetBundle 别名到
    //      WxUnityWebRequest，AHP / WebGL / Editor 三平台均编译通过）：
    //     using (var www = UnityWebRequestAssetBundle.GetAssetBundle(url))
    //     {
    //         yield return www.SendWebRequest();
    //         var bundle = DownloadHandlerAssetBundle.GetContent(www);
    //     }
    //
    //   AHP 侧的 downloadHandler setter 会自动挂 HEADER_USE_DOWNLOAD_FILE=1（走文件模式零拷贝加载），
    //   非 AHP 平台走 Unity 原生 AB 加载路径，代码完全一致。
    // ---------------------------------------------------------------------
    public void RunLoadAssetBundleOneShot()
    {
        StartCoroutine(CoLoadAssetBundleOneShot());
    }

    private IEnumerator CoLoadAssetBundleOneShot()
    {
        Debug.Log("[UWRAlias] 一步式下载并加载 AB: " + DEMO_URL);

        var www = new UnityWebRequest(DEMO_URL);
        www.downloadHandler = new DownloadHandlerAssetBundle(DEMO_URL, 0);
        www.timeout = 60;

        yield return www.SendWebRequest();

        if (www.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError("[UWRAlias] 下载失败: " + www.error);
            www.Dispose();
            yield break;
        }

        AssetBundle bundle = DownloadHandlerAssetBundle.GetContent(www);
        if (bundle == null)
        {
            Debug.LogError("[UWRAlias] AssetBundle 加载失败：GetContent 返回 null");
            www.Dispose();
            yield break;
        }

        Debug.Log("[UWRAlias] AB 加载成功，含 " + bundle.GetAllAssetNames().Length + " 个资源");
        _bundle = bundle;
        _lastReq = www;
    }

    // =====================================================================
    // POST 上传用例（5 种写法，与 UnityWebRequestDemo.cs 一一对齐，但采用官方接口）
    // =====================================================================

    // ---------------------------------------------------------------------
    // 用法 4：POST 表单（静态工厂写法）
    //   官方接口：UnityWebRequest.Post(url, "data")
    //   内部自动挂 UploadHandlerRaw + DownloadHandlerBuffer 并设 Content-Type
    //   为 application/x-www-form-urlencoded。
    // ---------------------------------------------------------------------
    public void RunUploadForm()
    {
        StartCoroutine(CoUploadForm());
    }

    private IEnumerator CoUploadForm()
    {
        const string formData = "hello=world&sdk=wx-ahp&ts=1";
        Debug.Log("[UWRAlias] POST 表单：" + UPLOAD_URL + "  body=" + formData);

        var req = UnityWebRequest.Post(UPLOAD_URL, formData);
        req.timeout = 30;

        yield return req.SendWebRequest();

        LogUploadResult("表单", req);
        req.Dispose();
    }

    // ---------------------------------------------------------------------
    // 用法 5：POST 二进制（UploadHandlerRaw + 自定义 Content-Type）
    //
    //   官方接口：
    //     var www = new UnityWebRequest(url, "POST");
    //     www.uploadHandler   = new UploadHandlerRaw(sendData) { contentType = "application/octet-stream" };
    //     www.downloadHandler = new DownloadHandlerBuffer();
    //     yield return www.SendWebRequest();
    // ---------------------------------------------------------------------
    public void RunUploadBytes()
    {
        StartCoroutine(CoUploadBytes());
    }

    private IEnumerator CoUploadBytes()
    {
        var sendData = new byte[256];
        for (int i = 0; i < sendData.Length; i++) sendData[i] = (byte)i;

        Debug.Log("[UWRAlias] POST 二进制：" + UPLOAD_URL + "  body=" + sendData.Length + " bytes");

        var www = new UnityWebRequest(UPLOAD_URL, "POST");
        www.uploadHandler   = new UploadHandlerRaw(sendData) { contentType = "application/octet-stream" };
        www.downloadHandler = new DownloadHandlerBuffer();
        www.timeout = 30;

        yield return www.SendWebRequest();

        LogUploadResult("二进制", www);
        www.Dispose();
    }

    // ---------------------------------------------------------------------
    // 用法 6：POST JSON + 多个自定义 Header（最贴近真实业务写法）
    //   验证自定义 Header（如鉴权头 ur-appkey / ur-sign）能否原样透传到服务端。
    // ---------------------------------------------------------------------
    public void RunUploadJson()
    {
        StartCoroutine(CoUploadJson());
    }

    private IEnumerator CoUploadJson()
    {
        var jsonBody = "{\"appKey\":\"wx-ahp\",\"ts\":" + DateTimeOffset.UtcNow.ToUnixTimeSeconds() + ",\"payload\":\"hello-json\"}";
        var bodyRaw = Encoding.UTF8.GetBytes(jsonBody);

        Debug.Log("[UWRAlias] POST JSON：" + UPLOAD_URL + "  body=" + jsonBody);

        var request = new UnityWebRequest(UPLOAD_URL, "POST");
        request.uploadHandler   = new UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
        request.SetRequestHeader("ur-appkey",   "appkey-demo-001");
        request.SetRequestHeader("ur-sign",     "sign-demo-abcdef");
        request.SetRequestHeader("ur-curtime",  DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
        request.SetRequestHeader("ur-checksum", "checksum-demo-9999");
        request.timeout = 30;

        yield return request.SendWebRequest();

        LogUploadResult("JSON", request);

        var respCT = request.GetResponseHeader("Content-Type");
        if (!string.IsNullOrEmpty(respCT))
        {
            Debug.Log("[UWRAlias] 响应头 Content-Type = " + respCT);
        }

        request.Dispose();
    }

    // ---------------------------------------------------------------------
    // 用法 7：sendOper.completed 回调链写法（不使用 yield）
    //
    //   官方接口：
    //     var sendOper = request.SendWebRequest();
    //     sendOper.completed += op => { request.Dispose(); callback?.Invoke(); };
    //
    //   注：通过 using 别名，op 的类型 UnityWebRequestAsyncOperation
    //       在 AHP 侧实际是 WeChatWASM.WxUnityWebRequestAsyncOp，
    //       接口签名（isDone / progress / completed 事件）完全对齐。
    // ---------------------------------------------------------------------
    public void RunUploadCompleted()
    {
        const string jsonBody = "{\"case\":\"completed-callback\",\"note\":\"业务用 sendOper.completed 而非 yield\"}";
        Debug.Log("[UWRAlias] POST completed 回调：" + UPLOAD_URL + "  body=" + jsonBody);

        var request = new UnityWebRequest(UPLOAD_URL, "POST");
        request.uploadHandler   = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
        request.timeout = 30;

        UnityWebRequestAsyncOperation sendOper = request.SendWebRequest();
        sendOper.completed += op =>
        {
            LogUploadResult("completed-cb", request);
            try { request.Dispose(); } catch { /* ignore */ }
        };
    }

    // ---------------------------------------------------------------------
    // 用法 8：文件上传（UploadHandlerFile）
    //
    //   官方接口：
    //     var req = new UnityWebRequest(url, "POST");
    //     req.uploadHandler   = new UploadHandlerFile(filePath) { contentType = "application/octet-stream" };
    //     req.downloadHandler = new DownloadHandlerBuffer();
    //     yield return req.SendWebRequest();
    //
    //   AHP 侧 UploadHandlerFile 采用"懒加载 + 一次性读入"策略：
    //     构造时不读文件，SendWebRequest 首次访问 uploadHandler.data 时才 File.ReadAllBytes。
    //     与官方原生边读边发的流式上传不同——适合几 MB 以内的日志/存档/截图；
    //     不适合大文件上传，避免 OOM。
    // ---------------------------------------------------------------------
    public void RunUploadFile()
    {
        StartCoroutine(CoUploadFile());
    }

    private IEnumerator CoUploadFile()
    {
        // 1) 先在 persistentDataPath 下造一份"待上传的文件"（约 1KB 的伪日志）
        var fileName = "uwralias_upload_probe.log";
        var filePath = Path.Combine(Application.persistentDataPath, fileName);
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# UWRAlias upload probe");
            sb.AppendLine("time: " + DateTime.UtcNow.ToString("o"));
            sb.AppendLine("device: " + UnityEngine.SystemInfo.deviceModel);
            sb.AppendLine("unity: " + Application.unityVersion);
            for (int i = 0; i < 20; i++)
            {
                sb.Append("line-").Append(i).Append(": ").Append(Guid.NewGuid().ToString("N")).AppendLine();
            }
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Debug.LogError("[UWRAlias] 写临时文件失败：" + ex.Message);
            yield break;
        }

        Debug.Log("[UWRAlias] POST 文件：" + UPLOAD_URL + "  file=" + filePath);

        // 2) 组装请求
        var request = new UnityWebRequest(UPLOAD_URL, "POST");
        request.uploadHandler   = new UploadHandlerFile(filePath) { contentType = "application/octet-stream" };
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("X-Upload-Filename", fileName);
        request.timeout = 60;

        yield return request.SendWebRequest();

        LogUploadResult("文件", request);
        request.Dispose();
    }

    // ---------------------------------------------------------------------
    // 上传结果统一打印工具
    // ---------------------------------------------------------------------
    private static void LogUploadResult(string tag, UnityWebRequest req)
    {
        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError("[UWRAlias][" + tag + "] 上传失败：" + req.error
                + " (result=" + req.result + ")");
            return;
        }

        var body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
        var preview = body == null ? string.Empty : (body.Length <= 200 ? body : body.Substring(0, 200) + "...");
        Debug.Log("[UWRAlias][" + tag + "] HTTP " + req.responseCode + "，响应体长度=" + (body == null ? 0 : body.Length)
                  + "，预览=" + preview);
    }

    // ---------------------------------------------------------------------
    // 清理
    // ---------------------------------------------------------------------
    private void OnDestroy()
    {
        if (_bundle != null)
        {
            try { _bundle.Unload(true); } catch { /* ignore */ }
            _bundle = null;
        }
        if (_lastReq != null)
        {
            _lastReq.Dispose();
            _lastReq = null;
        }
    }
}
