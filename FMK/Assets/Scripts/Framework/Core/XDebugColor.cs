namespace NewFramework.Core
{
    /// <summary>
    /// 日志颜色分级。原版 XUtliPoolLib.XDebugColor。
    /// Green = Unity &lt;color=green&gt; 包裹；Yellow = LogWarning；Red = LogError（同时落 XFileLogger）。
    /// </summary>
    public enum XDebugColor
    {
        XDebug_None = 0,
        XDebug_Green,
        XDebug_Yellow,
        XDebug_Red,
    }
}
