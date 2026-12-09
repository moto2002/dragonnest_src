#import "ChannelSDK.h"

#import <Foundation/Foundation.h>
#include <stdarg.h>
#include <string.h>

/*
 * 渠道 iOS 插件占位实现。
 *
 * 编译方式：把 ChannelSDK.h / ChannelSDK.mm 放进 Assets/Plugins/iOS/，
 * Unity 构建 Xcode 工程时会自动加入编译（也可运行 copy-to-unity.ps1）。
 *
 * 行为：
 *   _U3D_showLoginView   → 300ms 后 UnitySendMessage("LoginCallBack", "placeholder_ios_<时间戳>")
 *   _U3D_exchangeGoods   → 300ms 后 UnitySendMessage("PayCallBack", "{...}")
 *   _U3D_logout          → UnitySendMessage("LogoutCallBack", ...)
 *   _U3D_showCenterView  → UnitySendMessage("UserViewClosedCallBack", ...)
 *   _DragonNestNotifyJoystick → UnitySendMessage("NotifyJoystick", msg)
 *
 * 日志过滤：Xcode 控制台搜索 "[ChannelSDK]"
 */

extern void UnitySendMessage(const char *obj, const char *method, const char *msg);

static NSString *DNNotifyObject = @"SDKCallback";
static BOOL DNLogEnabled = YES;

static void DNLog(NSString *format, ...)
{
    if (!DNLogEnabled || format == nil) {
        return;
    }

    va_list args;
    va_start(args, format);
    NSString *message = [[NSString alloc] initWithFormat:format arguments:args];
    va_end(args);
    NSLog(@"[ChannelSDK] %@", message);
}

static void DNSend(const char *method, NSString *message)
{
    if (DNNotifyObject.length == 0) {
        return;
    }

    NSString *payload = message != nil ? message : @"";
    // UnitySendMessage 必须在主线程调用
    dispatch_async(dispatch_get_main_queue(), ^{
        UnitySendMessage([DNNotifyObject UTF8String], method, [payload UTF8String]);
    });
}

static NSString *DNMakeToken(void)
{
    long long ms = (long long)([[NSDate date] timeIntervalSince1970] * 1000.0);
    return [NSString stringWithFormat:@"placeholder_ios_%lld", ms];
}

static void DNSendLoginAfterDelay(void)
{
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.3 * NSEC_PER_SEC)),
                   dispatch_get_main_queue(), ^{
        NSString *token = DNMakeToken();
        DNLog(@"模拟登录成功 token=%@", token);
        UnitySendMessage([DNNotifyObject UTF8String], "LoginCallBack", [token UTF8String]);
    });
}

// ============================================================
//  原版 ITPNative 导出函数
// ============================================================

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
                  int32_t isOriPortraitUpsideDown)
{
    DNLogEnabled = logEnable != 0;

    if (notificationObjectName != NULL) {
        DNNotifyObject = [NSString stringWithUTF8String:notificationObjectName];
    }
    if (DNNotifyObject.length == 0) {
        DNNotifyObject = @"SDKCallback";
    }

    DNLog(@"Init appId=%d longConnect=%d recharge=%d/%d orientation=%d/%d/%d/%d notify=%@",
          appId, isLongConnect, rechargeEnable, rechargeAmount,
          isOriPortrait, isOriLandscapeLeft, isOriLandscapeRight, isOriPortraitUpsideDown,
          DNNotifyObject);

    if (appKey != NULL) {
        DNLog(@"appKey length=%lu", (unsigned long)strlen(appKey));
    }
    if (closeRechargeAlertMsg != NULL) {
        DNLog(@"closeRechargeAlertMsg=%@", [NSString stringWithUTF8String:closeRechargeAlertMsg]);
    }
}

void _U3D_showLoginView(void)
{
    DNLog(@"showLoginView（占位：模拟登录成功）");
    DNSendLoginAfterDelay();
}

void _U3D_showCenterView(void)
{
    DNLog(@"showCenterView");
    DNSend("UserViewClosedCallBack", @"placeholder user center closed");
}

void _U3D_logout(void)
{
    DNLog(@"logout");
    DNSend("LogoutCallBack", @"placeholder logout");
}

void _U3D_exchangeGoods(int price,
                        const char *billNo,
                        const char *billTitle,
                        const char *roleId,
                        int zoneId)
{
    NSString *orderId = billNo != NULL ? [NSString stringWithUTF8String:billNo] : @"";
    DNLog(@"exchangeGoods price=%d order=%@ title=%@ role=%@ zone=%d",
          price,
          orderId,
          billTitle != NULL ? [NSString stringWithUTF8String:billTitle] : @"",
          roleId != NULL ? [NSString stringWithUTF8String:roleId] : @"",
          zoneId);

    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.3 * NSEC_PER_SEC)),
                   dispatch_get_main_queue(), ^{
        NSString *json = @"{\"code\":0,\"orderId\":\"placeholder_ios_order\"}";
        UnitySendMessage([DNNotifyObject UTF8String], "PayCallBack", [json UTF8String]);
    });
}

// ============================================================
//  手柄透传
// ============================================================

void _DragonNestNotifyJoystick(const char *message)
{
    if (message == NULL) {
        return;
    }
    DNSend("NotifyJoystick", [NSString stringWithUTF8String:message]);
}
