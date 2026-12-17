namespace WeChatWASM
{
    // Tuanjie 1.6.10: 委托到 Shared 实现。
    internal sealed class LauncherInjectAhpModulePluginPatch_Tuanjie1_6_10 : IGradlePatch
    {
        private readonly LauncherInjectAhpModulePluginPatch _inner = new LauncherInjectAhpModulePluginPatch();
        public string Name => "LauncherInjectAhpModulePlugin_Tuanjie1_6_10";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
