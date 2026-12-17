namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LibraryInjectPluginSdkDependencyPatch : IGradlePatch
    {
        public string Name => "LibraryInjectPluginSdkDependency";

        private const string Marker = "com.tencent.mm.minigame:plugin-sdk";

        private const string InsertContent =
            "    if (gradle.ext.buildWVAPlugin) {\n" +
            "        implementation \"com.tencent.mm.minigame:plugin-sdk:$wx_minigame_sdk_version\"\n" +
            "    }\n";

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (content.Contains(Marker))
                return content;

            return GradleBlockInjector.InjectBeforeBlockEnd(content, "dependencies", InsertContent);
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            return content.Contains(Marker)
                ? null
                : $"Expected '{Marker}' not found after patch.";
        }
    }
}
