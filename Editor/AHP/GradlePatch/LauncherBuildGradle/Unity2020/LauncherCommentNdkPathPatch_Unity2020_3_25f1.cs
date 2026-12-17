namespace WeChatWASM
{
    // Unity 2020.3.25f1: launcher 无 ndkPath 行，safe no-op。委托 Shared 实现。
    internal sealed class LauncherCommentNdkPathPatch_Unity2020_3_25f1 : IGradlePatch
    {
        private readonly LauncherCommentNdkPathPatch _inner = new LauncherCommentNdkPathPatch();
        public string Name => "LauncherCommentNdkPath_Unity2020_3_25f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
