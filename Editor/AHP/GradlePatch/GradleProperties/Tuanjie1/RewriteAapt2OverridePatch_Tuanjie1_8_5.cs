using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// Tuanjie 1.8.5: Rewrite android.aapt2FromMavenOverride to the correct aapt2 path
    /// resolved from the local Android SDK (sdk.dir in local.properties).
    /// Falls back to commenting out if aapt2 cannot be detected.
    /// </summary>
    internal sealed class RewriteAapt2OverridePatch_Tuanjie1_8_5 : IGradlePatch
    {
        public string Name => "RewriteAapt2Override_Tuanjie1_8_5";

        private static readonly Regex Aapt2LineRegex = new Regex(
            @"^(\s*)(?!#|//)(android\.aapt2FromMavenOverride)=(.*)$",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (!Aapt2LineRegex.IsMatch(content))
                return content;

            string aapt2Path = DetectAapt2Path(ctx.SdkDir);
            if (string.IsNullOrEmpty(aapt2Path))
            {
                Debug.LogWarning("[AHP] RewriteAapt2Override: aapt2 not found in SDK, falling back to comment-out.");
                return Aapt2LineRegex.Replace(content, "$1# $2=$3");
            }

            // Idempotent: if already pointing to correct path, skip
            var m = Aapt2LineRegex.Match(content);
            if (m.Groups[3].Value.Trim() == aapt2Path)
                return content;

            return Aapt2LineRegex.Replace(content, "${1}android.aapt2FromMavenOverride=" + aapt2Path);
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            // Accept: line rewritten to valid aapt2 path, OR line commented out (fallback)
            var m = Aapt2LineRegex.Match(content);
            if (!m.Success)
                return null; // line is commented out or absent — acceptable

            string val = m.Groups[3].Value.Trim();
            if (val.EndsWith("aapt2") || val.EndsWith("aapt2.exe"))
                return null;

            return "android.aapt2FromMavenOverride value does not end with aapt2: " + val;
        }

        /// <summary>
        /// Find aapt2 binary in {sdkDir}/build-tools/{highestVersion}/aapt2.
        /// Returns null if not found.
        /// </summary>
        private static string DetectAapt2Path(string sdkDir)
        {
            if (string.IsNullOrEmpty(sdkDir))
                return null;

            string buildToolsDir = Path.Combine(sdkDir, "build-tools");
            if (!Directory.Exists(buildToolsDir))
                return null;

            // Find highest version directory
            string[] versions = Directory.GetDirectories(buildToolsDir);
            if (versions.Length == 0)
                return null;

            // Sort by version number (descending) — pick the highest
            string highestDir = versions
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                .First();

            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;
            string aapt2Name = isWindows ? "aapt2.exe" : "aapt2";
            string aapt2Path = Path.Combine(highestDir, aapt2Name);

            if (!File.Exists(aapt2Path))
                return null;

            return aapt2Path;
        }
    }
}
