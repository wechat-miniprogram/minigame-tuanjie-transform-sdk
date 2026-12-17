using System.Text.RegularExpressions;

namespace WeChatWASM
{
    internal sealed class SettingsInjectAhpPluginManagementPatch : IGradlePatch
    {
        public string Name => "SettingsInjectAhpPluginManagement";

        private const string IncludeBuildMarker = "includeBuild 'ahp-build'";

        private const string FullBlock =
            "pluginManagement {\n" +
            "    includeBuild 'ahp-build'\n\n" +
            "    repositories {\n" +
            "        maven { url \"${rootDir}/localAar\" }\n" +
            "        gradlePluginPortal()\n" +
            "        google()\n" +
            "        mavenCentral()\n" +
            "    }\n" +
            "}\n\n";

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (content.Contains(IncludeBuildMarker)) return content;

            var range = GradleBlockInjector.FindTopLevelBlockRange(content, "pluginManagement");
            if (range == null)
            {
                // No pluginManagement block exists — prepend full block
                return FullBlock + content;
            }

            // pluginManagement exists — inject includeBuild line + ensure repos
            var (headerStart, openBrace, closeBrace) = range.Value;
            string blockInner = content.Substring(openBrace + 1, closeBrace - openBrace - 1);

            // Inject includeBuild as first statement inside the block
            string includeBuildLine = "\n    includeBuild 'ahp-build'\n";
            blockInner = includeBuildLine + blockInner;

            // Ensure repositories block has required entries
            if (!Regex.IsMatch(blockInner, @"maven\s*\{\s*url\s+.*localAar", RegexOptions.IgnoreCase))
            {
                // If there's a repositories block, inject localAar into it; otherwise append one
                var repoRange = GradleBlockInjector.FindTopLevelBlockRange(
                    blockInner, "repositories");
                if (repoRange == null)
                {
                    blockInner += "\n    repositories {\n" +
                        "        maven { url \"${rootDir}/localAar\" }\n" +
                        "        gradlePluginPortal()\n" +
                        "        google()\n" +
                        "        mavenCentral()\n" +
                        "    }\n";
                }
                else
                {
                    // Inject localAar as first entry inside existing repositories block
                    var (repoStart, repoOpen, repoClose) = repoRange.Value;
                    string localAarLine = "\n        maven { url \"${rootDir}/localAar\" }";
                    blockInner = blockInner.Substring(0, repoOpen + 1)
                        + localAarLine
                        + blockInner.Substring(repoOpen + 1);
                }
            }

            return content.Substring(0, openBrace + 1) + blockInner + content.Substring(closeBrace);
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            return content.Contains(IncludeBuildMarker)
                ? null
                : "includeBuild 'ahp-build' not found after patch";
        }
    }
}
