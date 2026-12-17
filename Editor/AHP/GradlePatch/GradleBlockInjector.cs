using System.Collections.Generic;
using UnityEngine;

namespace WeChatWASM
{
    internal static class GradleBlockInjector
    {
        /// <summary>
        /// 在匹配 blockKeyword 的块的末尾 } 之前插入 insertContent。
        /// </summary>
        internal static string InjectBeforeBlockEnd(
            string content,
            string blockKeyword,
            string insertContent,
            bool   onlyFirst = true)
        {
            var lines  = content.Split('\n');
            var result = new List<string>(lines.Length + 8);
            int  depth    = 0;
            bool inBlock  = false;
            bool injected = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string line    = lines[i].TrimEnd('\r');
                string trimmed = line.TrimStart();

                // 块起始行：depth = 1（起始行的 { 已隐含）
                if (!inBlock && !(onlyFirst && injected)
                    && trimmed.StartsWith(blockKeyword)
                    && (trimmed.Length == blockKeyword.Length
                        || !char.IsLetterOrDigit(trimmed[blockKeyword.Length])))
                {
                    inBlock = true;
                    depth   = 1; // 起始行隐含一个 {；从下一行开始计算净变化
                    result.Add(line);
                    continue;
                }

                if (inBlock)
                {
                    int open  = CountChar(line, '{');
                    int close = CountChar(line, '}');
                    depth += open - close;

                    if (depth <= 0)
                    {
                        // 块闭合行，注入内容在 } 之前
                        result.Add(insertContent);
                        injected = true;
                        inBlock  = false;
                    }
                }

                result.Add(line);
            }

            if (!injected)
                Debug.LogWarning($"[AHP] GradleBlockInjector: block '{blockKeyword}' not found, content unchanged.");

            return string.Join("\n", result);
        }

        /// <summary>
        /// 在匹配 blockKeyword 的块的起始 { 之后插入 insertContent。
        /// </summary>
        internal static string InjectAfterBlockOpen(
            string content,
            string blockKeyword,
            string insertContent)
        {
            var lines  = content.Split('\n');
            var result = new List<string>(lines.Length + 4);
            bool done  = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string line    = lines[i].TrimEnd('\r');
                string trimmed = line.TrimStart();

                result.Add(line);

                if (!done
                    && trimmed.StartsWith(blockKeyword)
                    && (trimmed.Length == blockKeyword.Length
                        || !char.IsLetterOrDigit(trimmed[blockKeyword.Length]))
                    && line.Contains("{"))
                {
                    result.Add(insertContent);
                    done = true;
                }
            }

            if (!done)
                Debug.LogWarning($"[AHP] GradleBlockInjector: block '{blockKeyword}' not found for InjectAfterBlockOpen.");

            return string.Join("\n", result);
        }

        private static int CountChar(string s, char c)
        {
            int n = 0; foreach (var ch in s) if (ch == c) n++; return n;
        }

        /// <summary>
        /// Finds range of a top-level block: (headerStart, openBrace, closeBrace) or null.
        /// </summary>
        internal static (int headerStart, int openBrace, int closeBrace)? FindTopLevelBlockRange(
            string content, string blockName)
        {
            int depth = 0;
            int i = 0;
            int n = content.Length;

            while (i < n)
            {
                char ch = content[i];
                if (ch == '{')
                {
                    depth++;
                    i++;
                    continue;
                }
                if (ch == '}')
                {
                    depth--;
                    i++;
                    continue;
                }

                // Only match block header at depth 0
                if (depth == 0 && (char.IsLetter(ch) || ch == '_'))
                {
                    // Check if this position starts with blockName followed by whitespace+{
                    if (i + blockName.Length <= n
                        && content.Substring(i, blockName.Length) == blockName
                        && (i + blockName.Length == n
                            || !char.IsLetterOrDigit(content[i + blockName.Length])))
                    {
                        // Find the opening brace
                        int headerStart = i;
                        int j = i + blockName.Length;
                        while (j < n && content[j] != '{') j++;
                        if (j >= n) return null;

                        int openBrace = j;
                        // Walk to matching close brace
                        int d = 1;
                        j++;
                        while (j < n && d > 0)
                        {
                            if (content[j] == '{') d++;
                            else if (content[j] == '}')
                            {
                                d--;
                                if (d == 0)
                                    return (headerStart, openBrace, j);
                            }
                            j++;
                        }
                        return null; // unclosed block
                    }

                    // Skip past identifier
                    while (i < n && (char.IsLetterOrDigit(content[i]) || content[i] == '_')) i++;
                    continue;
                }

                i++;
            }
            return null;
        }
    }
}
