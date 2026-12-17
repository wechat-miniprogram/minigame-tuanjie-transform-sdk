using System.Text.RegularExpressions;

namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class CommentOutPluginManagementPatch : IGradlePatch
    {
        public string Name => "CommentOutPluginManagement";

        public string Apply(string content, GradlePatchContext ctx)
        {
            return GradleBlockCommentor.CommentOutBlock(content, "pluginManagement");
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            // Fail if an uncommented pluginManagement { block still exists.
            return Regex.IsMatch(content, @"^(?!//)[ \t]*pluginManagement\s*\{", RegexOptions.Multiline)
                ? "pluginManagement block is still uncommented after patch"
                : null;
        }
    }
}
