namespace WeChatWASM
{
    // Unity 2021.3.30f1: 与 Shared (2022.3.61f1) 逻辑一致，委托实现。
    // AGP 4.x 无 plugins {} 块，CommentOutBlock 为 no-op。
    internal sealed class CommentOutPluginsBlockPatch_Unity2021_3_30f1 : IGradlePatch
    {
        private readonly CommentOutPluginsBlockPatch _inner = new CommentOutPluginsBlockPatch();
        public string Name => "CommentOutPluginsBlock_Unity2021_3_30f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
