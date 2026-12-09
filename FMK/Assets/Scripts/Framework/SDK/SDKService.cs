using System;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// SDK 服务收口（对应原工程 XPlatform 内部持有的 JoyYouSDK 包装层）。
    ///
    /// 职责：
    ///   1. 持有 ISDK / IDeviceInfo / IPeripheral 三个抽象并注册进 InterfaceRegistry；
    ///   2. 转发 SDK 回调事件，业务只订阅这一层；
    ///   3. 提供 Login / Logout / Pay / GetSDKConfig 等便捷入口。
    ///
    /// 替换真实 SDK：Bootstrap 里把 new MockSDK() 换成真实实现即可，
    /// 业务代码（GameUIFlow 等）零改动。
    /// </summary>
    public sealed class SDKService : Singleton<SDKService>, IXInterface
    {
        public ISDK SDK { get; private set; }
        public IDeviceInfo Device { get; private set; }
        public IPeripheral Peripheral { get; private set; }

        public bool IsInitialized { get { return SDK != null; } }
        public bool Deprecated { get; set; }

        public event Action<SDKLoginResult> OnLoginResult;
        public event Action<SDKPayResult> OnPayResult;
        public event Action<string> OnLogout;

        private readonly Action<SDKLoginResult> _sdkLoginHandler;
        private readonly Action<SDKPayResult> _sdkPayHandler;
        private readonly Action<string> _sdkLogoutHandler;

        public SDKService()
        {
            _sdkLoginHandler = HandleSDKLogin;
            _sdkPayHandler = HandleSDKPay;
            _sdkLogoutHandler = HandleSDKLogout;
        }

        public void OnAttach() { }
        public void OnDetach() => Shutdown();

        // ============================================================
        //  初始化 / 关闭
        // ============================================================

        /// <summary>
        /// 注入 SDK/设备/外设实现并完成注册。
        /// enableKeyboardSimulation 仅对 MockPeripheral 生效（无手柄时用键盘联调）。
        /// </summary>
        public void Initialize(ISDK sdk, IDeviceInfo device, IPeripheral peripheral,
                               SDKConfig config, bool enableKeyboardSimulation)
        {
            if (IsInitialized)
            {
                XDebug.singleton.AddWarningLog("[SDKService] 重复 Initialize，已忽略");
                return;
            }
            if (sdk == null)
            {
                XDebug.singleton.AddErrorLog("[SDKService] Initialize 失败：sdk 为空");
                return;
            }

            SDK = sdk;
            Device = device;
            Peripheral = peripheral;

            SDKWiring(config, peripheral, enableKeyboardSimulation);

            var registry = InterfaceRegistry.singleton;
            registry.Register<ISDK>(sdk, skipLifecycle: true);
            if (device != null) registry.Register<IDeviceInfo>(device, skipLifecycle: true);
            if (peripheral != null) registry.Register<IPeripheral>(peripheral, skipLifecycle: true);

            XDebug.singleton.AddLog("[SDKService] 已接入 channel=",
                config != null ? config.ChannelName : "-",
                " peripheral=", peripheral != null && peripheral.IsConnected ? "connected" : "disconnected");
        }

        private void SDKWiring(SDKConfig config, IPeripheral peripheral, bool enableKeyboardSimulation)
        {
            SDK.Init(config ?? new SDKConfig());
            SDK.OnLoginResult += _sdkLoginHandler;
            SDK.OnPayResult += _sdkPayHandler;
            SDK.OnLogout += _sdkLogoutHandler;

            PeripheralBase basePeripheral = peripheral as PeripheralBase;
            if (basePeripheral != null) basePeripheral.EnableKeyboardSimulation = enableKeyboardSimulation;
            if (peripheral != null) peripheral.OnAttach();
        }

        public void Shutdown()
        {
            if (SDK != null)
            {
                SDK.OnLoginResult -= _sdkLoginHandler;
                SDK.OnPayResult -= _sdkPayHandler;
                SDK.OnLogout -= _sdkLogoutHandler;
                SDK.Shutdown();
            }
            if (Peripheral != null) Peripheral.OnDetach();

            SDK = null;
            Device = null;
            Peripheral = null;

            var registry = InterfaceRegistry.singleton;
            registry.Unregister<ISDK>(skipLifecycle: true);
            registry.Unregister<IDeviceInfo>(skipLifecycle: true);
            registry.Unregister<IPeripheral>(skipLifecycle: true);
        }

        // ============================================================
        //  便捷入口
        // ============================================================

        public void Login(SDKLoginType type)
        {
            if (SDK == null)
            {
                XDebug.singleton.AddWarningLog("[SDKService] 未初始化，忽略 Login");
                return;
            }
            SDK.Login(type);
        }

        public void Logout()
        {
            if (SDK != null) SDK.Logout();
        }

        public void Pay(int price, string orderId, string productId, ulong roleId, uint serverId)
        {
            if (SDK != null) SDK.Pay(price, orderId, productId, roleId, serverId);
        }

        public string GetSDKConfig(string type, string json)
        {
            return SDK != null ? SDK.GetSDKConfig(type, json) : "";
        }

        public bool CheckStatus(string type, string json)
        {
            return SDK == null || SDK.CheckStatus(type, json);
        }

        public void SendExtData(string type, string json)
        {
            if (SDK != null) SDK.SendExtData(type, json);
        }

        // ============================================================
        //  回调转发
        // ============================================================

        private void HandleSDKLogin(SDKLoginResult result)
        {
            XDebug.singleton.AddLog("[SDKService] 登录回调: ", result != null ? result.ToString() : "null");
            OnLoginResult?.Invoke(result);
        }

        private void HandleSDKPay(SDKPayResult result)
        {
            XDebug.singleton.AddLog("[SDKService] 支付回调: ", result != null ? result.ToString() : "null");
            OnPayResult?.Invoke(result);
        }

        private void HandleSDKLogout(string message)
        {
            XDebug.singleton.AddLog("[SDKService] 登出回调: ", message);
            OnLogout?.Invoke(message);
        }
    }
}
