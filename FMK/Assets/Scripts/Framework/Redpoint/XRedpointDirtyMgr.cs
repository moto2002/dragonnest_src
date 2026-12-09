using System.Collections.Generic;

namespace NewFramework.Redpoint
{
    /// <summary>
    /// 红点状态存储 + 脏列表（原版 XRedpointDirtyMgr）。
    ///
    /// 为什么用「脏列表」：
    ///   红点变化往往成批发生（登录后拉取一堆系统状态）。立即刷 UI 会造成大量重复 SetActive；
    ///   标脏 + 帧末 RefreshAllSysRedpoints 可以合并刷新，减少 UI 抖动与 GC。
    /// </summary>
    public abstract class XRedpointDirtyMgr : IRedpointDirtyMgr
    {
        /// <summary>待刷新系统集合。</summary>
        protected readonly HashSet<int> mDirtySysList = new HashSet<int>();

        /// <summary>系统 → 红点逻辑状态。</summary>
        protected readonly Dictionary<int, bool> mSysRedpointStateDic = new Dictionary<int, bool>();

        public abstract void RecalculateRedPointSelfState(int sys, bool bImmUpdateUI = true);

        public abstract void RefreshAllSysRedpoints();

        protected abstract void _RefreshSysRedpointUI(int sys, bool redpoint);

        protected bool _GetSysRedpointState(int sys)
        {
            return mSysRedpointStateDic.TryGetValue(sys, out bool state) && state;
        }
    }
}
