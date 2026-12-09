package com.joyyou.itf;

/**
 * Unity 侧 AndroidSDK 依赖的平台接口（对应原工程 JoyYouInterfaceFactory 的
 * __ICommonSDKPlatform 静态字段）。
 *
 * 方法签名必须与 FMK/Assets/Scripts/Framework/SDK/AndroidSDK.cs 的 JNI 调用严格一致：
 *   Init / Login(int) / Login(String,String,String) / Logout / PayGoods /
 *   ShowUserCentered / Release / SendGameExtData / CheckStatus / GetSDKConfig / ShowFloatToolkit
 *
 * 原生回调通过 UnityPlayer.UnitySendMessage 发到 SDKConfig.NotifyObjectName：
 *   LoginCallBack / LogoutCallBack / PayCallBack / UserViewClosedCallBack / NotifyJoystick
 */
public interface ICommonSDKPlatform {

    void Init(int appId,
              String appKey,
              boolean logEnable,
              boolean isLongConnect,
              boolean rechargeEnable,
              int rechargeAmount,
              String closeRechargeAlertMsg,
              String notificationObjectName,
              boolean isOriPortrait,
              boolean isOriLandscapeLeft,
              boolean isOriLandscapeRight,
              boolean isOriPortraitUpsideDown);

    /** 原版 ShowLoginViewWithType：0=游客，1=QQ，2=微信。 */
    void Login(int type);

    /** 原版 ShowLoginView：Login(null, "", "")。 */
    void Login(String openId, String token, String extra);

    void Logout();

    void PayGoods(int price, String billNo, String billTitle, String roleId, int zoneId);

    void ShowUserCentered();

    /** 原版 QuitGame 走 Release。 */
    void Release();

    void SendGameExtData(String type, String json);

    boolean CheckStatus(String type, String json);

    String GetSDKConfig(String type, String json);

    void ShowFloatToolkit(boolean visible, double x, double y);
}
