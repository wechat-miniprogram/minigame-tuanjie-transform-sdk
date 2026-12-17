using System;
using System.Text.RegularExpressions;

namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LauncherCommentDoNotStripPatch : IGradlePatch
    {
        public string Name => "LauncherCommentDoNotStrip";

        // Matches a doNotStrip line for any non-arm64-v8a .so file.
        private static readonly Regex DoNotStripNonArm64 = new Regex(
            @"doNotStrip\s+['""][^'""]*/(?!arm64-v8a)[^'""]*\.so['""]\s*",
            RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            // Process line-by-line so we can skip lines already starting with //.
            // .NET variable-width lookbehind is not supported, so we can't do (?<!//\s*) in-pattern.
            var lines = content.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line    = lines[i].TrimEnd('\r');
                string trimmed = line.TrimStart();
                if (!trimmed.StartsWith("//", StringComparison.Ordinal)
                    && DoNotStripNonArm64.IsMatch(line))
                {
                    lines[i] = "// " + line;
                }
            }
            return string.Join("\n", lines);
        }
        public string Verify(string content, GradlePatchContext ctx)
        {
            // Fail if any uncommented non-arm64 doNotStrip line remains.
            // Must check line-by-line (same logic as Apply) — the Regex matches inside
            // already-commented lines too, so a full-string IsMatch would give false failures.
            foreach (var rawLine in content.Split('\n'))
            {
                string line    = rawLine.TrimEnd('\r');
                string trimmed = line.TrimStart();
                if (!trimmed.StartsWith("//", StringComparison.Ordinal)
                    && DoNotStripNonArm64.IsMatch(line))
                    return "non-arm64 doNotStrip line still active after patch";
            }
            return null;
        }
    }
}
