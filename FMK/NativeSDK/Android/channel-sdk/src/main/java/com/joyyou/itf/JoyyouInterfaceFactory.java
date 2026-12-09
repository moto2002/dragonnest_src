package com.joyyou.itf;

import android.app.Activity;

import com.dragonnest.channel.ChannelPlatformImpl;

/**
 * 原工程 com.joyyou.itf.JoyyouInterfaceFactory 的占位实现。
 *
 * Unity 侧调用链：
 *   AndroidSDK.Call(...)
 *     → initInstance4BridgedCommonSDKPlatform(currentActivity)
 *     → GetStatic&lt;AndroidJavaObject&gt;("__ICommonSDKPlatform")
 *     → platform.Call("Login", type)
 *
 * 接入真实渠道时：
 *   1. 用渠道 SDK 实现替换 ChannelPlatformImpl；
 *   2. 保持本类的类名、静态字段名、init 方法名不变；
 *   3. 其他接口字段（__IDeviceInfomation 等）按需补 initInstance4Xxx。
 */
public final class JoyyouInterfaceFactory {

    /** Unity 通过这个静态字段取平台实现。 */
    public static ICommonSDKPlatform __ICommonSDKPlatform;

    private static ChannelPlatformImpl sImpl;

    private JoyyouInterfaceFactory() {
    }

    public static void initInstance4BridgedCommonSDKPlatform(Activity activity) {
        if (sImpl == null) {
            sImpl = new ChannelPlatformImpl(activity);
        }
        __ICommonSDKPlatform = sImpl;
    }

    // —— 以下为原版工厂的其余接口占位，当前 FMK 只用到 CommonPlatform ——

    public static void initInstance4DeviceInfomation(Activity activity) {
    }

    public static void initInstance4Statistical(Activity activity) {
    }

    public static void initInstance4GameRecord(Activity activity) {
    }

    public static void initInstance4Advertisement(Activity activity) {
    }
}
