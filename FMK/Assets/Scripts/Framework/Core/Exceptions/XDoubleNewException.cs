using System;

namespace NewFramework.Core
{
    /// <summary>Singleton 被二次实例化。对应原版 XDoubleNewException。</summary>
    [Serializable]
    public class XDoubleNewException : XException
    {
        public XDoubleNewException() : base("singleton cannot be created twice") { }
        public XDoubleNewException(string message) : base(message) { }
    }
}
