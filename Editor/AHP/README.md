# AHP (Android High Performance) 构建模块

将 Unity 导出的 Android Gradle 工程转换为微信小游戏 AHP 插件（`plugin-debug.wxapkg`）。

## 版本兼容状态

> **⚠️ 此表必须与 `GradlePatchRegistry.cs` 中的注册行保持同步。**
> 新增/移除已验证版本时，同步更新此表。

| 引擎 | 已验证基线 | fallback 覆盖 | AGP | Gradle | JDK | Windows | macOS | Linux |
|------|-----------|--------------|-----|--------|-----|---------|-------|-------|
| Unity 2020 | 2020.3.25f1 | 所有 2020.x.x | 4.0.1 | 6.1.1 | 8+ | ✅ 已验证 | ⚠️ 待验证 | ⚠️ 待验证 |
| Unity 2021 | 2021.3.30f1 | 所有 2021.x.x | 4.0.1 | 6.1.1 | 8+ | ✅ 已验证 | ⚠️ 待验证 | ⚠️ 待验证 |
| Unity 2022 | 2022.3.61f1 (Shared) | 所有 2022.x.x | 7.x | 7.3.2 | 11+ | ✅ 已验证 | ⚠️ 待验证 | ⚠️ 待验证 |
| Unity 2023 | — | — | — | — | — | ❌ 未适配 | ❌ 未适配 | ❌ 未适配 |
| Tuanjie 1 | 1.6.10 | 所有 1.x.x（含 1.8.5） | ~7.x | 7.3.2 | 11+ | ⚠️ 待验证 | ⚠️ 待验证 | ⚠️ 待验证 |

> **平台差异处理**：代码通过 `Application.platform` 分支覆盖三平台差异——
> Gradle 可执行选择（`gradle.bat` / `gradle`）、可执行权限（`chmod +x`）、
> JDK 路径探测（`AHPPathUtils.ResolveJdkHome`）、进程启动（`UseShellExecute=false`）。
>
> **Gradle 来源优先级（AHP 导出）**：`custom > Unity 匹配的 gradle > 工程/Unity 自带 gradlew > 匹配的 SDK offline gradle > SDK gradlew 模板`。
> 当 Unity 仅提供 `lib/*.jar` 而没有独立 `bin/gradle` 时，回退到已有 `gradlew`；
> wrapper 必须具备启动脚本、`gradle-wrapper.jar` 和可用的 `distributionUrl`。
>
> **JDK 版本**由 AGP 决定，AHP 代码不硬编码，仅透传 Unity Editor 配置的路径给 Gradle。
>
> **AHP SDK 版本**从 `localAar/` 自动探测 · **Kotlin** 1.5.0（`GradlePatchContext.KOTLIN_VERSION`）

---

## 1. 设计原理 — DLL 共存与双模式桥接

SDK 通过 U-P 架构实现 WebGL 和 AHP 双模式共存：

```
Protected/ (C# 源码)
  → csc + Obfuscar 混淆
  → wx-runtime.dll         (UNITY_WEBGL 编译)
  → wx-runtime-ahp.dll     (UNITY_ANDROID 编译)
  → wx-runtime-editor.dll  (UNITY_EDITOR 编译)
```

同一套公开 API（`WX.*`），编译期通过宏选择底层通信路径：

| | WebGL (WASM) | AHP (Android) |
|---|---|---|
| C# → 宿主 | `[DllImport]` → jslib → JS | `AndroidJavaObject.Call()` → JNI |
| 异步回调 | `SendMessage` / `dynCall` | `onHostEvent` → 反射调用 |
| 同步调用 | WASM 原生同步 | `AutoResetEvent.WaitOne(10s)` |
| 宏守卫 | `#if UNITY_WEBGL && !UNITY_EDITOR` | `#if UNITY_ANDROID && !UNITY_EDITOR` |

---

## 2. 版本兼容 — GradlePatch 路由架构

### 2.1 三层结构

```
GradlePatchRegistry  →  GradlePatchFactory  →  IGradlePatch
  (版本路由表)            (工厂方法)              (具体 patch 类)
```

### 2.2 目录组织

```
GradlePatch/<TargetFile>/
├── Shared/       ← 2022.3.61f1 基线（AGP 7.x, plugins DSL, namespace DSL）
├── Unity2020/    ← 2020.3.25f1 已验证（AGP 4.0.1, 无 plugins 块）
├── Unity2021/    ← 2021.3.30f1 已验证（AGP 4.0.1, 无 plugins 块）
└── Tuanjie1/     ← 1.6.10 已验证（Gradle 结构与 2022 一致）
```

### 2.3 路由规则 (highest-specificity-wins)

| 精度 | 示例 | 说明 |
|------|------|------|
| 3 (patch) | `U(2020, 3, 25)` | 精确命中已验证版本 |
| 1 (major) | `U(2020)` | 同大版本 fallback，复用基线 patcher |
| 无命中 | | throw `NotSupportedException` |

### 2.4 各版本 Gradle 关键差异

| | Unity 2020 | Unity 2021 | Unity 2022 (Shared) | Tuanjie 1.x |
|---|---|---|---|---|
| AGP | 4.0.1 | 4.0.1 | 7.x | ~7.x |
| root plugins {} | 无 | 无 | 有（需注释） | 有（需注释） |
| namespace DSL | 不支持 | 不支持 | 支持 | 支持 |
| ndkPath 硬编码 | 无 | 无 | 有（需注释） | 有（需注释） |
| BuildIl2Cpp 签名 | 5 参数 | 2 参数 | 2 参数 | 2 参数 |
| root build.gradle | allprojects 嵌套 | 独立 buildscript | 独立 buildscript | 独立 buildscript |

### 2.5 隔离保证

每个版本子文件夹的 patch 类**完全独立**，不引用 Shared 层。
修改 Shared 层只影响 Unity 2022+，2020/2021/Tuanjie 不受影响。

---

## 3. 执行流程

```
ExportAHP()
│
│  Phase 1: AHPProjectExporter.ExportAndroidProjectFolder()
│  ─────────────────────────────────────────────────────────
├── PreCheck → 逐项检测 + 自动修正 ARM64/IL2CPP/FramePacing/GraphicsAPIs
│   ├── 每项在检测点内联生成警告 → out List<string> warnings
│   ├── GUI: 弹出提示框（消息 + "不再提醒" checkbox + "已知悉"）· 不可取消
│   └── CLI: Debug.LogWarning 逐项输出
├── 备份 Editor 状态 + NDK/SDK/JDK 环境
├── SwitchActiveBuildTarget(Android)
├── BuildPipeline.BuildPlayer()
└── finally: 恢复环境（不切换平台）
│
│  Phase 2: try-finally 包裹
│  ─────────────────────────────────────────────────────────
├── 拷贝 localAar（AAR 依赖）
├── AHPProjectBuilder.Build()
│   ├── EnsureLocalProperties(sdk.dir, ndk.dir)
│   ├── GradleProjectVersion.Detect()
│   ├── GradlePatchRegistry 版本路由
│   ├── GradleFilePatcher.Apply() — 幂等修补 5 个 Gradle 文件
│   ├── FixAndroidManifest
│   └── gradle assemblePluginRelease → plugin-debug.wxapkg
├── 拷贝 demo 工程
└── finally: RestoreBuildTarget(success)
    ├── 成功 → SwitchActiveBuildTarget(原平台)
    └── 失败 → 不切换，保留 Console 错误日志
```

**平台恢复原则**：`SwitchActiveBuildTarget` 会清 Console（domain reload），
因此仅全流程成功后执行，所有失败路径保留完整日志现场。

---

## 4. 新增版本适配 — 4 步全加法

适配新 Unity 版本（如 2023.x）只需**添加文件**，不修改已验证版本代码：

### Step 1: 建版本子文件夹 + patch 类

```
GradlePatch/LauncherBuildGradle/Unity2023/
  LauncherApplyMinigamePluginPatch_Unity2023_x_x.cs
  ...
```

- 若 Gradle 结构与 Shared（2022 基线）一致 → 类内部直接转发 Shared 层同名类（inner 转发）
- 若有差异 → 写带 `_impl` 后缀的独立实现

### Step 2: 新增工厂方法

在 `GradlePatchFactory` 中添加：

```csharp
internal static IGradlePatch[] LauncherBuildGradle_Unity2023() => new IGradlePatch[]
{
    new LauncherApplyMinigamePluginPatch_Unity2023_x_x(),
    ...
};
```

### Step 3: 注册到 UnityPatchRegistry

```csharp
// patch 级精确入口
new PatchRegistration(GradleTargetFile.LauncherBuildGradle, U(2023, x, x), GradlePatchFactory.LauncherBuildGradle_Unity2023()),
// major fallback
new PatchRegistration(GradleTargetFile.LauncherBuildGradle, U(2023),       GradlePatchFactory.LauncherBuildGradle_Unity2023()),
```

### Step 4: 实机验证

验证清单：
- [ ] `gradle assemblePluginRelease` 成功
- [ ] 产出 `plugin-debug.wxapkg` 大小合理
- [ ] 微信开发者工具加载 demo 工程正常
- [ ] 真机运行 AHP 插件正常

> **快速接入捷径**：若新版本 Gradle 结构与 Shared 一致，所有 patch 类用 inner 转发，
> 无需理解每个 patch 的具体逻辑，5 个 TargetFile × 每个 2-7 个类 ≈ 20 个转发类即可完成适配。

---

## 5. 更新 localAar（AHP SDK 依赖）

`localAar/` 是 AHP Gradle 插件 + Runtime 的本地 Maven 仓库，包含以下 artifact：

```
localAar/com/tencent/mm/minigame/
├── gradle-plugin/          ← Gradle 构建插件
├── manifest-parser/        ← AndroidManifest 解析器
├── plugin-sdk/             ← AHP Runtime AAR（C# JNI 桥接目标）
├── runtime/                ← 运行时依赖
├── transform/              ← 字节码转换
└── transform-kit/          ← 转换工具库
```

### 更新步骤

1. **替换整个 `localAar/com/` 目录**为新版本的 Maven 仓库文件
2. **无需修改任何代码** — 版本号从 `gradle-plugin/maven-metadata.xml` 的 `<release>` 标签自动探测

```xml
<!-- localAar/com/tencent/mm/minigame/gradle-plugin/maven-metadata.xml -->
<metadata>
  <versioning>
    <release>1.7.0.4c2116c0.793</release>  ← 此值被自动读取
  </versioning>
</metadata>
```

### 自动探测机制

`GradlePatchContext.SdkPluginVersion` 属性在构建时自动从 `maven-metadata.xml` 读取版本号，
注入到 Gradle 脚本的 `wx_minigame_sdk_version` 变量中。所有 patch 通过 `ctx.SdkPluginVersion` 引用，
无需手动同步硬编码常量。

探测路径：`{SDK}/Editor/AHP/localAar/com/tencent/mm/minigame/gradle-plugin/maven-metadata.xml`

> **Fallback**：若 `maven-metadata.xml` 不存在或解析失败，使用 `SDK_PLUGIN_VERSION_FALLBACK` 常量兜底并输出 LogWarning。
