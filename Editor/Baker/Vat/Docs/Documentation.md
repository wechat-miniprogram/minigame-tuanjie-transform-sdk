# WxGame Skinning GPU Baker 开发文档

`WxGame Skinning GPU Baker`（包名 `com.wxgame.vat-baker`，当前版本 `0.5.0`）是面向 Unity 2019.4+（推荐 Unity 2022.3 / 团结引擎，支持 Built-in 与 URP 7+ 渲染管线）与微信小游戏（WebGL 2）的角色动画烘焙与 GPU 蒙皮插件。它将顶点动画烘焙（VAT）、烘焙骨骼 GPU 蒙皮、实时骨骼 GPU 蒙皮、分页数据纹理、附件代理、Root Motion、Shader 自动注入和 GPU Instancing 整合在同一套烘焙流程中。

如果是首次接入，建议先按 [快速开始](./快速开始.md) 跑通单个角色。

---

## 1. 能力与适用边界

### 核心能力

- **三种运行模式按角色独立配置**：`BakedVertices`、`BakedBones`、`GPUSkin`。
- **分页数据纹理**：支持 Clip Atlas、二维纹理平铺与 `Texture2DArray` 分页，自动适配便携 WebGL 2 纹理尺寸限制（单边最大 `2048`，最多 `256` 层切片）。
- **状态机与过渡**：烘焙模式下内置 `WxVATAnimator` 与状态机核心，支持 Base Layer + 1 个 Override 层（`BakedBones` 模式支持带单分界父骨骼的 `AvatarMask` 上下半身分层）、CrossFade、`Simple 1D` 及全部三种 2D Blend Tree（`Simple Directional 2D` / `Freeform Directional 2D` / `Freeform Cartesian 2D`）、四路采样混合及多 Renderer 统一时钟。
- **挂点、Root Motion 与动画事件**：支持骨骼挂点代理与对象迁移、四路 SampleSet Root Motion 合成以及 `AnimationEvent` 派发。
- **Shader 无侵入自动注入**：读取源 Shader 自动生成支持 GPU 动画与 Instancing 的缓存 Shader，不修改源 Shader 文件。
- **可逆工作流与自动化验收**：支持一键还原与清理生成资产，并提供动画机数值快检与隔离场景逐帧像素对比工具。

### 主要限制

- 支持 **Unity 2019.4+**（推荐 Unity 2022.3 / 团结引擎）与 **Built-in / URP（7+）** 渲染管线，暂不支持 HDRP；常规骨骼层级与 FBX 开启 `Optimize Game Objects` 的角色均支持直接烘焙。
- **仅支持 WebGL 2.0（不支持 WebGL 1.0）**：VAT / GPU Skinning Shader 依赖 `SV_VertexID`、`Texture2DArray` 与 GPU Instancing。打包 WebGL 时须在 `Player Settings → Other Settings → Graphics APIs` 中移除 `OpenGLES2`、仅保留 `OpenGLES3`，微信小游戏导出工具中须开启 **WebGL 2.0**（否则会触发 `SV_VertexID semantic is not supported on GLES 2.0` 编译错误）。
- Shader 自动适配支持手写 `HLSLPROGRAM`（URP）与 `CGPROGRAM`（Built-in）顶点/片元 Shader，以及 Built-in 常用内置 Shader（`Standard`、`Standard (Specular setup)`、`Unlit/*`、`Mobile/Diffuse`、`Mobile/Bumped*`、`Legacy Shaders` 漫反射/高光/法线/透明/镂空系列）；不支持 Shader Graph、自定义 Surface Shader（`#pragma surface`）、宏生成顶点函数或嵌套 Include 中的顶点函数。
- 烘焙状态机（`BakedVertices` / `BakedBones`）最多同时保留 **4 路**有效采样，且不覆盖原生 `AnimatorController` 的全部高级特性（详见 [第 8 节](#8-animatorcontroller-转换约束)）。

---

## 2. 环境与依赖要求

| 项目 | 要求 |
| --- | --- |
| Unity 版本 | `2019.4+`（推荐 `2022.3` / 团结引擎） |
| 渲染管线 | Built-in 渲染管线或 URP（`7+`，推荐 URP `14`） |
| 目标图形能力 | **仅支持 WebGL 2.0（`OpenGLES3`）**，不支持 WebGL 1.0（`OpenGLES2`）；需支持 `Texture2DArray` 与 `SV_VertexID` |
| 数据纹理便携上限 | 单页最大 `2048 × 2048`，数组切片最多 `256` |

> 数据纹理上限在 `GpuBakeTargetTextureLimits` 中按“编辑器硬件上限与便携 WebGL 2 上限（2048 / 256）取较小值”计算，以保证烘焙产物在移动端 WebGL 2 设备上可用。

---

## 3. 安装与编辑器入口

### 安装

- **Package Manager**：**Window → Package Manager → + → Add package from disk...**，选择插件根目录的 `package.json`。
- `Packages/manifest.json`：

```json
{
  "dependencies": {
    "com.wxgame.vat-baker": "file:<插件目录路径>/com.wxgame.vat-baker"
  }
}
```

- 使用对应的`.unitypackage` 文件

### 菜单与配置入口

安装后会在 Unity 编辑器中注册以下入口：

| 入口路径 | 用途 |
| --- | --- |
| `微信小游戏/动画烘焙工具/Baker Panel` | 主工作台（**Batch Baker**）：扫描角色、查看内存预估、选择模式、批量烘焙/还原、发起诊断 |
| `微信小游戏/动画烘焙工具/Diagnostics` | 效果验收诊断窗口（**Skinning GPU Diagnostics**）：提供动画机快速验收（`PASS` / `FAIL`）与逐帧像素对比 HTML 报告 |
| `微信小游戏/动画烘焙工具/Experimental` | 实验性工具：批量将工程内 `Animator` 源码引用适配为 `WxVATAnimator` 并支持回滚 |
| `Edit/Project Settings/动画烘焙工具` | 项目级配置：默认驱动与采样率、VAT 内存告警阈值、Shader 缓存清理、Live GPU Skinning 运行时池/剔除/LOD 参数 |

---

## 4. 三种运行模式选型

在 **Batch Baker** 面板中，每个角色可以独立指定模式。

| 维度        | `BakedVertices`                           | `BakedBones`                          | `GPUSkin`                            |
| --------- | ------------------------------------ | ---------------------------------------- | ---------------------------------------- |
| 底层驱动      | `BakedStateMachine`（`WxVATAnimator`） | `BakedStateMachine`（`WxVATAnimator`）     | 原生 `UnityEngine.Animator`                |
| 形变方式      | GPU 采样烘焙顶点位移                         | GPU 采样烘焙骨骼变换并实时蒙皮                        | CPU 计算实时骨骼，上传共享矩阵池由 GPU 蒙皮               |
| 纹理格式      | 固定 `RGBA32`                          | 固定 `RGBAHalf`                            | 运行时动态矩阵池，无离线动画纹理                         |
| 纹理内存增长因素  | 顶点数 × 总帧数                            | 骨骼数 × 总帧数（与顶点数无关）                        | 仅随同屏实例数与骨骼容量档位分配                         |
| 骨架与挂点     | 移除实时骨架，使用烘焙附件代理；默认还会禁用未使用的纯 Transform 骨骼节点 | 移除实时骨架，使用烘焙附件代理                          | 保留原骨架，骨骼子物体直接跟随                          |
| 状态机约束     | 受烘焙状态机约束，不支持 `AvatarMask`（见第 8 节）                     | 受烘焙状态机约束；支持 Base + 1 个单分界父骨骼 `AvatarMask` 分层（见第 8 节） | 无转换约束，完全保留原生 Animator 行为                 |
| 脱离原角色独立使用 | 可以                                   | 可以                                       | 不可以（依赖原角色父级 Animator 与骨架）                |
| 典型适用场景    | 顶点数少~中、动画总时长短、同屏数量极大且无 `AvatarMask` 的角色（小兵、怪物、群体 NPC）   | 顶点数高、动画总帧数多，或需要上下半身单分界 `AvatarMask` 分层的角色 | 主角、Boss 或重度依赖 IK、多层 Additive、多处分界 Mask、物理/脚本控骨、无法迁移状态机的角色 |

### 自动推荐与内存告警机制

面板的 `Auto` / 扫描默认推荐按下面三条规则生效（优先级从高到低）：

1. **状态机不兼容 → `GPUSkin`**：若角色的 `AnimatorController` 含有烘焙状态机不支持的特性（含不支持的复杂 Mask、第 3 层及以上 Layer、Additive Layer、Direct / 嵌套 BlendTree、Mirror / Foot IK 等，见 [第 8 节](#8-animatorcontroller-转换约束)），`Auto` 与扫描会自动推荐 `GPUSkin`。若手动改回 `BakedVertices` / `BakedBones`，该行 `Mode` 会标红；点击 `Bake Selected` 时还会弹出确认框，可选择仍继续烘焙、取消，或将这些角色改为 `GPUSkin`。强制走不兼容模式烘焙会直接报错。
2. **可支持的单分界 `AvatarMask` → 自动推荐 `BakedBones`**：若角色在 Override 层挂载了可支持的单分界 `AvatarMask`（且单 Renderer 骨骼数 `≤ 512`），`Auto` 与扫描会**强制自动推荐 `BakedBones`**，不受 VAT 显存阈值影响。若手动改回 `BakedVertices`，该行 `Mode` 会标红；点击 `Bake Selected` 时会弹窗拦截（仅提供「切换为 BakedBones」或「取消」），不允许以 `BakedVertices` 烘焙。
3. **无 `AvatarMask` 且 VAT 显存超阈值 → `BakedBones`**：在 `Edit → Project Settings → 动画烘焙工具` 中有一个 **VAT Memory Warning (MB)** 阈值（默认 `0.4 MB`）。扫描时若 `BakedVertices` 预估纹理内存大于阈值，会自动推荐 `BakedBones`，否则推荐 `BakedVertices`。手动切回 `BakedVertices` 时，VAT 预估列会高亮警示；`Bake Selected` 时也会弹出确认框（继续烘焙 VAT / 取消 / **将超标角色改为 Skinning**，即切为 `BakedBones` 模式）。阈值设为 `0` 可关闭该显存确认弹窗。

调整显存阈值会直接影响 `BakedVertices` 与 `BakedBones` 的默认分流，进而影响显存与运行性能；修改前请先阅读 [性能优化原理与选型指南](./性能文档.md)。

---

## 5. Batch Baker 工作流详解

打开 `微信小游戏 → 动画烘焙工具 → Baker Panel`。

### 5.1 扫描范围与面板布局

面板自上而下分为四个区域：

1. **Shared Bake Settings**：提供全局 `Override Sample Rate` 输入框（修改后立即写入项目配置并刷新列表中所有条目的内存预估）。
2. **扫描范围与全选**：
   - **Enabled Build Scenes**：点击 **Reload Enabled Scenes** 可重新同步 Build Settings 中的启用场景，点击 **Add Scene** 或 `-` 可增减目标场景。未加载的场景在扫描/烘焙时会被临时 Additive 打开，操作结束后自动恢复原场景布局。
   - **Target Folder**：指定项目内 Prefab 的扫描根目录，支持通过文件夹规则配置 Include / Exclude 路径过滤。
   - 点击 **Scan** 同时扫描列表中的所有场景和目标目录；扫描后可通过 **Select All** / **Select None** 快速勾选。
3. **快捷模式栏与可滚动角色列表**：
   - `Set Selected:` **快捷栏**（位于表头上方，勾选至少 1 个角色后可用）：提供 `Auto (<阈值>M)`（默认 `Auto (0.4M)`）、`BakedVertices`、`BakedBones`、`GPUSkin` 四个按钮，可一键批量修改当前勾选条目的模式。其中 `Auto` 会按优先级先检测状态机兼容性推荐 `GPUSkin`，再对含可支持单分界 `AvatarMask` 的角色推荐 `BakedBones`，最后按 VAT 内存阈值在 `BakedVertices` 与 `BakedBones` 之间推荐。
   - **固定表头 + 可滚动角色表格**，各列含义如下：

| 列 | 说明 |
| --- | --- |
| `Character` | 角色名称；场景条目附带 `[场景名]`，项目 Prefab 条目为可点击定位的 ObjectField |
| `BakedBones` | 预估的 `BakedBones` 纹理内存（骨骼姿势纹理 + 蒙皮权重纹理） |
| `BakedVertices` | 预估的 `BakedVertices` 纹理内存；仅当该行选为 `BakedVertices` 且超出阈值时高亮黄色提示 |
| `Mode` | 逐角色模式下拉框（`BakedVertices` / `BakedBones` / `GPUSkin`）。状态机不兼容却选用非 `GPUSkin` 时会标红；含可支持单分界 `AvatarMask` 却选用 `BakedVertices` 时也会标红。若多个条目指向同一源 Prefab（如目录 Prefab 与场景实例），修改任一条会自动同步其余条目 |
| `Source` | 来源与烘焙标记：`[Scene]`、`[Folder]`、`[Scene · Baked]` 或 `[Folder · Baked]` |
| `Status` | 角色状态（见下文 5.2） |

- 点击每行左侧的 `▶` 可展开该角色的详细信息：场景条目显示 `Scene` 与 `Hierarchy` 路径；项目 Prefab 显示 **Prefab Root Motion** 配置；非持久化场景对象显示 Bake Target 与 **Attachment Points**。

4. **底部操作栏**：显示当前选中计数 `Selected: X/Y`，并提供 **Bake Selected**、**Restore And Delete** 与 **Diagnose Selected**（仅单选已烘焙角色时可用）。

### 5.2 角色状态说明

| 状态 | 含义 |
| --- | --- |
| `Ready` | 满足烘焙前提条件，尚未烘焙，可直接勾选并执行 `Bake Selected` |
| `Baked` | 已完成烘焙并处于应用状态；可执行 `Restore And Delete` 或单选后 `Diagnose Selected` |
| `Assets` | 源 Prefab 当前未处于应用状态，但磁盘上存在历史烘焙记录或 `<name>_baked/` 输出目录 |
| `Unavailable` | 缺少必要组件或数据不完整，无法烘焙；条目下方会显示具体错误提示 |

### 5.3 场景角色与 Prefab 的处理差异

- **项目 Prefab（及其在场景中的实例）**：直接对源 Prefab 执行烘焙，所有场景实例共享结果。烘焙数据与生成的回放资产输出到源 Prefab 同级/关联的 `<name>_baked/` 目录。
- **仅存在于场景中的角色（Scene-only）**：插件会先在 `Assets/SkinningBaked/SceneSources/` 下为其创建稳定的源 Prefab 并建立连接，随后走与项目 Prefab 相同的烘焙管线。
- 再次对已烘焙角色执行 `Bake Selected` 时，插件会先恢复上一次状态再重新烘焙。

### 5.4 挂点与附件绑定（Attachment Points）

针对 `BakedVertices` 和 `BakedBones` 模式，插件支持将挂载在骨骼下的附件转换为由烘焙骨骼数据驱动的代理节点：

- **自动扫描**：常规 `[Scene]` 与 `[Folder]` Prefab 烘焙时，会自动扫描骨骼层级下的 `MeshRenderer` 作为附件挂点，无需手动逐一配置。
- **手动绑定**：对于非持久化场景对象，展开条目左侧的 `▶` 后可在 **Attachment Points** 区块点击 **Scan Attachments** 重新扫描，或通过 **Add Binding** / **Add Attached Object** 手动指定目标骨骼与武器挂点、特效挂点、空节点等非 `MeshRenderer` 对象。
- 烘焙后，这些挂载对象会自动迁移至由烘焙骨骼数据驱动的附件代理节点。
- `GPUSkin` **无需配置附件代理**：因为原活动骨架完整保留，骨骼层级下的子物体继续直接跟随骨骼运动。

### 5.5 Root Motion 配置

展开项目 Prefab 条目后，可在 **Prefab Root Motion** 区块配置：

| 模式 | 行为说明 |
| --- | --- |
| `Auto` | 先检查目标对象上是否存在 `OnAnimatorMove`（存在则解析为 `Script`），否则沿用源 `Animator` 的 `Apply Root Motion` 设置 |
| `None` | 关闭 Root Motion |
| `ApplyToVisual` | 将 Root Motion 位移/旋转应用到视觉回放节点 |
| `ApplyToTransform` | 将 Root Motion 位移/旋转应用到指定的 `Root Motion Target` Transform |
| `Script` | 不直接修改 Transform，而是触发 `WxVATAnimator.AnimatorMove` 事件并调用同 GameObject 上的 `OnAnimatorMove`，由业务脚本读取 `DeltaPosition` / `DeltaRotation` 自行处理 |

如果手动实例化独立的 Playback Prefab 且默认父节点/自身不是运动宿主，需在运行时重新指定 `GpuAnimationPlaybackCoordinator.RootMotionTarget`。

### 5.6 还原与清理

勾选已烘焙角色并点击 **Restore And Delete**：

- 恢复角色的原始蒙皮与组件状态。
- 删除该角色独占的生成资产（对于源 Prefab，会删除完整的 `<name>_baked/` 输出目录，删除不可撤销）。
- 共享 Shader 缓存目录 `Assets/SkinningBaked/ShaderCache/` **不会**被单角色还原删除。

---

## 6. 项目级配置

入口：`Edit → Project Settings → 动画烘焙工具`（配置文件保存在 `ProjectSettings/SkinningGpuBakerSettings.asset`）。

### 6.1 烘焙默认配置

| 配置项 | 默认值 | 说明 |
| --- | --- | --- |
| `Animation Driver` | `BakedStateMachine` | 通过代码 API（如 `SkinningGpuBakerEditor.Bake`）烘焙时使用的默认驱动模式（`BakedStateMachine` / `UnityAnimator`）；选 `UnityAnimator` 时自动对应 `Live GPU Skinning` |
| `Override Sample Rate` | `-1` | 动画烘焙采样率（FPS）。`-1` 表示使用每个 `AnimationClip` 自身的帧率；非负值会被钳制为至少 `1` FPS。Batch Baker 顶部也可直接修改并实时刷新预估内存 |
| `Deformation` | `VAT (Vertex Data)` | `BakedStateMachine` 下的默认形变模式：`VAT (Vertex Data)` 或 `Baked GPU Skinning` |
| `Texture Format` | 只读自动决定 | 由形变模式自动决定：VAT 固定 `Rgba32`（10-bit 压缩位移），Baked GPU Skinning 固定 `RgbaHalf` |
| `VAT Memory Warning (MB)` | `0.4` | 面板自动推荐 `BakedBones`、高亮警告及弹窗提示的 VAT 内存阈值；设为 `0` 关闭该显存确认弹窗 |
| `Hide Unused Bones After BakedVertices` | `true` | `BakedVertices` 烘焙后，自动禁用仅含 `Transform`、且不是保留对象（Renderer、挂点、Collider、脚本等）祖先节点的骨骼；`BakedBones` / `GPUSkin` 不受影响，`Restore` 时会还原 |
| `Clear VAT Shader Cache` | 操作按钮 | 清空 `Assets/SkinningBaked/ShaderCache/`。当插件升级或 Shader Include 变更导致旧缓存未更新时使用，下次烘焙会自动重新生成 |

### 6.2 Live GPU Skinning 运行时配置

在 **Edit → Project Settings → 动画烘焙工具** 的 **Live GPU Skinning Runtime** 区域，可点击按钮创建配置资产 `Assets/Settings/LiveGpuSkinningSettings.asset`（创建后会自动加入 `PlayerSettings` 的 Preloaded Assets，支持在 Play Mode 实时调整并生效）。未创建资产时运行时使用下表默认值：

| 参数 | 默认值 | 说明 |
| --- | --- | --- |
| `slotsPerPool` | `64` | 每个共享矩阵纹理池可容纳的角色实例数（对后续新建的池生效） |
| `boneCapacityStep` | `8` | 骨骼数按此步长向上取整分桶，用于匹配纹理池规格 |
| `maxPoolTextureWidth` | `1024` | 共享矩阵纹理的最大宽度（像素） |
| `cullInvisible` | `true` | 开启后，位于相机视锥外的渲染器将跳过矩阵更新 |
| `cullingPadding` | `1.0` | 视锥剔除前给渲染器包围盒每侧增加的世界空间外扩边距（米），防止边缘闪烁 |
| `lodDistances` | `{ 25, 50, 100 }` | 相机到包围盒的距离分段（米），用于降低远景角色的骨骼矩阵更新频率 |
| `lodUpdateIntervals` | `{ 1, 2, 4, 8 }` | 各距离档位的更新间隔帧数（数组长度必须比 `lodDistances` 多 1） |
| `lodHysteresis` | `0.1` | 距离阈值附近的滞回比例（`0 ~ 0.5`），防止角色在阈值边界来回跳档 |

---

## 7. Shader 自动注入与兼容性规则

### 7.1 工作机制

1. 烘焙时读取角色材质所引用 Shader 的源码（位于 `Assets/*.shader` 或 `Packages/*.shader`）。
2. 解析所有可识别的顶点入口函数，在顶点变换位置自动注入 `WXGBApplyVertexAnimation` 以及 GPU Instancing 相关宏，完整保留源 Shader 的属性、关键字、Render Queue、Render State 与各 Pass（包括 ShadowCaster 等）。
3. 转换后的 Shader 按“源 Shader GUID + 转换内容 Hash”缓存到 `Assets/SkinningBaked/ShaderCache/`。多个角色共用相同 Shader 时直接复用同一份缓存，不重复生成，也不会修改源 Shader 或其 `.hlsl` Include 文件。

### 7.2 失败关闭原则

Shader 自动注入采用 **失败关闭（Fail-Closed）** 策略：如果任一 Pass 的顶点入口、`POSITION` 语义输入或 Include 文件无法可靠解析，**整个烘焙会直接失败并报告具体原因**，不会静默回退到外观不同的通用 Shader。

### 7.3 支持与不支持的 Shader

| 类型 | 是否支持 | 说明 |
| --- | --- | --- |
| 手写 `HLSLPROGRAM` / `CGPROGRAM` 顶点片元 Shader | 支持 | 必须包含明确的 `#pragma vertex <func>`，顶点函数位于主 `.shader` 或直接 `#include` 文件中；`CGPROGRAM` 支持自定义输入结构体及 `appdata_base` / `appdata_tan` / `appdata_full`，自动升级 `#pragma target 3.5` 并在依赖 `Fallback` 投射阴影时自动补齐 `ShadowCaster` |
| Built-in 常用内置 Shader | 支持 | 支持 `Standard`、`Standard (Specular setup)`、`Unlit/*`（Texture / Color / Transparent / Cutout）、`Mobile/*`（Diffuse / Bumped Diffuse / Bumped Specular）及 `Legacy Shaders/*`（Diffuse / Specular / Bumped × 不透明 / 透明 / 镂空），自动映射至内置预适配版本 |
| Shader Graph（`.shadergraph`） | 不支持 | 无法按手写源码自动注入，需先转为手写 HLSL Shader |
| 自定义 Surface Shader（`#pragma surface`） | 不支持 | 暂不支持自定义 Surface Shader 自动注入，需改写为手写 vert/frag Shader |
| 宏拼接生成的顶点函数 / 多层嵌套 Include 中的顶点函数 | 不支持 | 解析器要求顶点入口位于主文件或直接 Include 中 |

### 7.4 不支持自动注入时的手动适配指南

如果角色的 Shader 属于上述不支持自动注入的类型（例如多层嵌套 Include、宏拼接顶点函数、非标准顶点签名，或是由 Shader Graph / Surface Shader 导出改写而来的自定义 `.shader`），开发者可以按以下 5 步**手动接入**插件的顶点动画逻辑。

> **前置条件**：手动适配后的 Shader 必须是位于 `Assets/*.shader`（或 `Packages/*.shader`）下的可读 `HLSLPROGRAM` 或 `CGPROGRAM` `.shader` 文件（Built-in `CGPROGRAM` 需声明 `#pragma target 3.5` 并在 `UnityCG.cginc` 之后引入 `VertexAnimation.hlsl`）。如果是 Shader Graph，可先通过 **View Generated Shader** 导出源码或改写为独立 `.shader` 文件并替换角色材质，再按下列步骤接入。

#### 第 1 步：添加跳过自动注入标记

烘焙器读取源码时，只要主 `.shader` 文件中包含标记注释 `// BEGIN WXGB VAT FALLBACK`，就会直接跳过自动源码改写，完整保留你的手动实现（仅做缓存与编译校验）。建议在手动添加的代码段首尾加上成对注释：

```hlsl
// BEGIN WXGB VAT FALLBACK
...
// END WXGB VAT FALLBACK
```

#### 第 2 步：在 `Properties` 块中声明插件数据属性

将以下隐藏属性加入 Shader 的 `Properties { ... }` 块中（运行时材质配置与 `MaterialPropertyBlock` 会绑定这些属性）：

```hlsl
// BEGIN WXGB VAT FALLBACK properties
[HideInInspector][NoScaleOffset] _PositionTexture("Vertex Animation Texture", 2DArray) = "" {}
[HideInInspector][NoScaleOffset] _SkinningTexture("Skinning Texture", 2DArray) = "" {}
[HideInInspector][NoScaleOffset] _SkinWeightTexture("Skin Weight Texture", 2DArray) = "" {}
[HideInInspector] _PositionDecodeCenter("Position Decode Center", Vector) = (0, 0, 0, 0)
[HideInInspector] _PositionDecodeExtent("Position Decode Extent", Vector) = (1, 1, 1, 0)
[HideInInspector] _PositionTextureLayout("Position Texture Layout", Vector) = (1, 1, 1, 1)
[HideInInspector] _SkinningTextureLayout("Skinning Texture Layout", Vector) = (1, 1, 1, 1)
[HideInInspector] _SkinWeightTextureLayout("Skin Weight Texture Layout", Vector) = (1, 1, 1, 1)
[HideInInspector] _SkinningBoneCount("Skinning Bone Count", Float) = 1
[HideInInspector] _CurrentClipData("Current Clip Data", Vector) = (0, 1, 1, 1)
[HideInInspector] _NextClipData("Next Clip Data", Vector) = (0, 1, 1, 1)
[HideInInspector] _PlaybackStartTime("Playback Start Time", Float) = 0
[HideInInspector] _NextPlaybackStartTime("Next Playback Start Time", Float) = 0
[HideInInspector] _CrossFadeStartTime("Cross Fade Start Time", Float) = 0
[HideInInspector] _CrossFadeDuration("Cross Fade Duration", Float) = 0
// END WXGB VAT FALLBACK properties
```

#### 第 3 步：在各渲染 Pass 中添加变体指令与头文件

在**每一个参与角色绘制的 Pass**（如 `ForwardLit`、`ShadowCaster`、`DepthOnly`、`DepthNormals` 等；`Meta` Pass 无需修改）的 `HLSLPROGRAM` 内，于 URP 核心头文件（如 `Core.hlsl`）之后引入插件头文件与关键字：

```hlsl
// BEGIN WXGB VAT FALLBACK declarations
#pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
#pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
#pragma shader_feature_local _ WXGB_CROSS_FADE
#pragma shader_feature_local _ WXGB_LAYER_MASK
#pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES
#pragma multi_compile_instancing
#pragma instancing_options forcemaxcount:32
#include "Assets/WX-WASM-SDK-V3/Runtime/Baker/Vat/Shaders/Includes/VertexAnimation.hlsl"
// END WXGB VAT FALLBACK declarations
```

> **提示**：上述 `#include` 路径对应微信小游戏 SDK V3（`WX-WASM-SDK-V3`）内置集成路径。若通过合包 UPM 安装，路径为 `Packages/com.wxgame.baker/Vat/Shaders/Includes/VertexAnimation.hlsl`；若通过独立源码包安装，路径为 `Packages/com.wxgame.vat-baker/Shaders/Includes/VertexAnimation.hlsl`。

- `WXGB_SKINNING_DATA` / `WXGB_SKINNING_POS_ROT`：用于 `BakedBones` 与 `GPUSkin`（均未启用时走 `BakedVertices`）。
- `WXGB_PACKED_POSITION_DELTA10`：用于 `BakedVertices` 的 10-bit 压缩位移解码。
- `WXGB_CROSS_FADE`：用于过渡混合与多路 Blend Tree 采样。
- `WXGB_LAYER_MASK`：用于 `BakedBones` 模式下单分界 `AvatarMask` 上下半身分层（无 Mask 时不启用，保持原有路径零额外开销）。
- `WXGB_PRECOMPUTED_FRAMES`：可选，用于启用预计算帧采样加速路径（未启用时保持原有路径不变）。
- `#pragma multi_compile_instancing` 与 `#pragma instancing_options forcemaxcount:32`：用于读取实例化缓冲区 `WXGBAnimationInstanceData` 中的逐实例播放参数，并将单批实例上限固定为 32（规避部分移动 GPU 驱动在 64 实例 UBO 下的链接失败）。

#### 第 4 步：在顶点输入结构体中补充 `SV_VertexID` 与 Instancing ID

确保对应 Pass 的顶点输入结构体（通常为 `Attributes`）包含 `SV_VertexID` 与 `UNITY_VERTEX_INPUT_INSTANCE_ID`：

```hlsl
struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 tangentOS  : TANGENT;
    uint vertexID     : SV_VertexID;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
```

#### 第 5 步：在顶点着色器入口调用 `WXGBApplyVertexAnimation`

在顶点函数最开始、**所有模型空间到世界/裁剪空间变换之前**，先初始化实例 ID，再调用 `WXGBApplyVertexAnimation` 原地更新模型空间位置、法线与切线：

```hlsl
Varyings Vert(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output); // 若片元阶段需要实例属性则保留

    // 若该 Pass（如 DepthOnly / ShadowCaster）没有 NORMAL 或 TANGENT 输入，可传入局部占位变量：
    // float3 normalOS = float3(0.0, 1.0, 0.0);
    // float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
    WXGBApplyVertexAnimation(
        input.vertexID,
        input.positionOS.xyz,
        input.normalOS,
        input.tangentOS);

    // 后续继续使用已变形的 input.positionOS / input.normalOS / input.tangentOS 做常规变换
    ...
}
```

#### 手动适配排查要点

- **阴影或深度不随动画变形**：检查是否漏改了 `ShadowCaster`、`DepthOnly` 或 `DepthNormals` Pass。
- **仍触发自动注入失败报错**：确认主 `.shader` 文件内包含精确字符串 `// BEGIN WXGB VAT FALLBACK`（注意大小写与空格），且该 Shader 资产位于 `Assets/` 或 `Packages/` 下的 `.shader` 文件中。
- **修改手动 Shader 后未生效**：在 `Edit → Project Settings → 动画烘焙工具` 点击 **Clear VAT Shader Cache** 后重新烘焙该角色。

---

## 8. AnimatorController 转换约束

以下约束**仅适用于** `BakedVertices` **和** `BakedBones`。使用 `GPUSkin` 时保留原生 `Animator` 与骨骼，不受以下任何限制。

### 支持的特性

- 根层 **Any State**
- **Exit Time** 与过渡时长（CrossFade）
- **Float / Int / Bool / Trigger** 条件参数
- 状态的 **Speed**、**Speed Parameter**、**Cycle Offset**
- **Simple 1D** 以及全部三种 2D Blend Tree：**Simple Directional 2D**、**Freeform Directional 2D**、**Freeform Cartesian 2D**（子节点须直接为 `AnimationClip`，不支持嵌套子 BlendTree 和 `Direct`）
- **Base Layer** + 最多 **1 个 Override 动作层**：
  - 无 `AvatarMask` 时：`BakedVertices` 与 `BakedBones` 均支持全身 Override。
  - 挂载 `AvatarMask` 时：**仅 `BakedBones` 支持** `Base Layer + 1 个 Override Layer` 挂载 `AvatarMask`（支持 Generic 路径遮罩与 Humanoid 身体部位映射并沿骨骼层级自动向下继承，避免头发/披风/挂点遗漏）；要求有效蒙皮骨骼树上最多形成 **1 个分界父骨骼**（例如 `Hips → Spine` 上下半身分离），且单 Renderer 骨骼数 `≤ 512`。带 `AvatarMask` 时动态分配 4 路采样槽（Base 保底 2 路 + Overlay 活跃时保底 1 路，第 4 槽在 Base 第 3 路与 Overlay 过渡第 2 路间竞争），挂点同步应用分界父骨骼修正。
- 嵌套子状态机（Sub-State Machine）内的普通状态：烘焙时会展开到对应层中，因此**同一层展开后的所有状态名必须唯一**

### 不支持的特性与处理方式

下表中标为「不支持」的项，扫描 / `Auto` 预检都会自动推荐 `GPUSkin`（若强制用 `BakedVertices` / `BakedBones` 烘焙会直接报错）；`Avatar Mask` 若满足单分界条件则仅允许 `BakedBones`（选 `BakedVertices` 时标红且烘焙弹窗拦截）。其余行按右侧说明处理，不会仅因该项触发 `GPUSkin` 推荐。

| 特性 | 处理方式 / 限制 |
| --- | --- |
| 第 3 个及以上的 Animation Layer | 不支持 |
| Additive Layer、运行时 Layer Weight | 不支持 |
| `Avatar Mask`（Base Layer 挂载、蒙皮骨骼形成 `> 1` 个分界父骨骼、或单 Renderer 骨骼数 `> 512`） | 不支持（回退 `GPUSkin`） |
| `Avatar Mask`（仅 Override 层挂载，单分界父骨骼且骨骼数 `≤ 512`） | **仅 `BakedBones` 支持**；`BakedVertices` 不支持（面板禁用拦截） |
| Entry / Exit / StateMachine Transition、嵌套子状态机内的 Any State | 不支持 |
| 非 `Simple1D` / 2D Blend Tree 的类型（如 `Direct`） | 不支持（`Simple 1D` 及三种 2D Blend Tree 均支持） |
| Blend Tree 嵌套子 Blend Tree | 不支持（Blend Tree 子节点必须直接是 `AnimationClip`） |
| 动作层（Override Layer）使用 Blend Tree | 不支持（动作层只支持直接 Clip 或 Empty 状态） |
| `Mirror`、`Mirror Parameter` 与 `Foot IK`（含 Blend Tree 子节点 `Mirror`） | 不支持 |
| Clip State 与 Blend Tree State 之间、或两个 Blend Tree State 之间的 Transition | 支持；若过渡两侧合计有效采样超过 4 路，保留权重最高的 4 路并重新归一化（输出警告） |
| 显式调用 `CrossFade` 时源或目标是 Blend Tree | 自动退化为立即 `Play` |
| Transition Interruption | 不转换 |
| 原生 `StateMachineBehaviour` | 不转换 |

---

## 9. 运行时控制与 API（`WxVATAnimator`）

在 `BakedVertices` / `BakedBones` 模式下，回放根节点挂载 `WxVATAnimator`（命名空间 `WxVatBaker`）。它是面向业务代码的兼容门面，内部由 `WxVATStateMachineCore` 负责状态机求值，再由 `GpuAnimationPlaybackCoordinator` 将最多 4 路 SampleSet 分发给渲染器、附件代理、Root Motion 与 AnimationEvent。

### 9.1 常用公开接口

```csharp
using WxVatBaker;

// 参数读写（全部支持参数名与 Animator.StringToHash 的 int parameterId）
animator.SetFloat("Speed", 1.5f);
animator.SetFloat("Speed", 1.5f, dampTime: 0.1f, deltaTime: Time.deltaTime);
float moveSpeed = animator.GetFloat("Speed");
animator.SetBool("IsGrounded", true);
bool grounded = animator.GetBool("IsGrounded");
animator.SetInteger("ComboStep", 2);
int combo = animator.GetInteger("ComboStep");
animator.SetTrigger("Attack");
animator.ResetTrigger("Attack");

// 状态播放：省略起点时保留同一状态的进度，显式传 0f 从头播放
animator.Play("Idle");
animator.Play(Animator.StringToHash("Run"), layer: 0, normalizedTime: 0f);
animator.Play(0, 0, 0.5f); // 将第 0 层的当前状态定位到 50%
animator.CrossFadeInFixedTime("Attack", 0.1f); // 按秒淡入
animator.CrossFade("Run", normalizedTransitionDuration: 0.15f);
animator.CrossFade(Animator.StringToHash("Run"), 0.15f, layer: 0, normalizedTimeOffset: 0f);
animator.CrossFadeInFixedTime("Run", 0.15f, 0, 0.2f, 0.5f); // 目标从 0.2 秒起播，过渡从 50% 开始

// 状态、过渡与图层查询/控制
bool ready = animator.isInitialized;
int paramCount = animator.parameterCount;
animator.speed = 1.0f;
animator.updateMode = AnimatorUpdateMode.Normal;
bool hasRun = animator.HasState(0, Animator.StringToHash("Run"));
bool fading = animator.IsInTransition(0);
string stateName = animator.GetCurrentStateName();
WxVATAnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
WxVATAnimatorStateInfo nextInfo = animator.GetNextAnimatorStateInfo(0);
bool hasNextLength = animator.TryGetNextStateLength(0, out float nextLength); // 无过渡或目标无有效时长时返回 false
WxVATAnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
int clipCount = animator.GetCurrentAnimatorClipInfoCount(0);
WxVATAnimatorClipInfo[] nextClips = animator.GetNextAnimatorClipInfo(0);
int nextClipCount = animator.GetNextAnimatorClipInfoCount(0);
float clipLen = animator.GetCurrentClipLength();
float layerWeight = animator.GetLayerWeight(1);
animator.SetLayerWeight(1, 0.5f);
string layerName = animator.GetLayerName(1);

// 手动推进与时间设置
animator.Update(Time.deltaTime);
animator.TickManual(Time.deltaTime);
animator.SetPlayTime(0.5f);

// Root Motion
animator.ApplyRootMotion = true;
Vector3 deltaPos = animator.DeltaPosition;
Quaternion deltaRot = animator.DeltaRotation;
animator.AnimatorMove += anim => { /* Script 模式下处理 anim.DeltaPosition / DeltaRotation */ };

// AnimationEvent 订阅
animator.OnAnimationEvent += evt => { /* 读取 evt.FunctionName / StringParameter / IntParameter / FloatParameter */ };
```

### 9.2 与 `UnityEngine.Animator` 的关键语义差异

接入前需特别留意以下行为差异：

1. **四路采样上限**：GPU 回放最多同时保留 4 路有效动画样本；混合叠加超过 4 路时，保留权重最高的 4 路并重新归一化，被裁样本不参与渲染、附件、Root Motion 或 AnimationEvent。
2. **名称查找规则**：`Play`、`CrossFade` 和 `CrossFadeInFixedTime` 支持状态短名、`层名.状态名` 及其 Hash。未指定层时，跨层重名优先 Base Layer；烘焙模式下字符串调用找不到状态时再按 Clip 名查找。`Play("Run", 1)` 只查找索引为 1 的层。
3. **烘焙状态查询**：过渡期间 `GetCurrentAnimatorStateInfo` 返回源状态，`GetNextAnimatorStateInfo` 返回目标状态；无过渡时后者返回默认值。`WxVATAnimatorStateInfo` 的 `shortNameHash` 按状态名计算，`fullPathHash` 按 `层名.状态名` 计算，`speed` 固定为 `1`，`tagHash` 固定为 `0`。
4. **AnimationEvent 派发与方法签名**：
   - 嵌套在源角色下使用时，事件发送到源 `Animator` 所在 `GameObject`；作为独立 Playback Prefab 使用时，发送到 `WxVATAnimator.gameObject`（也可通过 `ConfigureAnimationEventTarget` 手动指定）。
   - 混合期间，四路 SampleSet 中每个仍有效的 Clip 都可能派发事件。
   - 自动 `SendMessage` 分发支持接收方法签名为：**无参数**、`WxVATAnimationEvent`、`UnityEngine.Object` / `object`、`string`、`int`、`float`；**不支持**以原生 `UnityEngine.AnimationEvent` 为参数的方法。
   - 如只需通过 `OnAnimationEvent` 事件回调自行处理，可将 `animator.ReplicateAnimationEvents = false` 关闭自动分发。
5. **控制器替换**：给 `WxVATAnimator.runtimeAnimatorController` 赋值不会切换控制器。编辑器和开发构建会在首次赋值时输出警告。

### 9.3 实验性源码自动适配

如果你的项目中有大量既有脚本直接依赖 `Animator` 类型，可打开 `微信小游戏 → 动画烘焙工具 → Experimental`：

- 点击 **Adapt Animator Sources**：自动将 `Assets` 目录下（包含 Editor 脚本）的 `Animator` 标识符替换为 `WxVATAnimator`（`StateMachineBehaviour` 保持不变）。如果替换后编译失败，工具会自动回滚。
- 点击 **Restore Animator Sources**：一键恢复全部源码改动。

> 该功能标记为 Experimental，建议在 Git 工作区干净的状态下执行并及时检查 diff。

---

## 10. 编辑器自动化与批量替换 API

如需接入 CI / 打包脚本，可调用以下 Editor API（代码必须位于 `Editor` 目录或 Editor 程序集中）：

### 10.1 单角色烘焙与还原（`SkinningGpuBakerEditor`）

使用 `Edit → Project Settings → 动画烘焙工具` 中的当前默认配置执行烘焙：

```csharp
using WxGame.SkinningGpuBaker.Editor;
using UnityEngine;

public static class CharacterBakeAutomation
{
    public static void BakeCharacter(GameObject characterRoot)
    {
        if (!SkinningGpuBakerEditor.CanBake(characterRoot, out string error))
        {
            Debug.LogError($"无法烘焙 {characterRoot.name}: {error}");
            return;
        }

        GameObject playback = SkinningGpuBakerEditor.Bake(characterRoot);
        Debug.Log($"烘焙完成: {playback.name}");
    }

    public static void RestoreCharacter(GameObject characterRoot, bool deleteAssets = true)
    {
        SkinningGpuBakerEditor.Restore(characterRoot, deleteGeneratedAssets: deleteAssets);
    }
}
```

### 10.2 Prefab 批量替换与事务回退（`WxVATBatchBaker`）

`WxVATBatchBaker.BakeAndReplacePrefab` 会在 `Assets/SkinningBaked/Snapshots/` 生成回退快照（`WxVATBakeSnapshot`），记录源/生成 Prefab GUID、独占生成资产列表与业务引用 journal：

```csharp
using WxVatBaker.Editor;

public static class PrefabBatchAutomation
{
    public static void BakeAndRevertExample()
    {
        var result = WxVATBatchBaker.BakeAndReplacePrefab("Assets/Characters/Enemy.prefab");
        if (result.Succeeded)
        {
            // 需要回滚时，先执行预检再恢复业务资产引用、场景实例并清理独占生成资产
            WxVATPrefabReplacer.Revert(result.Snapshot);
        }
    }
}
```

**批量引用替换边界说明**：

- 业务引用指向的是保留源角色层级与业务组件的 Generated Character Prefab，纯 GPU Playback Prefab 仅作为其子对象。
- 全局引用 journal 仅扫描和重映射 **ScriptableObject 主资产与子资产**中的对象引用；普通 Prefab、场景 MonoBehaviour 字段和其他资产类型不会被全局扫描。
- 场景替换只处理顶层 Prefab 实例，嵌套 Prefab 实例会被跳过，且不保留新增/移除对象或组件 Override。
- 引用与生成资产文件具备事务备份，但已保存的场景切换不在同一文件回滚事务内。

---

## 11. 诊断与效果验收（Diagnostics）

入口：在 **Batch Baker** 选中单个已烘焙角色后点击 **Diagnose Selected**，或直接打开 `微信小游戏 → 动画烘焙工具 → Diagnostics`。

### 支持的 4 种输入模式

| 输入模式 | 适用场景 |
| --- | --- |
| `Baked Scene Root` | 场景中已烘焙的角色，通过内置恢复状态在隔离场景中自动还原源蒙皮进行对比，不修改当前场景 |
| `Prefab Panel Bake` | 通过 Batch Baker 烘焙的项目 Prefab（读取 `VertexPositionPrefabBakeRecord`） |
| `Prefab Bake Snapshot` | 消费 `WxVATBatchBaker` 生成的 `WxVATBakeSnapshot` |
| `Manual Source And Target` | 手动指定两份独立对象进行对比（`GPUSkin` 的 Target 须保留独立源骨架） |

### 页签 1：Animator Diagnostics (Numerical)（快速验收）

打开窗口后默认位于此页签，点击 **Run Animator Diagnostics** 即可自动采样并检查单 Clip、状态过渡（Transition）、BlendTree、AvatarMask 以及挂点的整体表现，输出简洁的 `PASS` / `FAIL` 结论：

- **`PASS`**：烘焙结果在稳态与过渡表现上均满足要求，可直接使用。
- **`FAIL`**：检测到明显的稳态偏差或过渡畸变，建议将该角色切换为 `GPUSkin` 模式，或点击 **Reveal** 导出 `animator_diagnostics.json` 报告供进一步排查（窗口内也支持点击 **Load JSON** 回看历史报告）。

### 页签 2：Clip Pixel Compare（逐帧像素对比）

切换到 **Clip Pixel Compare** 页签后点击 **Run Pixel Compare** 即可开始视觉对比。工具会按配置的分辨率（默认 `512`）、帧步长（`frameStep`）与帧数上限，对烘焙资产中的每个 Clip 逐帧渲染，并在项目根目录下配置的输出目录（默认 `SkinningGpuDiagnostics`）生成：

- 逐 Clip、逐机位、逐帧的 Source 原图、GPU Playback 回放图与 Diff 热力图
- 静态 HTML 汇总报告
- 支持在 **Skinning GPU Diagnostics** 窗口内加载运行目录进行交互式逐帧拖拽对比

---

## 12. 微信小游戏（WebGL 2）集成建议

1. **按显存预算混用** `BakedVertices` **与** `BakedBones`：微信小游戏对运行时内存与包体敏感。充分利用 **Batch Baker** 的 `BakedBones` / `BakedVertices` 预估列与 `VAT Memory Warning (MB)` 阈值，高模或长动画角色切为 `BakedBones`，低模短动画的群体角色使用 `BakedVertices`。
2. **合理控制采样率**：大部分移动小游戏角色动作并不需要 60 FPS 逐帧烘焙。将 **Override Sample Rate** 调整为 `24` 或 `30` FPS 可显著降低数据纹理体积与分页数，同时避免触碰 WebGL 2 的 `2048 × 2048 × 256` 纹理上限。
3. **利用 GPU Instancing 合批**：同模型角色在材质开启 GPU Instancing 后，可借助内置实例化属性缓冲区（`WXGBAnimationInstanceData`）实现同屏多实例合批绘制，同时各自独立播放不同动画片段与进度；生成与预适配 Shader 默认固定单批上限为 32 实例（`forcemaxcount:32`），超出自动分批。
4. **为** `GPUSkin` **配置距离分层更新**：同屏存在较多原生 Animator 角色时，创建 `Assets/Settings/LiveGpuSkinningSettings.asset` 并根据游戏镜头距离微调 `lodDistances`、`lodUpdateIntervals` 与 `cullInvisible`，减少远景和屏幕外角色的 CPU 矩阵更新。

---

## 13. 故障排查

### 角色在 Batch Baker 中显示 `Unavailable`

- **可能原因**：缺少 `AnimatorController`、Controller 中没有有效 `AnimationClip`、缺少 `SkinnedMeshRenderer`、Mesh/材质为空或骨骼引用缺失。
- **处理方式**：查看该条目下方的黄色警告提示，补齐对应组件或资产后点击 **Scan** 重新扫描。

### 烘焙失败，提示 Shader 无法解析或不支持注入

- **可能原因**：材质使用了 Shader Graph、Unity 内置 Shader、`CGPROGRAM`、Surface Shader，或顶点函数位于多层嵌套 Include / 宏展开中。
- **处理方式**：查看 Console 中的具体失败 Shader 名称与原因，将对应材质替换为手写 `HLSLPROGRAM`（含明确 `#pragma vertex`）的自定义 URP Shader，或参考 [7.4 手动适配 Shader 指南](#74-不支持自动注入时的手动适配指南) 手动接入 `VertexAnimation.hlsl` 后重试。

### 烘焙失败，提示超出纹理尺寸或切片上限

- **可能原因**：单角色 `顶点数 × 总帧数`（VAT）或 `骨骼数 × 总帧数`（BakedBones）超出了便携 WebGL 2 限制（`2048 × 2048 × 256`）。
- **处理方式**：将该角色切换为 `BakedBones`，或在 **Shared Bake Settings** 中降低 `Override Sample Rate`，也可以清理 `AnimatorController` 中未使用的冗余 `AnimationClip`。

### 烘焙后动画不播放，或业务代码调用状态切换无效

- **可能原因**：
  1. 业务脚本仍在调用原 `Animator`（在 `BakedVertices`/`BakedBones` 模式下原 `Animator` 已被替换/禁用），未切到 `WxVATAnimator`。
  2. `AnimatorController` 中存在不支持的特性（例如第 3 层 Layer、Base Layer 挂载或含多处分界的 `AvatarMask`、Additive、Mirror / Foot IK、`Direct` 或嵌套 Blend Tree、嵌套子状态机中的重名状态或嵌套 Any State）。
- **处理方式**：确认业务脚本获取的是 `WxVATAnimator`；对照 [第 8 节](#8-animatorcontroller-转换约束) 检查 Controller 结构。扫描 / `Auto` 通常会把这类角色自动推荐为 `GPUSkin`；也可手动切到 `GPUSkin`。

### `AnimationEvent` 没有触发

- **可能原因**：接收方法的参数类型是原生 `UnityEngine.AnimationEvent`，或事件目标对象与接收脚本不在同一 GameObject 上，或 `ReplicateAnimationEvents` 被关闭。
- **处理方式**：将接收方法签名改为无参数、`WxVATAnimationEvent`、`string`、`int`、`float` 或 `UnityEngine.Object`；若为独立 Playback Prefab，确认脚本挂在 `WxVATAnimator.gameObject` 上或通过 `ConfigureAnimationEventTarget` 指定接收对象。

### 清理 Shader 缓存或升级插件后角色材质变粉

- **可能原因**：点击了 `Clear VAT Shader Cache` 清空了 `Assets/SkinningBaked/ShaderCache/`，而旧烘焙材质仍引用原缓存 Shader。
- **处理方式**：在 **Batch Baker** 中重新对受影响角色执行一次 **Bake Selected**，缓存 Shader 会自动重新生成并重新关联。
