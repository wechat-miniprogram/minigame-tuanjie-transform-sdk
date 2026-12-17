namespace WeChatWASM
{
    // Unity 2020.3.25f1: AGP ~4.0.1 does NOT support namespace DSL (introduced in AGP 7.0).
    // No-op: applicationId already defines the package namespace in AGP 3.x/4.x.
    internal sealed class LauncherAddNamespacePatch_Unity2020_3_25f1 : IGradlePatch
    {
        public string Name => "LauncherAddNamespace_Unity2020_3_25f1";

        public string Apply(string content, GradlePatchContext ctx) { return content; }

        public string Verify(string content, GradlePatchContext ctx) { return null; }
    }
}
