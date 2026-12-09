using System;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// 临时测试 SDK：不依赖任何原生库，完整走通
    /// 初始化 → 登录（异步回调）→ 支付（异步回调）→ 登出 → 透传数据 的链路。
    ///
    /// 用途：
    ///   1. 没有正式渠道 SDK 时，业务可以先按真实时序联调；
    ///   2. 通过 FailNextLogin / FailNextPay 注入失败分支，验证错误提示；
    ///   3. 正式接入时新增 XXXSDK : ISDK，Bootstrap 换一行注册即可。
    /// </summary>
    [MockSDK]
    public sealed class MockSDK : ISDK
    {
        /// <summary>模拟登录耗时（秒）。</summary>
        public float LoginDelay = 0.2f;

        /// <summary>模拟支付耗时（秒）。</summary>
        public float PayDelay = 0.2f;

        /// <summary>下一次登录返回失败（测试错误分支），触发后自动复位。</summary>
        public bool FailNextLogin;

        /// <summary>下一次支付返回失败（测试错误分支），触发后自动复位。</summary>
        public bool FailNextPay;

        private uint _loginTick;
        private uint _payTick;
        private SDKLoginType _pendingLoginType;
        private string _pendingOrderId = "";

        public bool Deprecated { get; set; }
        public bool IsInitialized { get; private set; }
        public SDKConfig Config { get; private set; }

        public event Action<SDKLoginResult> OnLoginResult;
        public event Action<string> OnLogout;
        public event Action<SDKPayResult> OnPayResult;
        public event Action<string> OnUserViewClosed;

        public void OnAttach() { }
        public void OnDetach() => Shutdown();

        // ============================================================
        //  生命周期
        // ============================================================

        public void Init(SDKConfig config)
        {
            Config = config ?? new SDKConfig();
            IsInitialized = true;
            Log("Init channel=" + Config.ChannelName + " appId=" + Config.AppId);
        }

        public void Shutdown()
        {
            CancelPending();

            if (IsInitialized) Log("Shutdown");
            IsInitialized = false;
        }

        // ============================================================
        //  账号
        // ============================================================

        public void Login(SDKLoginType type)
        {
            if (!IsInitialized)
            {
                RaiseLogin(SDKLoginResult.Fail(-1, "SDK 尚未初始化"));
                return;
            }
            if (_loginTick != 0)
            {
                Log("登录进行中，忽略重复请求");
                return;
            }

            _pendingLoginType = type;
            Log("Login type=" + type);

            if (LoginDelay <= 0f)
            {
                CompleteLogin();
                return;
            }
            _loginTick = TickManager.singleton.Register(delegate (float dt) { CompleteLogin(); }, 0, LoginDelay);
        }

        public void Logout()
        {
            if (!IsInitialized) return;
            Log("Logout");
            OnLogout?.Invoke("mock logout");
        }

        private void CompleteLogin()
        {
            if (_loginTick != 0)
            {
                TickManager.singleton.Unregister(_loginTick);
                _loginTick = 0;
            }

            if (FailNextLogin)
            {
                FailNextLogin = false;
                RaiseLogin(SDKLoginResult.Fail(1001, "Mock SDK 登录失败（测试注入）"));
                return;
            }

            // 临时 token 直接用 account 形式，方便本地 DevLoginServer 直接接受
            string prefix = _pendingLoginType.ToString().ToLowerInvariant();
            string account = prefix + "10001";
            SDKLoginResult result = SDKLoginResult.Ok(account, account);
            Log("Login success → " + result);
            RaiseLogin(result);
        }

        // ============================================================
        //  支付 / 用户中心
        // ============================================================

        public void Pay(int price, string orderId, string productId, ulong roleId, uint serverId)
        {
            if (!IsInitialized)
            {
                RaisePay(SDKPayResult.Fail(-1, "SDK 尚未初始化"));
                return;
            }
            if (_payTick != 0)
            {
                Log("支付进行中，忽略重复请求");
                return;
            }

            _pendingOrderId = string.IsNullOrEmpty(orderId)
                ? "mock_order_" + Environment.TickCount
                : orderId;
            Log("Pay price=" + price + " order=" + _pendingOrderId +
                " product=" + productId + " role=" + roleId + " server=" + serverId);

            if (PayDelay <= 0f)
            {
                CompletePay();
                return;
            }
            _payTick = TickManager.singleton.Register(delegate (float dt) { CompletePay(); }, 0, PayDelay);
        }

        public void ShowCenter()
        {
            Log("ShowCenter");
            OnUserViewClosed?.Invoke("mock user center closed");
        }

        public void QuitGame(string param)
        {
            Log("QuitGame param=" + param);
        }

        private void CompletePay()
        {
            if (_payTick != 0)
            {
                TickManager.singleton.Unregister(_payTick);
                _payTick = 0;
            }

            if (FailNextPay)
            {
                FailNextPay = false;
                RaisePay(SDKPayResult.Fail(2001, "Mock SDK 支付失败（测试注入）"));
                return;
            }

            SDKPayResult result = SDKPayResult.Ok(_pendingOrderId, "mock_receipt");
            Log("Pay success → " + result);
            RaisePay(result);
        }

        // ============================================================
        //  渠道扩展
        // ============================================================

        public void SendExtData(string type, string json)
        {
            Log("SendExtData type=" + type + " json=" + json);
        }

        public bool CheckStatus(string type, string json)
        {
            // Mock 渠道：微信视为已安装，其余状态一律 true
            if (type == "Weixin_Installed") return true;
            return true;
        }

        public string GetSDKConfig(string type, string json)
        {
            switch (type)
            {
                case "get_channel_id":
                    return string.IsNullOrEmpty(Config?.ChannelName) ? "Mock" : Config.ChannelName;
                case "get_battery_level":
                    return "1.0";
                case "get_payment_bill":
                    return "mock_bill_" + Environment.TickCount;
                default:
                    return "";
            }
        }

        public void ShowFloatToolkit(bool visible, double x, double y)
        {
            Log("ShowFloatToolkit visible=" + visible + " x=" + x + " y=" + y);
        }

        // ============================================================
        //  内部
        // ============================================================

        private void CancelPending()
        {
            if (_loginTick != 0)
            {
                TickManager.singleton.Unregister(_loginTick);
                _loginTick = 0;
            }
            if (_payTick != 0)
            {
                TickManager.singleton.Unregister(_payTick);
                _payTick = 0;
            }
        }

        private void RaiseLogin(SDKLoginResult result)
        {
            try { OnLoginResult?.Invoke(result); }
            catch (Exception ex) { XDebug.singleton.AddErrorLog("[MockSDK] OnLoginResult 回调异常: ", ex.Message); }
        }

        private void RaisePay(SDKPayResult result)
        {
            try { OnPayResult?.Invoke(result); }
            catch (Exception ex) { XDebug.singleton.AddErrorLog("[MockSDK] OnPayResult 回调异常: ", ex.Message); }
        }

        private void Log(string message)
        {
            if (Config != null && !Config.LogEnabled) return;
            XDebug.singleton.AddLog("[MockSDK] ", message);
        }
    }
}
