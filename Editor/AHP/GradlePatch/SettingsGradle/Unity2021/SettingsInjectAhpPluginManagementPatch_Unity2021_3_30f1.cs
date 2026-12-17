namespace WeChatWASM
{
    // Unity 2021.3.30f1: 委托到 Shared 实现。
    internal sealed class SettingsInjectAhpPluginManagementPatch_Unity2021_3_30f1 : IGradlePatch
    {
        private readonly SettingsInjectAhpPluginManagementPatch _inner = new SettingsInjectAhpPluginManagementPatch();
        public string Name => "SettingsInjectAhpPluginManagement_Unity2021_3_30f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
