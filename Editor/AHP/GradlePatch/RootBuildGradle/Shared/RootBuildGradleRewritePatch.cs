using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// 重写 root build.gradle：
    ///   - 保留原始工程里的 AGP classpath 行（不主动升级版本）
    ///   - 保留 Kotlin classpath 行（如有）
    ///   - 注入 buildscript {} + allprojects {}（含 AHP SDK plugin 依赖）
    ///   - 保留 task clean 块（如有）
    ///   - 幂等：检测到 buildWVAPlugin 则跳过
    /// </summary>
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class RootBuildGradleRewritePatch : IGradlePatch
    {
        public string Name => "RootBuildGradleRewrite";

        private const string IdempotencyMarker = "buildWVAPlugin";

        // Gradle 模板：buildscript + allprojects 全量重写。
        // {0} = kotlinClasspathLine（含换行，或空字符串）
        // {1} = agpClasspathLine（含换行，或空字符串）
        // {2} = ctx.SdkPluginVersion
        // {3} = ctx.LibraryDirName
        private const string Template = @"buildscript {{
    ext {{
        buildWVAPlugin = true
        wx_minigame_sdk_version = '{2}'
    }}
    repositories {{
        google()
        mavenCentral()
        maven {{ url ""${{rootDir}}/localAar"" }}
    }}
    dependencies {{
        if (buildWVAPlugin) {{
{0}            classpath ""com.tencent.mm.minigame:gradle-plugin:$wx_minigame_sdk_version""
        }}
{1}    }}
    gradle.ext.buildWVAPlugin = buildWVAPlugin
}}

allprojects {{
    buildscript {{
        repositories {{
            google()
            mavenCentral()
            maven {{ url ""${{rootDir}}/localAar"" }}
        }}
    }}
    repositories {{
        google()
        mavenCentral()
        maven {{ url ""${{rootDir}}/localAar"" }}
        flatDir {{
            dirs ""${{project(':{3}').projectDir}}/libs""
        }}
    }}
}}";

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (content.Contains(IdempotencyMarker))
            {
                Debug.Log("[AHP] RootBuildGradleRewritePatch: already applied, skipping.");
                return content;
            }

            // Extract original AGP classpath line (preserve Unity's version, don't upgrade).
            // Strategy 1: legacy buildscript format — classpath 'com.android.tools.build:gradle:x.x.x' / classpath "..."
            string agpClasspath = ExtractLine(content,
                @"classpath\s+['""]com\.android\.tools\.build:gradle:[^'""]*['""]");

            // Strategy 2: Unity 2022+ plugins DSL — id 'com.android.application' version '7.1.2' apply false
            // Also supports double quotes and com.android.library.
            // Convert to legacy classpath format for the buildscript {} rewrite.
            if (string.IsNullOrEmpty(agpClasspath))
            {
                var pluginsDsl = Regex.Match(content,
                    @"id\s+['""]com\.android\.(?:application|library)['""]\s+version\s+['""]([^'""]+)['""]");
                if (pluginsDsl.Success)
                {
                    agpClasspath = "classpath 'com.android.tools.build:gradle:" +
                                   pluginsDsl.Groups[1].Value + "'";
                }
            }

            if (string.IsNullOrEmpty(agpClasspath))
                Debug.LogWarning(
                    "[AHP] RootBuildGradleRewritePatch: AGP classpath not found in original build.gradle; " +
                    "buildscript.dependencies will have no AGP entry.");

            // Extract Kotlin classpath line if present (supports single/double quotes).
            string kotlinClasspath = ExtractLine(content,
                @"classpath\s+['""]org\.jetbrains\.kotlin:kotlin-gradle-plugin:[^'""]*['""]");

            // Extract task clean block if present.
            string taskClean = ExtractTaskCleanBlock(content);

            // Build the output from template.
            string kotlinLine = string.IsNullOrEmpty(kotlinClasspath)
                ? ""
                : "            " + kotlinClasspath.TrimStart() + "\n";
            string agpLine = string.IsNullOrEmpty(agpClasspath)
                ? ""
                : "        " + agpClasspath.TrimStart() + "\n";

            string result = string.Format(Template,
                kotlinLine,
                agpLine,
                ctx.SdkPluginVersion,
                ctx.LibraryDirName);

            // 若 library 模块目录在工程中不存在（FromExistingAndroidProject 的组合式/引用式工程），
            // 模板中的 project(':tuanjieLibrary') 引用会导致 Gradle 报 "Project with path not found"。
            // 改为使用 rootDir 相对路径作为兜底。
            string libDirName = ctx.LibraryDirName;
            string libBuildFile = System.IO.Path.Combine(ctx.ProjectPath, libDirName, "build.gradle");
            string libBuildFileKts = System.IO.Path.Combine(ctx.ProjectPath, libDirName, "build.gradle.kts");
            if (!System.IO.File.Exists(libBuildFile) && !System.IO.File.Exists(libBuildFileKts))
            {
                string projectRef = $"${{project(':{libDirName}').projectDir}}";
                string fallback = $"${{rootDir}}/{libDirName}";
                if (result.Contains(projectRef))
                {
                    Debug.LogWarning("[AHP] RootBuildGradleRewritePatch: library module '" + libDirName
                        + "' not found in project — replacing project(':...') with rootDir fallback for flatDir libs.");
                    result = result.Replace(projectRef, fallback);
                }
            }

            if (!string.IsNullOrEmpty(taskClean))
                result += "\n" + taskClean + "\n";

            return result;
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            if (!content.Contains(IdempotencyMarker))
                return "Expected '" + IdempotencyMarker + "' not found after rewrite.";
            if (!content.Contains(ctx.LibraryDirName))
                return "Expected library dir '" + ctx.LibraryDirName + "' not found in rewritten root build.gradle.";
            return null;
        }

        // Returns the first matching line (trimmed), or empty string if not found.
        private static string ExtractLine(string content, string pattern)
        {
            var m = Regex.Match(content, pattern, RegexOptions.Singleline);
            return m.Success ? m.Value.Trim() : string.Empty;
        }

        // Extracts the task clean(...) { ... } block, preserving original content.
        private static string ExtractTaskCleanBlock(string content)
        {
            var m = Regex.Match(content, @"task clean\(type:\s*Delete\)\s*\{.*?\r?\n\}", RegexOptions.Singleline);
            return m.Success ? m.Value : string.Empty;
        }
    }
}
