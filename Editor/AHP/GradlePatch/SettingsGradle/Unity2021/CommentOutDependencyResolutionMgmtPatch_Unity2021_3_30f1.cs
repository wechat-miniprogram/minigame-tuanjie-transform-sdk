namespace WeChatWASM
{
    // Unity 2021.3.30f1: 与 Shared (2022.3.61f1) 逻辑一致，委托实现。
    // 2021.3 晚期版本的 settings.gradle 仅含 include 语句，dependencyResolutionManagement 不存在时 CommentOutBlock 为 no-op。
    internal sealed class CommentOutDependencyResolutionMgmtPatch_Unity2021_3_30f1 : IGradlePatch
    {
        private readonly CommentOutDependencyResolutionMgmtPatch _inner = new CommentOutDependencyResolutionMgmtPatch();
        public string Name => "CommentOutDependencyResolutionManagement_Unity2021_3_30f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
