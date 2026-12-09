using UnityEngine;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// 临时设备信息实现：Editor / 桌面直接用 UnityEngine.SystemInfo。
    /// 真机渠道接入时替换为原生桥实现。
    /// </summary>
    public sealed class MockDeviceInfo : IDeviceInfo
    {
        public bool Deprecated { get; set; }
        public void OnAttach() { }
        public void OnDetach() { }

        public string GetMacAddress()
        {
            return "02:00:00:00:00:01";
        }

        public string GetDeviceModel()
        {
            return SystemInfo.deviceModel;
        }

        public string GetOSVersion()
        {
            return SystemInfo.operatingSystem;
        }

        public string GetBatteryLevel()
        {
            float level = SystemInfo.batteryLevel;
            if (level < 0f) return "1.0";
            return Mathf.Clamp01(level).ToString("F2");
        }

        public bool IsCharging()
        {
            return SystemInfo.batteryStatus == BatteryStatus.Charging
                || SystemInfo.batteryStatus == BatteryStatus.Full;
        }

        public string GetNetworkType()
        {
            switch (Application.internetReachability)
            {
                case NetworkReachability.ReachableViaLocalAreaNetwork:
                    return "WIFI";
                case NetworkReachability.ReachableViaCarrierDataNetwork:
                    return "Mobile";
                default:
                    return "None";
            }
        }

        public void Vibrate(int milliseconds)
        {
#if UNITY_ANDROID || UNITY_IOS
            // Handheld.Vibrate 没有时长参数，Mock 只记录请求并触发一次震动
            // （Handheld 仅在移动端程序集中提供，桌面平台编不过）
            Handheld.Vibrate();
#endif
            XDebug.singleton.AddLog("[MockDeviceInfo] Vibrate ", milliseconds.ToString(), "ms");
        }
    }
}
