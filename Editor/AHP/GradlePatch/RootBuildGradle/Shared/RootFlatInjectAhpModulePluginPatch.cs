using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// Flat 单模块工程（FromExistingAndroidProject 且 app 模块=根目录、无 launcher 子模块）专用。
    ///
    /// 与标准多模块工程的处理策略相反：不重写 root build.gradle，不抹掉业务方已有的
    /// `apply plugin: 'com.android.application'` / `android {}` 定义。只在根 build.gradle 里
    /// 注入 `id 'ahp-module'`，其余全部交给 includeBuild 的 ahp-build
    /// （AhpModulePlugin 检测到 com.android.application 后 apply com.tencent.mm.minigame，
    /// 由其生成 plugin flavor 与 assemblePluginRelease task）。
    ///
    /// Gradle 语法约束：
    ///   1. `plugins {}` 块只能位于 `buildscript {}` / `pluginManagement {}` 之后、任何其他语句之前；
    ///   2. 一个脚本只允许一个顶层 `plugins {}` 块。
    /// 因此注入策略分三种情形：
    ///   - 已有顶层 `plugins {}` 块 → 注入 `id 'ahp-module'` 到块内（避免双块导致构建失败）；
    ///   - 有 `buildscript {}` 但无 `plugins {}` → 在 buildscript 闭合后新建块（wjhy 的典型形态）；
    ///   - 都没有 → 前置到文件头。
    /// </summary>
    internal sealed class RootFlatInjectAhpModulePluginPatch : IGradlePatch
    {
        public string Name => "RootFlatInjectAhpModulePlugin";

        private const string IdLine       = "id 'ahp-module'";
        private const string PluginsBlock = "plugins { id 'ahp-module' }\n";

        // 匹配 ahp-module 声明。不锚定行首：已有声明可能是单行块
        // `plugins { id 'ahp-module' }`（id 不在行首），也可能是多行块里的
        // `    id 'ahp-module'`。两种都要判定为"已注入"，否则会重复注入导致
        // Gradle 报 "Plugin with id 'ahp-module' was already requested"。
        private static readonly Regex AhpModuleDecl = new Regex(
            @"(?m)(^|\{|\s)id\s+['""]ahp-module['""]");

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (AhpModuleDecl.IsMatch(content))
            {
                Debug.Log("[AHP] RootFlatInjectAhpModulePlugin: already present, skipping.");
                return content;
            }

            // 情形 1：已有顶层 plugins {} 块 → 注入 id 到块内（不能再新建第二个块）。
            var pluginsRange = GradleBlockInjector.FindTopLevelBlockRange(content, "plugins");
            if (pluginsRange != null)
            {
                int openBrace = pluginsRange.Value.openBrace;
                return content.Substring(0, openBrace + 1)
                    + "\n    " + IdLine + "\n"
                    + content.Substring(openBrace + 1);
            }

            // 情形 2：有 buildscript {} 但无 plugins {} → 在 buildscript 闭合后新建块。
            var bsRange = GradleBlockInjector.FindTopLevelBlockRange(content, "buildscript");
            if (bsRange != null)
            {
                int insertAt = bsRange.Value.closeBrace + 1;
                return content.Substring(0, insertAt)
                    + "\n\n" + PluginsBlock
                    + content.Substring(insertAt);
            }

            // 情形 3：都没有 → 前置到文件头。
            return PluginsBlock + "\n" + content;
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            return AhpModuleDecl.IsMatch(content)
                ? null
                : "id 'ahp-module' not found after patch";
        }
    }
}
