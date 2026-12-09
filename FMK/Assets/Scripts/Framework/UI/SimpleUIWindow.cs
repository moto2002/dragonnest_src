namespace NewFramework.UI
{
    /// <summary>
    /// 通用窗口实现：Prefab 不挂业务脚本、也不需要额外生命周期时直接用它。
    /// 需要业务逻辑时再派生 UIWindow 子类。
    /// </summary>
    public sealed class SimpleUIWindow : UIWindow
    {
    }
}
