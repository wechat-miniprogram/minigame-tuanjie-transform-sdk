using System.Text.RegularExpressions;

namespace WeChatWASM
{
    /// <summary>
    /// If settings.gradle has dependencyResolutionManagement { repositories { ... } },
    /// ensure required repos (localAar, google, mavenCentral) are all present.
    /// Idempotent: returns content unchanged when all three are already present.
    /// </summary>
    internal sealed class SettingsInjectDrmLocalAarRepoPatch : IGradlePatch
    {
        public string Name => "SettingsInjectDrmLocalAarRepo";

        private const string LocalAarSnippet = @"maven { url ""${rootDir}/localAar"" }";
        private const string GoogleSnippet = "google()";
        private const string CentralSnippet = "mavenCentral()";

        private static readonly Regex LocalAarRegex =
            new Regex(@"maven\s*\{\s*url\s+[""']\$\{rootDir\}/localAar[""']\s*\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex GoogleRegex =
            new Regex(@"(?m)^\s*google\s*\(\s*\)", RegexOptions.Compiled);
        private static readonly Regex MavenCentralRegex =
            new Regex(@"(?m)^\s*mavenCentral\s*\(\s*\)", RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            var drmRange = GradleBlockInjector.FindTopLevelBlockRange(content, "dependencyResolutionManagement");
            if (drmRange == null) return content;

            var (_, openBrace, closeBrace) = drmRange.Value;
            string blockInner = content.Substring(openBrace + 1, closeBrace - openBrace - 1);

            var repoRange = GradleBlockInjector.FindTopLevelBlockRange(blockInner, "repositories");

            if (repoRange == null)
            {
                // No repositories block inside DRM — create one with all required entries
                blockInner += "\n    repositories {\n        " + LocalAarSnippet + "\n        "
                    + GoogleSnippet + "\n        " + CentralSnippet + "\n    }\n";
                return content.Substring(0, openBrace + 1) + blockInner + content.Substring(closeBrace);
            }

            var (_, repoOpen, repoClose) = repoRange.Value;
            string repoInner = blockInner.Substring(repoOpen + 1, repoClose - repoOpen - 1);

            // Collect missing entries (in declaration order as Python)
            var missing = new System.Collections.Generic.List<string>(3);
            if (!LocalAarRegex.IsMatch(repoInner)) missing.Add(LocalAarSnippet);
            if (!GoogleRegex.IsMatch(repoInner)) missing.Add(GoogleSnippet);
            if (!MavenCentralRegex.IsMatch(repoInner)) missing.Add(CentralSnippet);

            if (missing.Count == 0) return content; // idempotent

            string insertion = "";
            foreach (var s in missing)
                insertion += "\n        " + s;

            string newRepoInner;
            if (repoInner.StartsWith("\n") || repoInner.StartsWith("\r"))
                newRepoInner = insertion + repoInner;
            else
                newRepoInner = insertion + "\n" + repoInner;

            blockInner = blockInner.Substring(0, repoOpen + 1) + newRepoInner + blockInner.Substring(repoClose);
            return content.Substring(0, openBrace + 1) + blockInner + content.Substring(closeBrace);
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            var drmRange = GradleBlockInjector.FindTopLevelBlockRange(content, "dependencyResolutionManagement");
            if (drmRange == null) return null;

            var (_, openBrace, closeBrace) = drmRange.Value;
            string blockInner = content.Substring(openBrace + 1, closeBrace - openBrace - 1);

            if (!LocalAarRegex.IsMatch(blockInner))
                return "localAar repo not found in dependencyResolutionManagement block";
            if (!GoogleRegex.IsMatch(blockInner))
                return "google() not found in dependencyResolutionManagement block";
            if (!MavenCentralRegex.IsMatch(blockInner))
                return "mavenCentral() not found in dependencyResolutionManagement block";
            return null;
        }
    }
}
