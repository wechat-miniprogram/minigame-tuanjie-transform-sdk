using System;
using System.Text.RegularExpressions;

namespace WeChatWASM
{
    /// <summary>
    /// Fix BuildIl2Cpp in unityLibrary/build.gradle:
    ///   1. Comment out the hardcoded ndkPath line (Unity 2022+ declares ndkPath "..." in android {},
    ///      which conflicts with ndk.dir in local.properties and prevents EnsureLocalProperties from
    ///      writing ndk.dir — causing getNdkDir() to return null).
    ///   2. Inject getNdkDir() function after getSdkDir() to read ndk.dir from local.properties.
    ///   3. Replace "--tool-chain-path=" + android.ndkDirectory with "--tool-chain-path=" + getNdkDir().
    /// </summary>
    internal sealed class LibraryFixIl2CppBuildPatch : IGradlePatch
    {
        public string Name => "LibraryFixIl2CppBuild";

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

        // Unity 2022+ hardcodes ndkPath in android {} block, e.g.:
        //     ndkPath "D:/Unity/Editor/.../NDK"
        // This must be commented out so EnsureLocalProperties writes ndk.dir to local.properties,
        // which getNdkDir() then reads.
        private static readonly Regex NdkPathLineRegex = new Regex(
            @"^([ \t]*)(ndkPath\s+""[^""]*"")",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            // Step 0: Comment out hardcoded ndkPath line (Unity 2022+).
            // 2020/2021 don't have this line — regex is a safe no-op.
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

            var result = new System.Collections.Generic.List<string>(lines.Length + 6);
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
