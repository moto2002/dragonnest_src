package com.dragonnest.channel;

import android.app.Activity;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;

import com.joyyou.itf.ICommonSDKPlatform;
import com.unity3d.player.UnityPlayer;

/**
 * 渠道平台占位实现：不依赖真实渠道 SDK，只演示"Unity ↔ 原生"的完整回调闭环。
 *
 * 行为：
 *   - Login  → 300ms 后回调 LoginCallBack("placeholder_android_<时间戳>")
 *   - PayGoods → 300ms 后回调 PayCallBack({"code":0,...})
 *   - Logout / ShowUserCentered / Release 同步打日志并按需回调
 *   - CheckStatus / GetSDKConfig 返回可用的模拟值
 *   - notifyJoystick(msg) 供渠道手柄监听器把 "A:1;JLXY:0.5,0.5" 透传给 Unity
 *
 * 真机日志过滤：adb logcat -s ChannelSDK
 */
public class ChannelPlatformImpl implements ICommonSDKPlatform {

    private static final String TAG = "ChannelSDK";
    private static final long CALLBACK_DELAY_MS = 300L;

    /** UnitySendMessage 的目标对象名，由 Init 注入。 */
    private static String sNotifyObject = "SDKCallback";

    private final Activity activity;

    public ChannelPlatformImpl(Activity activity) {
        this.activity = activity;
    }

    // ============================================================
    //  初始化
    // ============================================================

    @Override
    public void Init(int appId,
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
                     boolean isOriPortraitUpsideDown) {
        if (notificationObjectName != null && notificationObjectName.length() > 0) {
            sNotifyObject = notificationObjectName;
        }
        Log.i(TAG, "Init appId=" + appId
                + " logEnable=" + logEnable
                + " longConnect=" + isLongConnect
                + " recharge=" + rechargeEnable + "/" + rechargeAmount
                + " orientation=" + isOriPortrait + "/" + isOriLandscapeLeft
                + "/" + isOriLandscapeRight + "/" + isOriPortraitUpsideDown
                + " notify=" + sNotifyObject);
    }

    // ============================================================
    //  账号
    // ============================================================

    @Override
    public void Login(int type) {
        Log.i(TAG, "Login type=" + type + "（占位：模拟登录成功）");
        simulateLogin();
    }

    @Override
    public void Login(String openId, String token, String extra) {
        Log.i(TAG, "Login openId=" + openId + "（占位：模拟登录成功）");
        simulateLogin();
    }

    private void simulateLogin() {
        new Handler(Looper.getMainLooper()).postDelayed(new Runnable() {
            @Override
            public void run() {
                String token = "placeholder_android_" + System.currentTimeMillis();
                sendToUnity("LoginCallBack", token);
            }
        }, CALLBACK_DELAY_MS);
    }

    @Override
    public void Logout() {
        Log.i(TAG, "Logout");
        sendToUnity("LogoutCallBack", "placeholder logout");
    }

    // ============================================================
    //  支付 / 用户中心
    // ============================================================

    @Override
    public void PayGoods(int price, String billNo, String billTitle, String roleId, int zoneId) {
        Log.i(TAG, "PayGoods price=" + price + " billNo=" + billNo
                + " title=" + billTitle + " role=" + roleId + " zone=" + zoneId);
        new Handler(Looper.getMainLooper()).postDelayed(new Runnable() {
            @Override
            public void run() {
                String json = "{\"code\":0,\"orderId\":\"placeholder_android_order\"}";
                sendToUnity("PayCallBack", json);
            }
        }, CALLBACK_DELAY_MS);
    }

    @Override
    public void ShowUserCentered() {
        Log.i(TAG, "ShowUserCentered");
        sendToUnity("UserViewClosedCallBack", "placeholder user center closed");
    }

    @Override
    public void Release() {
        Log.i(TAG, "Release");
    }

    // ============================================================
    //  渠道扩展
    // ============================================================

    @Override
    public void SendGameExtData(String type, String json) {
        Log.i(TAG, "SendGameExtData type=" + type + " json=" + json);
    }

    @Override
    public boolean CheckStatus(String type, String json) {
        Log.i(TAG, "CheckStatus type=" + type);
        return true;
    }

    @Override
    public String GetSDKConfig(String type, String json) {
        if ("get_channel_id".equals(type)) {
            return "Android_Placeholder";
        }
        if ("get_battery_level".equals(type)) {
            return "1.0";
        }
        if ("get_payment_bill".equals(type)) {
            return "placeholder_bill_" + System.currentTimeMillis();
        }
        return "";
    }

    @Override
    public void ShowFloatToolkit(boolean visible, double x, double y) {
        Log.i(TAG, "ShowFloatToolkit visible=" + visible + " x=" + x + " y=" + y);
    }

    // ============================================================
    //  手柄透传（供渠道外设监听调用）
    // ============================================================

    /** 渠道手柄监听器解析到按键后调用，例如 notifyJoystick("A:1;JLXY:0.5,0.5")。 */
    public static void notifyJoystick(String message) {
        sendToUnity("NotifyJoystick", message);
    }

    // ============================================================
    //  Unity 回调
    // ============================================================

    private static void sendToUnity(final String method, final String message) {
        new Handler(Looper.getMainLooper()).post(new Runnable() {
            @Override
            public void run() {
                try {
                    UnityPlayer.UnitySendMessage(sNotifyObject, method, message == null ? "" : message);
                } catch (Throwable t) {
                    Log.e(TAG, "UnitySendMessage failed: " + method, t);
                }
            }
        });
    }
}
