using System;
using NewFramework.Core;
using NewFramework.Version;

namespace NewFramework.Platform
{
    /// <summary>
    /// Unity Editor / Standalone 平台的 IPlatform 默认实现。
    /// 所有方法返回合理的默认值或空操作，方便在桌面调试时运行完整链路。
    /// </summary>
    public sealed class EditorPlatform : XInterfaceBase, IPlatform
    {
        public PlatformType Platform() => PlatformType.Editor;
        [Obsolete("Use Platform() instead.")]
        public PlatformType Platfrom() => Platform();
        public bool IsEditor() => true;
        [Obsolete("Use IsEditor() instead.")]
        public bool IsEdior() => IsEditor();

        public void SetNoBackupFlag(string fullpath) { /* Editor 无此概念 */ }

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

        public string GetHostWithHttpDns(string url) => url;  // Editor 直接回传原 URL
        public bool CheckStatus(string type, string json) => PlatformSDKBridge.CheckStatus(type, json);
        public string GetSDKConfig(string type, string json) => PlatformSDKBridge.GetSDKConfig(type, json);
        public bool CheckWeChatInstalled() => PlatformSDKBridge.CheckStatus("Weixin_Installed", "");

        public string GetChannelID() => PlatformSDKBridge.GetChannelId("Editor");
        public string GetBatteryLevel() => PlatformSDKBridge.GetBatteryLevel("1.0");

        public void SendUserInfo(uint serverID, ulong roleID) => PlatformSDKBridge.SendUserInfo(serverID, roleID);

        public int GetQualityLevel() => 3;  // Editor 默认最高画质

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
        {
            // 有 SDK 时走真实渠道；没有时只记录，保证 Editor 可跑通
            PlatformDebug.Log($"[EditorPlatform] Pay mock: price={price}, orderID={orderID}");
            PlatformSDKBridge.Pay(price, orderID, paramID, role, serverID);
        }

        public void SendExtData(string key, string param) => PlatformSDKBridge.SendExtData(key, param);
        [Obsolete("Use SendExtData() instead.")]
        public void SendExtDara(string key, string param) => SendExtData(key, param);
        public void CreateWXGroup(string param) { }
        public void JoinWXGroup(string param) { }
        public void ShareWithWXGroup(string param) { }
        public void QueryWXGroup(string param) { }

        public string GetMD5(string plainText)
        {
            return HashUtil.Hash(plainText).ToString("X8");
        }

        public LaunchMode GetLaunchMode() => LaunchMode.Dev;
        public UnityEngine.RuntimePlatform GetRuntimePlatform() => UnityEngine.RuntimePlatform.WindowsEditor;
        public string ReadStreamingAssetsText(string filename) => XPath.ReadStreamingAssetsText(filename);
    }
}
