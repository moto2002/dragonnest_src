using System;

namespace NewFramework.Platform
{
    /// <summary>
    /// 腾讯 Android 渠道的具体 JoyYouSDKAttribute 子类。
    /// 对应原工程 Assets.SDK.InitAndroidTencentAttribute。
    /// 构造函数接收 QQ / 微信 / MSDK / Midas 等腾讯 SDK 参数，
    /// 然后把它们拼接成一个 __JOYYOU__ 分隔的字符串交给基类 appKey。
    /// </summary>
    public sealed class InitAndroidTencentAttribute : JoyYouSDKAttribute
    {
        public override string NAME => "__Android_Tencent__";

        public InitAndroidTencentAttribute(
            int qqAppId,
            string qqAppKey,
            string weixinAppId,
            string midasId,
            string msdkKey,
            string notifyObjName,
            string url4cb,
            bool isOriPortrait,
            bool isOriLandscapeLeft,
            bool isOriLandscapeRight,
            bool isOriPortraitUpsideDown,
            bool logEnable)
            : base(
                appId: 0,
                appKey: string.Concat(qqAppId, "__JOYYOU__", qqAppKey, "__JOYYOU__", weixinAppId, "__JOYYOU__", msdkKey, "__JOYYOU__", midasId),
                noficationObjectName: notifyObjName,
                isLongConnect: true,
                rechargeEnable: true,
                rechargeAmount: 0,
                closeRechargeAlertMsg: url4cb,
                isOriPortrait: isOriPortrait,
                isOriLandscapeLeft: isOriLandscapeLeft,
                isOriLandscapeRight: isOriLandscapeRight,
                isOriPortraitUpsideDown: isOriPortraitUpsideDown,
                logEnable: logEnable)
        {
        }
    }
}
