using System.Text.RegularExpressions;

namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class CommentOutEnableR8Patch : IGradlePatch
    {
        public string Name => "CommentOutEnableR8";

        public string Apply(string content, GradlePatchContext ctx)
        {
            // Comment out android.enableR8=... if present and not already commented.
            const string pattern = @"^(\s*)(?!#|//)(android\.enableR8\s*=\s*[^\r\n]*)";
            return Regex.Replace(content, pattern, "$1# $2", RegexOptions.Multiline);
        }

        public string Verify(string content, GradlePatchContext ctx) { return null; }
    }
}
