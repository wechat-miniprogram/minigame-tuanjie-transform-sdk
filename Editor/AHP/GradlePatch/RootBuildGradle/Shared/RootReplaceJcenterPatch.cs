using System.Text.RegularExpressions;

namespace WeChatWASM
{
    /// <summary>
    /// 把 root build.gradle 中所有 jcenter() 替换为 mavenCentral()。
    /// jcenter 已于 2022 年彻底下线，在无本地 Gradle 缓存的机器上会导致构建挂起（TCP 超时）。
    /// 适用于 Unity 2020 / 2021（root build.gradle 不做全量重写的版本）。
    /// </summary>
    internal sealed class RootReplaceJcenterPatch : IGradlePatch
    {
        public string Name => "RootReplaceJcenter";

        private static readonly Regex JcenterRegex = new Regex(
            @"\bjcenter\(\)", RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
            => JcenterRegex.Replace(content, "mavenCentral()");

        public string Verify(string content, GradlePatchContext ctx)
            => JcenterRegex.IsMatch(content)
                ? "jcenter() still present after patch"
                : null;
    }
}
