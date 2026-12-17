namespace WeChatWASM
{
    // Unity 2021.3.30f1: 委托到 Shared 实现。
    internal sealed class LibraryInjectAhpModulePluginPatch_Unity2021_3_30f1 : IGradlePatch
    {
        private readonly LibraryInjectAhpModulePluginPatch _inner = new LibraryInjectAhpModulePluginPatch();
        public string Name => "LibraryInjectAhpModulePlugin_Unity2021_3_30f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
