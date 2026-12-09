using System;
using NewFramework.Core;
using NewFramework.Version;

namespace NewFramework.Platform
{
    /// <summary>
    /// 平台类型，对应原工程 XUtliPoolLib.XPlatformType。
    /// </summary>
    public enum PlatformType
    {
        IOS,
        Android,
        Standalone,   // 包含 Editor 和 Windows/Mac/Linux Player
        Editor,       // Standalone 的细分，表示 Unity Editor
        Unknown,
    }

    /// <summary>
    /// 平台相关的所有能力抽象。每个平台实现（Editor / Android / iOS）继承
    /// NewFramework.Core.XInterfaceBase 并返回合理默认值。
    /// 对应原工程 XUtliPoolLib.IPlatform。
    /// </summary>
    public interface IPlatform : IXInterface
    {
        PlatformType Platform();

        [Obsolete("Use Platform() instead.")]
        PlatformType Platfrom();       // 原工程反编译拼写错误，保留以兼容旧代码

        bool IsEditor();

        [Obsolete("Use IsEditor() instead.")]
        bool IsEdior();                // 原工程反编译拼写错误，保留以兼容旧代码

        void SetNoBackupFlag(string fullpath);

        void OnPlatformLogin();
        void OnQQLogin();
        void OnWeChatLogin();
        void OnGuestLogin();
        void LogOut();

        void RegisterSDONotification(uint serverid, string rolename);

        [Obsolete("Use RegisterSDONotification() instead.")]
        void ResgiterSDONotification(uint serverid, string rolename);  // 原工程反编译拼写错误，保留以兼容旧代码

        string GetPFToken();
        string GetVersionServer();
        string GetHostUrl();
        string GetLoginServer(string loginType);

        bool IsPublish();
        bool IsTestMode();

        void SendGameExData(string type, string json);
        void SetPushStatus(bool status);

        string GetHostWithHttpDns(string url);
        bool CheckStatus(string type, string json);
        string GetSDKConfig(string type, string json);
        bool CheckWeChatInstalled();

        string GetChannelID();
        string GetBatteryLevel();

        void SendUserInfo(uint serverID, ulong roleID);

        int GetQualityLevel();

        void EnableUIHalfResolution(bool enable);
        bool IsUIHalfResolution();
        void EnableUIDelayLoad(bool enable);
        bool IsUIDelayLoad();

        void MarkLoadlevel(string scene_name);
        void MarkLoadlevelCompleted();
        void MarkLevelEnd();

        void SetScreenLightness(int percentage);
        void ResetScreenLightness();

        string GetPayBill();
        void Pay(int price, string orderID, string paramID, ulong role, uint serverID);

        void SendExtData(string key, string param);

        [Obsolete("Use SendExtData() instead.")]
        void SendExtDara(string key, string param);   // 原工程反编译拼写错误，保留以兼容旧代码

        void CreateWXGroup(string param);
        void JoinWXGroup(string param);
        void ShareWithWXGroup(string param);
        void QueryWXGroup(string param);

        string GetMD5(string plainText);

        // ============================================================
        //  热更必需辅助（XUpdater 调用）
        // ============================================================

        /// <summary>返回当前 LaunchMode（Dev / Live / PreProduct）。</summary>
        LaunchMode GetLaunchMode();

        /// <summary>返回 Unity RuntimePlatform。</summary>
        UnityEngine.RuntimePlatform GetRuntimePlatform();

        /// <summary>读取 StreamingAssets 里的小文本文件（原版 buildin-version / ios-version / android-version）。</summary>
        string ReadStreamingAssetsText(string filename);
    }
}
