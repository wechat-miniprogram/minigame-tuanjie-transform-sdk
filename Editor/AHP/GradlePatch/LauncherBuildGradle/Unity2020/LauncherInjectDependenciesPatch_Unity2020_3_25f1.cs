namespace WeChatWASM
{
    // Unity 2020.3.25f1: 与 Shared (2022.3.61f1) 逻辑一致，委托实现。
    internal sealed class LauncherInjectDependenciesPatch_Unity2020_3_25f1 : IGradlePatch
    {
        private readonly LauncherInjectDependenciesPatch _inner = new LauncherInjectDependenciesPatch();
        public string Name => "LauncherInjectDependencies_Unity2020_3_25f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
