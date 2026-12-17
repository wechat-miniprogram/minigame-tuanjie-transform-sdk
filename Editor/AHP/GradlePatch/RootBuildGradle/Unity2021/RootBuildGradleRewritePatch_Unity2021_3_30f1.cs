namespace WeChatWASM
{
    // Unity 2021.3.30f1: 与 Shared (2022.3.61f1) 逻辑一致，委托实现。
    // 全量重写 buildscript + allprojects。
    internal sealed class RootBuildGradleRewritePatch_Unity2021_3_30f1 : IGradlePatch
    {
        private readonly RootBuildGradleRewritePatch _inner = new RootBuildGradleRewritePatch();
        public string Name => "RootBuildGradleRewrite_Unity2021_3_30f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
