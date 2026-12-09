using NewFramework.Core;
using NewFramework.SDK;

namespace NewFramework.Platform
{
    /// <summary>
    /// IPlatform → SDK 的适配层（对应原工程 XPlatform 把登录/支付/透传转给 JoyYouSDK）。
    ///
    /// 三个平台实现共用这里的转发逻辑；未注册 SDK 时全部降级为空操作/默认值，
    /// 保证 Editor 下没有渠道也能跑通主流程。
    /// </summary>
    internal static class PlatformSDKBridge
    {
        private static ISDK Sdk
        {
            get { return InterfaceRegistry.singleton.Get<ISDK>(); }
        }

        private static IDeviceInfo Device
        {
            get { return InterfaceRegistry.singleton.Get<IDeviceInfo>(); }
        }

        // —— 账号 ——

        public static void LoginPlatform() { if (Sdk != null) Sdk.Login(SDKLoginType.Platform); }
        public static void LoginQQ() { if (Sdk != null) Sdk.Login(SDKLoginType.QQ); }
        public static void LoginWeChat() { if (Sdk != null) Sdk.Login(SDKLoginType.WeChat); }
        public static void LoginGuest() { if (Sdk != null) Sdk.Login(SDKLoginType.Guest); }
        public static void Logout() { if (Sdk != null) Sdk.Logout(); }

        // —— 支付 ——

        public static void Pay(int price, string orderId, string productId, ulong roleId, uint serverId)
        {
            if (Sdk != null) Sdk.Pay(price, orderId, productId, roleId, serverId);
        }

        public static string GetPayBill()
        {
            return Sdk != null ? Sdk.GetSDKConfig("get_payment_bill", "") : "";
        }

        // —— 透传 / 配置 ——

        public static void SendExtData(string type, string json)
        {
            if (Sdk != null) Sdk.SendExtData(type, json);
        }

        public static bool CheckStatus(string type, string json)
        {
            return Sdk == null || Sdk.CheckStatus(type, json);
        }

        public static string GetSDKConfig(string type, string json)
        {
            return Sdk != null ? Sdk.GetSDKConfig(type, json) : "";
        }

        public static string GetChannelId(string fallback)
        {
            string value = GetSDKConfig("get_channel_id", "");
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        public static string GetBatteryLevel(string fallback)
        {
            if (Device != null) return Device.GetBatteryLevel();
            string value = GetSDKConfig("get_battery_level", "");
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        public static void SetPushStatus(bool status)
        {
            SendExtData("push_setting", status ? "{\"status\":1}" : "{\"status\":0}");
        }

        public static void SendUserInfo(uint serverId, ulong roleId)
        {
            SendExtData("send_user_info",
                "{\"zone_id\":" + serverId + ",\"role_id\":\"" + roleId + "\"}");
        }

        public static void SetScreenLightness(int percentage)
        {
            SendExtData("set_screen_lightness", "{\"percent\":" + percentage + "}");
        }

        public static void ResetScreenLightness()
        {
            SendExtData("reset_screen_lightness", "");
        }
    }
}
