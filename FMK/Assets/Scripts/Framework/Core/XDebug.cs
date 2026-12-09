using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using UnityEngine;
using NewFramework.Platform;

namespace NewFramework.Core
{
    /// <summary>
    /// 框架日志系统。对应原版 XUtliPoolLib.XDebug（163 行），现代化重写。
    ///
    /// 原版 vs 当前：
    ///   - 原版 6 参可选 + XDebugChannel + XDebugColor + 线程头 + IsPublish 分流 + XFileLog 落盘 + 12 种方法
    ///   - 我们 params string[] 主签名 + 原版 6 参 [Obsolete] 重载 + 全部原版方法对齐
    ///
    /// 核心设计：
    ///   1. _OutputChannels bitmask 默认 = XDebug_All（原版是 5 即 Default|Skill）
    ///   2. IsPublish() = true 时屏蔽所有 AddLog（AddErrorLog 除外，始终落盘）
    ///   3. color=Green 包裹 &lt;color=green&gt; 让 Unity Console 彩色显示
    ///   4. color=Yellow 走 LogWarning；color=Red 走 LogError + AddCustomLog 落 XFileLogger
    ///   5. 主线程追加 "(Frame: N sec: F)"；子线程追加 "(from thread X with id Y)"
    ///   6. 原版依赖 XSingleton<XUpdater>.singleton.ManagedThreadId 判主线程 → 我们用 Thread.CurrentThread.ManagedThreadId
    /// </summary>
    public sealed class XDebug : Singleton<XDebug>
    {
        /// <summary>bitmask，控制哪些通道输出。默认全开；原版默认 5（Default|Skill）。</summary>
        public int OutputChannels { get; set; } = (int)XDebugChannel.XDebug_All;

        /// <summary>是否输出日志（全局开关）。默认 true。</summary>
        public bool ShowLog { get; set; } = true;

        /// <summary>是否追加主线程 Frame/Seconds 或子线程 Thread 头。默认 true。</summary>
        public bool ShowTimestamp { get; set; } = true;

        private readonly StringBuilder _buffer = new StringBuilder();

        // —— Unity 运行时注入 ——
        // 原版用 XSingleton<XUpdater>.singleton.ManagedThreadId 判主线程；
        // 我们直接用 Thread.CurrentThread.ManagedThreadId（Unity 主线程 MTI 固定）。

        // ============================================================
        //  公共入口（原版 AddLog 重载）
        // ============================================================

        /// <summary>
        /// 原版 AddLog 的 params 现代化版本。channel 默认 Default，color 默认 None。
        /// IsPublish 时不输出（Publish 构建只保留 AddErrorLog）。
        /// </summary>
        public void AddLog(params string[] messages)
            => AddLog(XDebugChannel.XDebug_Default, XDebugColor.XDebug_None, messages);

        public void AddLog(XDebugColor color, params string[] messages)
            => AddLog(XDebugChannel.XDebug_Default, color, messages);

        public void AddLog(XDebugChannel channel, params string[] messages)
            => AddLog(channel, XDebugColor.XDebug_None, messages);

        public void AddLog(XDebugChannel channel, XDebugColor color, params string[] messages)
        {
            if (!ShouldLog(channel)) return;

            BuildMessage(messages, color, out var text);
            Output(text, color);
        }

        // —— 原版 6 参可选重载（[Obsolete]，业务代码迁移用）——

        [Obsolete("Use AddLog(params string[]) instead. Kept for original-project API compatibility.")]
        public void AddLog(string log1, string log2 = null, string log3 = null,
            string log4 = null, string log5 = null, string log6 = null,
            XDebugColor color = XDebugColor.XDebug_None)
        {
            AddLog(XDebugChannel.XDebug_Default, color, log1, log2, log3, log4, log5, log6);
        }

        [Obsolete("Use AddLog(channel, params string[]) instead.")]
        public void AddLog(XDebugChannel channel, string log1, string log2 = null, string log3 = null,
            string log4 = null, string log5 = null, string log6 = null,
            XDebugColor color = XDebugColor.XDebug_None)
        {
            AddLog(channel, color, log1, log2, log3, log4, log5, log6);
        }

        // ============================================================
        //  AddGreenLog / AddWarningLog / AddErrorLog
        // ============================================================

        public void AddGreenLog(params string[] messages)
        {
            if (!ShouldLog(XDebugChannel.XDebug_Default)) return;
            BuildMessage(messages, XDebugColor.XDebug_Green, out var text);
            Output(text, XDebugColor.XDebug_Green);
        }

        public void AddWarningLog(params string[] messages)
        {
            if (!ShouldLog(XDebugChannel.XDebug_Default)) return;
            BuildMessage(messages, XDebugColor.XDebug_Yellow, out var text);
            Output(text, XDebugColor.XDebug_Yellow);
        }

        public void AddWarningLog2(string format, params object[] args)
        {
            if (!ShowLog) return;
            UnityEngine.Debug.LogWarning(string.Format(format, args));
        }

        /// <summary>
        /// Error 日志 **始终输出**（不受 IsPublish 屏蔽）。
        /// 同时落 XFileLogger（原版 AddCustomLog 逻辑）。
        /// </summary>
        public void AddErrorLog(params string[] messages)
        {
            BuildMessage(messages, XDebugColor.XDebug_Red, out var text);

            // 错误日志：即使 Publish 也写 XFileLogger，便于崩溃后看日志
            XFileLogger.AddCustomLog("AddErrorLog: " + text);

            Output(text, XDebugColor.XDebug_Red);
        }

        public void AddErrorLog2(string format, params object[] args)
        {
            if (!ShowLog) return;
            string text = string.Format(format, args);
            XFileLogger.AddCustomLog("AddErrorLog2: " + text);
            UnityEngine.Debug.LogError(text);
        }

        // —— 原版 6 参 [Obsolete] 版本 ——

        [Obsolete("Use AddGreenLog(params string[]) instead.")]
        public void AddGreenLog(string log1, string log2 = null, string log3 = null,
            string log4 = null, string log5 = null, string log6 = null)
            => AddGreenLog(new[] { log1, log2, log3, log4, log5, log6 });

        [Obsolete("Use AddWarningLog(params string[]) instead.")]
        public void AddWarningLog(string log1, string log2 = null, string log3 = null,
            string log4 = null, string log5 = null, string log6 = null)
            => AddWarningLog(new[] { log1, log2, log3, log4, log5, log6 });

        [Obsolete("Use AddErrorLog(params string[]) instead.")]
        public void AddErrorLog(string log1, string log2 = null, string log3 = null,
            string log4 = null, string log5 = null, string log6 = null)
            => AddErrorLog(new[] { log1, log2, log3, log4, log5, log6 });

        // ============================================================
        //  Profile 接口（原版全空，保留签名供原版代码调用）
        // ============================================================

        public void BeginProfile(string title) { }
        public void RegisterGroupProfile(string title) { }
        public void BeginGroupProfile(string title) { }
        public void EndProfile() { }
        public void EndGroupProfile(string title) { }
        public void InitProfiler() { }
        public void PrintProfiler() { }

        // ============================================================
        //  内部
        // ============================================================

        private bool ShouldLog(XDebugChannel channel)
        {
            if (!ShowLog) return false;

            // IsPublish 时屏蔽普通日志，只留 AddErrorLog（在 AddErrorLog 里绕过此判断）
            if (IsPublish()) return false;

            // channel bitmask 过滤
            int ch = (int)channel;
            if (ch == 0 && channel != XDebugChannel.XDebug_Invalid)
            {
                // flag enum 的组合值 & 0 会误伤；改用 channel==Invalid 判无效
            }
            return (OutputChannels & ch) != 0;
        }

        private bool IsPublish()
        {
            var platform = InterfaceRegistry.singleton.Get<IPlatform>();
            return platform != null && platform.IsPublish();
        }

        private void BuildMessage(string[] messages, XDebugColor color, out string text)
        {
            _buffer.Length = 0;
            if (messages != null)
            {
                foreach (var m in messages)
                    _buffer.Append(m ?? string.Empty);
            }

            if (color == XDebugColor.XDebug_Green)
            {
                _buffer.Insert(0, "<color=green>");
                _buffer.Append("</color>");
            }

            if (ShowTimestamp)
                AppendThreadHeader(_buffer);

            text = _buffer.ToString();
        }

        private void AppendThreadHeader(StringBuilder sb)
        {
            int mti = Thread.CurrentThread.ManagedThreadId;
            // Unity 主线程 MTI 固定；用 Time.frameCount / realtimeSinceStartup 必须主线程
            bool isMainThread = mti == 1; // Unity 主线程 Thread.CurrentThread.ManagedThreadId 通常为 1

            if (isMainThread)
            {
                sb.Append(" (Frame: ").Append(Time.frameCount)
                  .Append(" sec: ").Append(Time.realtimeSinceStartup.ToString("F3"))
                  .Append(')');
            }
            else
            {
                string name = Thread.CurrentThread.Name;
                if (string.IsNullOrEmpty(name))
                    sb.Append(" (from anonymous thread with id ").Append(mti).Append(')');
                else
                    sb.Append(" (from thread ").Append(name).Append(" with id ").Append(mti).Append(')');
            }
        }

        private void Output(string text, XDebugColor color)
        {
            switch (color)
            {
                case XDebugColor.XDebug_Red:
                    UnityEngine.Debug.LogError(text);
                    break;
                case XDebugColor.XDebug_Yellow:
                    UnityEngine.Debug.LogWarning(text);
                    break;
                default:
                    UnityEngine.Debug.Log(text);
                    break;
            }
        }
    }
}
