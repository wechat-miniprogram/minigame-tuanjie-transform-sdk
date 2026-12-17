namespace WeChatWASM
{
    /// <summary>
    /// 注释掉 root build.gradle 中的 plugins {} 块（Unity 2022+/Tuanjie 特有）。
    /// 2020/2021 没有该块，GradleBlockCommentor 找不到时 LogWarning 并返回原内容（非错误）。
    /// </summary>
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class CommentOutPluginsBlockPatch : IGradlePatch
    {
        public string Name => "CommentOutPluginsBlock";

        public string Apply(string content, GradlePatchContext ctx)
        {
            return GradleBlockCommentor.CommentOutBlock(content, "plugins");
        }

        public string Verify(string content, GradlePatchContext ctx) { return null; }
    }
}
