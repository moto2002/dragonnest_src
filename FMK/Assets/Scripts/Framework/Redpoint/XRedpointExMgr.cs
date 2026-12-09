using System.Collections.Generic;

namespace NewFramework.Redpoint
{
    /// <summary>
    /// 带等级禁显的扩展管理器（原版 XRedpointExMgr）：
    /// 某些系统在特定等级段不显示红点（例如未解锁的玩法）。
    /// </summary>
    public class XRedpointExMgr : XRedpointMgr, IRedpointExMgr
    {
        protected uint mCurrentLevel;

        /// <summary>系统 → 需要禁显的等级集合。</summary>
        protected readonly Dictionary<int, HashSet<uint>> mSysForbidLevelsDic =
            new Dictionary<int, HashSet<uint>>();

        public void SetCurrentLevel(uint level)
        {
            uint old = mCurrentLevel;
            if (level == old) return;
            mCurrentLevel = level;

            // 旧等级被禁显的系统要恢复，新等级被禁显的系统要隐藏
            foreach (var kv in mSysForbidLevelsDic)
            {
                if (kv.Value.Contains(old) || kv.Value.Contains(level))
                    _RefreshSysRedpointUI(kv.Key, _GetSysRedpointState(kv.Key));
            }
        }

        public void AddSysForbidLevels(int sys, uint level)
        {
            if (!mSysForbidLevelsDic.TryGetValue(sys, out HashSet<uint> levels))
            {
                levels = new HashSet<uint>();
                mSysForbidLevelsDic[sys] = levels;
            }

            if (levels.Add(level) && mCurrentLevel == level)
                _RefreshSysRedpointUI(sys, _GetSysRedpointState(sys));
        }

        public void RemoveSysForbidLevels(int sys, uint level)
        {
            if (!mSysForbidLevelsDic.TryGetValue(sys, out HashSet<uint> levels)) return;
            if (!levels.Remove(level)) return;

            if (levels.Count == 0) mSysForbidLevelsDic.Remove(sys);
            if (mCurrentLevel == level) _RefreshSysRedpointUI(sys, _GetSysRedpointState(sys));
        }

        protected override bool _ComputeDisplayState(int sys)
        {
            if (!base._ComputeDisplayState(sys)) return false;

            return !(mSysForbidLevelsDic.TryGetValue(sys, out HashSet<uint> levels) &&
                     levels.Contains(mCurrentLevel));
        }
    }
}
