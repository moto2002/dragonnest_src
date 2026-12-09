using System;

namespace NewFramework.Core
{
    /// <summary>
    /// 日志通道 bitmask。原版 XUtliPoolLib.XDebugChannel。
    /// 枚举值 = 2 的幂，这样 _OutputChannels = 组合值时用位与就能过滤。
    /// </summary>
    [Flags]
    public enum XDebugChannel
    {
        XDebug_Invalid    = 0,
        XDebug_Default    = 1,
        XDebug_Move       = 2,
        XDebug_Skill      = 4,
        XDebug_Buff       = 8,
        XDebug_Death      = 16,
        XDebug_AI         = 32,
        XDebug_UI         = 64,
        XDebug_Component  = 128,
        XDebug_Network    = 256,

        /// <summary>所有通道全开，原版默认值 _OutputChannels = 5 即 Default|Skill。</summary>
        XDebug_All = XDebug_Default | XDebug_Move | XDebug_Skill | XDebug_Buff | XDebug_Death
                   | XDebug_AI | XDebug_UI | XDebug_Component | XDebug_Network,
    }
}
