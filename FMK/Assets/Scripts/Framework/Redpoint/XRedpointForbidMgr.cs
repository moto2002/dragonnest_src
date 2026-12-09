using System.Collections.Generic;

namespace NewFramework.Redpoint
{
    /// <summary>
    /// 禁显集合（原版 XRedpointForbidMgr）：被 forbid 的系统“逻辑上仍亮”，但 UI 不显示。
    /// 典型场景：功能未开放、活动结束、引导中临时屏蔽。
    /// </summary>
    public abstract class XRedpointForbidMgr : XRedpointRelationMgr, IRedpointForbidMgr
    {
        protected readonly HashSet<int> mForbidHashSet = new HashSet<int>();

        public void AddForbid(int sys, bool bImmUpdateUI = true)
        {
            if (!mForbidHashSet.Add(sys)) return;

            if (bImmUpdateUI) _RefreshSysRedpointUI(sys, _GetSysRedpointState(sys));
            else mDirtySysList.Add(sys);
        }

        public void AddForbids(int[] systems, bool bImmUpdateUI = true)
        {
            if (systems == null || systems.Length == 0) return;

            for (int i = 0; i < systems.Length; i++)
            {
                if (!mForbidHashSet.Add(systems[i])) continue;
                if (bImmUpdateUI) _RefreshSysRedpointUI(systems[i], _GetSysRedpointState(systems[i]));
                else mDirtySysList.Add(systems[i]);
            }
        }

        public void RemoveForbid(int sys, bool bImmUpdateUI = true)
        {
            if (!mForbidHashSet.Remove(sys)) return;

            if (bImmUpdateUI) _RefreshSysRedpointUI(sys, _GetSysRedpointState(sys));
            else mDirtySysList.Add(sys);
        }

        public void RemoveForbids(int[] systems, bool bImmUpdateUI = true)
        {
            if (systems == null || systems.Length == 0) return;

            for (int i = 0; i < systems.Length; i++)
            {
                if (!mForbidHashSet.Remove(systems[i])) continue;
                if (bImmUpdateUI) _RefreshSysRedpointUI(systems[i], _GetSysRedpointState(systems[i]));
                else mDirtySysList.Add(systems[i]);
            }
        }

        public void ClearForbids(bool bImmUpdateUI = true)
        {
            foreach (int sys in mForbidHashSet)
            {
                if (bImmUpdateUI) _RefreshSysRedpointUI(sys, _GetSysRedpointState(sys));
                else mDirtySysList.Add(sys);
            }
            mForbidHashSet.Clear();
        }

        /// <summary>是否被禁显。</summary>
        public bool IsForbidden(int sys) => mForbidHashSet.Contains(sys);
    }
}
