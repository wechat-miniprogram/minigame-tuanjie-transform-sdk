using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// AHP（Android High Performance）功能开关。
    ///
    /// 开关来源：SDK 模板配置 Runtime/wechat-default/wx-game-kit/config.json 中的
    ///     "ahp": { "showExportOptions": true|false }
    /// 只有该配置为 true 时，微信小游戏转换工具面板才会展示 "Android High Performance" 折叠区。
    /// 本开关只控制面板 UI，不影响导出能力（导出链路不读本开关）。
    ///
    /// 注意：模板 config.json 里存在 $XXX 形式的未加引号占位符（如 $FEATURE_JSON），
    /// 它不是合法 JSON，因此这里不能用 JSON 解析器，只能用正则做容错读取。
    /// </summary>
    public static class AHPFeatureGate
    {
        /// <summary>
        /// 开关配置项 key（位于 config.json 的 "ahp" 对象内）
        /// </summary>
        public const string ShowExportOptionsKey = "showExportOptions";

        /// <summary>
        /// 相对 SDK 根目录的模板配置文件路径
        /// </summary>
        public const string ConfigRelativePath = "Runtime/wechat-default/wx-game-kit/config.json";

        // 优先匹配 "ahp" 对象内部的 key，避免与其它同名 key 冲突
        private static readonly Regex AhpSectionRegex = new Regex(
            "\"ahp\"\\s*:\\s*\\{[^}]*?\"" + ShowExportOptionsKey + "\"\\s*:\\s*(true|false)",
            RegexOptions.Singleline);

        // 兜底：直接全文匹配 key
        private static readonly Regex FallbackKeyRegex = new Regex(
            "\"" + ShowExportOptionsKey + "\"\\s*:\\s*(true|false)",
            RegexOptions.Singleline);

        private static bool cachedValue = false;
        private static string cachedPath = null;
        private static DateTime cachedWriteTime = DateTime.MinValue;

        /// <summary>
        /// AHP 导出选项是否需要在转换工具面板中展示。
        /// 读取失败（文件不存在 / 解析不到配置项）时一律返回 false，即默认不展示。
        /// </summary>
        public static bool IsEnabled()
        {
            string path = ResolveConfigPath();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return false;
            }

            try
            {
                DateTime writeTime = File.GetLastWriteTimeUtc(path);
                if (cachedPath == path && cachedWriteTime == writeTime)
                {
                    return cachedValue;
                }

                bool value = ReadFlag(path);
                cachedPath = path;
                cachedWriteTime = writeTime;
                cachedValue = value;
                return value;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AHP] 读取 AHP 功能开关失败，默认不展示 AHP 导出选项：" + e.Message);
                return false;
            }
        }

        /// <summary>
        /// 手动清掉缓存（修改 config.json 后如需立即生效可调用；正常情况下会按文件修改时间自动失效）
        /// </summary>
        public static void ResetCache()
        {
            cachedPath = null;
            cachedWriteTime = DateTime.MinValue;
            cachedValue = false;
        }

        private static bool ReadFlag(string path)
        {
            string content = File.ReadAllText(path);

            Match match = AhpSectionRegex.Match(content);
            if (!match.Success)
            {
                match = FallbackKeyRegex.Match(content);
            }

            return match.Success && match.Groups[1].Value == "true";
        }

        /// <summary>
        /// 解析模板 config.json 的绝对路径：优先走 SDK 根目录，其次兼容 Assets / Packages 两种引入方式。
        /// </summary>
        private static string ResolveConfigPath()
        {
            try
            {
                string sdkRoot = UnityUtil.GetWxSDKRootPath();
                if (!string.IsNullOrEmpty(sdkRoot))
                {
                    string path = Path.Combine(sdkRoot, ConfigRelativePath.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(path))
                    {
                        return path;
                    }
                }
            }
            catch (Exception)
            {
                // GetWxSDKRootPath 依赖运行时环境，取不到时走下面的兜底路径
            }

            string[] fallbackRoots = new string[]
            {
                Path.Combine(Application.dataPath, "WX-WASM-SDK-V3"),
                Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Packages", "com.qq.weixin.minigame"),
            };

            foreach (string root in fallbackRoots)
            {
                string path = Path.Combine(root, ConfigRelativePath.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(path))
                {
                    return path;
                }
            }

            return null;
        }
    }
}
