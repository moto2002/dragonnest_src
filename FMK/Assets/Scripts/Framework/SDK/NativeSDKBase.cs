using System;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// 原生渠道 SDK 基类：统一回调事件、初始化顺序与 UnitySendMessage 接收器。
    ///
    /// 子类只负责把 ISDK 方法翻译成平台原生调用：
    ///   - <see cref="AndroidSDK"/>：JNI com.joyyou.itf.JoyyouInterfaceFactory
    ///   - <see cref="IOSSdk"/>：DllImport("__Internal") 的 _U3D_* 导出函数
    ///
    /// 原生 → Unity 的回调统一走 SDKCallbackReceiver：
    ///   LoginCallBack / LogoutCallBack / PayCallBack / UserViewClosedCallBack / NotifyJoystick。
    /// </summary>
    public abstract class NativeSDKBase : ISDK
    {
        public bool Deprecated { get; set; }
        public bool IsInitialized { get; protected set; }
        public SDKConfig Config { get; protected set; }

        public event Action<SDKLoginResult> OnLoginResult;
        public event Action<string> OnLogout;
        public event Action<SDKPayResult> OnPayResult;
        public event Action<string> OnUserViewClosed;

        protected SDKCallbackReceiver Receiver;

        public void OnAttach() { }
        public void OnDetach() => Shutdown();

        public void Init(SDKConfig config)
        {
            if (IsInitialized) return;

            Config = config ?? new SDKConfig();
            Receiver = SDKCallbackReceiver.Ensure(Config.NotifyObjectName);

            OnInit(Config);
            IsInitialized = true;
        }

        /// <summary>调用平台原生初始化。</summary>
        protected abstract void OnInit(SDKConfig config);

        public virtual void Shutdown()
        {
            if (!IsInitialized) return;

            OnShutdown();
            IsInitialized = false;
            SDKCallbackReceiver.DestroyInstance();
        }

        protected virtual void OnShutdown() { }

        // —— 账号 / 支付 / 渠道 ——

        public abstract void Login(SDKLoginType type);
        public abstract void Logout();
        public abstract void Pay(int price, string orderId, string productId, ulong roleId, uint serverId);
        public abstract void ShowCenter();
        public abstract void QuitGame(string param);
        public abstract void SendExtData(string type, string json);
        public abstract bool CheckStatus(string type, string json);
        public abstract string GetSDKConfig(string type, string json);
        public abstract void ShowFloatToolkit(bool visible, double x, double y);

        // ============================================================
        //  原生回调入口（由 SDKCallbackReceiver 调用）
        // ============================================================

        public void NativeLogin(string token)
        {
            if (!IsInitialized) return;
            XDebug.singleton.AddLog("[" + GetType().Name + "] 原生登录回调 token=", token);
            OnLoginResult?.Invoke(SDKLoginResult.Ok("", token));
        }

        public void NativeLogout(string message)
        {
            if (!IsInitialized) return;
            XDebug.singleton.AddLog("[" + GetType().Name + "] 原生登出回调: ", message);
            OnLogout?.Invoke(message);
        }

        public void NativePay(string message)
        {
            if (!IsInitialized) return;
            XDebug.singleton.AddLog("[" + GetType().Name + "] 原生支付回调: ", message);
            // 渠道回调只代表"支付流程返回"，是否到账以服务器验单为准
            OnPayResult?.Invoke(SDKPayResult.Ok("", message));
        }

        public void NativeUserViewClosed(string message)
        {
            if (!IsInitialized) return;
            OnUserViewClosed?.Invoke(message);
        }
    }
}
