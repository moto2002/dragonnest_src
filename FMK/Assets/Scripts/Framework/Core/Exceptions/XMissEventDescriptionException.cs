using System;

namespace NewFramework.Core
{
    /// <summary>事件 Event 没有绑定 Description 字符串（原版每个 XXEvent 都有对应的 StringDefine key）。</summary>
    [Serializable]
    public class XMissEventDescriptionException : XException
    {
        public XMissEventDescriptionException() : base("event miss description") { }
        public XMissEventDescriptionException(string eventName) : base($"event '{eventName}' miss description") { }
    }
}
