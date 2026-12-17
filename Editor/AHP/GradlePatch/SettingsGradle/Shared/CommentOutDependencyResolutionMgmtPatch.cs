using System.Text.RegularExpressions;

namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class CommentOutDependencyResolutionMgmtPatch : IGradlePatch
    {
        public string Name => "CommentOutDependencyResolutionManagement";

        public string Apply(string content, GradlePatchContext ctx)
        {
            return GradleBlockCommentor.CommentOutBlock(content, "dependencyResolutionManagement");
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            // Fail if an uncommented dependencyResolutionManagement { block still exists.
            return Regex.IsMatch(content, @"^(?!//)[ \t]*dependencyResolutionManagement\s*\{", RegexOptions.Multiline)
                ? "dependencyResolutionManagement block is still uncommented after patch"
                : null;
        }
    }
}
