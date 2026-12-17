# wx ahp · C# 侧集成指南（Samples）

> 本包只提供 **C# 侧集成示例** 帮助你把插件能力接入到自己的游戏里。
>
> 覆盖示例：
> - **UnityWebRequest**（HTTP 请求 / 文件下载 / AB 加载）—— `WX.CreateUnityWebRequest(...)` / `WX.CreateUnityWebRequestAssetBundle(...)` 工厂
> - **WebSocket**（长连接）—— `WX.CreateWebSocket(...)` 工厂
> - **C# ↔ JS 双向自定义桥**（业务自建通路模板）—— `CSharpJsBridgeUnityDemo/`
>
> 所有接口均在 `WeChatWASM` 命名空间下，通过 `WX` 静态门面统一暴露。

---

## a. 前置条件：先装 AHP 版转换插件

**本包不包含 C# Runtime 实现**（AHP jslib、`WxUnityWebRequest` / `WxWebSocket` 等类型均在转换插件内）。使用本包前必须先完成：

1. **导入 AHP 版转换插件** 到 Unity 工程 —— 导入后 `Assets/WX-WASM-SDK-V2/` 下会出现 `WXAhp.cs` / `WxUnityWebRequest.cs` / `WxWebSocket.cs` / `Runtime/Plugins/AHP/*.jslib` 等运行时文件
2. **在 `game.js` 中挂载 `GameGlobal.WXAhpKit`**（对应启动插件 `MiniGameAndroidHighPerformance`）—— 详见下文 **b. game.js 关键改造**

安装完成后，业务方 Unity 工程中会看到这些运行时入口：

| API / 文件 | 业务方 Unity 工程中的路径 | 说明 |
|---|---|---|
| `WX`（AHP 相关静态门面：UnityWebRequest / WebSocket 创建入口） | `Assets/WX-WASM-SDK-V2/Runtime/WXAhp.cs` | **业务侧唯一入口**，通过 `WX.CreateUnityWebRequest(...)` / `WX.CreateWebSocket(...)` 创建实例；非 AHP 环境自动返回 null 并输出一次警告 |
| `BizLogForwarder`（C# `Debug.Log` → JS vConsole 转发） | `Assets/WX-WASM-SDK-V2/Runtime/BizLogForwarder.cs` | 可选：真机调试时打开可把 C# 日志转发到微信开发者工具 vConsole |
| `BizBridge`（C# ↔ JS 底层协议实现） | 暂未开放，后续按需要提供自定义接口 | — |

>`WxUnityWebRequest` / `WxWebSocket` / `DownloadHandlerWxAhpAssetBundle` 是转换插件内部实现类型，由 `WX.CreateXxx` 工厂方法返回，业务代码里用 `var` 接住即可。

---

## b. game.js 关键改造

启动插件（`MiniGameAndroidHighPerformance`）跑在 `isolatedContext` 沙箱内，宿主 `GameGlobal` 对插件不可见。因此 **`game.js` 必须做以下三步改造**，把 `ahp` 实例挂到宿主 `GameGlobal.WXAhpKit` 上，供转换插件内的 jslib（`WVA_AHPLib_UnityWebRequest.jslib` / `WVA_AHPLib_WebSocket.jslib` 等）访问。

### b.1 引入 AHP jslib 生成的 `bizFunctions`

转换插件在导出小游戏时会把 `.jslib` 转成 `biz-jslib/` 目录下的 JS 文件（`_index.js` 汇总），业务侧 `game.js` 需要把这份 `bizFunctions` 作为参数传给启动插件工厂：

```js
const bizFunctions = {
  // ===== AUTO-GENERATED-FROM-JSLIB-BEGIN =====
  // !!! 此区块由 AHP 导出插件自动生成，请勿手工修改 !!!
  ...require('./biz-jslib/_index.js'),
  // ===== AUTO-GENERATED-FROM-JSLIB-END =====
};
```

### b.2 `requirePlugin` + `createAhp` 拿到 ahp 实例

```js
// 加载启动插件
let createAhp = null;
try {
  const pluginModule = requirePlugin('MiniGameAndroidHighPerformance', {
    enableRequireHostModule: true,
    customEnv: {
      wx,
      unityNamespace,   // 供插件内 wx-runtime 读取 DATA_CDN / STREAMING_CDN / isCacheableFile 等
    },
  });
  createAhp = pluginModule && pluginModule.default;
} catch (e) {
  console.warn('[ahp] requirePlugin MiniGameAndroidHighPerformance failed:', e && (e.message || e));
}

// 构造 ahp 实例：packageName 必须与 game.json 中 subPackageType=androidHighPerformance 的分包 root 一致
let ahp = null;
if (typeof createAhp === 'function') {
  try {
    ahp = createAhp({
      packageName: '/pkgcode/',
      bizFunctions,
      unityNamespace,
      // loadingPageConfig: { materialConfig: { backgroundImage: 'images/background.jpg' } },
    });
  } catch (e) {
    console.warn('[ahp] createMiniGameAndroidHighPerformance failed:', e && (e.message || e));
    ahp = null;
  }
}
```

### b.3 挂到 `GameGlobal.WXAhpKit` 一个入口对外暴露

**这是最关键的一步**，我们需要将创建的`ahp`挂载到GameGlobal.WXAhpKit变量上，以便jslib能访问`ahp`的相关能力，`ahp` 实例本身就是入口，`uwrHost` / `wsHost` / `sendBizMessage` 都通过它访问：

```js
if (ahp) {
  // 一个入口 GameGlobal.WXAhpKit 统一暴露：
  //   • WXAhpKit.enterLaunchFlow / canIUse / download / getStatus / exit / suspend / resume
  //                                    —— AHP 生命周期 API
  //   • WXAhpKit.uwrHost              —— UnityWebRequest 通路 host（供 WVA_AHPLib_UnityWebRequest.js 用）
  //   • WXAhpKit.wsHost               —— WebSocket 通路 host（供 WVA_AHPLib_WebSocket.js 用）
  //   • WXAhpKit.sendBizMessage(m,s)  —— JS → C# 反向 SendMessage 通路（供各 jslib 反推事件用）
  GameGlobal.WXAhpKit = ahp;
  console.log('[ahp] GameGlobal.WXAhpKit hooked');
}
```

### b.4 启动分流：AHP 优先，失败降级 H5

```js
if (!ahp) {
  console.warn('[ahp] 插件不可用，仅以 H5/WebGL 模式运行');
  startWebGL();
} else {
  console.log('[ahp] enterLaunchFlow start...');
  ahp.enterLaunchFlow().then(() => {
    console.log('[ahp] enterLaunchFlow resolved (VA launched)');
  }).catch((err) => {
    console.warn('[ahp] enterLaunchFlow rejected, fallback to H5. code=', err && err.code, 'msg=', err && err.msg);
    startWebGL();
  });
}
```

---

## c. 拷 Samples 到工程

把本包 `csharp/Samples~/` 下的示例拷到工程任意目录（推荐 `Assets/Scripts/Samples/`）：

| 示例文件 | 演示能力 |
|---|---|
| [Samples~/UnityWebRequestDemo.cs](Samples~/UnityWebRequestDemo.cs) | UnityWebRequest 内存/文件模式 + AB 一步式加载（**AHP 侧写法**） |
| [Samples~/UnityWebRequestAliasDemo.cs](Samples~/UnityWebRequestAliasDemo.cs) | 同上功能，改为**官方 API 别名写法**（`using` 别名 + `new UnityWebRequest(url)` 官方方式） |
| [Samples~/WebSocketDemo.cs](Samples~/WebSocketDemo.cs) | WebSocket 连接/收发/关闭 |
| [Samples~/CSharpJsBridgeUnityDemo/](Samples~/CSharpJsBridgeUnityDemo/) | 业务自建 C# ↔ JS 双向通路的**完整 Unity 工程版 Demo**（双击场景即可运行），含 `BizApi.cs` + `BizApiWebGL.jslib` 两份参考实现 |

前 3 份是独立 `MonoBehaviour`，挂到场景中任意 GameObject 上即可运行；最后一份 `CSharpJsBridgeUnityDemo/` 是**开箱即用的完整 Unity 工程**，业务方拷到本地后先装 AHP 转换插件再用 Unity 打开体验。

> **`UnityWebRequestDemo.cs` vs `UnityWebRequestAliasDemo.cs`**：两份 Demo 功能完全一致（3 种下载 + 5 种上传），区别只在**调用方式**：前者是"AHP 侧原生写法"（`WX.CreateUnityWebRequest(...)` / `WxUnityWebRequest.Post(...)`），显式感知 SDK；后者是"官方 API 别名写法"（`new UnityWebRequest(url)` / `UnityWebRequest.Post(...)` / `req.result != UnityWebRequest.Result.Success`），业务代码里**零 SDK 符号**，双模式自动分流，最适合已有大量官方 UWR 代码的存量业务方作为迁移模板。

> **关于 `CSharpJsBridgeUnityDemo` 内 GameObject 名字约束**（经典双模式坑点）：
> - **WebGL 模式**：挂 `TestMain.cs` 的 GameObject 名字必须与传给 `BizApi.SetListener(...)` 的字符串**完全一致**（`Module.SendMessage` 靠此名反射定位实例方法）
> - **AHP 模式**：不依赖 GameObject 名字（走 `BizBridge` 事件订阅链路，与名字无关）
> - **建议**：即使只跑 AHP 模式也让名字与类名一致，这样同一份 C# 代码在双模式下都跑通，无需按平台分叉
>
> **关于 `BizApi` / `BizApiWebGL.jslib` 的 host 依赖**：其中引用的 `GameGlobal.channel_sdk` / `GameGlobal.DodMiniGameCfgText` 是业务的 host 全局对象，业务方拷到自己工程后需按实际 host 结构改造这些访问路径。

---

## d. UnityWebRequest

### d.1 能力速览

AHP 环境下通过 **`WX.CreateUnityWebRequest(...)` / `WX.CreateUnityWebRequestAssetBundle(...)`** 系列静态工厂方法创建请求对象，用法上对齐 Unity 原生 `UnityWebRequest` / `UnityWebRequestAssetBundle` 常用子集，底层走 `wx.request` / `wx.downloadFile`；WebGL / Editor 模式下 `WX.CreateUnityWebRequest*` 返回 `null`（并输出一次警告），业务侧建议按平台宏选择直接使用 Unity 原生 `UnityWebRequest`。

主要覆盖能力：
- **内存模式（默认）**：小文件（JSON / 小图片 / 小 AB 等短数据），`downloadHandler.data` 直接是 `byte[]`
- **文件模式**（`SetRequestHeader(WxUnityWebRequest.HEADER_USE_DOWNLOAD_FILE, "1")`）：大文件走 `wx.downloadFile` 直接落盘，`downloadHandler.nativeFilePath` 是宿主原生绝对路径，可直接 `File.ReadAllBytes` / `AssetBundle.LoadFromFile` 零拷贝加载
- **AB 一步式加载**：`WX.CreateUnityWebRequestAssetBundle(url)` + `DownloadHandlerWxAhpAssetBundle.GetContent(req)` 完全对齐 Unity 原生 `UnityWebRequestAssetBundle.GetAssetBundle` + `DownloadHandlerAssetBundle.GetContent`，业务代码迁移只需替换类名

> `WxUnityWebRequest` / `DownloadHandlerWxAhpAssetBundle` 是转换插件内部实现类型，业务侧只需从 `WX.CreateXxx` 拿到返回值继续操作即可（用 `var` 接住最省事）。

### d.2 平滑迁移：用 `using` 别名让业务代码"零改造"复用官方写法（推荐）

如果业务侧已有大量基于官方 `UnityEngine.Networking.UnityWebRequest` 的代码，希望**保留完全一致的调用方式**（`new UnityWebRequest(url)` / `UnityWebRequest.Get(url)` / `downloadHandler.data` / ...），可以直接在需要用到的 `.cs` 文件顶部加**平台分叉的 C# `using` 类型别名**，让编译器把 `UnityWebRequest` 字面量在 AHP 模式下指向我们的实现、在其它平台指向官方实现：

```csharp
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
```

加完这几行后，业务代码里可以完全按官方 API 写，双模式自动分流：

```csharp
using System.Collections;
using UnityEngine;

#if UNITY_ANDROID && !UNITY_EDITOR
    using UnityWebRequest            = WeChatWASM.WxUnityWebRequest;
    using UnityWebRequestAssetBundle = WeChatWASM.WxUnityWebRequest;   // 官方是独立类，AHP 侧复用同一个实现
    using DownloadHandlerBuffer      = WeChatWASM.WxUnityWebRequest.DownloadHandlerBuffer;
    using DownloadHandlerAssetBundle = WeChatWASM.DownloadHandlerWxAhpAssetBundle;
#else
    using UnityEngine.Networking;
#endif

public class MyDemo : MonoBehaviour
{
    private IEnumerator DownloadAB(string url)
    {
        using (var req = UnityWebRequest.Get(url))              // 静态工厂
        {
            req.timeout = 30;                                    // int，双侧一致
            req.SetRequestHeader("Content-Type", "application/octet-stream");
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)   // Result 枚举
            {
                Debug.LogError(req.error);
                yield break;
            }
            var bytes = req.downloadHandler.data;                // AHP 侧同样返回 byte[]
            Debug.Log("bytes: " + bytes.Length);
        }
    }
}
```

**已对齐的官方 API 清单**（AHP 侧签名逐字段对齐，`using` 别名后可无缝调用）：

| 类型 / 成员 | 官方对齐情况 |
|---|---|
| 构造函数 `new UnityWebRequest()` / `(url)` / `(url, method)` / `(Uri)` / `(Uri, method)` | ✅ 5 个重载完全一致 |
| 静态工厂 `Get` / `Post(string)` / `Post(byte[])` / `Put(byte[]/string)` / `Delete` / `Head` | ✅ 覆盖官方全部常用工厂 |
| 静态工厂 `GetAssetBundle(url)` / `GetAssetBundle(url, uint crc)` / `(url, Hash128, uint)` | ✅ 3 个重载对齐（Hash128 参数被忽略）；**官方在独立类 `UnityWebRequestAssetBundle` 上**，别名区已把 `UnityWebRequestAssetBundle` 指向 `WxUnityWebRequest`，因此调用姿势 `UnityWebRequestAssetBundle.GetAssetBundle(url)` 与官方 100% 一致 |
| 静态工具 `EscapeURL` / `UnEscapeURL` | ✅ 转发到 `System.Uri.*` |
| 静态常量 `kHttpVerbGET/POST/PUT/DELETE/HEAD/CREATE` | ✅ 6 个常量对齐 |
| 属性 `url` / `method` / `timeout`（int）/ `responseCode` / `isDone` / `error` | ✅ 类型与语义一致 |
| 属性 `downloadProgress` / `downloadedBytes` | ✅ 完全一致 |
| 属性 `isNetworkError` / `isHttpError` | ✅ 保留（官方 Deprecated，但仍可用） |
| 属性 `result`（Unity 2020.1+ 推荐 API） | ✅ `UnityWebRequest.Result` 枚举对齐 |
| 请求头 `SetRequestHeader` / `GetRequestHeader` / `ClearRequestHeaders` | ✅ 对称的 3 件套 |
| 响应头 `GetResponseHeader` / `GetResponseHeaders()` | ✅ 完全一致 |
| 生命周期 `SendWebRequest()` / `Abort()` / `Dispose()` | ✅ 完全一致 |
| `UnityWebRequestAsyncOperation`：`webRequest` / `isDone` / `progress` / `completed` 事件 / `yield return` | ✅ 别名到 `WxUnityWebRequestAsyncOp` |
| `DownloadHandlerBuffer`：`data` / `text` / `Dispose` / `DownloadHandlerBuffer.GetContent(req)` | ✅（额外增强：`nativeFilePath` 属性） |
| `UploadHandlerRaw`：`data` / `contentType` / `Dispose` | ✅ **`contentType` 现在会自动透传到 Content-Type 请求头**（除非业务显式 `SetRequestHeader("Content-Type", ...)` 覆盖） |
| `UploadHandlerFile(filePath [, contentType])` | ✅ 签名一致（AHP 侧首次访问 `data` 时 `File.ReadAllBytes` 加载，不适合超大文件） |
| `DownloadHandlerAssetBundle.GetContent(req)` → 别名到 `DownloadHandlerWxAhpAssetBundle.GetContent(req)` | ✅ 别名后调用方式与官方一致 |
| **手动挂 AB handler**：`new UnityWebRequest(url)` + `www.downloadHandler = new DownloadHandlerAssetBundle(url, crc)` | ✅ **setter 自动挂 `HEADER_USE_DOWNLOAD_FILE=1`**，与 `GetAssetBundle` 静态工厂等价（可通过 `SetRequestHeader(HEADER_USE_DOWNLOAD_FILE, "0")` 强制关闭） |
| `DownloadHandlerAssetBundle` 构造重载 4 个：`(url, crc)` / `(url, Hash128, crc)` / `(url, uint version, crc)` / `(url, CachedAssetBundle, crc)` | ✅ 签名逐字段对齐（Hash128/version/CachedAssetBundle 参数被吞，仅 crc 参与本地校验） |

**已知的语义偏差 / 限制**（业务侧务必留意）：

| 项 | 官方 | 我们（AHP 侧） | 影响 |
|---|---|---|---|
| `uploadProgress` / `uploadedBytes` | 上传过程中实时更新 | 完成时一次性置 1 / 总长度 | 上传进度条无法做丝滑动画 |
| `UploadHandlerFile` | native 流式读文件 | 一次性 `File.ReadAllBytes` 到内存 | 大文件（几十 MB+）会 OOM；请分片或用其它上传机制 |
| `CertificateHandler` / `redirectLimit` / `useHttpContinue` | 支持 | 不支持（`wx.request` 底层不暴露） | 无自定义 TLS 校验；重定向次数由 `wx.request` 内部策略决定 |
| `DownloadHandlerTexture` / `DownloadHandlerAudioClip` / `DownloadHandlerScript` / `DownloadHandlerFile` | 支持 | ❌ 未实现 | Texture 请业务侧从 `data` 手动 `Texture2D.LoadImage`；AudioClip 建议改用 `WX.CreateInnerAudioContext`；流式响应体不可用 |
| **自定义 handler**（继承 `DownloadHandlerScript` / `DownloadHandler` 抽象基类 override `ReceiveData` 做边下边解析） | 支持 | ❌ **根本无法支持**（协议层限制） | 响应体在 JS 层完整拼装后才一次性推给 C#，不存在数据分片事件；替代方案：走文件模式落盘后用 `System.IO.FileStream` 边读边处理 |
| Multipart form / `WWWForm` | 支持 | ❌ 未实现 | 需业务自己拼 body |
| `Hash128` / `uint version` / `CachedAssetBundle` AB 版本校验 | 支持 | ❌ 参数被吞掉，仅 `crc` 生效 | 请改用 crc 或 URL 版本号；Unity Caching 系统与 `wx.downloadFile` 缓存不共存 |

如果业务需要"更保守"的迁移策略（只在 AHP 环境下覆盖，避免任何符号污染 WebGL / Editor 代码），可以只在跑 UWR 的**单个源文件顶部**加 `using` 别名，其它文件保持不变。

### d.3 接入方式 & 性能预期（重要）

完整代码请参考示例 [Samples~/UnityWebRequestDemo.cs](Samples~/UnityWebRequestDemo.cs)（三种用法各一个可绑定按钮的 `public` 方法，改 `DEMO_URL` 即可跑通）。下面只总结各用法的接入要点与性能特征：

| 用法 | 接入要点 | 性能特征 & 适用场景 |
|---|---|---|
| **内存模式（默认）** | `WX.CreateUnityWebRequest(url)` → `SendWebRequest()` → `downloadHandler.data` 拿 `byte[]` | 响应数据 **底层走 base64 编解码**（JS Base64 → C# `Convert.FromBase64String`）每字节约 4/3 膨胀 + 双向 CPU 开销；**仅适合几百字节 ~ 几百 KB 的短数据**（JSON / 小图片 / 小 AB 等） |
| **文件模式（推荐）** | 先 `req.SetRequestHeader(WxUnityWebRequest.HEADER_USE_DOWNLOAD_FILE, "1")`→发送→从 `downloadHandler.nativeFilePath` 拿宿主原生绝对路径，直接 `File.ReadAllBytes` / `AssetBundle.LoadFromFile` | AHP 通路下 `wx.downloadFile` **直接落盘** + `nativeFilePath` **零拷贝**，C# 堆无需承载文件内容，内存占用极低；**一律推荐用于 AB / 音视频等大文件下载** |
| **AB 一步式加载** | `WX.CreateUnityWebRequestAssetBundle(url)` → `SendWebRequest()` → `DownloadHandlerWxAhpAssetBundle.GetContent(req)` 直接拿 `AssetBundle` | 底层同文件模式（零拷贝）；**完全对齐 Unity 原生 `UnityWebRequestAssetBundle.GetAssetBundle` + `DownloadHandlerAssetBundle.GetContent`**，业务代码迁移只需替换类名 |

**POST body 注意**：上行 body 同样走内存模式（`Convert.ToBase64String(uploadHandler.data)`），建议 body 保持小体积（后续会优化成共享内存/直传）。

---

## e. WebSocket

### e.1 能力速览

AHP 环境下通过 **`WX.CreateWebSocket(url)`** 静态工厂方法创建长连接实例，用法上对齐 WebSocketSharp 常用子集（`ConnectAsync` / `SendAsync` / `CloseAsync` + `OnOpen` / `OnMessage` / `OnClose` / `OnError` 事件），底层走 `wx.connectSocket`；WebGL / Editor 下 `WX.CreateWebSocket` 返回 `null` 并输出一次警告（业务侧建议按平台宏选择直接使用 Unity 原生 `System.Net.WebSockets` / 第三方 `WebSocketSharp` 等实现）。

- 事件回调全部在 **Unity 主线程**触发，可直接操作 UI / 场景对象
- 支持文本消息 + 二进制消息
- `WxWebSocketMessageEventArgs.IsBinary` 自动区分消息类型

> `WxWebSocket` 是转换插件内部实现类型，业务侧只需从 `WX.CreateWebSocket(...)` 拿到返回值继续操作即可（用 `var` 接住最省事）。

### e.2 接入方式 & 性能预期（重要）

完整代码请参考示例 [Samples~/WebSocketDemo.cs](Samples~/WebSocketDemo.cs)（覆盖 `ConnectServer` / `SendText` / `SendBinary` / `CloseConnection` 4 个可绑定按钮的入口方法，改 `DEMO_URL` 即可跑通，示例默认指向公共 echo 服务）。下面只总结接入要点与性能特征：

**接入要点**（写法接近 WebSocketSharp）：

1. `var ws = WX.CreateWebSocket("wss://...");`（非 AHP 环境返回 `null`，需先判空）
2. 订阅事件：`ws.OnOpen` / `ws.OnMessage` / `ws.OnClose` / `ws.OnError`
3. 调用 `ws.ConnectAsync()` 发起连接
4. 发送：`ws.SendAsync(string)`（文本）/ `ws.SendAsync(byte[], offset, length)`（二进制）
5. 关闭：`ws.CloseAsync()`
6. `OnMessage` 事件参数 `WxWebSocketMessageEventArgs.IsBinary` 自动区分文本 / 二进制；文本取 `e.Data`，二进制取 `e.RawData`

> 所有事件回调均在 **Unity 主线程** 触发，可直接操作 UI / 场景对象。

**性能特征**：

| 消息类型 | 底层传输 | 适用场景 |
|---|---|---|
| **文本**（`SendAsync(string)` / `OnMessage[text]`） | C# ↔ JS **直接以字符串透传**，无编解码开销 | 聊天 / 信令 / JSON 等任意体积，可放心使用 |
| **二进制**（`SendAsync(byte[])` / `OnMessage[binary]`） | 底层走 **base64 编解码**（发送：C# Base64 → JS 解码为 ArrayBuffer；接收：JS Base64 → C# 解码为 byte[]），每字节约 4/3 膨胀 + 双向 CPU 开销 | **仅适合短数据**（心跳包 / 小型二进制协议帧，建议几百字节量级）；**不适合频繁发送大块 buffer**（后续会优化成共享内存/直传） |

**其他注意事项**：
- 微信真机默认拒绝 `ws://` 明文协议，请使用 `wss://`
- 业务代码里无需显式引用 `WxWebSocket` 类型，用 `var ws = WX.CreateWebSocket(...)` 接住即可

---

## f. 编写自定义 jslib 函数的规范（Callback 类通道）

如果业务方需要为自定义场景编写 AHP 模式下运行的 jslib，**回调句柄 `cb` 必须是 jslib 函数的第一个形参**（对齐 WebGL 官方约定）：

```js
mergeInto(LibraryManager.library, {
  // cb 作为第一个形参；WebGL / AHP 两种模式共用一份源码
  biz_my_callback_fn: function (cb, arg1, arg2) {
    // WebGL 模式：cb 是函数指针 int，Module.dynCall_vi(cb, x) 回推
    // AHP  模式：cb 是 callbackId 字符串，用 sendBizCallback(cb, [...]) 异步回推
  },
});
```

```csharp
BizBridge.RegisterPersistentCallback(
    "biz_my_callback_fn",
    (Action<string[]>)(evt => { /* 处理事件 */ }),
    arg1Value, arg2Value    // ← 只传业务参数，不用传 cb
);
```

！！常见错误：把 `cb` 放在业务参数之后（如 `function (arg1, cb)`）。这在 WebGL 模式下勉强能跑，但 AHP 模式下 `arg1` 会拿到 `callbackId` 字符串，功能异常。

**其他两类通道无此约束**：

| 通道 | 触发方式 | args 结构 |
|---|---|---|
| `BIZ_OneWayNoReturn` | C# `SendOneWay` | args 全是业务参数（无 cb） |
| `BIZ_SyncReturn` | C# `CallSync` | args 全是业务参数（无 cb） |
| `BIZ_OneWayCallback` | C# `RegisterCallback` / `RegisterPersistentCallback` | **args[0] = cb，args[1..N] = 业务参数** |

---

## 常见问题

**Q1：UnityWebRequest 文件模式的 `nativeFilePath` 是空的？**
必查两点：（1）请求 URL 是否命中业务方 `unityNamespace.isCacheableFile(url)` 白名单（决定是否落盘缓存）；（2）`game.js` 里 `createAhp(...)` 前是否已挂 `GameGlobal.managerConfig`（用于把 `DATA_CDN` 桥接到 `unityNamespace` 供 URL 前缀剥离）。

**Q2：WebGL / Editor 下 `WX.CreateUnityWebRequest*` / `WX.CreateWebSocket` 返回 null？**
`WXAhp.cs` 的所有工厂方法仅在 `UNITY_ANDROID && !UNITY_EDITOR`（AHP 真机环境）下真正构造对象，其他平台会返回 `null` 并在首次调用时输出一次警告日志（`[WXAhp] 该接口仅在 Android AHP 运行环境下有效，其他平台将直接返回 null。`）。业务侧建议按平台宏分叉：AHP 环境走 `WX.CreateXxx`，WebGL / Editor 走 Unity 原生 API（`UnityWebRequest` / `System.Net.WebSockets` 等）。

**Q3：如何在 C# 侧做强类型 JSON 解析？**
本包刻意保持极简，不做解析。业务可自行引入 `LitJson`（转换插件内部已在用）/ `Newtonsoft.Json` / `Unity JsonUtility` 等按需处理。

**Q4：`GameGlobal.WXAhpKit` 挂了但 jslib 里读到的还是 `null`？**
可能是 `game.js` 里 `createAhp()` 抛异常（`ahp` 为 null 导致 `GameGlobal.WXAhpKit` 没挂上）。请检查 console 是否有 `[ahp] requirePlugin ... failed` 或 `[ahp] createMiniGameAndroidHighPerformance failed` 的警告日志，一般是 `game.json` 里 `plugins.MiniGameAndroidHighPerformance` 声明缺失、`packageName` 与 `subPackageType=androidHighPerformance` 分包 root 不匹配、或宿主 `unityNamespace.DATA_CDN` 未初始化导致的。
