namespace WeChatWASM
{
    // Unity 2020.3.25f1: 委托到 Shared 实现。
    internal sealed class LauncherInjectAhpModulePluginPatch_Unity2020_3_25f1 : IGradlePatch
    {
        private readonly LauncherInjectAhpModulePluginPatch _inner = new LauncherInjectAhpModulePluginPatch();
        public string Name => "LauncherInjectAhpModulePlugin_Unity2020_3_25f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
