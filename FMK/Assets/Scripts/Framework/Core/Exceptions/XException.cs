using System;

namespace NewFramework.Core
{
    /// <summary>
    /// 框架层异常基类。对应反编译工程 XUtliPoolLib.XException。
    /// [Serializable] 保留：Unity 的 JsonUtility/BinaryFormatter 可能序列化异常对象。
    /// </summary>
    [Serializable]
    public class XException : ApplicationException
    {
        public XException() { }
        public XException(string message) : base(message) { }
        public XException(string message, Exception inner) : base(message, inner) { }
        protected XException(System.Runtime.Serialization.SerializationInfo info,
            System.Runtime.Serialization.StreamingContext context) : base(info, context) { }
    }
}
