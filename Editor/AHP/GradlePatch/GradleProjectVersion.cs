using System.IO;
using System.Text.RegularExpressions;

namespace WeChatWASM
{
    internal static class GradleProjectVersion
    {
        /// <summary>
        /// 从 versionHint (Application.unityVersion) 或项目文件探测 Unity/Tuanjie 版本。
        /// </summary>
        internal static UnityVersionId Detect(string projectPath, string versionHint = null)
        {
            // 步骤 1：从 versionHint type 后缀判定引擎（t=Tuanjie, f/b/a/p/rc=Unity）
            if (!string.IsNullOrEmpty(versionHint))
            {
                var typeMatch = Regex.Match(versionHint, @"^(\d+\.\d+\.\d+)(t|f|b|a|p|rc)");
                if (typeMatch.Success)
                {
                    string engineFromHint = typeMatch.Groups[2].Value == "t" ? "tuanjie" : "unity";
                    return UnityVersionId.Parse(engineFromHint, typeMatch.Groups[1].Value);
                }

                // 无 type 后缀（异常格式），fallback 到宏判定
                var numMatch = Regex.Match(versionHint, @"^(\d+\.\d+\.\d+)");
                if (numMatch.Success)
                {
                    string engineFallback = UnityUtil.GetEngineVersion() != UnityUtil.EngineVersion.Unity
                        ? "tuanjie" : "unity";
                    return UnityVersionId.Parse(engineFallback, numMatch.Groups[1].Value);
                }
            }

            // ── hint 缺失：宏判定 + 文件探测
            string engine = UnityUtil.GetEngineVersion() != UnityUtil.EngineVersion.Unity
                ? "tuanjie" : "unity";

            // 步骤 2：gradle.properties 中 unityVersion/tuanjieVersion 字段
            string gpPath = Path.Combine(projectPath, "gradle.properties");
            if (File.Exists(gpPath))
            {
                string gp = File.ReadAllText(gpPath);
                var vm = Regex.Match(gp,
                    @"(?:unity|tuanjie)Version\s*=\s*(\d+\.\d+\.\d+)[a-zA-Z]");
                if (vm.Success)
                    return UnityVersionId.Parse(engine, vm.Groups[1].Value);
            }

            // 步骤 3：settings.gradle 特征区分
            string settingsPath = Path.Combine(projectPath, "settings.gradle");
            if (File.Exists(settingsPath))
            {
                string settings = File.ReadAllText(settingsPath);
                if (settings.Contains("pluginManagement") || settings.Contains("dependencyResolutionManagement"))
                {
                    int fallbackMajor = engine == "tuanjie" ? 1 : 2022;
                    return new UnityVersionId(engine, fallbackMajor);
                }
                // settings 存在但无 pluginManagement → 继续
            }

            // 步骤 4：root build.gradle AGP major 推断 Unity major
            if (engine == "unity")
            {
                string rootBuildPath = Path.Combine(projectPath, "build.gradle");
                if (File.Exists(rootBuildPath))
                {
                    string content = File.ReadAllText(rootBuildPath);
                    var agpMatch = Regex.Match(content, @"com\.android\.tools\.build:gradle:(\d+)\.");
                    if (agpMatch.Success)
                    {
                        int agpMajor = int.Parse(agpMatch.Groups[1].Value);
                        return new UnityVersionId(engine, agpMajor < 4 ? 2020 : 2021);
                    }
                }
            }

            // 步骤 5：兜底
            return new UnityVersionId(engine, -1);
        }

        internal static string GetLibraryDirName(UnityVersionId version)
            => version.Engine == "tuanjie" ? "tuanjieLibrary" : "unityLibrary";
    }
}
