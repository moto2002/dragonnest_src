#ifndef ChannelSDK_h
#define ChannelSDK_h

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/*
 * 原工程 ITPNative 约定的 iOS 导出函数，FMK IOSSdk 通过
 * [DllImport("__Internal")] 调用。
 *
 * 注意：C# 的 bool 在 P/Invoke 中默认按 4 字节 BOOL 传递，
 * 因此这里统一用 int32_t，避免 IL2CPP 下的参数错位。
 */
void _U3D_initSDK(int appId,
                  const char *appKey,
                  int32_t logEnable,
                  int32_t isLongConnect,
                  int32_t rechargeEnable,
                  int32_t rechargeAmount,
                  const char *closeRechargeAlertMsg,
                  const char *notificationObjectName,
                  int32_t isOriPortrait,
                  int32_t isOriLandscapeLeft,
                  int32_t isOriLandscapeRight,
                  int32_t isOriPortraitUpsideDown);

void _U3D_showLoginView(void);

void _U3D_showCenterView(void);

void _U3D_logout(void);

void _U3D_exchangeGoods(int price,
                        const char *billNo,
                        const char *billTitle,
                        const char *roleId,
                        int zoneId);

/*
 * 渠道外设监听器解析到按键后调用，例如：
 *   _DragonNestNotifyJoystick("A:1;JLXY:0.5,0.5");
 * Unity 侧落到 SDKCallbackReceiver.NotifyJoystick → IPeripheral.FeedMessage。
 */
void _DragonNestNotifyJoystick(const char *message);

#ifdef __cplusplus
}
#endif

#endif /* ChannelSDK_h */
