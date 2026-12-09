namespace NewFramework.Core
{
    /// <summary>
    /// 所有可被 InterfaceRegistry 注册/替换的服务实现，都要实现这个接口。
    /// Deprecated 标记让持有旧引用的调用方在下次访问时发现接口已被替换。
    /// </summary>
    public interface IXInterface
    {
        bool Deprecated { get; set; }
        void OnAttach();
        void OnDetach();
    }

    public abstract class XInterfaceBase : IXInterface
    {
        public bool Deprecated { get; set; }
        public virtual void OnAttach() { }
        public virtual void OnDetach() { }
    }
}
