using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LauncherApplyMinigamePluginPatch : IGradlePatch
    {
        public string Name => "LauncherApplyMinigamePlugin";

        private const string Marker = "apply plugin: 'com.tencent.mm.minigame'";

        private const string InsertContent = @"

if (gradle.ext.buildWVAPlugin) {
    // 执行 gradle 插件逻辑
    apply plugin: 'com.tencent.mm.minigame'
}
";

        // Unity 2022+ / Tuanjie: `plugins { id 'com.android.application' }` (single-line DSL).
        // Root build.gradle is rewritten to buildscript {} style by RootBuildGradleRewritePatch,
        // and settings.gradle pluginManagement is commented out, so the new-style plugins {}
        // DSL cannot resolve. Convert to legacy `apply plugin:` format for compatibility.
        private const string PluginsBlockPattern =
            @"plugins\s*\{\s*id\s+'com\.android\.application'\s*\}";

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (content.Contains(Marker))
                return content;

            // Step 1: Convert new-style plugins {} DSL to legacy apply plugin: format if present.
            if (Regex.IsMatch(content, PluginsBlockPattern))
            {
                content = Regex.Replace(content, PluginsBlockPattern,
                    "apply plugin: 'com.android.application'");
            }

            // Step 2: Insert minigame plugin after apply plugin line.
            const string pattern = @"apply\s+plugin\s*:\s*'com\.android\.application'";
            var match = Regex.Match(content, pattern, RegexOptions.Singleline);
            if (!match.Success)
            {
                Debug.LogWarning("[AHP] LauncherApplyMinigamePluginPatch: 'apply plugin: com.android.application' not found.");
                return content;
            }

            return content.Insert(match.Index + match.Length, InsertContent);
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            return content.Contains(Marker) ? null : $"Expected '{Marker}' not found after patch.";
        }
    }
}
