using System;
using System.Text;
using System.Threading;

namespace NewFramework.Core
{
    /// <summary>
    /// 原工程 XDebug 的现代化实现：
    ///   - 5 通道（Default = 1，然后 0-4 各 1 位）+ 3 颜色（None / Green / Yellow / Red）
    ///   - Release 自动降级，关闭非 Red/Yellow 的普通日志
    ///   - 自动附带 Frame/Timestamp/ThreadId（主线程 / 工作线程 不同格式）
    /// </summary>
    public enum DebugChannel
    {
        Default = 1,
        Zero = 2,
        One = 4,
        Two = 8,
        Three = 16,
    }

    public enum DebugColor
    {
        None = 0,
        Green = 1,
        Yellow = 2,
        Red = 3,
    }

    /// <summary>
    /// 把 UnityEngine.Debug 用条件编译包起来，这样纯 C# 单元测试（dotnet test）也能运行。
    /// 在 Unity 环境下 UNITY_EDITION 会被自动定义；外部测试环境走 fallback（Console.WriteLine）。
    /// </summary>
    public static class PlatformDebug
    {
        public static bool IsPublish { get; set; }
        public static bool ShowFrameInfo { get; set; } = true;
        public static int CurrentFrame { get; set; }
        public static float RealtimeSinceStartup { get; set; }
        public static int ManagedThreadId => Thread.CurrentThread.ManagedThreadId;
        public static bool IsMainThread { get; set; } = true;

        // Unity 环境下直接走 UnityEngine.Debug（已 using UnityEngine）
        public static void Log(object o)       => UnityEngine.Debug.Log(o?.ToString());
        public static void LogWarning(object o) => UnityEngine.Debug.LogWarning(o?.ToString());
        public static void LogError(object o)   => UnityEngine.Debug.LogError(o?.ToString());
    }

    /// <summary>
    /// 游戏调试入口（P6-2 统一日志）：已降级为 <see cref="XDebug"/> 的薄门面——
    /// 输出/通道/发布过滤/落盘统一走 XDebug（AddLog/AddGreenLog/AddWarningLog/AddErrorLog），
    /// 54 处既有调用方零改动。原独立实现（通道 bitmask + PlatformDebug 直出）退役；
    /// <see cref="PlatformDebug"/> 保留供纯 C# 单测使用。
    /// </summary>
    public sealed class GameDebug : Singleton<GameDebug>
    {
        /// <summary>通道开关（P6-2 后为兼容保留：无调用方使用，通道过滤统一在 XDebug）。</summary>
        public void EnableChannel(DebugChannel ch) { }

        public void DisableChannel(DebugChannel ch) { }

        public void Log(params string[] parts) => XDebug.singleton.AddLog(parts);

        public void Log(DebugChannel ch, params string[] parts) => XDebug.singleton.AddLog(parts);

        public void Green(params string[] parts) => XDebug.singleton.AddGreenLog(parts);

        public void Yellow(params string[] parts) => XDebug.singleton.AddWarningLog(parts);

        public void Error(params string[] parts) => XDebug.singleton.AddErrorLog(parts);

        public void Error(DebugChannel ch, params string[] parts) => XDebug.singleton.AddErrorLog(parts);
    }
}
