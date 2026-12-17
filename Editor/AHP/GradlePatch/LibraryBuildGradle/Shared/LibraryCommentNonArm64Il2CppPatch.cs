using System;
using System.Collections.Generic;

namespace WeChatWASM
{
    /// <summary>
    /// 注释掉 unityLibrary/build.gradle 中所有 doLast {} 块里的非 arm64-v8a BuildIl2Cpp() 调用。
    /// 处理所有 doLast 块（老代码用 lazy regex 只处理第一个，此处用行扫描修正该缺陷）。
    /// </summary>
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LibraryCommentNonArm64Il2CppPatch : IGradlePatch
    {
        public string Name => "LibraryCommentNonArm64Il2Cpp";

        public string Apply(string content, GradlePatchContext ctx)
        {
            var  lines   = content.Split('\n');
            var  result  = new List<string>(lines.Length);
            bool inDoLast = false;
            int  depth    = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line    = lines[i].TrimEnd('\r');
                string trimmed = line.TrimStart();

                // Detect start of a doLast block
                if (!inDoLast
                    && trimmed.StartsWith("doLast")
                    && (trimmed.Length == 6 || !char.IsLetterOrDigit(trimmed[6])))
                {
                    inDoLast = true;
                    // Count braces on this line instead of hard-coding depth=1,
                    // so both "doLast {" (same line) and "doLast\n{" (next line) are handled.
                    depth = CountChar(line, '{') - CountChar(line, '}');
                    result.Add(line);
                    continue;
                }

                if (inDoLast)
                {
                    int open  = CountChar(line, '{');
                    int close = CountChar(line, '}');
                    depth += open - close;

                    if (depth <= 0)
                        inDoLast = false;

                    // Comment out any active BuildIl2Cpp line that is not arm64.
                    // Avoid arch-enum allowlist; real projects may use variants like
                    // armeabi-v7a / x86_64 / ARMv7 that should all be disabled.
                    bool commented = false;
                    if (!trimmed.StartsWith("//", StringComparison.Ordinal)
                        && trimmed.StartsWith("BuildIl2Cpp", StringComparison.Ordinal)
                        && !ContainsArm64(line))
                    {
                        result.Add("// " + line);
                        commented = true;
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
            // Fail if any uncommented non-arm64 BuildIl2Cpp call remains inside doLast blocks.
            var lines = content.Split('\n');
            bool inDoLast = false;
            int depth = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line    = lines[i].TrimEnd('\r');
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
                    if (depth <= 0)
                        inDoLast = false;

                    if (!trimmed.StartsWith("//", StringComparison.Ordinal)
                        && trimmed.StartsWith("BuildIl2Cpp", StringComparison.Ordinal)
                        && !ContainsArm64(line))
                    {
                        return "non-arm64 BuildIl2Cpp call still active after patch";
                    }
                }
            }
            return null;
        }

        private static bool ContainsArm64(string line)
            => line.IndexOf("arm64", StringComparison.OrdinalIgnoreCase) >= 0;

        private static int CountChar(string s, char c)
        {
            int n = 0;
            foreach (var ch in s) if (ch == c) n++;
            return n;
        }
    }
}
