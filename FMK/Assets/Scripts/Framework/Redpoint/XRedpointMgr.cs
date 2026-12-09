using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Redpoint
{
    /// <summary>
    /// 红点主管理器（原版 XRedpointMgr）：状态设置 + 父子传播 + UI 绑定。
    ///
    /// 传播规则：
    ///   child 变亮  → 所有 parent 直接变亮；
    ///   child 变暗  → 所有 parent 重算（还有其它亮着的 child 就保持亮）。
    ///
    /// 相对原版修正的两处（原版反编译逻辑缺陷）：
    ///   1. RecalculateRedPointSelfState 里遍历 children 的条件写反（原版 `array[num] == 0`），
    ///      导致移除关系后父节点永远重算不出 true；
    ///   2. 脏标记模式下 SetSysRedpointState 不向上传播，父节点会漏亮。
    /// </summary>
    public class XRedpointMgr : XRedpointForbidMgr, IRedpointMgr
    {
        protected struct RedpointUIEntry
        {
            public GameObject go;
            public SetRedpointUIHandler callback;
        }

        protected readonly Dictionary<int, RedpointUIEntry[]> mSysGameObjectListDic =
            new Dictionary<int, RedpointUIEntry[]>();

        // —— IXInterface（可注册进 InterfaceRegistry）——
        public bool Deprecated { get; set; }
        public void OnAttach() { }
        public void OnDetach() { }

        /// <summary>框架便利入口：各系统共享同一个红点管理器。</summary>
        public static XRedpointMgr Instance { get; private set; } = new XRedpointMgr();

        /// <summary>切号/重登时重置全局实例。</summary>
        public static void ResetInstance() => Instance = new XRedpointMgr();

        // ============================================================
        //  状态
        // ============================================================

        public void SetSysRedpointState(int sys, bool redpoint, bool bImmUpdateUI = true)
        {
            bool changed = !mSysRedpointStateDic.TryGetValue(sys, out bool old) || old != redpoint;
            mSysRedpointStateDic[sys] = redpoint;
            if (!changed) return;

            if (bImmUpdateUI)
            {
                _RefreshSysRedpointUI(sys, redpoint);
            }
            else
            {
                mDirtySysList.Add(sys);
            }

            // child 状态变化 → 向上传播（脏模式同样传播，只标脏不刷 UI）
            _RecalculateRedPointParentStates(sys, bImmUpdateUI);
        }

        /// <summary>公共查询：返回最终显示状态（已计入 forbid / 等级禁显）。</summary>
        public bool GetSysRedpointState(int sys) => _ComputeDisplayState(sys);

        /// <summary>纯逻辑状态（不含 forbid），业务判断“是否有新内容”时用这个。</summary>
        public bool GetSysRawRedpointState(int sys) => _GetSysRedpointState(sys);

        // ============================================================
        //  父子重算
        // ============================================================

        public override void RecalculateRedPointSelfState(int sys, bool bImmUpdateUI = true)
        {
            bool redpoint = false;

            if (mParentChildRelationDic.TryGetValue(sys, out int[] children))
            {
                for (int i = 0; i < children.Length && children[i] != NULL_ID; i++)
                {
                    if (_GetSysRedpointState(children[i]))
                    {
                        redpoint = true;
                        break;
                    }
                }
            }

            if (redpoint == _GetSysRedpointState(sys)) return;

            mSysRedpointStateDic[sys] = redpoint;
            if (bImmUpdateUI)
            {
                _RefreshSysRedpointUI(sys, redpoint);
                // 自身变化后，继续向上传播
                _RecalculateRedPointParentStates(sys, true);
            }
            else
            {
                mDirtySysList.Add(sys);
                _RecalculateRedPointParentStates(sys, false);
            }
        }

        /// <summary>把 child 的状态变化传播给所有 parent。</summary>
        protected void _RecalculateRedPointParentStates(int child, bool bImmUpdateUI)
        {
            if (!mChildParentRelationDic.TryGetValue(child, out int[] parents)) return;

            bool childState = _GetSysRedpointState(child);
            for (int i = 0; i < parents.Length && parents[i] != NULL_ID; i++)
            {
                if (parents[i] == child) continue;   // 防御自环

                if (childState)
                    SetSysRedpointState(parents[i], true, bImmUpdateUI);
                else
                    RecalculateRedPointSelfState(parents[i], bImmUpdateUI);
            }
        }

        public override void RefreshAllSysRedpoints()
        {
            // 复制一份，_RefreshSysRedpointUI 内部会 Remove
            var dirty = new List<int>(mDirtySysList);
            for (int i = 0; i < dirty.Count; i++)
                _RefreshSysRedpointUI(dirty[i], _GetSysRedpointState(dirty[i]));
            mDirtySysList.Clear();
        }

        // ============================================================
        //  UI 绑定
        // ============================================================

        public void AddSysRedpointUI(int sys, GameObject go, SetRedpointUIHandler callback = null)
        {
            if (go == null) return;

            if (mSysGameObjectListDic.TryGetValue(sys, out RedpointUIEntry[] array))
            {
                if (InsertEntry(ref array, go, callback)) mSysGameObjectListDic[sys] = array;
            }
            else
            {
                array = new RedpointUIEntry[4];
                array[0].go = go;
                array[0].callback = callback;
                mSysGameObjectListDic[sys] = array;
            }

            go.SetActive(_ComputeDisplayState(sys));
        }

        public void RemoveSysRedpointUI(int sys, GameObject go)
        {
            if (go == null) return;
            if (!mSysGameObjectListDic.TryGetValue(sys, out RedpointUIEntry[] array)) return;

            DeleteEntry(array, go);
        }

        public void RemoveAllSysRedpointsUI(int sys) => mSysGameObjectListDic.Remove(sys);

        public void ClearAllSysRedpointsUI() => mSysGameObjectListDic.Clear();

        /// <summary>最终是否显示：逻辑状态 && 未被 forbid。</summary>
        protected virtual bool _ComputeDisplayState(int sys)
        {
            return _GetSysRedpointState(sys) && !mForbidHashSet.Contains(sys);
        }

        protected override void _RefreshSysRedpointUI(int sys, bool redpoint)
        {
            bool display = _ComputeDisplayState(sys);

            if (mSysGameObjectListDic.TryGetValue(sys, out RedpointUIEntry[] array))
            {
                for (int i = 0; i < array.Length && array[i].go != null; i++)
                {
                    if (array[i].callback == null) array[i].go.SetActive(display);
                    else array[i].callback(array[i].go);
                }
            }

            mDirtySysList.Remove(sys);
        }

        // ============================================================
        //  稀疏数组工具（GameObject 版）
        // ============================================================

        private static bool InsertEntry(ref RedpointUIEntry[] array, GameObject go, SetRedpointUIHandler callback)
        {
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i].go == null || array[i].go == go)
                {
                    array[i].go = go;
                    array[i].callback = callback;
                    return false;
                }
            }

            var expanded = new RedpointUIEntry[array.Length << 1];
            array.CopyTo(expanded, 0);
            expanded[array.Length].go = go;
            expanded[array.Length].callback = callback;
            array = expanded;
            return true;
        }

        private static void DeleteEntry(RedpointUIEntry[] array, GameObject go)
        {
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i].go != go) continue;

                RedpointUIEntry last = default;
                for (int j = array.Length - 1; j > i; j--)
                {
                    if (array[j].go != null)
                    {
                        last = array[j];
                        array[j] = default;
                        break;
                    }
                }
                array[i] = last;
                return;
            }
        }
    }
}
