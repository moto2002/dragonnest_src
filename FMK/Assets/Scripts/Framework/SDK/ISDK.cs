using System;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// 第三方渠道 SDK 抽象（对应原工程 I3RDPlatformSDK / I3RDPlatformSDKEX 的收口）。
    ///
    /// 设计原则：
    ///   1. 框架层只依赖本接口，不引用任何渠道程序集；
    ///   2. 接入真实 SDK 时新增一个实现，在 Bootstrap 里替换注册即可；
    ///   3. 登录/支付结果通过事件异步回传，业务层不阻塞主线程；
    ///   4. 原工程里散落在 JoyYouSDK 的扩展能力（透传数据、配置查询、浮窗）统一放在这里。
    /// </summary>
    public interface ISDK : IXInterface
    {
        bool IsInitialized { get; }
        SDKConfig Config { get; }

        /// <summary>登录结果（成功带 token，业务拿 token 去登录服务器）。</summary>
        event Action<SDKLoginResult> OnLoginResult;

        /// <summary>登出回调（账号被踢、用户主动退出等）。</summary>
        event Action<string> OnLogout;

        /// <summary>支付结果。</summary>
        event Action<SDKPayResult> OnPayResult;

        /// <summary>用户中心关闭等需要业务透传的消息。</summary>
        event Action<string> OnUserViewClosed;

        void Init(SDKConfig config);
        void Shutdown();

        // —— 账号 ——
        void Login(SDKLoginType type);
        void Logout();

        // —— 支付 / 用户中心 ——
        void Pay(int price, string orderId, string productId, ulong roleId, uint serverId);
        void ShowCenter();
        void QuitGame(string param);

        // —— 渠道扩展（原 I3RDPlatformSDKEX）——
        void SendExtData(string type, string json);
        bool CheckStatus(string type, string json);
        string GetSDKConfig(string type, string json);
        void ShowFloatToolkit(bool visible, double x, double y);
    }
}
