using System;

namespace NewFramework.Update
{
    /// <summary>
    /// 更新状态机的阶段枚举。
    /// 对应反编译工程 XUpdater.eUPdatePhase（去掉原 xUP_ 前缀）。
    /// None 为初始态，Finish / Error 为终止态。
    /// </summary>
    public enum eUpdatePhase
    {
        None,
        Prepare,
        FetchVersion,
        LoadVersion,
        CompareVersion,
        DownLoadConfirm,
        DownLoadBundle,
        ShowVersion,
        LaunchGame,
        Ending,
        Finish,
        Error,
    }
}
