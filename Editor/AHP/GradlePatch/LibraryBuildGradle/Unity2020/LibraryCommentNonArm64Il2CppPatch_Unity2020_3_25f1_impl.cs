using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WeChatWASM
{
    // Unity 2020.3.25f1: BuildIl2Cpp uses 5-parameter signature:
    //   BuildIl2Cpp(dir, targetDir, architecture, abi, configuration)
    // e.g.: BuildIl2Cpp(projectDir.toString().replaceAll('\\\\', '/'), '/src/main/jniLibs/', 'ARMv7', 'armeabi-v7a', 'Release');
    // Need to comment out non-arm64 entries (ARMv7, x86, x64).
    //
    // ⚠️ 不可委托到 Shared 层（LibraryCommentNonArm64Il2CppPatch）：
    //   Shared 层匹配的是 Unity 2021+ 的 2 参数签名 BuildIl2Cpp(projectDir, arch)，
    //   2020 的 5 参数签名需要本文件独立处理。
    internal sealed class LibraryCommentNonArm64Il2CppPatch_Unity2020_3_25f1 : IGradlePatch
    {
        public string Name => "LibraryCommentNonArm64Il2Cpp_Unity2020_3_25f1";

        // Match BuildIl2Cpp calls that are NOT arm64-v8a / ARM64
        // Unity 2020 style: BuildIl2Cpp(dir, targetDir, 'ARMv7', 'armeabi-v7a', 'Release')
        // Unity 2021 style: BuildIl2Cpp(projectDir.toString(), 'armv7')
        // Cover both: any BuildIl2Cpp line NOT containing arm64
        private static readonly Regex NonArm64BuildIl2Cpp = new Regex(
            @"^\s*BuildIl2Cpp\(.*$",
            RegexOptions.Compiled | RegexOptions.Multiline);

        public string Apply(string content, GradlePatchContext ctx)
        {
            string[] lines = content.Split('\n');
            List<string> result = new List<string>(lines.Length);
            bool inDoLast = false;
            int depth = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                string trimmed = line.TrimStart();

                if (!inDoLast
                    && trimmed.StartsWith("doLast")
                    && (trimmed.Length == 6 || !char.IsLetterOrDigit(trimmed[6])))
                {
                    inDoLast = true;
                    depth = CountChar(line, '{') - CountChar(line, '}');
                    result.Add(line);
                    continue;
                }

                if (inDoLast)
                {
                    int open = CountChar(line, '{');
                    int close = CountChar(line, '}');
                    depth += open - close;

                    if (depth <= 0)
                        inDoLast = false;

                    // Comment out BuildIl2Cpp lines that don't contain arm64
                    bool commented = false;
                    if (trimmed.StartsWith("BuildIl2Cpp", StringComparison.Ordinal)
                        && !trimmed.StartsWith("//", StringComparison.Ordinal))
                    {
                        // Keep arm64 lines, comment everything else
                        bool isArm64 = line.Contains("arm64") || line.Contains("ARM64");
                        if (!isArm64)
                        {
                            result.Add("// " + line);
                            commented = true;
                        }
                    }
                    if (!commented)
                        result.Add(line);
                }
                else
                {
                    result.Add(line);
                }
            }

            return string.Join("\n", result);
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            // Verify no uncommented non-arm64 BuildIl2Cpp lines remain in doLast blocks
            string[] lines = content.Split('\n');
            bool inDoLast = false;
            int depth = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                string trimmed = line.TrimStart();

                if (!inDoLast
                    && trimmed.StartsWith("doLast")
                    && (trimmed.Length == 6 || !char.IsLetterOrDigit(trimmed[6])))
                {
                    inDoLast = true;
                    depth = CountChar(line, '{') - CountChar(line, '}');
                    continue;
                }

                if (inDoLast)
                {
                    depth += CountChar(line, '{') - CountChar(line, '}');
                    if (depth <= 0) inDoLast = false;

                    if (!trimmed.StartsWith("//", StringComparison.Ordinal)
                        && trimmed.StartsWith("BuildIl2Cpp", StringComparison.Ordinal)
                        && !line.Contains("arm64") && !line.Contains("ARM64"))
                    {
                        return "non-arm64 BuildIl2Cpp call still active after patch";
                    }
                }
            }
            return null;
        }

        private static int CountChar(string s, char c)
        {
            int n = 0;
            foreach (char ch in s) if (ch == c) n++;
            return n;
        }
    }
}
