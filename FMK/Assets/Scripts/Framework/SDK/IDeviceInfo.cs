using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// 设备信息抽象（对应原工程 IDeviceInfomation 中与设备相关的能力）。
    /// 真实渠道接入时可用原生桥替换；Editor/Mock 走 UnityEngine.SystemInfo。
    /// </summary>
    public interface IDeviceInfo : IXInterface
    {
        string GetMacAddress();
        string GetDeviceModel();
        string GetOSVersion();

        /// <summary>电量，形如 "0.87"（0~1）。无法获取时返回 "1.0"。</summary>
        string GetBatteryLevel();

        bool IsCharging();

        /// <summary>网络类型：WIFI / Mobile / None。</summary>
        string GetNetworkType();

        /// <summary>震动（毫秒）。桌面端为模拟日志。</summary>
        void Vibrate(int milliseconds);
    }
}
