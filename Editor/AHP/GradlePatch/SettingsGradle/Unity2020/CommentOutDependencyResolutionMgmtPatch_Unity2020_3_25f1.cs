namespace WeChatWASM
{
    // Unity 2020.3.25f1: 与 Shared (2022.3.61f1) 逻辑一致，委托实现。
    // 2020.3 的 settings.gradle 仅含 include 语句，dependencyResolutionManagement 不存在时 CommentOutBlock 为 no-op。
    internal sealed class CommentOutDependencyResolutionMgmtPatch_Unity2020_3_25f1 : IGradlePatch
    {
        private readonly CommentOutDependencyResolutionMgmtPatch _inner = new CommentOutDependencyResolutionMgmtPatch();
        public string Name => "CommentOutDependencyResolutionManagement_Unity2020_3_25f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
