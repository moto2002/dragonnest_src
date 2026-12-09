using System;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// iOS 真实渠道 SDK 桥（DllImport __Internal）。
    ///
    /// 对齐原工程 Assets.JoyYouSDK.NativeImpl.ITPNative 的导出函数名：
    ///   _U3D_initSDK / _U3D_showLoginView / _U3D_showCenterView /
    ///   _U3D_logout / _U3D_exchangeGoods
    ///
    /// 运行时要求：
    ///   1. 渠道 Xcode 工程/静态库已合入 iOS 构建；
    ///   2. 原生侧导出上述 C 函数，并通过 UnitySendMessage 回调 SDKCallbackReceiver；
    ///   3. 扩展接口（透传/配置）原版 iOS 即为空实现，这里保持一致。
    ///
    /// 注意：`__Internal` 符号只在 iOS 构建里存在。这里用编译条件隔离，
    /// 避免 Android IL2CPP 链接时出现 undefined symbol: _U3D_*。
    /// </summary>
    public sealed class IOSSdk : NativeSDKBase
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void _U3D_initSDK(
            int appId, string appKey, bool logEnable, bool isLongConnect,
            bool rechargeEnable, int rechargeAmount, string closeRechargeAlertMsg,
            string notificationObjectName, bool isOriPortrait, bool isOriLandscapeLeft,
            bool isOriLandscapeRight, bool isOriPortraitUpsideDown);

        [DllImport("__Internal")]
        private static extern void _U3D_showLoginView();

        [DllImport("__Internal")]
        private static extern void _U3D_showCenterView();

        [DllImport("__Internal")]
        private static extern void _U3D_logout();

        [DllImport("__Internal")]
        private static extern void _U3D_exchangeGoods(
            int paramPrice, string paramBillNo, string paramBillTitle,
            string paramRoleId, int paramZoneId);
#endif

        private bool _unavailableLogged;

        private static bool CanUseNative
        {
            get { return Application.platform == RuntimePlatform.IPhonePlayer; }
        }

        protected override void OnInit(SDKConfig c)
        {
#if UNITY_IOS && !UNITY_EDITOR
            Guard("_U3D_initSDK", delegate
            {
                _U3D_initSDK(
                    c.AppId, c.AppKey, c.LogEnabled, c.IsLongConnect,
                    c.RechargeEnabled, c.RechargeAmount, c.CloseRechargeAlertMsg,
                    c.NotifyObjectName, c.IsOriPortrait, c.IsOriLandscapeLeft,
                    c.IsOriLandscapeRight, c.IsOriPortraitUpsideDown);
            });
#else
            LogUnavailable("_U3D_initSDK");
#endif
        }

        public override void Login(SDKLoginType type)
        {
            // iOS 渠道登录面板内部处理账号类型（QQ/微信/游客）
#if UNITY_IOS && !UNITY_EDITOR
            Guard("_U3D_showLoginView", delegate { _U3D_showLoginView(); });
#else
            LogUnavailable("_U3D_showLoginView");
#endif
        }

        public override void Logout()
        {
#if UNITY_IOS && !UNITY_EDITOR
            Guard("_U3D_logout", delegate { _U3D_logout(); });
#else
            LogUnavailable("_U3D_logout");
#endif
        }

        public override void Pay(int price, string orderId, string productId, ulong roleId, uint serverId)
        {
#if UNITY_IOS && !UNITY_EDITOR
            Guard("_U3D_exchangeGoods", delegate
            {
                _U3D_exchangeGoods(price, orderId, productId, roleId.ToString(), (int)serverId);
            });
#else
            LogUnavailable("_U3D_exchangeGoods");
#endif
        }

        public override void ShowCenter()
        {
#if UNITY_IOS && !UNITY_EDITOR
            Guard("_U3D_showCenterView", delegate { _U3D_showCenterView(); });
#else
            LogUnavailable("_U3D_showCenterView");
#endif
        }

        public override void QuitGame(string param)
        {
#if UNITY_IOS && !UNITY_EDITOR
            Guard("_U3D_logout", delegate { _U3D_logout(); });
#else
            LogUnavailable("_U3D_logout");
#endif
        }

        // —— 原版 iOS 扩展接口为空实现 ——

        public override void SendExtData(string type, string json)
        {
            if (Config != null && Config.LogEnabled)
                XDebug.singleton.AddLog("[IOSSdk] iOS 扩展接口未导出，忽略 SendExtData: ", type);
        }

        public override bool CheckStatus(string type, string json) { return true; }

        public override string GetSDKConfig(string type, string json) { return ""; }

        public override void ShowFloatToolkit(bool visible, double x, double y) { }

        // ============================================================

        private void Guard(string method, Action action)
        {
            if (!CanUseNative)
            {
                LogUnavailable(method);
                return;
            }

            try
            {
                action();
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddErrorLog(
                    "[IOSSdk] 原生调用失败: ", method,
                    "（确认 iOS 插件已导出 _U3D_* 函数）: ", ex.Message);
            }
        }

        private void LogUnavailable(string method)
        {
            if (_unavailableLogged) return;
            _unavailableLogged = true;
            XDebug.singleton.AddWarningLog(
                "[IOSSdk] 当前不是 iOS 真机环境，原生调用被忽略（首个: ", method, "）");
        }
    }
}
