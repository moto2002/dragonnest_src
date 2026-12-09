namespace NewFramework.UI
{
    /// <summary>
    /// UI 层级。数值越大越靠前（Canvas sortingOrder = 层 × 100）。
    /// 对应原版 UI 面板的分层约定。
    /// </summary>
    public enum UILayer
    {
        Background = 0,
        Scene = 1,
        Hud = 2,
        Window = 3,
        Popup = 4,
        Top = 5,
        Toast = 6,
        Loading = 7,
    }
}
