using System.Collections.Concurrent;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>
    /// C# 日志转发到 JS vConsole（仅 AHP 模式）。
    /// WebGL 模式 Unity 自动转 console.log。有性能开销，正式版本请通过 <see cref="Enabled"/> 关闭。
    /// </summary>
    public static class BizLogForwarder
    {
        private const bool DEFAULT_ENABLED = true;

        /// <summary>运行时开关：关闭后丢弃队列，重新开启后恢复转发。</summary>
        public static bool Enabled { get; set; } = DEFAULT_ENABLED;

        private const string BIZ_FN_LOG = "biz_log";
        private const int MAX_PER_FRAME = 32;
        private const int MAX_CONSECUTIVE_FAILURES = 3;

#if UNITY_ANDROID && !UNITY_EDITOR
        private static readonly ConcurrentQueue<LogEntry> s_queue = new ConcurrentQueue<LogEntry>();
        private static GameObject s_pumpGo;
        private static int s_droppedSinceLastFlush;

        private struct LogEntry
        {
            public LogType Type;
            public string Message;
            public string StackTrace;
        }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (s_pumpGo != null)
            {
                return;
            }

            Application.logMessageReceivedThreaded += OnLogReceived;

            s_pumpGo = new GameObject("__BizLogPump");
            UnityEngine.Object.DontDestroyOnLoad(s_pumpGo);
            s_pumpGo.hideFlags = HideFlags.HideAndDontSave;
            s_pumpGo.AddComponent<Pump>();

            Debug.Log("[BizLogForwarder] installed (AHP -> vConsole)");
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static void OnLogReceived(string condition, string stackTrace, LogType type)
        {
            if (!Enabled)
            {
                return;
            }
            if (string.IsNullOrEmpty(condition))
            {
                return;
            }
            if (!WXSDKManagerHandler.IsAHPSDKReady)
            {
                return;
            }

            // 只有错误/异常/断言才带栈，避免普通日志放大传输量
            bool needStack = type == LogType.Error || type == LogType.Exception || type == LogType.Assert;
            s_queue.Enqueue(new LogEntry
            {
                Type = type,
                Message = condition,
                StackTrace = needStack ? (stackTrace ?? "") : "",
            });
        }

        private class Pump : MonoBehaviour
        {
            private int _consecutiveFailures;
            private bool _circuitOpen;

            public void Update()
            {
                // 熔断：连续失败达阈值后彻底关闭，避免持续报错刷日志
                if (_circuitOpen)
                {
                    while (s_queue.TryDequeue(out _)) { /* drop */ }
                    return;
                }

                if (!Enabled)
                {
                    while (s_queue.TryDequeue(out _)) { /* drop */ }
                    s_droppedSinceLastFlush = 0;
                    return;
                }

                if (!WXSDKManagerHandler.IsAHPSDKReady)
                {
                    while (s_queue.TryDequeue(out _)) { /* drop */ }
                    return;
                }

                int flushed = 0;
                while (flushed < MAX_PER_FRAME && s_queue.TryDequeue(out var entry))
                {
                    int level = MapLevel(entry.Type);
                    bool ok = TrySend(level, entry.Message, entry.StackTrace);
                    if (!ok && _circuitOpen)
                    {
                        return;
                    }
                    flushed++;
                }

                // 超预算未消费完的日志用一条汇总代替
                if (s_queue.Count > 0)
                {
                    s_droppedSinceLastFlush += s_queue.Count;
                }
                else if (s_droppedSinceLastFlush > 0 && flushed < MAX_PER_FRAME)
                {
                    TrySend(
                        /*level=*/1,
                        $"[+{s_droppedSinceLastFlush} log(s) coalesced by BizLogForwarder]",
                        "");
                    s_droppedSinceLastFlush = 0;
                }
            }

            private bool TrySend(int level, string message, string stackTrace)
            {
                try
                {
                    BizBridge.SendOneWay(BIZ_FN_LOG, level, "Unity", message, stackTrace);
                    _consecutiveFailures = 0;
                    return true;
                }
                catch (System.Exception ex)
                {
                    _consecutiveFailures++;
                    System.Console.WriteLine(
                        $"[BizLogForwarder] SendOneWay failed ({_consecutiveFailures}/{MAX_CONSECUTIVE_FAILURES}): {ex.GetType().Name}: {ex.Message}");
                    if (_consecutiveFailures >= MAX_CONSECUTIVE_FAILURES)
                    {
                        _circuitOpen = true;
                        System.Console.WriteLine(
                            "[BizLogForwarder] circuit opened: forwarding disabled until app restart (logcat still works)");
                    }
                    return false;
                }
            }

            /// <summary>对齐 vConsole / wx.getLogManager 语义：0=log, 1=warn, 2=error。</summary>
            private static int MapLevel(LogType type)
            {
                switch (type)
                {
                    case LogType.Warning: return 1;
                    case LogType.Error:
                    case LogType.Exception:
                    case LogType.Assert: return 2;
                    case LogType.Log:
                    default: return 0;
                }
            }
        }
#endif
    }
}
