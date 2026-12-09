using System;

namespace NewFramework.Core
{
    /// <summary>timer 的 delay 参数非法（原版是 int delay; &lt;=0 抛这个）。</summary>
    [Serializable]
    public class XZeroDelayException : XException
    {
        public XZeroDelayException() : base("delay must be > 0") { }
        public XZeroDelayException(int delay) : base($"delay={delay} must be > 0") { }
    }
}
