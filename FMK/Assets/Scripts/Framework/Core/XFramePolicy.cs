using UnityEngine;

namespace NewFramework.Core
{
    /// <summary>
    /// 帧率与省电策略（对齐原版 XShell：TargetFrame + sleepTimeout）。
    ///
    /// 职责：
    ///   - 统一设置 <see cref="Application.targetFrameRate"/>（限帧 = 省电、稳定帧间隔）；
    ///   - 统一设置 <see cref="Screen.sleepTimeout"/>（游戏期常亮，避免中途息屏）；
    ///   - 提供运行时切换入口（画质/省电设置、后台/前台切换时调用）。
    ///
    /// 默认策略：桌面 60 FPS、移动端 30 FPS；均可在运行时用 <see cref="Apply"/> 覆盖。
    /// </summary>
    public static class XFramePolicy
    {
        /// <summary>桌面默认帧率。</summary>
        public const int DesktopDefaultFps = 60;

        /// <summary>移动端默认帧率（限帧省电）。</summary>
        public const int MobileDefaultFps = 30;

        /// <summary>当前已生效的目标帧率（-1 = 不限制）。</summary>
        public static int TargetFrameRate { get; private set; } = -1;

        /// <summary>当前已生效的息屏超时（秒，-1 = 常亮）。</summary>
        public static int SleepTimeoutSeconds { get; private set; } = SleepTimeout.NeverSleep;

        /// <summary>按平台给出默认帧率：移动端 30、其余 60。</summary>
        public static int ResolveDefaultFps()
        {
            return Application.isMobilePlatform ? MobileDefaultFps : DesktopDefaultFps;
        }

        /// <summary>
        /// 应用帧率/息屏策略。
        /// </summary>
        /// <param name="fps">目标帧率；null 走平台默认值。</param>
        /// <param name="sleepTimeoutSeconds">息屏超时秒数；null 保持常亮（NeverSleep）。</param>
        public static void Apply(int? fps = null, int? sleepTimeoutSeconds = null)
        {
            int targetFps = fps.HasValue ? fps.Value : ResolveDefaultFps();
            int sleep = sleepTimeoutSeconds.HasValue ? sleepTimeoutSeconds.Value : SleepTimeout.NeverSleep;

            TargetFrameRate = targetFps;
            SleepTimeoutSeconds = sleep;

            Application.targetFrameRate = targetFps;
            Screen.sleepTimeout = sleep;

            GameDebug.singleton.Log("[XFramePolicy] targetFps=", targetFps.ToString(),
                                    " sleepTimeout=", sleep.ToString(),
                                    " mobile=", Application.isMobilePlatform.ToString());
        }

        /// <summary>恢复 Unity 默认（不限帧、跟随系统息屏），退出游戏或测试收尾时使用。</summary>
        public static void Reset()
        {
            TargetFrameRate = -1;
            SleepTimeoutSeconds = SleepTimeout.SystemSetting;
            Application.targetFrameRate = -1;
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
        }
    }
}
