using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using WeChatWASM;

/// <summary>
/// wx-ahp-sdk · WxUnityWebRequest 极简示例（对齐 Unity 原生 UnityWebRequest 子集）
///
/// 主要用途：AHP 模式下把远端文件下载到微信小游戏本地缓存目录，以及将本地文件/字节上传到业务后台。
///   • 内存模式（默认）：小文件适用，data 直接是 byte[]
///   • 文件模式（推荐大文件用）：wx.downloadFile 直接落盘，C# 拿到的 "WxUnityWebRequest.downloadHandler.nativeFilePath"
///     是**宿主原生绝对路径**（如 /storage/emulated/0/Android/data/.../xxx.ab），可直接给
///     File.ReadAllBytes / AssetBundle.LoadFromFile 使用，零数据内存拷贝。
///   • POST 上传（新增）：5 种典型业务（表单 / 二进制 / JSON+Header / completed 回调 / 文件），
///     底层链路：uploadHandler.data (byte[]) → base64 → jslib biz_uwr_send → wx-runtime
///     → base64ToArrayBuffer → wx.request({ data: ArrayBuffer })
///
/// AB 一步式加载："WX.CreateUnityWebRequestAssetBundle" + "DownloadHandlerWxAhpAssetBundle.GetContent"
/// 与 Unity 原生 UnityWebRequestAssetBundle.GetAssetBundle + DownloadHandlerAssetBundle.GetContent
/// 一一对应，业务代码迁移只需替换类名。
///
/// 前置条件：
///   1. 已在 game.json 声明 AHP 插件；game.js 里执行了 installAhp(...)
///   2. 本示例所有 API 均由AHP转换插件提供，在WeChatWASM命名空间下，需按照对应转换插件
///   3. 上传用例需将业务后台域名加入小程序后台 request 合法域名
/// </summary>
public class UnityWebRequestDemo : MonoBehaviour
{
    // 请替换为业务方自己的 CDN 地址
    private const string DEMO_URL = "https://your.cdn.com/path/to/example.ab";

    // 请替换为业务方自己的上传接口（需支持 POST），服务端建议回显 request headers/body
    // 以方便业务侧实时验证上传是否原样送达（参考 httpbin.org/post 的语义）。
    private const string UPLOAD_URL = "https://your.api.com/upload";

    // 上一次下载完成的请求（供 Bundle 加载示例复用）
    private WxUnityWebRequest _lastReq;
    private AssetBundle _bundle;

    // ---------------------------------------------------------------------
    // 用法 1：内存模式（arraybuffer）
    //   适用：JSON / 小图片 / 小 AB 等短数据（建议几百字节这种，底层走base64编解码传递，性能不行，后续会优化成共享内存）
    // ---------------------------------------------------------------------
    public void RunDownloadInMemory()
    {
        StartCoroutine(CoDownloadInMemory());
    }

    private IEnumerator CoDownloadInMemory()
    {
        Debug.Log("[UWRDemo] 内存模式下载: " + DEMO_URL);
        var req = WX.CreateUnityWebRequest(DEMO_URL);
        req.timeout = 60;

        yield return req.SendWebRequest();

        if (!string.IsNullOrEmpty(req.error))
        {
            Debug.LogError("[UWRDemo] 下载失败: " + req.error);
            req.Dispose();
            yield break;
        }

        // 内存模式：downloadHandler.data 是完整二进制 byte[]
        byte[] bytes = req.downloadHandler.data;
        Debug.Log("[UWRDemo] 下载完成: " + (bytes == null ? 0 : bytes.Length) + " bytes, HTTP=" + req.responseCode);

        _lastReq = req;
        // 业务侧就地解析 bytes（例：Encoding.UTF8.GetString(bytes) / new Texture2D().LoadImage(bytes)）
    }

    // ---------------------------------------------------------------------
    // 用法 2：文件模式（useDownloadFile）
    //   适用：AB 包 / 视频 / 音频 / 大 JSON 等 数 MB 的大文件
    //   特点：走 wx.downloadFile 直接落盘 → nativeFilePath 拿到**Android原生绝对路径**
    //         可直接 File.ReadAllBytes / AssetBundle.LoadFromFile 当做原生本地文件使用
    // ---------------------------------------------------------------------
    public void RunDownloadAsFile()
    {
        StartCoroutine(CoDownloadAsFile());
    }

    private IEnumerator CoDownloadAsFile()
    {
        Debug.Log("[UWRDemo] 文件模式下载: " + DEMO_URL);
        var req = WX.CreateUnityWebRequest(DEMO_URL);
        req.timeout = 60;

        // 关键：加此请求头，声明"走 wx.downloadFile 落盘，只要 nativeFilePath"
        req.SetRequestHeader(WxUnityWebRequest.HEADER_USE_DOWNLOAD_FILE, "1");

        yield return req.SendWebRequest();

        if (!string.IsNullOrEmpty(req.error))
        {
            Debug.LogError("[UWRDemo] 下载失败: " + req.error);
            req.Dispose();
            yield break;
        }

        // 文件模式：nativeFilePath 是宿主原生绝对路径（Android 上形如 /storage/emulated/0/...）
        //    可直接给下面这些 API 用，无需再走小游戏文件系统：
        //      - System.IO.File.ReadAllBytes(path)
        //      - System.IO.File.OpenRead(path)
        //      - AssetBundle.LoadFromFile(path)
        //      - VideoPlayer.url = "file://" + path
        string nativePath = req.downloadHandler.nativeFilePath;
        Debug.Log("[UWRDemo] 落盘成功: nativeFilePath = " + nativePath);

        // 示例：直接从原生路径加载 AssetBundle（零拷贝）
        AssetBundle ab = null;
        try
        {
            ab = AssetBundle.LoadFromFile(nativePath);
        }
        catch (Exception ex)
        {
            Debug.LogError("[UWRDemo] AssetBundle.LoadFromFile 失败: " + ex.Message);
        }
        if (ab != null)
        {
            Debug.Log("[UWRDemo] AssetBundle 加载成功，含 " + ab.GetAllAssetNames().Length + " 个资源");
            _bundle = ab;
        }
        _lastReq = req;

        // 注：若访问 req.downloadHandler.data，SDK 会自动 File.ReadAllBytes(nativePath) 一次也能拿到 bytes，但会把整包读进 C# 堆。
    }

    // ---------------------------------------------------------------------
    // 用法 3：AB 一步式加载（对齐 Unity 原生 UnityWebRequestAssetBundle.GetAssetBundle）
    //
    // 与 Unity 原生 API 一一对应（迁移只需替换类名）：
    //   Unity 原生：
    //     UnityWebRequest req = UnityWebRequestAssetBundle.GetAssetBundle(url);
    //     yield return req.SendWebRequest();
    //     AssetBundle bundle = DownloadHandlerAssetBundle.GetContent(req);
    //
    //   AHP 版：
    //     WxUnityWebRequest req = WX.CreateUnityWebRequestAssetBundle(url);
    //     yield return req.SendWebRequest();
    //     AssetBundle bundle = DownloadHandlerWxAhpAssetBundle.GetContent(req);
    //
    // 底层自动挂 DownloadHandlerWxAhpAssetBundle + 强制 HEADER_USE_DOWNLOAD_FILE=1（下载到磁盘），
    // 拿到原生路径后走 AssetBundle.LoadFromFile 零拷贝加载。
    // ---------------------------------------------------------------------
    public void RunLoadAssetBundleOneShot()
    {
        StartCoroutine(CoLoadAssetBundleOneShot());
    }

    private IEnumerator CoLoadAssetBundleOneShot()
    {
        Debug.Log("[UWRDemo] 一步式下载并加载 AB: " + DEMO_URL);
        var req = WX.CreateUnityWebRequestAssetBundle(DEMO_URL);
        req.timeout = 60;

        yield return req.SendWebRequest();

        if (!string.IsNullOrEmpty(req.error))
        {
            Debug.LogError("[UWRDemo] 下载失败: " + req.error);
            req.Dispose();
            yield break;
        }

        // 名字替换即可从 Unity 原生迁移（DownloadHandlerAssetBundle → DownloadHandlerWxAhpAssetBundle）
        AssetBundle bundle = DownloadHandlerWxAhpAssetBundle.GetContent(req);
        if (bundle == null)
        {
            Debug.LogError("[UWRDemo] AssetBundle 加载失败：GetContent 返回 null");
            req.Dispose();
            yield break;
        }

        Debug.Log("[UWRDemo] AB 加载成功，含 " + bundle.GetAllAssetNames().Length + " 个资源");
        _bundle = bundle;
        _lastReq = req;
    }

    // =====================================================================
    // POST 上传用例（5 种写法，覆盖业务侧典型 UnityWebRequest 上传用法）
    //
    // 迭代说明：
    //   - 当前 SDK 底层不支持上传进度回报（uploadProgress 在 SendWebRequest 后直接锁定为 1），
    //     若业务需要上传进度，待后续支持
    // =====================================================================

    // ---------------------------------------------------------------------
    // 用法 4：POST 表单（静态工厂写法）
    //   对齐 Unity 原生 UnityWebRequest.Post(url, "data") 。
    //   Post(url, string) 内部已自动挂 UploadHandlerRaw + DownloadHandlerBuffer
    //   并将 Content-Type 设为 application/x-www-form-urlencoded。
    // ---------------------------------------------------------------------
    public void RunUploadForm()
    {
        StartCoroutine(CoUploadForm());
    }

    private IEnumerator CoUploadForm()
    {
        const string formData = "hello=world&sdk=wx-ahp&ts=1";

        Debug.Log("[UWRDemo] POST 表单：" + UPLOAD_URL + "  body=" + formData);

        // 业务写法：UnityWebRequest req = UnityWebRequest.Post(url, "data");
        // AHP 版  ：WxUnityWebRequest req = WxUnityWebRequest.Post(url, "data");
        var req = WxUnityWebRequest.Post(UPLOAD_URL, formData);
        req.timeout = 30;

        yield return req.SendWebRequest();

        LogUploadResult("表单", req);
        req.Dispose();
    }

    // ---------------------------------------------------------------------
    // 用法 5：POST 二进制（UploadHandlerRaw + 自定义 Content-Type）
    //   对齐：
    //     var www = new UnityWebRequest(url, "POST");
    //     www.uploadHandler   = new UploadHandlerRaw(sendData);
    //     www.downloadHandler = new DownloadHandlerBuffer();
    //     yield return www.SendWebRequest();
    //   AHP 版（仅 3 处名字替换）：
    //     var www = new WxUnityWebRequest(url, "POST");
    //     www.uploadHandler   = new WxUnityWebRequest.UploadHandlerRaw(sendData);
    //     www.downloadHandler = new WxUnityWebRequest.DownloadHandlerBuffer();
    // ---------------------------------------------------------------------
    public void RunUploadBytes()
    {
        StartCoroutine(CoUploadBytes());
    }

    private IEnumerator CoUploadBytes()
    {
        // 构造一段有辨识度的二进制（256 字节 0x00..0xFF 递增序列）
        var sendData = new byte[256];
        for (int i = 0; i < sendData.Length; i++) sendData[i] = (byte)i;

        Debug.Log("[UWRDemo] POST 二进制：" + UPLOAD_URL + "  body=" + sendData.Length + " bytes");

        var www = new WxUnityWebRequest(UPLOAD_URL, "POST");
        www.uploadHandler   = new WxUnityWebRequest.UploadHandlerRaw(sendData) { contentType = "application/octet-stream" };
        www.downloadHandler = new WxUnityWebRequest.DownloadHandlerBuffer();
        www.SetRequestHeader("Content-Type", "application/octet-stream");
        www.timeout = 30;

        yield return www.SendWebRequest();

        LogUploadResult("二进制", www);
        www.Dispose();
    }

    // ---------------------------------------------------------------------
    // 用法 6：POST JSON + 多个自定义 Header（最贴近真实业务的写法）
    //   验证自定义 Header（如鉴权头 ur-appkey / ur-sign）是否能原样透传到服务端。
    // ---------------------------------------------------------------------
    public void RunUploadJson()
    {
        StartCoroutine(CoUploadJson());
    }

    private IEnumerator CoUploadJson()
    {
        var jsonBody = "{\"appKey\":\"wx-ahp\",\"ts\":" + DateTimeOffset.UtcNow.ToUnixTimeSeconds() + ",\"payload\":\"hello-json\"}";
        var bodyRaw = Encoding.UTF8.GetBytes(jsonBody);

        Debug.Log("[UWRDemo] POST JSON：" + UPLOAD_URL + "  body=" + jsonBody);

        var request = new WxUnityWebRequest(UPLOAD_URL, "POST");
        request.uploadHandler   = new WxUnityWebRequest.UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new WxUnityWebRequest.DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
        request.SetRequestHeader("ur-appkey",   "appkey-demo-001");
        request.SetRequestHeader("ur-sign",     "sign-demo-abcdef");
        request.SetRequestHeader("ur-curtime",  DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
        request.SetRequestHeader("ur-checksum", "checksum-demo-9999");
        request.timeout = 30;

        yield return request.SendWebRequest();

        LogUploadResult("JSON", request);

        // 额外演示：从响应头里拿 Content-Type
        var respCT = request.GetResponseHeader("Content-Type");
        if (!string.IsNullOrEmpty(respCT))
        {
            Debug.Log("[UWRDemo] 响应头 Content-Type = " + respCT);
        }

        request.Dispose();
    }

    // ---------------------------------------------------------------------
    // 用法 7：sendOper.completed 回调链写法（不使用 yield）
    //   对齐业务：
    //     var sendOper = request.SendWebRequest();
    //     sendOper.completed += (op) => { request.Dispose(); callback?.Invoke(); };
    //   适用于不方便开协程的发送方（如一次性采集上报、事件回调中发送）。
    // ---------------------------------------------------------------------
    public void RunUploadCompleted()
    {
        const string jsonBody = "{\"case\":\"completed-callback\",\"note\":\"业务用 sendOper.completed 而非 yield\"}";
        Debug.Log("[UWRDemo] POST completed 回调：" + UPLOAD_URL + "  body=" + jsonBody);

        var request = new WxUnityWebRequest(UPLOAD_URL, "POST");
        request.uploadHandler   = new WxUnityWebRequest.UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
        request.downloadHandler = new WxUnityWebRequest.DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
        request.timeout = 30;

        var sendOper = request.SendWebRequest();
        sendOper.completed += op =>
        {
            LogUploadResult("completed-cb", request);
            try { request.Dispose(); } catch { /* ignore */ }
        };
    }

    // ---------------------------------------------------------------------
    // 用法 8：文件上传（对齐 Unity 原生 UploadHandlerFile(path) 用法）
    //
    //   完全对齐 Unity 原生，仅 3 处名字替换：
    //     Unity 原生：
    //       var req = new UnityWebRequest(url, "POST");
    //       req.uploadHandler   = new UploadHandlerFile(filePath) { contentType = "application/octet-stream" };
    //       req.downloadHandler = new DownloadHandlerBuffer();
    //       yield return req.SendWebRequest();
    //
    //     AHP 版：
    //       var req = new WxUnityWebRequest(url, "POST");
    //       req.uploadHandler   = new WxUnityWebRequest.UploadHandlerFile(filePath, "application/octet-stream");
    //       req.downloadHandler = new WxUnityWebRequest.DownloadHandlerBuffer();
    //       yield return req.SendWebRequest();
    //
    //   实现说明：
    //     - UploadHandlerFile 内部采用"懒加载 + 一次性读入"策略：构造时不读文件，
    //       SendWebRequest 首次访问 uploadHandler.data 时才 File.ReadAllBytes。
    //     - 与真正的 Unity 原生 UploadHandlerFile（边读边发流式上传）不同：因此适合几 MB 以内的
    //       日志/存档/截图；不适合大文件上传。
    // ---------------------------------------------------------------------
    public void RunUploadFile()
    {
        StartCoroutine(CoUploadFile());
    }

    private IEnumerator CoUploadFile()
    {
        // 1) 先在 persistentDataPath 下造一份"待上传的文件"（约 1KB 的伪日志）
        var fileName = "uwrdemo_upload_probe.log";
        var filePath = Path.Combine(Application.persistentDataPath, fileName);
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# UWRDemo upload probe");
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
            Debug.LogError("[UWRDemo] 写临时文件失败：" + ex.Message);
            yield break;
        }

        Debug.Log("[UWRDemo] POST 文件：" + UPLOAD_URL + "  file=" + filePath);

        // 2) 组装请求 —— 完全对齐 Unity 原生 UploadHandlerFile(path) 用法，仅 3 处名字替换
        var request = new WxUnityWebRequest(UPLOAD_URL, "POST");
        request.uploadHandler   = new WxUnityWebRequest.UploadHandlerFile(filePath, "application/octet-stream");
        request.downloadHandler = new WxUnityWebRequest.DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type",      "application/octet-stream");
        request.SetRequestHeader("X-Upload-Filename", fileName);
        request.timeout = 60;

        yield return request.SendWebRequest();

        LogUploadResult("文件", request);
        request.Dispose();
    }

    // ---------------------------------------------------------------------
    // 上传结果统一打印工具
    // ---------------------------------------------------------------------
    private static void LogUploadResult(string tag, WxUnityWebRequest req)
    {
        if (!string.IsNullOrEmpty(req.error))
        {
            Debug.LogError("[UWRDemo][" + tag + "] 上传失败：" + req.error
                + " (isNetworkError=" + req.isNetworkError + ", isHttpError=" + req.isHttpError + ")");
            return;
        }

        var body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
        var preview = body == null ? string.Empty : (body.Length <= 200 ? body : body.Substring(0, 200) + "...");
        Debug.Log("[UWRDemo][" + tag + "] HTTP " + req.responseCode + "，响应体长度=" + (body == null ? 0 : body.Length)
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
