using System.Text.RegularExpressions;

namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LauncherUseLegacyPackagingPatch : IGradlePatch
    {
        public string Name => "LauncherUseLegacyPackaging";

        public string Apply(string content, GradlePatchContext ctx)
        {
            const string pattern = @"useLegacyPackaging\s+true";
            return Regex.Replace(content, pattern, "useLegacyPackaging false");
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            // Fail if useLegacyPackaging true is still present after the patch.
            // Absence of useLegacyPackaging entirely is acceptable (AGP default is false).
            return Regex.IsMatch(content, @"useLegacyPackaging\s+true")
                ? "useLegacyPackaging true still present after patch"
                : null;
        }
    }
}
