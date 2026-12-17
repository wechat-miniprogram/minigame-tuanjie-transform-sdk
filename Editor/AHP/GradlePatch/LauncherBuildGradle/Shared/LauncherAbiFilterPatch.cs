using System.Text.RegularExpressions;

namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LauncherAbiFilterPatch : IGradlePatch
    {
        public string Name => "LauncherAbiFilter";

        // Match one active abiFilters declaration line and normalize it to arm64-only.
        // Example:
        //   abiFilters 'x86', 'armv7'  ->  abiFilters 'arm64-v8a'
        //   abiFilters "arm64-v8a", "armeabi-v7a" -> abiFilters 'arm64-v8a'
        private static readonly Regex AbiFiltersLine = new Regex(
            @"(?m)^(\s*)abiFilters\s+['""][^'""]*['""](?:\s*,\s*['""][^'""]*['""])*\s*$",
            RegexOptions.Compiled);
        private static readonly Regex ActiveAbiFiltersAnyLine = new Regex(
            @"(?m)^\s*abiFilters\b.*$",
            RegexOptions.Compiled);
        private static readonly Regex QuotedToken = new Regex(
            @"['""]([^'""]+)['""]",
            RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            // Important: do NOT early-return on "contains arm64-v8a".
            // A vulnerable case is: abiFilters 'arm64-v8a', 'armeabi-v7a'
            // which still contains arm64 but keeps an unwanted armv7 ABI.
            return AbiFiltersLine.Replace(content, "$1abiFilters 'arm64-v8a'");
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            var allAbiFiltersLines = ActiveAbiFiltersAnyLine.Matches(content);
            if (allAbiFiltersLines.Count == 0)
                return "abiFilters 'arm64-v8a' not found after patch";

            foreach (Match m in allAbiFiltersLines)
            {
                // Unknown syntax (e.g. abiFilters(*ABIS)) is unsafe here:
                // we cannot guarantee arm64-only, so fail verification.
                if (!AbiFiltersLine.IsMatch(m.Value))
                    return "unsupported abiFilters syntax still active after patch";

                foreach (Match token in QuotedToken.Matches(m.Value))
                {
                    if (token.Groups.Count < 2) continue;
                    if (token.Groups[1].Value != "arm64-v8a")
                        return "non-arm64 abiFilters token still active after patch";
                }
            }

            return null;
        }
    }
}
