using System;
using System.Text.RegularExpressions;

namespace WeChatWASM
{
    /// <summary>
    /// Unity / Tuanjie 版本标识。
    /// 格式：{major}.{minor}.{patch}，引擎类型单独表达。
    /// 例：2022.3.62 (Unity)，2022.3.1 (Tuanjie)
    /// </summary>
    internal readonly struct UnityVersionId : IComparable<UnityVersionId>
    {
        public readonly string Engine;  // "unity" | "tuanjie"（小写规范化）
        public readonly int    Major;
        public readonly int    Minor;
        public readonly int    Patch;   // -1 表示未指定（用于前缀匹配）

        public UnityVersionId(string engine, int major, int minor = -1, int patch = -1)
        {
            Engine = engine.ToLowerInvariant();
            Major  = major;
            Minor  = minor;
            Patch  = patch;
        }

        /// <summary>
        /// 从 Unity 版本字符串解析数字段，例如 "2022.3.62f3c1"。
        /// 引擎类型由调用者通过目录名检测传入，不从版本字符串推断。
        /// </summary>
        public static UnityVersionId Parse(string engine, string versionStr)
        {
            // 格式：{major}.{minor}.{patch}{type}{revision}[c1]
            var m = Regex.Match(versionStr, @"^(\d+)\.(\d+)\.(\d+)");
            if (!m.Success)
                throw new ArgumentException($"Cannot parse Unity version: {versionStr}");

            int major = int.Parse(m.Groups[1].Value);
            int minor = int.Parse(m.Groups[2].Value);
            int patch = int.Parse(m.Groups[3].Value);

            return new UnityVersionId(engine, major, minor, patch);
        }

        /// <summary>
        /// 此 ID 是否是 other 的前缀（包含相等）。
        /// </summary>
        public bool IsPrefixOf(UnityVersionId other)
        {
            if (!string.Equals(Engine, other.Engine, StringComparison.OrdinalIgnoreCase))
                return false;
            if (Major == -1) return true;                // 引擎级，匹配所有版本
            if (Major != other.Major) return false;
            if (Minor == -1) return true;                // major 级，匹配该 major 下所有版本
            if (Minor != other.Minor) return false;
            if (Patch == -1) return true;                // minor 级，匹配该 minor 下所有版本
            return Patch == other.Patch;                 // 精确匹配
        }

        /// <summary>前缀的"精度"：patch=3，minor=2，major=1，engine=0</summary>
        public int Specificity =>
            Patch != -1 ? 3 : Minor != -1 ? 2 : Major != -1 ? 1 : 0;

        public int CompareTo(UnityVersionId other)
        {
            int c = string.Compare(Engine, other.Engine, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            c = Major.CompareTo(other.Major); if (c != 0) return c;
            c = Minor.CompareTo(other.Minor); if (c != 0) return c;
            return Patch.CompareTo(other.Patch);
        }

        public override string ToString()
        {
            string v = Major == -1 ? Engine :
                       Minor == -1 ? $"{Engine}/{Major}" :
                       Patch == -1 ? $"{Engine}/{Major}.{Minor}" :
                                     $"{Engine}/{Major}.{Minor}.{Patch}";
            return v;
        }
    }
}
