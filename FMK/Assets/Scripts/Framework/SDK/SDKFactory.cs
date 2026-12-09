using UnityEngine;

namespace NewFramework.SDK
{
    /// <summary>
    /// 按运行时平台选择 SDK / 外设实现。
    ///
    ///   Android  → AndroidSDK（JNI）+ NativePeripheral（SDK 透传手柄消息）
    ///   iOS      → IOSSdk（DllImport）+ NativePeripheral
    ///   其它     → MockSDK + UnityPeripheral（真实桌面手柄，Editor 可键盘兜底）
    ///
    /// 正式接入新渠道时，在 CreateSDK 里加分支或直接替换为渠道实现。
    /// </summary>
    public static class SDKFactory
    {
        public static bool IsNativePlatform
        {
            get
            {
                return Application.platform == RuntimePlatform.Android
                    || Application.platform == RuntimePlatform.IPhonePlayer;
            }
        }

        public static ISDK CreateSDK()
        {
            if (Application.platform == RuntimePlatform.Android) return new AndroidSDK();
            if (Application.platform == RuntimePlatform.IPhonePlayer) return new IOSSdk();
            return new MockSDK();
        }

        public static IPeripheral CreatePeripheral(bool enableKeyboardSimulation)
        {
            if (IsNativePlatform) return new NativePeripheral();

            var peripheral = new UnityPeripheral();
            peripheral.EnableKeyboardSimulation = enableKeyboardSimulation;
            return peripheral;
        }

        /// <summary>
        /// 默认 SDK 参数。AppId/AppKey 需由渠道方分配后填入（或改为读打包配置）。
        /// </summary>
        public static SDKConfig CreateConfig()
        {
            string channel = "Mock";
            if (Application.platform == RuntimePlatform.Android) channel = "Android_Native";
            else if (Application.platform == RuntimePlatform.IPhonePlayer) channel = "iOS_Native";

            return new SDKConfig
            {
                AppId = 0,
                AppKey = "",
                ChannelName = channel,
                NotifyObjectName = "SDKCallback",
                LogEnabled = true,
                RechargeEnabled = true,
                IsLongConnect = false,
                RechargeAmount = 0,
                CloseRechargeAlertMsg = "",
                IsOriPortrait = true,
                IsOriLandscapeLeft = false,
                IsOriLandscapeRight = false,
                IsOriPortraitUpsideDown = false,
            };
        }
    }
}
