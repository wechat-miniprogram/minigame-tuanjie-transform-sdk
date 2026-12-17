using System.Text.RegularExpressions;

namespace WeChatWASM
{
    internal sealed class LauncherInjectAhpModulePluginPatch : IGradlePatch
    {
        public string Name => "LauncherInjectAhpModulePlugin";

        private const string Marker = "id 'ahp-module'";
        private const string Inject = "plugins { id 'ahp-module' }\n\n";

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (content.Contains(Marker)) return content;
            return Inject + content;
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            return Regex.IsMatch(content, @"^\s*plugins\s*\{\s*id\s+'ahp-module'\s*\}", RegexOptions.Multiline)
                ? null
                : "plugins { id 'ahp-module' } not found at top of file";
        }
    }
}
