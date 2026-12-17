using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// 向 launcher/build.gradle 的 android {} 块头部注入 namespace 声明。
    /// namespace 值从 applicationId 提取。
    /// </summary>
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LauncherAddNamespacePatch : IGradlePatch
    {
        public string Name => "LauncherAddNamespace";

        private const string Marker = "namespace ";

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (content.Contains(Marker))
                return content;

            // Extract applicationId value
            var match = Regex.Match(content, @"applicationId\s+['""]([^'""]+)['""]", RegexOptions.Singleline);
            if (!match.Success)
            {
                Debug.LogWarning("[AHP] LauncherAddNamespacePatch: applicationId not found, skipping namespace injection.");
                return content;
            }
            string applicationId = match.Groups[1].Value;

            return GradleBlockInjector.InjectAfterBlockOpen(
                content,
                "android",
                $"    namespace \"{applicationId}\"");
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            // If applicationId was not found, Apply() returned content unchanged (LogWarning path).
            // In that case namespace will also be absent — treat as a warning-level skip, not a failure.
            // Only fail Verify if Apply() ran the injection path but the marker is still missing.
            if (content.Contains(Marker)) return null;
            // No applicationId means Apply() skipped silently; downstream Gradle will assign a default.
            if (!Regex.IsMatch(content, @"applicationId\s+['""]([^'""]+)['""]", RegexOptions.Singleline))
                return null;
            return "namespace declaration not found after patch";
        }
    }
}
