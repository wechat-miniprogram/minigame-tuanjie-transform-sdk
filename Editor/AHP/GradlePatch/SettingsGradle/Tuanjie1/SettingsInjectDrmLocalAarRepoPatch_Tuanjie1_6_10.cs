namespace WeChatWASM
{
    internal sealed class SettingsInjectDrmLocalAarRepoPatch_Tuanjie1_6_10 : IGradlePatch
    {
        private readonly SettingsInjectDrmLocalAarRepoPatch _inner = new SettingsInjectDrmLocalAarRepoPatch();
        public string Name => "SettingsInjectDrmLocalAarRepo_Tuanjie1_6_10";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
