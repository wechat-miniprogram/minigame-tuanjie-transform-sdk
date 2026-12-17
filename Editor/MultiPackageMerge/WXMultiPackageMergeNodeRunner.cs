using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace WeChatWASM
{
    /// <summary>
    /// 多包融合 Node CLI 执行器。
    /// 编译产物位于 Editor/MultiPackageMerge/merge-cli.cjs，由 NodeMergeTools 工程生成。
    /// </summary>
    internal static class WXMultiPackageMergeNodeRunner
    {
        private const string FrameworkWxGameKit = "wxgamekit";
        private const string FrameworkUnity = "unity";
        private const int TimeoutMinutes = 30;

        private static readonly Regex SuffixRegex = new Regex("^[a-zA-Z0-9-]+$", RegexOptions.Compiled);

        private static readonly object StderrLock = new object();
        private static readonly StringBuilder StderrTail = new StringBuilder();
        private static readonly ConcurrentQueue<Action> MainThreadActions = new ConcurrentQueue<Action>();

        private static Process process;
        private static string tempConfigPath;
        private static Action<string> onLogCallback;
        private static Action<MergeResult> onDoneCallback;
        private static DateTime startTimeUtc;
        private static int running;
        private static int finished;
        private static volatile bool cancelRequested;
        private static volatile bool timedOut;
        private static string cachedNodePath;

        public class MergeResult
        {
            public bool Success;
            public bool Canceled;
            public string Message;
        }

        [Serializable]
        public class CliConfig
        {
            public string defaultPackagePath;
            public string outputPath;
            public PackageCondition[] packageConditions;
            public string[] commonDirectories;
            public string[] commonFiles;
            public string devPluginId;
            public string framework;
        }

        public static bool IsRunning
        {
            get { return Interlocked.CompareExchange(ref running, 0, 0) == 1; }
        }

        private static string NormalizeFramework(string framework)
        {
            return string.Equals(framework, FrameworkUnity, StringComparison.OrdinalIgnoreCase)
                ? FrameworkUnity
                : FrameworkWxGameKit;
        }

        /// <summary>
        /// 校验融合配置。与旧 C# 引擎不同：wxgamekit 下 condition 允许为空（运行时回退到默认条件）。
        /// </summary>
        public static bool Validate(MultiPackageMergeConfig config, out string error)
        {
            error = null;
            if (config == null)
            {
                error = "配置对象为空";
                return false;
            }

            string framework = NormalizeFramework(config.framework);

            if (string.IsNullOrEmpty(config.defaultPackagePath) || !Directory.Exists(config.defaultPackagePath))
            {
                error = "请选择有效的默认包路径（else 分支）";
                return false;
            }
            if (!ValidatePackageDir("默认包", config.defaultPackagePath, out error))
            {
                return false;
            }

            var conditions = config.GetPackageConditions();
            if (conditions == null || conditions.Length == 0)
            {
                error = "至少需要配置一个条件";
                return false;
            }

            var suffixes = new HashSet<string>();
            for (int i = 0; i < conditions.Length; i++)
            {
                var condition = conditions[i];
                if (string.IsNullOrEmpty(condition.packageSuffix))
                {
                    error = $"条件 {i + 1} 的包后缀不能为空";
                    return false;
                }
                if (!SuffixRegex.IsMatch(condition.packageSuffix))
                {
                    error = $"条件 {i + 1} 的包后缀只能包含字母、数字和连字符";
                    return false;
                }
                if (suffixes.Contains(condition.packageSuffix))
                {
                    error = $"包后缀 '{condition.packageSuffix}' 重复";
                    return false;
                }
                suffixes.Add(condition.packageSuffix);

                if (string.IsNullOrEmpty(condition.packagePath) || !Directory.Exists(condition.packagePath))
                {
                    error = $"条件 {i + 1} 的条件包路径为空或不存在：{condition.packagePath}";
                    return false;
                }
                if (!ValidatePackageDir($"条件 {i + 1}", condition.packagePath, out error))
                {
                    return false;
                }

                if (framework == FrameworkUnity && string.IsNullOrEmpty(condition.condition))
                {
                    error = $"条件 {i + 1} 的表达式不能为空（unity 框架要求）";
                    return false;
                }
            }

            if (string.IsNullOrEmpty(config.outputPath))
            {
                error = "请选择输出目录";
                return false;
            }

            try
            {
                string outputFull = Path.GetFullPath(config.outputPath);
                if (string.Equals(outputFull, Path.GetPathRoot(outputFull), StringComparison.OrdinalIgnoreCase))
                {
                    error = "输出目录不能是文件系统根目录";
                    return false;
                }

                var forbiddenExact = new List<string>
                {
                    Path.GetTempPath(),
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                };
                if (Application.platform != RuntimePlatform.WindowsEditor)
                {
                    forbiddenExact.Add("/tmp");
                    forbiddenExact.Add("/private/tmp");
                    forbiddenExact.Add("/var/tmp");
                }
                foreach (var forbidden in forbiddenExact)
                {
                    if (!string.IsNullOrEmpty(forbidden) &&
                        string.Equals(NormalizePath(outputFull), NormalizePath(forbidden), PathComparison))
                    {
                        error = $"输出目录不能是临时目录或用户主目录：{outputFull}";
                        return false;
                    }
                }

                var inputs = new List<string> { config.defaultPackagePath };
                inputs.AddRange(conditions.Select(c => c.packagePath));
                foreach (var input in inputs)
                {
                    if (IsSameOrInside(outputFull, input))
                    {
                        error = $"输出目录不能等于或位于输入包内：\noutput={outputFull}\ninput={input}";
                        return false;
                    }
                    if (IsSameOrInside(input, outputFull))
                    {
                        error = $"输出目录不能是输入包的父目录：\noutput={outputFull}\ninput={input}";
                        return false;
                    }
                }

                string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
                string sdkRoot = UnityUtil.GetWxSDKRootPath();
                foreach (var protectedPath in new[] { projectRoot, Application.dataPath, sdkRoot })
                {
                    if (string.IsNullOrEmpty(protectedPath))
                    {
                        continue;
                    }
                    if (IsSameOrInside(outputFull, protectedPath) || IsSameOrInside(protectedPath, outputFull))
                    {
                        error = $"输出目录不能与 Unity 工程/SDK 目录重叠，请选择工程外的目录：\noutput={outputFull}\npath={protectedPath}";
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                error = $"输出目录无效：{ex.Message}";
                return false;
            }

            return true;
        }

        /// <summary>
        /// 校验包目录确实是小游戏包根目录（含 game.js）。
        /// 用户容易选中构建根目录（其下才是 minigame/），这里给出明确提示。
        /// </summary>
        private static bool ValidatePackageDir(string label, string dir, out string error)
        {
            error = null;
            if (File.Exists(Path.Combine(dir, "game.js")))
            {
                return true;
            }
            string nested = Path.Combine(dir, "minigame");
            if (File.Exists(Path.Combine(nested, "game.js")))
            {
                error = $"{label}路径应指向 minigame/ 子目录：\n{nested}";
                return false;
            }
            error = $"{label}路径缺少 game.js，请选择小游戏包根目录：\n{dir}";
            return false;
        }

        /// <summary>
        /// 执行多包融合。
        /// onLog/onDone 都会在 Unity 主线程回调。
        /// </summary>
        public static void Run(
            MultiPackageMergeConfig config,
            Action<string> onLog = null,
            Action<MergeResult> onDone = null)
        {
            if (IsRunning)
            {
                onDone?.Invoke(new MergeResult { Success = false, Message = "已有融合任务正在执行" });
                return;
            }

            string error;
            if (!Validate(config, out error))
            {
                onDone?.Invoke(new MergeResult { Success = false, Message = error });
                return;
            }

            string cliPath = Path.Combine(UnityUtil.GetWxSDKRootPath(), "Editor", "MultiPackageMerge", "merge-cli.cjs");
            if (!File.Exists(cliPath))
            {
                onDone?.Invoke(new MergeResult
                {
                    Success = false,
                    Message = "未找到多包融合 CLI：\n" + cliPath + "\n请重新导入 SDK 或重新执行 ev build。"
                });
                return;
            }

            string nodePath;
            if (!TryResolveNode(out nodePath, out error))
            {
                onDone?.Invoke(new MergeResult { Success = false, Message = error });
                return;
            }

            try
            {
                tempConfigPath = WriteTempConfig(config);
                var startInfo = new ProcessStartInfo(nodePath)
                {
                    Arguments = Quote(cliPath) + " --config " + Quote(tempConfigPath),
                    WorkingDirectory = Path.GetDirectoryName(cliPath),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = new UTF8Encoding(false),
                    StandardErrorEncoding = new UTF8Encoding(false),
                };

                process = new Process { StartInfo = startInfo };
                process.OutputDataReceived += OnOutputData;
                process.ErrorDataReceived += OnErrorData;

                onLogCallback = onLog;
                onDoneCallback = onDone;
                startTimeUtc = DateTime.UtcNow;
                cancelRequested = false;
                timedOut = false;
                finished = 0;
                Interlocked.Exchange(ref running, 1);

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                EditorApplication.update += Pump;
                EditorApplication.quitting += OnEditorQuitting;
                AssemblyReloadEvents.beforeAssemblyReload += OnEditorQuitting;

                var waiter = new Thread(() =>
                {
                    int exitCode = -1;
                    try
                    {
                        process.WaitForExit();
                        exitCode = process.ExitCode;
                    }
                    catch (Exception ex)
                    {
                        Enqueue(() => Debug.LogError("[多包融合] 等待 Node 进程失败：" + ex.Message));
                    }
                    Enqueue(() => Finish(exitCode));
                })
                {
                    IsBackground = true,
                    Name = "WXMultiPackageMergeRunner"
                };
                waiter.Start();

                Debug.Log($"[多包融合] 启动：{nodePath}\n{startInfo.Arguments}");
            }
            catch (Exception ex)
            {
                Cleanup();
                onDone?.Invoke(new MergeResult { Success = false, Message = "启动 Node 融合进程失败：" + ex.Message });
            }
        }

        public static void Cancel()
        {
            if (!IsRunning)
            {
                return;
            }
            cancelRequested = true;
            TryKill();
        }

        private static void OnOutputData(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null)
            {
                return;
            }
            string line = e.Data;
            Enqueue(() =>
            {
                Debug.Log("[Merge] " + line);
                onLogCallback?.Invoke(line);
            });
        }

        private static void OnErrorData(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null)
            {
                return;
            }
            string line = e.Data;
            lock (StderrLock)
            {
                StderrTail.AppendLine(line);
                if (StderrTail.Length > 8192)
                {
                    StderrTail.Remove(0, StderrTail.Length - 8192);
                }
            }
            Enqueue(() => Debug.LogWarning("[Merge] " + line));
        }

        private static void Pump()
        {
            while (MainThreadActions.TryDequeue(out var action))
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    Debug.LogError("[多包融合] 主线程回调异常：" + ex);
                }
            }

            if (IsRunning && (DateTime.UtcNow - startTimeUtc).TotalMinutes > TimeoutMinutes)
            {
                timedOut = true;
                Debug.LogError($"[多包融合] 超过 {TimeoutMinutes} 分钟，终止 Node 进程");
                TryKill();
            }
        }

        private static void Finish(int exitCode)
        {
            if (Interlocked.Exchange(ref finished, 1) == 1)
            {
                return;
            }

            bool canceled = cancelRequested;
            bool timeout = timedOut;
            bool success = exitCode == 0 && !canceled && !timeout;

            string stderr;
            lock (StderrLock)
            {
                stderr = StderrTail.ToString().Trim();
            }

            string message;
            if (canceled)
            {
                message = "融合已取消";
            }
            else if (timeout)
            {
                message = $"融合超时（{TimeoutMinutes} 分钟）";
            }
            else if (success)
            {
                message = "多包融合完成";
            }
            else
            {
                message = string.IsNullOrEmpty(stderr)
                    ? $"Node 进程退出码：{exitCode}"
                    : stderr;
            }

            Cleanup();
            Debug.Log(success
                ? "[多包融合] 完成"
                : $"[多包融合] 失败：{message}");

            var callback = onDoneCallback;
            onDoneCallback = null;
            callback?.Invoke(new MergeResult
            {
                Success = success,
                Canceled = canceled,
                Message = message
            });
        }

        private static void Cleanup()
        {
            Interlocked.Exchange(ref running, 0);
            EditorApplication.update -= Pump;
            EditorApplication.quitting -= OnEditorQuitting;
            AssemblyReloadEvents.beforeAssemblyReload -= OnEditorQuitting;

            try
            {
                if (process != null)
                {
                    process.OutputDataReceived -= OnOutputData;
                    process.ErrorDataReceived -= OnErrorData;
                    process.Dispose();
                }
            }
            catch
            {
                // ignored
            }
            process = null;

            if (!string.IsNullOrEmpty(tempConfigPath))
            {
                try
                {
                    File.Delete(tempConfigPath);
                }
                catch
                {
                    // ignored
                }
                tempConfigPath = null;
            }

            onLogCallback = null;
            lock (StderrLock)
            {
                StderrTail.Length = 0;
            }
            while (MainThreadActions.TryDequeue(out _))
            {
            }
        }

        private static void OnEditorQuitting()
        {
            cancelRequested = true;
            TryKill();
            if (!string.IsNullOrEmpty(tempConfigPath))
            {
                try
                {
                    File.Delete(tempConfigPath);
                }
                catch
                {
                    // ignored
                }
            }
        }

        private static void TryKill()
        {
            try
            {
                if (process != null && !process.HasExited)
                {
                    process.Kill();
                }
            }
            catch
            {
                // ignored
            }
        }

        private static void Enqueue(Action action)
        {
            MainThreadActions.Enqueue(action);
        }

        private static string WriteTempConfig(MultiPackageMergeConfig config)
        {
            string framework = NormalizeFramework(config.framework);
            var dto = new CliConfig
            {
                defaultPackagePath = config.defaultPackagePath,
                outputPath = config.outputPath,
                packageConditions = config.GetPackageConditions(),
                commonDirectories = config.GetCommonDirectories(),
                commonFiles = config.GetCommonFiles(),
                devPluginId = config.devPluginId ?? string.Empty,
                framework = framework,
            };

            string dir = Path.Combine(Path.GetTempPath(), "WXMultiPackageMerge");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, JsonUtility.ToJson(dto, true), new UTF8Encoding(false));
            return path;
        }

        private static bool TryResolveNode(out string nodePath, out string error)
        {
            nodePath = cachedNodePath;
            error = null;
            if (!string.IsNullOrEmpty(nodePath) && File.Exists(nodePath))
            {
                return true;
            }

            string customNodePath = null;
            try
            {
                if (WXConvertCore.config != null && WXConvertCore.config.CompileOptions != null)
                {
                    customNodePath = WXConvertCore.config.CompileOptions.CustomNodePath;
                }
            }
            catch
            {
                // ignored
            }

            var tried = new List<string>();
            foreach (var candidate in GetNodeCandidates(customNodePath))
            {
                if (string.IsNullOrEmpty(candidate))
                {
                    continue;
                }

                bool isPathLookup = !Path.IsPathRooted(candidate) && candidate.IndexOf(Path.DirectorySeparatorChar) < 0;
                if (!isPathLookup && !File.Exists(candidate))
                {
                    continue;
                }

                if (TryGetNodeVersion(candidate, out Version version))
                {
                    cachedNodePath = candidate;
                    nodePath = candidate;
                    Debug.Log($"[多包融合] 使用 Node：{candidate} (v{version})");
                    return true;
                }
                tried.Add(candidate);
            }

            error =
                "未找到可用的 Node.js（需要 >= 14.14）。\n" +
                "已尝试：\n  " + string.Join("\n  ", tried.Distinct().ToArray()) + "\n\n" +
                "可在「微信小游戏 / 导出配置 / 调试编译选项」中设置自定义 Node 路径，" +
                "或安装 Node.js 14.14+ 并加入 PATH。";
            nodePath = null;
            return false;
        }

        private static IEnumerable<string> GetNodeCandidates(string customNodePath)
        {
            bool isWindows = Application.platform == RuntimePlatform.WindowsEditor;
            string exe = isWindows ? "node.exe" : "node";

            if (!string.IsNullOrEmpty(customNodePath))
            {
                if (File.Exists(customNodePath))
                {
                    yield return customNodePath;
                }
                else
                {
                    yield return Path.Combine(customNodePath, exe);
                }
            }

            string contents = EditorApplication.applicationContentsPath;
            string editorRoot;
            try
            {
                if (Application.platform == RuntimePlatform.OSXEditor)
                {
                    editorRoot = Directory.GetParent(Directory.GetParent(contents).FullName).FullName;
                }
                else
                {
                    editorRoot = Directory.GetParent(contents).FullName;
                }
            }
            catch
            {
                editorRoot = contents;
            }

            yield return Path.Combine(editorRoot, "PlaybackEngines", "WeixinMiniGameSupport", "BuildTools", "Emscripten", "node", exe);
            yield return Path.Combine(editorRoot, "PlaybackEngines", "WebGLSupport", "BuildTools", "Emscripten", "node", exe);
            yield return Path.Combine(contents, "PlaybackEngines", "WeixinMiniGameSupport", "BuildTools", "Emscripten", "node", exe);
            yield return Path.Combine(contents, "PlaybackEngines", "WebGLSupport", "BuildTools", "Emscripten", "node", exe);
            yield return Path.Combine(contents, "Tools", "nodejs", "bin", exe);
            yield return Path.Combine(contents, "Tools", "nodejs", exe);
            yield return exe;

            if (Application.platform == RuntimePlatform.OSXEditor)
            {
                yield return "/usr/local/bin/node";
                yield return "/opt/homebrew/bin/node";
            }
            else if (isWindows)
            {
                yield return "C:\\Program Files\\nodejs\\node.exe";
            }
        }

        private static bool TryGetNodeVersion(string nodePath, out Version version)
        {
            version = null;
            try
            {
                var startInfo = new ProcessStartInfo(nodePath, "--version")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                using (var p = Process.Start(startInfo))
                {
                    if (p == null)
                    {
                        return false;
                    }
                    if (!p.WaitForExit(3000))
                    {
                        try
                        {
                            p.Kill();
                        }
                        catch
                        {
                            // ignored
                        }
                        return false;
                    }

                    string output = p.StandardOutput.ReadToEnd().Trim();
                    var match = Regex.Match(output, @"^v?(\d+)\.(\d+)\.(\d+)");
                    if (!match.Success)
                    {
                        return false;
                    }

                    version = new Version(
                        int.Parse(match.Groups[1].Value),
                        int.Parse(match.Groups[2].Value),
                        int.Parse(match.Groups[3].Value));
                    return version >= new Version(14, 14, 0);
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool IsSameOrInside(string child, string parent)
        {
            string c = NormalizePath(child);
            string p = NormalizePath(parent);
            if (string.Equals(c, p, PathComparison))
            {
                return true;
            }
            return c.StartsWith(p + Path.DirectorySeparatorChar, PathComparison);
        }

        private static string NormalizePath(string path)
        {
            string full = Path.GetFullPath(path);
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static StringComparison PathComparison
        {
            get
            {
                return Application.platform == RuntimePlatform.WindowsEditor
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal;
            }
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
