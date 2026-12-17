using System.Text.RegularExpressions;

namespace WeChatWASM
{
    /// <summary>
    /// Comment out the hardcoded ndkPath line in launcher/build.gradle.
    /// Unity 2022+ exports ndkPath "D:/Unity/.../NDK" inside the android {} block,
    /// which conflicts with ndk.dir written by EnsureLocalProperties into local.properties.
    /// Unity 2020/2021 do not emit this line — the regex is a safe no-op.
    /// </summary>
    internal sealed class LauncherCommentNdkPathPatch : IGradlePatch
    {
        public string Name => "LauncherCommentNdkPath";

        // Same regex as LibraryFixIl2CppBuildPatch.NdkPathLineRegex.
        // Matches:   ndkPath "D:/Unity/Editor/.../NDK"
        // Captures leading whitespace ($1) and the ndkPath statement ($2).
        private static readonly Regex NdkPathLineRegex = new Regex(
            @"^([ \t]*)(ndkPath\s+""[^""]*"")",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            // Idempotent: already-commented lines start with "// " before ndkPath,
            // so the regex (anchored at ^whitespace) won't re-match them.
            return NdkPathLineRegex.Replace(content, "$1// $2");
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            // Fail if any uncommented ndkPath line remains.
            if (Regex.IsMatch(content, @"^[ \t]*ndkPath\s+""[^""]*""", RegexOptions.Multiline))
                return "Uncommented ndkPath line still present in launcher/build.gradle after patch.";

            return null;
        }
    }
}
