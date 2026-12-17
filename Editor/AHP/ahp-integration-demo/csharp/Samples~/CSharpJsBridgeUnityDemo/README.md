# CSharpJsBridgeUnityDemo · C# ↔ JS 双向通路完整 Unity 工程示例

一份**开箱即用的最小 Unity 工程**，演示如何基于 `wx-ahp-sdk` 打通 C# ↔ JS 双向通信。

---

##  工程目录结构

```
CSharpJsBridgeUnityDemo/
├── Assets/
│   ├── Scenes/Test.unity                场景：挂着一个 GameObject "TestMain"
│   ├── Scripts/
│   │   ├── TestMain.cs                  演示脚本（挂在 Test.unity 场景的 TestMain 上）
│   │   └── BizApi.cs                    业务扩展 API 封装（C# ↔ JS 双向通路桩）
│   └── Plugins/
│       └── BizApiWebGL.jslib            WebGL 侧桩函数（AHP 转换器会自动扫描并注入到 game.js）
├── Packages/manifest.json               Unity 官方标准包依赖
└── ProjectSettings/                     Unity 2021.3.30f1 工程配置（productName / EditorBuildSettings 等）
```

---

##  使用步骤

### 1. 打开工程前，先装 AHP 转换插件

**必须先装转换插件**，否则工程一打开就是满屏红线（找不到 `WeChatWASM.*` 命名空间）。

安装方式：把 AHP 转换插件（`WX-WASM-SDK-V2` 目录 + 或对应 `.unitypackage`）导入到本工程的 `Assets/` 下。转换插件详细安装文档见 [`wx-ahp-sdk/csharp/README.md`](../../README.md#前置条件先装-ahp-小游戏导出插件) 的「前置条件」章节。

### 2. Unity 打开工程

- Unity 版本：**2021.3.30f1**（其它 2021 LTS 版本理论上也可用，2020/2022 未测）
- 打开后在 `Project` 面板双击 `Assets/Scenes/Test.unity` 打开场景
- 场景里有一个 GameObject 叫 **`TestMain`**（挂着 `Scripts/TestMain.cs`）

### 3. 导出 WebGL 小游戏并把 `wx-ahp-sdk` 接入 `game.js`

按 [`wx-ahp-sdk/README.md`](../../../README.md) 的「集成骨架」章节：
- `game.json` 加 `subpackages` + `plugins.MiniGameAndroidHighPerformance` 配置
- `game.js` 里 `installAhp({ bizFunctions, webglSendMessageTarget: 'TestMain' })` — 注意这里传 **`'TestMain'`**（与本工程场景里的 GameObject 名一致）

### 4. 真机验证

跑起来后可以在小游戏调试器（vConsole / adb logcat）看到 `TestMain.cs` 输出的 5 类交互日志。

---

##  关于 GameObject 名字

`TestMain.cs` 里调 `BizApi.SetListener(nameof(TestMain))`——传入字符串 `"TestMain"`：

| 模式 | 是否依赖 GameObject 名字 | 原因 |
|---|---|---|
| **WebGL** |  **强制依赖** | JS 侧 `Module.SendMessage(goName, method, arg)` 靠 `GameObject.Find(goName)` 反射定位实例方法，goName 必须精确匹配 |
| **AHP** |  不依赖 | 走 SDK 内置的 `BizBridge` 事件订阅链路（`RegisterSendMessageHandler` → 内部映射表 → 主线程调度），跟 GameObject 名字无关 |

**建议**：即使只跑 AHP 模式，也让 GameObject 名字与 `nameof(TestMain)` 一致 —— 这样同一份 C# 代码在双模式下都能跑通，无需按平台分叉。

---

##  相关文档

- [`wx-ahp-sdk/README.md`](../../../README.md)：SDK 总览 + JS 侧集成
- [`wx-ahp-sdk/csharp/README.md`](../../README.md)：C# 侧完整集成指南
- [`wx-ahp-sdk/AHP_VERSION_MANAGEMENT.md`](../../../AHP_VERSION_MANAGEMENT.md)：AHP 版本管理专项
