using System;

namespace NewFramework.Core
{
    /// <summary>向管理器请求一个组件，但这个组件从未被注册过。</summary>
    [Serializable]
    public class XErrorUnregisteredComponentException : XException
    {
        public XErrorUnregisteredComponentException() : base("component is not registered") { }
        public XErrorUnregisteredComponentException(string componentName) : base($"component '{componentName}' is not registered") { }
    }
}
