namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class AppendOptimizeDependenciesPatch : IGradlePatch
    {
        public string Name => "AppendOptimizeDependencies";

        private const string Marker = "org.gradle.unsafe.optimize-dependencies=false";

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (content.Contains(Marker))
                return content;

            return content.TrimEnd('\n', '\r') + "\n" + Marker + "\n";
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            return content.Contains(Marker)
                ? null
                : $"Expected '{Marker}' not found after patch.";
        }
    }
}
