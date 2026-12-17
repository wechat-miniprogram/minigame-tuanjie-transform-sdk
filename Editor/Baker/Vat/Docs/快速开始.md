# 快速开始

`WxGame Skinning GPU Baker`（`com.wxgame.vat-baker`）是面向 Unity 2022.3（URP 14 / Built-in 渲染管线）的角色动画烘焙与 GPU 蒙皮插件，用于降低微信小游戏（WebGL 2）中大量蒙皮角色的 CPU 动画与蒙皮开销。

本指南带你用最短路径完成第一个角色的烘焙、效果验证与回滚。完整原理、配置项和 API 请阅读 [开发文档](./Documentation.md)。

---

## 前置条件

在开始前确认项目满足以下要求：

- **Unity 版本**：Unity 2022.3
- **渲染管线**：Built-in 渲染管线或 URP 14（`com.unity.render-pipelines.universal` 14.0.11）
- **图形接口**：编辑器和目标运行环境支持 **WebGL 2** 与 `Texture2DArray`
- **角色资产**：
  - 包含 `SkinnedMeshRenderer`（非空 Mesh、非空材质、完整骨骼引用）
  - 包含有效的 `AnimatorController` 及至少一个 `AnimationClip`
  - 角色材质使用手写 `HLSLPROGRAM` / `CGPROGRAM` 自定义 Shader，或 Built-in 常用内置 Shader（`Standard`、`Unlit/*`、`Mobile/Diffuse`、`Legacy Shaders/Diffuse` 等）；暂不支持 Shader Graph 与自定义 Surface Shader，详见 [Shader 兼容性](./Documentation.md#7-shader-自动注入与兼容性规则)

---

## 第 1 步：安装插件

任选以下一种方式安装：

- **方式 A（Package Manager 界面）**：打开 **Window → Package Manager**，点击左上角 **+** → **Add package from disk...**，选择本插件目录下的 `package.json`。
- **方式 B（手动编辑** `manifest.json`**）**：在项目 `Packages/manifest.json` 的 `dependencies` 中添加：

```json
{
  "dependencies": {
    "com.wxgame.vat-baker": "file:<插件所在路径>/com.wxgame.vat-baker"
  }
}
```

- **方式 C（使用 `.unitypackage`）**：打开该插件的 `.unitypackage` 文件，将所有相关文件导入至你的项目。

**验证安装成功**：Unity 编译完成后，顶部菜单栏会出现 `微信小游戏 → 动画烘焙工具 → Baker Panel`（若采用方式 A / B 的 UPM 安装，Package Manager 列表中也会出现 `WxGame Skinning GPU Baker 0.5.0`）。

---

## 第 2 步：扫描可烘焙角色

1. 打开菜单 `微信小游戏 → 动画烘焙工具 → Baker Panel`，弹出 **Batch Baker** 窗口。
2. 配置扫描范围：
   - **Enabled Build Scenes**：默认自动加载 Build Settings 中已启用的场景，也可点击 **Add Scene** 手动添加场景。
   - **Target Folder**：指定要扫描的 Prefab 根目录（默认为 `Assets`），可按需勾选 `Folders to include` / `Folders to exclude` 配置路径过滤。
3. 点击 **Scan**。窗口打开时也会自动执行一次扫描。

扫描完成后，面板下方会以可滚动表格显示所有识别到的角色（支持 `Select All` / `Select None`），表格列从左到右为：

| 列 | 说明 |
| --- | --- |
| `Character` | 角色名称（场景角色会附带 `[场景名]`；项目 Prefab 可直接点击定位） |
| `BakedBones` | 烘焙为 `BakedBones` 的预估纹理内存占用（骨骼姿势 + 蒙皮权重纹理） |
| `BakedVertices` | 烘焙为 `BakedVertices` 的预估纹理内存占用；仅当该行选为 `BakedVertices` 且超出阈值时高亮提示 |
| `Mode` | 每个角色独立的模式下拉框：`BakedVertices`、`BakedBones` 或 `GPUSkin`（状态机不兼容时自动推荐 `GPUSkin`；含支持的单分界 `AvatarMask` 时自动推荐 `BakedBones`；手动改回不兼容的模式时标红） |
| `Source` | `[Scene]` 表示来自场景，`[Folder]` 表示来自项目 Prefab 目录；已烘焙时会显示 `[Scene · Baked]` / `[Folder · Baked]` |
| `Status` | `Ready`（可烘焙）、`Baked`（已烘焙）、`Assets`（存在旧烘焙产物但未应用）、`Unavailable`（条件不满足，下方会提示具体原因） |

> 默认推荐规则（按优先级从高到低）：
> 1. 若 `AnimatorController` 含有烘焙状态机不支持的特性（如第 3 层 Layer、Additive、不支持的复杂 Mask、Nested/Direct BlendTree、Mirror / Foot IK 等），面板自动推荐 `GPUSkin`；
> 2. 若包含可支持的单分界 `AvatarMask`（Base Layer + 1 个 Override Layer 挂载 Mask，且在蒙皮骨骼树上最多形成 1 个分界父骨骼、单 Renderer 骨骼数 `≤ 512`），面板强制自动推荐 `BakedBones`（不受 VAT 显存阈值影响；若手动改回 `BakedVertices`，`Mode` 列标红且点击 **Bake Selected** 时弹窗拦截，不允许以 `BakedVertices` 烘焙）；
> 3. 无 `AvatarMask` 时，当 `BakedVertices` 预估内存超过 `0.4 MB`（可在 `Edit → Project Settings → 动画烘焙工具` 调整）自动推荐 `BakedBones`，否则推荐 `BakedVertices`（仍手动选 `BakedVertices` 且超阈值时预估列高亮提示）。
>
> 表格上方还提供 **`Set Selected:`** 快捷栏（`Auto (0.4M)`、`BakedVertices`、`BakedBones`、`GPUSkin`），可对已勾选角色一键批量设置模式。

---

## 第 3 步：选择模式并一键烘焙

1. 勾选一个或多个状态为 `Ready` 的角色。
2. 在每行的 **`Mode`** 下拉框中逐个确认烘焙模式，或使用表格上方的 **`Set Selected:`** 快捷栏一键批量设置（首次试用建议保留面板的自动推荐；若多个条目来自同一源 Prefab，修改其中一条的模式会自动同步）：
   - `BakedVertices`：烘焙顶点位移到纹理，运行时不依赖原生 `Animator` 和骨骼，适合动画较短、顶点数适中、数量多且不使用 `AvatarMask` 的角色。
   - `BakedBones`：烘焙骨骼变换到纹理并在 GPU 蒙皮，内存占用与顶点数无关，适合顶点数较多、动画较长，或需要单分界 `AvatarMask`（如上下半身分层）的角色。
   - `GPUSkin`：保留原生 `Animator` 与骨骼，将蒙皮计算迁移到 GPU 共享矩阵纹理池，适合使用了复杂状态机（如第 3 层 Layer、Additive、多处分界 Mask）、IK、Mirror / Foot IK 等烘焙状态机不支持特性，或不能改写驱动逻辑的角色。
3. 若角色骨骼下挂载了武器、饰品等 `MeshRenderer` 子物体，烘焙时会自动扫描并生成对应的附件代理节点，无需手动逐一配置（对于非持久化场景对象，也可展开条目左侧的 `▶` 在 **Attachment Points** 区块中手动 **Add Binding**）。
4. 点击底部 **Bake Selected**。

**验证烘焙成功**：

- 列表中该角色状态变为 `Baked`。
- 若烘焙的是场景角色，原 `SkinnedMeshRenderer` 会被禁用，角色节点下会生成 GPU 回放节点；场景独有角色会自动在 `Assets/SkinningBaked/SceneSources/` 下生成源 Prefab 并走统一的 Prefab 烘焙路径。
- 若烘焙的是项目 Prefab，生成的数据纹理、材质和回放资源会输出到源 Prefab 对应的 `<name>_baked/` 目录，生成的共享 Shader 缓存在 `Assets/SkinningBaked/ShaderCache/`。
- 点击 Unity 的 **Play**，确认角色在场景中能够正常播放动画。

---

## 第 4 步：烘焙效果验收（可选）

如果需要验证烘焙结果与原始蒙皮动画的一致性：

1. 在 **Batch Baker** 列表中仅勾选 1 个状态为 `Baked` 的角色。
2. 点击底部 **Diagnose Selected**（或手动打开 `微信小游戏 → 动画烘焙工具 → Diagnostics`），弹出并自动预填 **Skinning GPU Diagnostics** 窗口。
3. 按需使用窗口内的两个验收页签（均在隔离环境中执行，不修改当前场景）：
   - **Animator Diagnostics (Numerical)**（推荐，默认页签）：点击 **Run Animator Diagnostics**，快速检查单 Clip、状态过渡（Transition）、BlendTree、AvatarMask 与挂点表现，直接给出 `PASS` / `FAIL` 结论。若结果为 `FAIL`，可按提示将该角色切换为 `GPUSkin` 模式，或点击 **Reveal** 获取诊断 JSON 报告反馈排查。
   - **Clip Pixel Compare**：切换到该页签并点击 **Run Pixel Compare**，离线渲染原始蒙皮与 GPU 回放，输出逐 Clip、逐帧的原图、回放图、差异热力图及 HTML 对比报告（默认输出到项目根目录的 `SkinningGpuDiagnostics` 文件夹）。

---

## 第 5 步：业务代码对接状态机

- 如果你选择的是 `GPUSkin`：原 `Animator` 和骨骼保持不变，现有业务代码**无需修改**。
- 如果你选择的是 `BakedVertices` 或 `BakedBones`：烘焙后的回放根节点会挂载 `WxVATAnimator`，提供与 `UnityEngine.Animator` 近似的常用调用方式。

业务脚本可通过 `WxVATAnimator` 驱动状态切换与参数更新：

```csharp
using UnityEngine;
using WxVatBaker;

public class CharacterAnimDriver : MonoBehaviour
{
    private WxVATAnimator _animator;

    private void Awake()
    {
        _animator = GetComponentInChildren<WxVATAnimator>();
    }

    public void Move(float speed)
    {
        _animator.SetFloat("Speed", speed);
    }

    public void Attack()
    {
        _animator.SetTrigger("Attack");
    }

    public void PlayDie()
    {
        _animator.CrossFade("Die", 0.15f);
    }
}
```

如果你的工程中已有大量脚本直接引用了 `Animator`，也可以评估使用 `微信小游戏 → 动画烘焙工具 → Experimental` 中的 **Adapt Animator Sources**（将 `Assets` 下的 `Animator` 标识符批量替换为 `WxVATAnimator`，支持一键回滚，详见 [文档说明](./Documentation.md#93-实验性源码自动适配)）。

---

## 第 6 步：还原与回滚

如果烘焙效果不符合预期，或需要修改源角色动画后重新烘焙：

1. 在 **Batch Baker** 中勾选已烘焙的角色。
2. 点击底部 **Restore And Delete**，并在确认弹窗中点击 **Restore And Delete**。

该操作会恢复源角色的原始状态并删除该角色对应的生成资产（对于源 Prefab，会删除完整的 `<name>_baked` 输出目录）。共享 Shader 缓存 `Assets/SkinningBaked/ShaderCache/` 不会被单个角色的还原操作删除。

---

## 下一步

- 了解三种模式的性能/显存差异与选型建议：[三种运行模式选型](./Documentation.md#4-三种运行模式选型)
- 查看 `AnimatorController` 支持与不支持的特性清单：[AnimatorController 转换约束](./Documentation.md#8-animatorcontroller-转换约束)
- 调整 `GPUSkin` 的视锥剔除与距离 LOD 参数：[项目级配置](./Documentation.md#6-项目级配置)
- 遇到烘焙失败、Shader 报错或画面异常：[故障排查](./Documentation.md#13-故障排查)
