using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// 重写 root build.gradle：
    ///   - 兼容 V2 legacy buildscript classpath 与 V3 plugins {} DSL
    ///   - 仅采信有效数字 AGP 版本（拒绝 x.x.x 等占位符，保留 -alpha/-rc 后缀）
    ///   - 保留 Kotlin classpath 或 plugins DSL 中的 Kotlin 版本
    ///   - 注入 buildscript {} + allprojects {}（含 AHP SDK plugin 依赖）
    ///   - 保留 task clean 块（如有）
    ///   - 幂等：检测到 buildWVAPlugin 则跳过
    /// </summary>
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class RootBuildGradleRewritePatch : IGradlePatch
    {
        public string Name => "RootBuildGradleRewrite";

        private const string IdempotencyMarker = "buildWVAPlugin";

        private const string KotlinPluginIdPattern =
            @"(?:org\.jetbrains\.kotlin\.(?:android|jvm|multiplatform|kapt)|" +
            @"kotlin-(?:android|jvm|multiplatform|kapt))";

        private static readonly Regex KotlinPluginsRegex = new Regex(
            GradlePatchContext.GradleDeclarationPrefix +
            @"\bid\s*(?:\(\s*)?['""]" + KotlinPluginIdPattern + @"['""]\s*\)?\s+" +
            @"version\s*(?:\(\s*)?['""](" + GradlePatchContext.DependencyVersionPattern + @")['""]\s*\)?");

        private static readonly Regex KotlinLegacyRegex = new Regex(
            GradlePatchContext.GradleDeclarationPrefix +
            @"\bclasspath\s*(?:\(\s*)?['""]org\.jetbrains\.kotlin:kotlin-gradle-plugin:(" +
            GradlePatchContext.DependencyVersionPattern + @")['""]\s*\)?");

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

            // 和 GradlePatchContext 用同一套正则，保证检测和重写对 AGP 版本的判断一致
            var pluginsDsl = GradlePatchContext.AgpPluginsRegex.Match(content);
            var agpMatch = pluginsDsl.Success
                ? pluginsDsl
                : GradlePatchContext.AgpLegacyRegex.Match(content);
            if (!agpMatch.Success)
                throw new InvalidOperationException(
                    "[RootBuildGradleRewritePatch] 无法从 build.gradle 解析有效的 AGP 版本" +
                    "（plugins DSL 或 legacy classpath，x.x.x 等占位符不支持）。");

            string agpClasspath = "classpath 'com.android.tools.build:gradle:" +
                                  agpMatch.Groups[1].Value + "'";
            string kotlinClasspath = ExtractKotlinClasspath(content);

            // Extract task clean block if present.
            string taskClean = ExtractTaskCleanBlock(content);

            // Build the output from template.
            string kotlinLine = string.IsNullOrEmpty(kotlinClasspath)
                ? ""
                : "            " + kotlinClasspath.TrimStart() + "\n";
            string agpLine = "        " + agpClasspath + "\n";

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
            if (!GradlePatchContext.AgpLegacyRegex.IsMatch(content))
                return "Expected valid AGP classpath not found after rewrite.";

            return null;
        }

        private static string ExtractKotlinClasspath(string content)
        {
            var match = KotlinPluginsRegex.Match(content);
            if (!match.Success)
                match = KotlinLegacyRegex.Match(content);

            return match.Success
                ? "classpath 'org.jetbrains.kotlin:kotlin-gradle-plugin:" +
                  match.Groups[1].Value + "'"
                : string.Empty;
        }

        // Extracts the task clean(...) { ... } block, preserving original content.
        private static string ExtractTaskCleanBlock(string content)
        {
            var m = Regex.Match(content, @"task clean\(type:\s*Delete\)\s*\{.*?\r?\n\}", RegexOptions.Singleline);
            return m.Success ? m.Value : string.Empty;
        }
    }
}
