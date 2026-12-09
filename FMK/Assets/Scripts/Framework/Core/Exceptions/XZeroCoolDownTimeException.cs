using System;

namespace NewFramework.Core
{
    /// <summary>技能冷却时间非法（原版 &lt;=0 抛）。</summary>
    [Serializable]
    public class XZeroCoolDownTimeException : XException
    {
        public XZeroCoolDownTimeException() : base("cooldown time must be > 0") { }
        public XZeroCoolDownTimeException(float cd) : base($"cooldown time={cd} must be > 0") { }
    }
}
