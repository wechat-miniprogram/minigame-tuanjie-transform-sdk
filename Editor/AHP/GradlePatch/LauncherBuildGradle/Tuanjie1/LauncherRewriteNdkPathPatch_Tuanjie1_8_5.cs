using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// Tuanjie 1.8.5: Rewrite ndkPath in launcher/build.gradle to the AHP toolchain NDK path
    /// (read from ndk.dir in local.properties) instead of commenting it out.
    /// </summary>
    internal sealed class LauncherRewriteNdkPathPatch_Tuanjie1_8_5 : IGradlePatch
    {
        public string Name => "LauncherRewriteNdkPath_Tuanjie1_8_5";

        private static readonly Regex NdkPathLineRegex = new Regex(
            @"^([ \t]*)(ndkPath\s+)""[^""]*""",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (!NdkPathLineRegex.IsMatch(content))
                return content; // no ndkPath line — no-op

            string ndkDir = ctx.NdkDir;
            if (string.IsNullOrEmpty(ndkDir))
            {
                Debug.LogWarning("[AHP] LauncherRewriteNdkPath: ndk.dir not found in local.properties, falling back to comment-out.");
                return Regex.Replace(content, @"^([ \t]*)(ndkPath\s+""[^""]*"")",
                    "$1// $2", RegexOptions.Multiline);
            }

            // Normalize path separators for Gradle (forward slashes)
            ndkDir = ndkDir.Replace('\\', '/');

            return NdkPathLineRegex.Replace(content, "${1}${2}\"" + ndkDir + "\"");
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            string ndkDir = ctx.NdkDir;
            if (string.IsNullOrEmpty(ndkDir))
            {
                // Fallback mode: should be commented out
                if (Regex.IsMatch(content, @"^[ \t]*ndkPath\s+""[^""]*""", RegexOptions.Multiline))
                    return "Uncommented ndkPath line still present (fallback mode expected comment-out).";
                return null;
            }

            // Rewrite mode: ndkPath should contain the correct value
            var m = NdkPathLineRegex.Match(content);
            if (!m.Success)
                return null; // no ndkPath line at all — acceptable

            // Extract the quoted value
            var valMatch = Regex.Match(m.Value, @"ndkPath\s+""([^""]*)""");
            if (valMatch.Success)
            {
                string actual = valMatch.Groups[1].Value;
                string expected = ndkDir.Replace('\\', '/');
                if (actual != expected)
                    return "ndkPath value '" + actual + "' does not match expected '" + expected + "'.";
            }

            return null;
        }
    }
}
