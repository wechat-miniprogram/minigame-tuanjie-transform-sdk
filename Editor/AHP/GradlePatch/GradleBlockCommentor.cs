using System.Text;

namespace WeChatWASM
{
    internal static class GradleBlockCommentor
    {
        /// <summary>
        /// 逐行注释以 blockKeyword 开头的第一个顶层块。找不到则返回原内容。
        /// </summary>
        internal static string CommentOutBlock(string content, string blockKeyword)
        {
            var lines  = content.Split('\n');
            var result = new StringBuilder(content.Length + 64);
            int  depth        = 0;
            bool inBlock      = false;
            bool alreadyDone  = false;

            foreach (var raw in lines)
            {
                string line    = raw.TrimEnd('\r');
                string trimmed = line.TrimStart();

                if (!inBlock && !alreadyDone
                    && trimmed.StartsWith(blockKeyword)
                    && (trimmed.Length == blockKeyword.Length
                        || !char.IsLetterOrDigit(trimmed[blockKeyword.Length])))
                {
                    inBlock = true;
                    depth   = 0;
                }

                if (inBlock)
                {
                    result.Append("// ").AppendLine(line);
                    depth += CountChar(line, '{') - CountChar(line, '}');
                    if (depth <= 0)
                    {
                        inBlock      = false;
                        alreadyDone  = true; // 只注释第一个匹配块
                    }
                }
                else
                {
                    result.AppendLine(line);
                }
            }
            return result.ToString();
        }

        private static int CountChar(string s, char c)
        {
            int n = 0;
            foreach (var ch in s) if (ch == c) n++;
            return n;
        }
    }
}
