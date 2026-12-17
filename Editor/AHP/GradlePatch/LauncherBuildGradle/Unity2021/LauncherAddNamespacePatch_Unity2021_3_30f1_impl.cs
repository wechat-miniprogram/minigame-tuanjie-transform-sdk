namespace WeChatWASM
{
    // Unity 2021.3.30f1: AGP ~4.x does NOT support the `namespace` DSL property
    // (introduced in AGP 7.0). With the original Unity toolchain (AGP 4.x + Gradle 6.x),
    // injecting `namespace` causes: "Could not find method namespace()".
    // The package namespace is already defined by `applicationId` in AGP 4.x, so this
    // patch is intentionally a no-op for Unity 2021.3.
    internal sealed class LauncherAddNamespacePatch_Unity2021_3_30f1 : IGradlePatch
    {
        public string Name => "LauncherAddNamespace_Unity2021_3_30f1";

        public string Apply(string content, GradlePatchContext ctx)
        {
            // No-op: AGP 4.x uses applicationId as the namespace; explicit namespace is unsupported.
            return content;
        }

        public string Verify(string content, GradlePatchContext ctx) { return null; }
    }
}
