using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WeChatWASM
{
    /// <summary>
    /// Tuanjie 1.8.5: Comment out ndkPath (same as Shared strategy) instead of rewriting it.
    /// 
    /// Why comment-out instead of rewrite:
    ///   Tuanjie 1.8.5's BuildIl2CppTask internally references il2cpp.exe relative to the
    ///   ndkPath declared in the android {} block (pointing to Tuanjie Editor's bundled NDK).
    ///   Replacing ndkPath with AHP's toolchain NDK breaks il2cpp.exe resolution because
    ///   il2cpp.exe lives under the Tuanjie Editor install directory, not in the NDK toolchain.
    /// 
    ///   By commenting out ndkPath (like Shared does), we:
    ///   1. Let il2cpp.exe use Tuanjie's default path resolution (unchanged ndkPath in
    ///      BuildIl2Cpp task context — the comment-out only affects android.ndkDirectory)
    ///   2. Still inject getNdkDir() so --tool-chain-path uses the correct NDK from
    ///      local.properties for cross-compilation toolchains
    /// 
    /// Steps 1-2 (getNdkDir injection + --tool-chain-path replacement) remain unchanged.
    /// </summary>
    internal sealed class LibraryFixIl2CppBuildPatch_Tuanjie1_8_5 : IGradlePatch
    {
        public string Name => "LibraryFixIl2CppBuild_Tuanjie1_8_5";

        private const string NdkDirMarker = "getNdkDir()";

        private const string GetNdkDirFunction =
            "\ndef getNdkDir() {\n" +
            "    Properties local = new Properties()\n" +
            "    local.load(new FileInputStream(\"${rootDir}/local.properties\"))\n" +
            "    return local.getProperty('ndk.dir')\n" +
            "}\n";

        private static readonly Regex ToolChainPathRegex = new Regex(
            @"""--tool-chain-path=""\s*\+\s*android\.ndkDirectory",
            RegexOptions.Compiled);

        private static readonly Regex NdkPathLineRegex = new Regex(
            @"^([ \t]*)(ndkPath\s+""[^""]*"")",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            // Step 0: Comment out hardcoded ndkPath line (same as Shared).
            // This allows il2cpp.exe to be found at its default location within the
            // Tuanjie exported project, while getNdkDir() provides the correct NDK
            // for --tool-chain-path cross-compilation.
            content = NdkPathLineRegex.Replace(content, "$1// $2");

            // Step 1: Inject getNdkDir() function if not already present.
            if (!content.Contains(NdkDirMarker))
            {
                content = InjectGetNdkDir(content);
            }

            // Step 2: Replace android.ndkDirectory with getNdkDir().
            content = ToolChainPathRegex.Replace(content, "\"--tool-chain-path=\" + getNdkDir()");

            return content;
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            if (!content.Contains("def getNdkDir()"))
                return "getNdkDir() function not found after patch.";

            if (ToolChainPathRegex.IsMatch(content))
                return "android.ndkDirectory still used in --tool-chain-path after patch.";

            // Verify ndkPath line is commented out (if it existed).
            if (Regex.IsMatch(content, @"^[ \t]*ndkPath\s+""[^""]*""", RegexOptions.Multiline))
                return "Uncommented ndkPath line still present after patch.";

            return null;
        }

        private static string InjectGetNdkDir(string content)
        {
            var lines = content.Split('\n');
            int insertIndex = -1;
            bool inGetSdkDir = false;
            int depth = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].TrimEnd('\r').TrimStart();

                if (!inGetSdkDir && trimmed.StartsWith("def getSdkDir("))
                {
                    inGetSdkDir = true;
                    depth = 0;
                }

                if (inGetSdkDir)
                {
                    depth += CountChar(lines[i], '{') - CountChar(lines[i], '}');
                    if (depth <= 0)
                    {
                        insertIndex = i;
                        inGetSdkDir = false;
                        break;
                    }
                }
            }

            if (insertIndex < 0)
                return content;

            var result = new List<string>(lines.Length + 6);
            for (int i = 0; i < lines.Length; i++)
            {
                result.Add(lines[i].TrimEnd('\r'));
                if (i == insertIndex)
                {
                    result.Add(GetNdkDirFunction.TrimEnd('\n'));
                }
            }

            return string.Join("\n", result);
        }

        private static int CountChar(string s, char c)
        {
            int n = 0;
            foreach (char ch in s) if (ch == c) n++;
            return n;
        }
    }
}
