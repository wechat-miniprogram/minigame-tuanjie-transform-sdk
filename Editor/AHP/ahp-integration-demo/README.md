# wx ahp · Samples

> **微信小游戏「安卓高性能模式（AHP）」C# 侧集成示例包**
>
> 本包仅提供 C# 侧的集成示例和文档，帮助你快速把插件能力接入到自己的 Unity 游戏工程里。
---

## 文档说明

| 文档 / 目录 | 内容 |
|---|---|
| **本文档（README.md）** | 集成总览：如何装 AHP 转换插件 / game.js 关键改造 / 目录结构 |
| [csharp/README.md](csharp/README.md) | C# 侧完整集成指南：前置条件 / game.js 改造 / UnityWebRequest / WebSocket / 自定义 jslib |
| [csharp/Samples~/](csharp/Samples~/) | 4 份 C# 示例（3 个独立脚本 + 1 个完整 Unity 工程） |
| [js/csharp-js-bridge-minigame-demo/](js/csharp-js-bridge-minigame-demo/) | 完整小游戏 Demo：上述 Unity 工程的**导出产物** + 关键 game.js 改造，微信开发者工具可直接打开跑 AHP 一条龙 |

---

## AHP集成说明

**业务方现在只需要做两件事**即可完成 AHP 集成：

1. 装好 AHP 版转换插件（Unity 工程侧）
2. 在 `game.js` 中挂载 `GameGlobal.WXAhpKit`（宿主侧，几行代码）

本包（**Samples**）只是为第 2 步的接入提供**参考实现和示例**，包含以下四类内容：

- **UnityWebRequest 示例**：3 种下载 + 5 种上传的完整用例（原生写法版 + 官方 API 别名版）
- **WebSocket 示例**：连接 / 发文本 / 发二进制 / 关闭
- **完整 Unity 工程示例**：`CSharpJsBridgeUnityDemo/`，业务自建 C# ↔ JS 双向通路的开箱即用参考
- **完整小游戏 Demo**：`js/csharp-js-bridge-minigame-demo/`，上述 Unity 工程的**导出产物** + 关键 game.js 改造，微信开发者工具直接打开即可跑 AHP 一条龙

---

## 工程文件结构

```
ahp-integration-demo/
├── README.md                              # **本文档** 集成总览
│
├── csharp/
│   ├── README.md                          # C# 侧完整集成指南
│   └── Samples~/                          # C# 集成示例
│       ├── UnityWebRequestDemo.cs         # UnityWebRequest 示例（AHP 侧原生写法）
│       ├── UnityWebRequestAliasDemo.cs    # UnityWebRequest 示例（官方 API 别名写法，双模式分流）
│       ├── WebSocketDemo.cs               # WebSocket 完整示例（连接/收发/关闭）
│       └── CSharpJsBridgeUnityDemo/       # 完整 Unity 工程：C# ↔ JS 双向通路开箱即用示例
│           ├── Assets/
│           ├── Packages/
│           └── ProjectSettings/
│
└── js/
    └── csharp-js-bridge-minigame-demo/    # 完整小游戏 Demo（上述 Unity 工程的导出产物）
        ├── README.md                      # 小游戏 Demo 说明 + game.js 改造 3 步指南
        ├── game.js                        # ⭐ 关键改造后的入口文件
        ├── game.json                      # 声明 AHP 分包 + v2 版启动插件
        ├── biz-jslib/                     # AHP 转换插件自动生成的 5 份 JS
        └── ...                            # Unity WebGL 构建产物 + 其他附属文件
```

**业务小游戏工程的目标结构**：

```
your-minigame/
├── game.js                                # 你原来的入口，加几行接入 v2 版启动插件（见下节）
├── game.json                              # 加 plugins + subpackages 段（见下节）
├── pkgcode/                               # AHP 子包目录（与 subpackages.root 一致，构建产物无需手写）
└── biz-jslib/                             # AHP 转换插件输出的 jslib 函数表
    └── _index.js
```

---

## game.json 必要配置（硬约束）

```jsonc
{
  "subpackages": [
    {
      "name": "pkgcode",                              //  固定值，不可改
      "root": "pkgcode/",                             //  固定值，不可改（必须以 / 结尾）
      "subPackageType": "androidHighPerformance",     //  固定值，不可改
      "resourcePackageId": "1781098804"               //  业务可自定义（上传 AHP 版本包时后台分配，上传插件会自动修改，也可人工指定）
    }
  ],
  "plugins": {
    "MiniGameAndroidHighPerformance": {
      "version": "0.0.25",  // 插件版本号，不定期更新
      "provider": "wx7397ecbc0b3bb0f3",                   // 固定 AppId
      "contexts": [{ "type": "isolatedContext" }]
    }
  }
}
```

---

## game.js 关键改造

**只需 3 步**，即可把 v2 版启动插件接入宿主 `game.js`：

### 1) 引入 `bizFunctions`

```js
const bizFunctions = {
  // ===== AUTO-GENERATED-FROM-JSLIB-BEGIN =====
  // 由 AHP 转换插件自动生成的 jslib 函数表，请勿手工修改
  ...require('./biz-jslib/_index.js'),
  // ===== AUTO-GENERATED-FROM-JSLIB-END =====
};
```

### 2) `requirePlugin` + `createAhp` 拿到 ahp 实例

```js
let createAhp = null;
try {
  const pluginModule = requirePlugin('MiniGameAndroidHighPerformance', {
    enableRequireHostModule: true,
    customEnv: { wx, unityNamespace },
  });
  createAhp = pluginModule && pluginModule.default;
} catch (e) {
  console.warn('[ahp] requirePlugin failed:', e && (e.message || e));
}

let ahp = null;
if (typeof createAhp === 'function') {
  try {
    ahp = createAhp({
      packageName: '/pkgcode/',   // 必须与 game.json 里 subpackages.root 一致
      bizFunctions,
      unityNamespace,
    });
  } catch (e) {
    console.warn('[ahp] createAhp failed:', e && (e.message || e));
  }
}
```

### 3) 挂到 `GameGlobal.WXAhpKit` 一个入口对外暴露

**这是最关键的一步**，对齐通用启动插件 `WXGameKit` 的做法——`ahp` 实例本身就是入口：

```js
if (ahp) {
  // 一个入口 GameGlobal.WXAhpKit 统一暴露：
  //   • WXAhpKit.enterLaunchFlow / canIUse / download / getStatus / exit
  //                                    —— AHP 生命周期 API
  //   • WXAhpKit.uwrHost              —— UnityWebRequest 通路 host（供转换插件 jslib 用）
  //   • WXAhpKit.wsHost               —— WebSocket 通路 host（供转换插件 jslib 用）
  //   • WXAhpKit.sendBizMessage(m,s)  —— JS → C# 反向 SendMessage 通路
  GameGlobal.WXAhpKit = ahp;
  console.log('[ahp] GameGlobal.WXAhpKit hooked');
}

// 启动分流：AHP 优先，失败降级 H5
if (!ahp) {
  startWebGL();
} else {
  ahp.enterLaunchFlow().catch((err) => {
    console.warn('[ahp] enterLaunchFlow rejected, fallback to H5. code=', err && err.code);
    startWebGL();
  });
}
```

> **完整 `game.js` 示例**：参考 `csharp-js-bridge-minigame-demo/game.js`。

---

## 下一步

- 详细的 C# 侧集成流程、UnityWebRequest / WebSocket API 说明、性能特征、常见问题 → 见 [csharp/README.md](csharp/README.md)
- 具体示例代码 → 见 [csharp/Samples~/](csharp/Samples~/)
