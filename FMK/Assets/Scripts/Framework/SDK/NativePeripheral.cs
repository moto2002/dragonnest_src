namespace NewFramework.SDK
{
    /// <summary>
    /// 移动端外设：状态完全由 SDK 原生回调驱动。
    /// 原生层通过 UnitySendMessage → SDKCallbackReceiver.NotifyJoystick(msg)
    /// → IPeripheral.FeedMessage(msg) 送入。
    /// </summary>
    public sealed class NativePeripheral : PeripheralBase
    {
        protected override void Poll(float deltaTime)
        {
            // 无本地轮询：Android/iOS 手柄事件由渠道 SDK 透传
        }
    }
}
