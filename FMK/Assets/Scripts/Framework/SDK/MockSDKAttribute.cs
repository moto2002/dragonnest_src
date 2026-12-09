using NewFramework.Core;
using NewFramework.Platform;

namespace NewFramework.SDK
{
    /// <summary>
    /// 临时测试渠道标记。挂在 <see cref="MockSDK"/> 上，让 ChannelScan
    /// 能像扫描真实渠道一样扫描到 NAME="Mock" 的渠道，验证渠道发现链路。
    ///
    /// 接入真实渠道时，把本类替换为对应的 InitXXXAttribute 派生类即可。
    /// </summary>
    public sealed class MockSDKAttribute : JoyYouSDKAttribute
    {
        public override string NAME => "Mock";

        public MockSDKAttribute()
            : base(
                appId: 1000,
                appKey: "mock_app_key",
                noficationObjectName: "MockSDKBridge",
                isLongConnect: false,
                rechargeEnable: true,
                rechargeAmount: 0,
                closeRechargeAlertMsg: "",
                isOriPortrait: true,
                isOriLandscapeLeft: false,
                isOriLandscapeRight: false,
                isOriPortraitUpsideDown: false,
                logEnable: true)
        {
        }

        public override void InitSDK()
        {
            XDebug.singleton.AddLog("[MockSDK] InitSDK channel=", NAME);
        }
    }
}
