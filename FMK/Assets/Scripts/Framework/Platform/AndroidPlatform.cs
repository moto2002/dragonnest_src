using System;
using NewFramework.Core;
using NewFramework.Version;

namespace NewFramework.Platform
{
    /// <summary>
    /// Android 平台的 IPlatform 默认实现。
    /// 真正的渠道接入应继承此类或直接替换（通过 InterfaceRegistry 重新注册），
    /// 本实现提供所有方法的合理默认值，方便未接入渠道时也能在 Android 上跑通。
    /// </summary>
    public sealed class AndroidPlatform : XInterfaceBase, IPlatform
    {
        public PlatformType Platform() => PlatformType.Android;
        [Obsolete("Use Platform() instead.")]
        public PlatformType Platfrom() => Platform();
        public bool IsEditor() => false;
        [Obsolete("Use IsEditor() instead.")]
        public bool IsEdior() => IsEditor();

        public void SetNoBackupFlag(string fullpath) { /* 需要 Android ADB 文件操作 stub */ }

        public void OnPlatformLogin() => PlatformSDKBridge.LoginPlatform();
        public void OnQQLogin() => PlatformSDKBridge.LoginQQ();
        public void OnWeChatLogin() => PlatformSDKBridge.LoginWeChat();
        public void OnGuestLogin() => PlatformSDKBridge.LoginGuest();
        public void LogOut() => PlatformSDKBridge.Logout();

        public void RegisterSDONotification(uint serverid, string rolename) { }
        [Obsolete("Use RegisterSDONotification() instead.")]
        public void ResgiterSDONotification(uint serverid, string rolename) => RegisterSDONotification(serverid, rolename);

        public string GetPFToken() => "";
        public string GetVersionServer() => "";
        public string GetHostUrl() => "";
        public string GetLoginServer(string loginType) => "";

        public bool IsPublish() => false;
        public bool IsTestMode() => true;

        public void SendGameExData(string type, string json) => PlatformSDKBridge.SendExtData(type, json);
        public void SetPushStatus(bool status) => PlatformSDKBridge.SetPushStatus(status);

        public string GetHostWithHttpDns(string url) => url;
        public bool CheckStatus(string type, string json) => PlatformSDKBridge.CheckStatus(type, json);
        public string GetSDKConfig(string type, string json) => PlatformSDKBridge.GetSDKConfig(type, json);
        public bool CheckWeChatInstalled() => PlatformSDKBridge.CheckStatus("Weixin_Installed", "");

        public string GetChannelID() => PlatformSDKBridge.GetChannelId("Android_Default");
        public string GetBatteryLevel() => PlatformSDKBridge.GetBatteryLevel("1.0");

        public void SendUserInfo(uint serverID, ulong roleID) => PlatformSDKBridge.SendUserInfo(serverID, roleID);

        public int GetQualityLevel() => 2;  // Android 默认中画质

        private bool _halfResolution;
        public void EnableUIHalfResolution(bool enable) => _halfResolution = enable;
        public bool IsUIHalfResolution() => _halfResolution;

        private bool _delayLoad;
        public void EnableUIDelayLoad(bool enable) => _delayLoad = enable;
        public bool IsUIDelayLoad() => _delayLoad;

        public void MarkLoadlevel(string scene_name) { }
        public void MarkLoadlevelCompleted() { }
        public void MarkLevelEnd() { }

        public void SetScreenLightness(int percentage) => PlatformSDKBridge.SetScreenLightness(percentage);
        public void ResetScreenLightness() => PlatformSDKBridge.ResetScreenLightness();

        public string GetPayBill() => PlatformSDKBridge.GetPayBill();
        public void Pay(int price, string orderID, string paramID, ulong role, uint serverID)
            => PlatformSDKBridge.Pay(price, orderID, paramID, role, serverID);

        public void SendExtData(string key, string param) => PlatformSDKBridge.SendExtData(key, param);
        [Obsolete("Use SendExtData() instead.")]
        public void SendExtDara(string key, string param) => SendExtData(key, param);
        public void CreateWXGroup(string param) { }
        public void JoinWXGroup(string param) { }
        public void ShareWithWXGroup(string param) { }
        public void QueryWXGroup(string param) { }

        public string GetMD5(string plainText) => HashUtil.Hash(plainText).ToString("X8");

        public LaunchMode GetLaunchMode() => LaunchMode.Dev;
        public UnityEngine.RuntimePlatform GetRuntimePlatform() => UnityEngine.RuntimePlatform.Android;
        // Android 的 StreamingAssets 在 apk 内（jar: 协议），XPath 会识别并返回 null，
        // 上层应改走资源包 / UnityWebRequest。
        public string ReadStreamingAssetsText(string filename) => XPath.ReadStreamingAssetsText(filename);
    }
}
