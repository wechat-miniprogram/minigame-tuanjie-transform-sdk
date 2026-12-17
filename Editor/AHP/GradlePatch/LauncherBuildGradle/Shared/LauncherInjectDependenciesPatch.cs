namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LauncherInjectDependenciesPatch : IGradlePatch
    {
        public string Name => "LauncherInjectDependencies";

        private const string Marker = "com.tencent.mm.minigame:runtime";

        private const string InsertContent =
            "    if (gradle.ext.buildWVAPlugin) {\n" +
            "        // 游戏在打包 plugin 的过程中，需要依赖 runtime 模块，里面是一些必要的接口类，主要逻辑还是在 loader 中。\n" +
            "        pluginCompileOnly \"com.tencent.mm.minigame:runtime:$wx_minigame_sdk_version\"\n" +
            "        compileOnly \"com.tencent.mm.minigame:gradle-plugin:$wx_minigame_sdk_version\"\n" +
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
