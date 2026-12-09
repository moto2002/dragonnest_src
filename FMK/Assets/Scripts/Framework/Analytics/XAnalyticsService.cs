using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NewFramework.Core;

namespace NewFramework.Analytics
{
    /// <summary>埋点出口类型。</summary>
    public enum XAnalyticsSink
    {
        /// <summary>输出到 Unity Console / XDebug。</summary>
        Console = 0,

        /// <summary>按天追加到 persistentDataPath/analytics/analytics_yyyyMMdd.jsonl。</summary>
        File = 1,

        /// <summary>投递到远端上报函数；不可用时自动降级 Console。</summary>
        Remote = 2,
    }

    /// <summary>关键事件名（对齐 P9-5.3 验收：登录 / 进入副本 / 结算 / 退出）。</summary>
    public static class XAnalyticsEvent
    {
        public const string Login = "login";
        public const string EnterDungeon = "enter_dungeon";
        public const string Settle = "settle";
        public const string Exit = "exit";
    }

    /// <summary>
    /// 统一埋点出口（P9-5.3）：所有关键事件走一个入口，输出结构化记录
    /// `{"event","uid","ts","extra"}`，可在 Console / 文件 / 远端三种出口间切换。
    ///
    /// 降级约定：文件写失败、远端不可用（未注入 / 抛异常 / 返回 false）时
    /// 只打 warning 并回落到 Console，绝不让埋点异常影响业务。
    /// </summary>
    public sealed class XAnalyticsService
    {
        public static XAnalyticsService Instance { get; } = new XAnalyticsService();

        /// <summary>时间戳 provider（测试可注入固定时间）。</summary>
        public static Func<DateTime> NowProvider { get; set; } = () => DateTime.Now;

        /// <summary>当前出口，默认 Console。</summary>
        public XAnalyticsSink Sink { get; set; } = XAnalyticsSink.Console;

        /// <summary>当前用户 id（登录成功后写入）。</summary>
        public string Uid { get; set; } = string.Empty;

        /// <summary>文件出口目录；空则使用 persistentDataPath/analytics。</summary>
        public string FileDirectory { get; set; } = string.Empty;

        /// <summary>远端接口地址（仅用于记录，实际发送由 RemoteSender 注入）。</summary>
        public string RemoteEndpoint { get; set; } = string.Empty;

        /// <summary>远端发送函数：返回 true 表示送达。未注入视为不可用。</summary>
        public Func<string, bool> RemoteSender { get; set; }

        /// <summary>记录观察者（测试断言用；可选）。</summary>
        public Action<string> RecordObserver { get; set; }

        /// <summary>最近一条结构化记录。</summary>
        public string LastRecord { get; private set; } = string.Empty;

        /// <summary>已产生的记录条数。</summary>
        public int EmittedCount { get; private set; }

        private bool _remoteDegraded;

        private XAnalyticsService()
        {
        }

        /// <summary>
        /// 上报一条事件。extra 为成对的 key/value：Log("settle", "kills", "3", "reward", "200")。
        /// 奇数个参数时最后一个按空值处理。
        /// </summary>
        public void Log(string eventName, params string[] keyValues)
        {
            string record = BuildRecord(eventName, keyValues);

            LastRecord = record;
            EmittedCount++;

            var observer = RecordObserver;
            if (observer != null) observer(record);

            switch (Sink)
            {
                case XAnalyticsSink.File:
                    WriteFile(record);
                    break;

                case XAnalyticsSink.Remote:
                    WriteRemote(record);
                    break;

                default:
                    WriteConsole(record);
                    break;
            }
        }

        // ============================================================
        //  记录构造
        // ============================================================

        private string BuildRecord(string eventName, string[] keyValues)
        {
            var sb = new StringBuilder(160);
            sb.Append("{\"event\":\"").Append(Escape(eventName)).Append('"');
            sb.Append(",\"uid\":\"").Append(Escape(Uid)).Append('"');
            sb.Append(",\"ts\":\"").Append(NowProvider().ToString("yyyy-MM-dd HH:mm:ss.fff")).Append('"');
            sb.Append(",\"extra\":{");

            if (keyValues != null)
            {
                bool first = true;
                for (int i = 0; i < keyValues.Length; i += 2)
                {
                    if (!first) sb.Append(',');
                    first = false;

                    string key = keyValues[i] ?? string.Empty;
                    string value = i + 1 < keyValues.Length ? keyValues[i + 1] : string.Empty;
                    sb.Append('"').Append(Escape(key)).Append("\":\"").Append(Escape(value)).Append('"');
                }
            }

            sb.Append("}}");
            return sb.ToString();
        }

        // ============================================================
        //  出口
        // ============================================================

        private void WriteConsole(string record)
        {
            XDebug.singleton.AddLog("[Analytics] ", record);
        }

        private void WriteFile(string record)
        {
            try
            {
                string dir = string.IsNullOrEmpty(FileDirectory)
                    ? Path.Combine(XFileLogger.GetPersistentDataPath(), "analytics")
                    : FileDirectory;

                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "analytics_" + NowProvider().ToString("yyyyMMdd") + ".jsonl");
                File.AppendAllText(path, record + "\n", Encoding.UTF8);
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[Analytics] 文件出口失败，降级 Console: ", ex.Message);
                WriteConsole(record);
            }
        }

        private void WriteRemote(string record)
        {
            if (TrySendRemote(record)) return;

            if (!_remoteDegraded)
            {
                _remoteDegraded = true;
                XDebug.singleton.AddWarningLog("[Analytics] 远端出口不可用，降级 Console");
            }
            WriteConsole(record);
        }

        private bool TrySendRemote(string record)
        {
            var sender = RemoteSender;
            if (sender == null) return false;

            try
            {
                return sender(record);
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[Analytics] 远端上报异常，降级 Console: ", ex.Message);
                return false;
            }
        }

        // ============================================================
        //  辅助
        // ============================================================

        private static string Escape(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            var sb = new StringBuilder(raw.Length + 8);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }
}
