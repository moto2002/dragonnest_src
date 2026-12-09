namespace NewFramework.Platform
{
    /// <summary>
    /// 直播/广播接口。
    /// 原工程拼写为 IBroardcast（反编译错误），这里修正为 IBroadcast。
    /// </summary>
    public interface IBroadcast
    {
        bool IsBroadState();
        void SetAccount(int platf, string openid, string token);
        void StartLiveBroadcast(string title, string desc);
        void StopBroadcast();
        int GetState();
        void EnterHall();
        bool ShowCamera(bool show);
    }
}
