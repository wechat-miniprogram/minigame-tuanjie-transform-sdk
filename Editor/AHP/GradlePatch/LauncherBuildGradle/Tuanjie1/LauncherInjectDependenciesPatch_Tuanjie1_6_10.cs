namespace WeChatWASM
{
    // Tuanjie 1.6.10: 与 Shared (Unity 2022.3.61f1) 逻辑一致，委托实现。
    internal sealed class LauncherInjectDependenciesPatch_Tuanjie1_6_10 : IGradlePatch
    {
        private readonly LauncherInjectDependenciesPatch _inner = new LauncherInjectDependenciesPatch();
        public string Name => "LauncherInjectDependencies_Tuanjie1_6_10";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
