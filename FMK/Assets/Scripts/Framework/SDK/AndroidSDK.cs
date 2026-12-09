using System;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// Android 真实渠道 SDK 桥（JNI）。
    ///
    /// 对齐原工程 Assets.JoyYouSDK.NativeImpl.Android.AndroidBridge：
    ///   Java 入口类：com.joyyou.itf.JoyyouInterfaceFactory
    ///   接口静态字段：__ICommonSDKPlatform
    ///   初始化方法：initInstance4BridgedCommonSDKPlatform(Activity)
    ///
    /// 运行时要求：
    ///   1. 渠道提供的 AAR/JAR 已放入 Assets/Plugins/Android；
    ///   2. 原生类实现了 Login / Logout / PayGoods / ShowUserCentered / Release /
    ///      SendGameExtData / CheckStatus / GetSDKConfig / ShowFloatToolkit；
    ///   3. 原生回调通过 UnitySendMessage 发到 SDKConfig.NotifyObjectName。
    ///
    /// 未接入 AAR 时不会崩溃：JNI 异常被捕获并降级为错误日志，业务可继续跑 Mock 流程。
    /// </summary>
    public sealed class AndroidSDK : NativeSDKBase
    {
        private const string FactoryClass = "com.joyyou.itf.JoyyouInterfaceFactory";
        private const string PlatformField = "__ICommonSDKPlatform";

        private bool _unavailableLogged;

        private static bool CanUseNative
        {
            get { return Application.platform == RuntimePlatform.Android; }
        }

        protected override void OnInit(SDKConfig c)
        {
            Call("Init",
                c.AppId,
                c.AppKey,
                c.LogEnabled,
                c.IsLongConnect,
                c.RechargeEnabled,
                c.RechargeAmount,
                c.CloseRechargeAlertMsg,
                c.NotifyObjectName,
                c.IsOriPortrait,
                c.IsOriLandscapeLeft,
                c.IsOriLandscapeRight,
                c.IsOriPortraitUpsideDown);
        }

        public override void Login(SDKLoginType type)
        {
            if (type == SDKLoginType.Platform)
            {
                // 原版 ShowLoginView：Login(null, "", "")
                Call("Login", new object[] { null, "", "" });
            }
            else
            {
                // 原版 ShowLoginViewWithType：Login(int type)
                Call("Login", (int)type);
            }
        }

        public override void Logout() => Call("Logout");

        public override void Pay(int price, string orderId, string productId, ulong roleId, uint serverId)
        {
            Call("PayGoods", price, orderId, productId, roleId.ToString(), (int)serverId);
        }

        public override void ShowCenter() => Call("ShowUserCentered");

        public override void QuitGame(string param) => Call("Release");

        public override void SendExtData(string type, string json) => Call("SendGameExtData", type, json);

        public override bool CheckStatus(string type, string json) => Call<bool>("CheckStatus", type, json);

        public override string GetSDKConfig(string type, string json)
        {
            string result = Call<string>("GetSDKConfig", type, json);
            return result ?? "";
        }

        public override void ShowFloatToolkit(bool visible, double x, double y)
        {
            Call("ShowFloatToolkit", visible, x, y);
        }

        // ============================================================
        //  JNI 调用
        // ============================================================

        private void Call(string method, params object[] args)
        {
            if (!CanUseNative)
            {
                LogUnavailable(method);
                return;
            }

            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var factory = new AndroidJavaClass(FactoryClass))
                {
                    factory.CallStatic("initInstance4BridgedCommonSDKPlatform", activity);

                    using (AndroidJavaObject platform = factory.GetStatic<AndroidJavaObject>(PlatformField))
                    {
                        if (platform == null)
                        {
                            XDebug.singleton.AddErrorLog(
                                "[AndroidSDK] 未取到 ", PlatformField, "（渠道 AAR 未初始化？）");
                            return;
                        }
                        platform.Call(method, args);
                    }
                }
            }
            catch (Exception ex)
            {
                LogError(method, ex);
            }
        }

        private T Call<T>(string method, params object[] args)
        {
            if (!CanUseNative)
            {
                LogUnavailable(method);
                return default(T);
            }

            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var factory = new AndroidJavaClass(FactoryClass))
                {
                    factory.CallStatic("initInstance4BridgedCommonSDKPlatform", activity);

                    using (AndroidJavaObject platform = factory.GetStatic<AndroidJavaObject>(PlatformField))
                    {
                        if (platform == null) return default(T);
                        return platform.Call<T>(method, args);
                    }
                }
            }
            catch (Exception ex)
            {
                LogError(method, ex);
                return default(T);
            }
        }

        private void LogUnavailable(string method)
        {
            if (_unavailableLogged) return;
            _unavailableLogged = true;
            XDebug.singleton.AddWarningLog(
                "[AndroidSDK] 当前不是 Android 环境，原生调用被忽略（首个: ", method, "）");
        }

        private void LogError(string method, Exception ex)
        {
            XDebug.singleton.AddErrorLog(
                "[AndroidSDK] JNI 调用失败: ", method,
                "（确认已导入渠道 AAR 且 ", FactoryClass, " 存在）: ", ex.Message);
        }
    }
}
