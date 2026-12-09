using System;

namespace NewFramework.Core
{
    /// <summary>Event 回调参数类型不匹配（原版 Event 用 object[] 传参，目标 Action 参数数量/类型对不上）。</summary>
    [Serializable]
    public class XErrorEventArgTypeException : XException
    {
        public XErrorEventArgTypeException() : base("event arg type mismatch") { }
        public XErrorEventArgTypeException(string message) : base(message) { }
    }
}
