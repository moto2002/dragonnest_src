using System;

namespace NewFramework.SDK
{
    /// <summary>
    /// 第三方登录方式。数值对齐原工程 ShowLoginViewWithType(int)：
    /// 0=游客，1=QQ，2=微信；Platform 表示 SDK 默认登录面板。
    /// </summary>
    public enum SDKLoginType
    {
        Guest = 0,
        QQ = 1,
        WeChat = 2,
        Platform = 3,
    }

    /// <summary>
    /// SDK 初始化参数。真实渠道接入时由打包配置注入 appId/appKey，
    /// 临时 Mock 实现直接使用代码里的默认值。
    /// </summary>
    [Serializable]
    public sealed class SDKConfig
    {
        public int AppId;
        public string AppKey = "";
        public string ChannelName = "Mock";

        /// <summary>原生回调接收对象名（Android/iOS 通过 SendMessage 回调到该 GameObject）。</summary>
        public string NotifyObjectName = "";

        public bool LogEnabled = true;
        public bool RechargeEnabled = true;

        // —— 原生 SDK 初始化参数（对齐原版 InitAndroidTencent 等特性）——
        public bool IsLongConnect;
        public int RechargeAmount;
        public string CloseRechargeAlertMsg = "";

        public bool IsOriPortrait = true;
        public bool IsOriLandscapeLeft;
        public bool IsOriLandscapeRight;
        public bool IsOriPortraitUpsideDown;
    }

    /// <summary>登录回调结果（对应原工程 LoginCallBack(string token)）。</summary>
    public sealed class SDKLoginResult
    {
        public bool Success;
        public string UserId = "";
        public string Token = "";
        public int ErrorCode;
        public string ErrorMessage = "";

        public static SDKLoginResult Ok(string userId, string token)
        {
            return new SDKLoginResult
            {
                Success = true,
                UserId = userId ?? "",
                Token = token ?? "",
            };
        }

        public static SDKLoginResult Fail(int code, string message)
        {
            return new SDKLoginResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message ?? "",
            };
        }

        public override string ToString()
        {
            return Success
                ? "OK user=" + UserId + " token=" + Token
                : "FAIL code=" + ErrorCode + " msg=" + ErrorMessage;
        }
    }

    /// <summary>支付回调结果（对应原工程 PayCallBack(string msg)）。</summary>
    public sealed class SDKPayResult
    {
        public bool Success;
        public string OrderId = "";
        public int ErrorCode;
        public string ErrorMessage = "";
        public string Raw = "";

        public static SDKPayResult Ok(string orderId, string raw = "")
        {
            return new SDKPayResult
            {
                Success = true,
                OrderId = orderId ?? "",
                Raw = raw ?? "",
            };
        }

        public static SDKPayResult Fail(int code, string message)
        {
            return new SDKPayResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message ?? "",
            };
        }

        public override string ToString()
        {
            return Success
                ? "OK order=" + OrderId
                : "FAIL code=" + ErrorCode + " msg=" + ErrorMessage;
        }
    }
}
