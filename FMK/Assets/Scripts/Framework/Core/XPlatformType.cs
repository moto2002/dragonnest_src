namespace NewFramework.Core
{
    /// <summary>
    /// 平台类型枚举。原版 XUtliPoolLib.XPlatformType。
    /// IPlatform.PlatformType 返回这个；Unity 运行时用 RuntimePlatform 转换。
    /// </summary>
    public enum XPlatformType
    {
        IOS = 0,
        Android = 1,
        Standalone = 2,
    }
}
