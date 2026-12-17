using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class CommentOutAapt2OverridePatch : IGradlePatch
    {
        public string Name => "CommentOutAapt2Override";

        // 匹配未注释的 android.aapt2FromMavenOverride 行（$1=前导空白, $3=值）。
        private static readonly Regex Aapt2LineRegex = new Regex(
            @"^(\s*)(?!#|//)(android\.aapt2FromMavenOverride)=(.*)$",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            // compileSdk >= 33 时，AGP 7.x 自带的旧 aapt2 读不了 android-33/34/35 的 android.jar
            // （RES_TABLE_TYPE_TYPE entry offsets overlap）。此时改用 SDK build-tools 里的新版
            // aapt2：注入/重写 android.aapt2FromMavenOverride 指向它，而不是注释掉。
            if (ctx.CompileSdkVersion >= 33)
            {
                string aapt2Path = DetectAapt2Path(ctx.SdkDir);
                if (!string.IsNullOrEmpty(aapt2Path))
                {
                    // gradle.properties 用正斜杠避免反斜杠转义问题。
                    string val = aapt2Path.Replace('\\', '/');

                    if (Aapt2LineRegex.IsMatch(content))
                    {
                        // 已有 override 行（含被本 patch 之前注释过的场景）→ 重写为可用 aapt2 路径。
                        return Aapt2LineRegex.Replace(content,
                            "${1}android.aapt2FromMavenOverride=" + val);
                    }
                    // 无 override 行 → 追加一行。
                    return content.TrimEnd('\n', '\r') + "\n"
                        + "android.aapt2FromMavenOverride=" + val + "\n";
                }

                Debug.LogWarning("[AHP] CommentOutAapt2Override: compileSdk=" + ctx.CompileSdkVersion
                    + " 需要新版 aapt2，但未在 SDK build-tools 找到可用 aapt2（sdkDir="
                    + (ctx.SdkDir ?? "(null)") + "）。回退到注释 override。");
            }

            // compileSdk < 33 或探测失败：维持原行为——注释掉 override，用 AGP 自带 aapt2。
            const string pattern = @"^(\s*)(?!#|//)(android\.aapt2FromMavenOverride=.*)$";
            return Regex.Replace(content, pattern, "$1# $2", RegexOptions.Multiline);
        }

        public string Verify(string content, GradlePatchContext ctx) { return null; }

        /// <summary>
        /// 在 {sdkDir}/build-tools/{最高版本}/ 下查找 aapt2(.exe)。找不到返回 null。
        /// </summary>
        private static string DetectAapt2Path(string sdkDir)
        {
            if (string.IsNullOrEmpty(sdkDir))
                return null;

            string buildToolsDir = Path.Combine(sdkDir, "build-tools");
            if (!Directory.Exists(buildToolsDir))
                return null;

            string[] versions = Directory.GetDirectories(buildToolsDir);
            if (versions.Length == 0)
                return null;

            string highestDir = versions
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                .First();

            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;
            string aapt2Name = isWindows ? "aapt2.exe" : "aapt2";
            string aapt2Path = Path.Combine(highestDir, aapt2Name);

            return File.Exists(aapt2Path) ? aapt2Path : null;
        }
    }
}
