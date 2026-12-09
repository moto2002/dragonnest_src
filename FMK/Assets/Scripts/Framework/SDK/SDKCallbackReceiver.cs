using UnityEngine;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// 原生 SDK 回调接收器（Android UnitySendMessage / iOS UnitySendMessage 的落点）。
    ///
    /// 原版 JoyYouSDK 使用 notificationObjectName 指定接收对象，
    /// 这里由 NativeSDKBase.Init 时自动创建同名 DontDestroyOnLoad GameObject。
    ///
    /// 已覆盖原版 IJoyYouCB 的回调方法名：
    ///   RegisterCallBack / LoginCallBack / LogoutCallBack / UserViewClosedCallBack /
    ///   PayCallBack / VerifyingUpdatePassCallBack / ShareContentCallBack /
    ///   NotifyIDFA / RealUserRegisterCallBack / NotifyJoystick
    /// </summary>
    public sealed class SDKCallbackReceiver : MonoBehaviour
    {
        private static SDKCallbackReceiver _instance;

        public static SDKCallbackReceiver Instance { get { return _instance; } }

        public static SDKCallbackReceiver Ensure(string notifyObjectName)
        {
            if (_instance != null) return _instance;

            string name = string.IsNullOrEmpty(notifyObjectName) ? "SDKCallback" : notifyObjectName;
            var go = new GameObject(name);
            Object.DontDestroyOnLoad(go);
            _instance = go.AddComponent<SDKCallbackReceiver>();
            XDebug.singleton.AddLog("[SDKCallback] 已创建原生回调接收器: ", name);
            return _instance;
        }

        public static void DestroyInstance()
        {
            if (_instance == null) return;
            Object.Destroy(_instance.gameObject);
            _instance = null;
        }

        private static NativeSDKBase ActiveSDK
        {
            get { return InterfaceRegistry.singleton.Get<ISDK>() as NativeSDKBase; }
        }

        private static IPeripheral ActivePeripheral
        {
            get { return InterfaceRegistry.singleton.Get<IPeripheral>(); }
        }

        // ============================================================
        //  账号 / 支付回调
        // ============================================================

        public void LoginCallBack(string token)
        {
            NativeSDKBase sdk = ActiveSDK;
            if (sdk == null)
            {
                XDebug.singleton.AddWarningLog("[SDKCallback] LoginCallBack 到达时没有原生 SDK 实例，token=", token);
                return;
            }
            sdk.NativeLogin(token);
        }

        public void LogoutCallBack(string msg)
        {
            NativeSDKBase sdk = ActiveSDK;
            if (sdk != null) sdk.NativeLogout(msg);
        }

        public void PayCallBack(string msg)
        {
            NativeSDKBase sdk = ActiveSDK;
            if (sdk != null) sdk.NativePay(msg);
        }

        public void UserViewClosedCallBack(string msg)
        {
            NativeSDKBase sdk = ActiveSDK;
            if (sdk != null) sdk.NativeUserViewClosed(msg);
        }

        // ============================================================
        //  扩展回调（原版 IJoyYouCB 全量保留，避免原生侧 SendMessage 报缺失）
        // ============================================================

        public void RegisterCallBack(string result)
        {
            XDebug.singleton.AddLog("[SDKCallback] RegisterCallBack: ", result);
        }

        public void VerifyingUpdatePassCallBack(string msg)
        {
            XDebug.singleton.AddLog("[SDKCallback] VerifyingUpdatePassCallBack: ", msg);
        }

        public void ShareContentCallBack(string msg)
        {
            XDebug.singleton.AddLog("[SDKCallback] ShareContentCallBack: ", msg);
        }

        public void NotifyIDFA(string msg)
        {
            XDebug.singleton.AddLog("[SDKCallback] NotifyIDFA: ", msg);
        }

        public void RealUserRegisterCallBack(string msg)
        {
            XDebug.singleton.AddLog("[SDKCallback] RealUserRegisterCallBack: ", msg);
        }

        // ============================================================
        //  外设回调
        // ============================================================

        /// <summary>原生手柄消息（原版 IDeviceInfomation.ProcessJoystick）。</summary>
        public void NotifyJoystick(string msg)
        {
            IPeripheral peripheral = ActivePeripheral;
            if (peripheral == null)
            {
                XDebug.singleton.AddWarningLog("[SDKCallback] NotifyJoystick 到达时外设未接入");
                return;
            }
            peripheral.FeedMessage(msg);
        }
    }
}
