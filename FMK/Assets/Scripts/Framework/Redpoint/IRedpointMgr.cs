using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Redpoint
{
    /// <summary>红点 UI 刷新回调：由业务决定怎么表现（SetActive 或播放动画）。</summary>
    public delegate void SetRedpointUIHandler(GameObject go);

    /// <summary>
    /// 脏标记与状态存储（原版 XRedpointDirtyMgr 的接口部分）。
    /// </summary>
    public interface IRedpointDirtyMgr
    {
        /// <summary>重算某个系统自身的红点（其子节点任一为 true 则为 true）。</summary>
        void RecalculateRedPointSelfState(int sys, bool bImmUpdateUI = true);

        /// <summary>把脏列表里的系统一次性刷新到 UI。</summary>
        void RefreshAllSysRedpoints();
    }

    /// <summary>
    /// 父子关系（原版 IXRedpointRelationMgr）：
    ///   child 亮 → 所有 parent 亮；child 全灭 → parent 重算。
    /// </summary>
    public interface IRedpointRelationMgr
    {
        void AddRelation(int child, int parent, bool bImmUpdateUI = false);
        void AddRelations(int child, int[] parents, bool bImmUpdateUI = false);
        void RemoveRelation(int child, int parent, bool bImmUpdateUI = false);
        void RemoveRelations(int child, int[] parents, bool bImmUpdateUI = false);
        void RemoveAllRelations(int child, bool bImmUpdateUI = false);
        void ClearAllRelations(bool bImmUpdateUI = false);
    }

    /// <summary>
    /// 禁显控制（原版 IXRedpointForbidMgr）：被 forbid 的系统即使状态为 true 也不显示。
    /// </summary>
    public interface IRedpointForbidMgr
    {
        void AddForbid(int sys, bool bImmUpdateUI = true);
        void AddForbids(int[] systems, bool bImmUpdateUI = true);
        void RemoveForbid(int sys, bool bImmUpdateUI = true);
        void RemoveForbids(int[] systems, bool bImmUpdateUI = true);
        void ClearForbids(bool bImmUpdateUI = true);
    }

    /// <summary>
    /// 红点主管理器（原版 IXRedpointMgr）：状态 + UI 绑定。
    /// </summary>
    public interface IRedpointMgr : IRedpointRelationMgr, IRedpointForbidMgr, IXInterface
    {
        void AddSysRedpointUI(int sys, GameObject go, SetRedpointUIHandler callback = null);
        void RemoveSysRedpointUI(int sys, GameObject go);
        void RemoveAllSysRedpointsUI(int sys);
        void ClearAllSysRedpointsUI();

        void SetSysRedpointState(int sys, bool redpoint, bool bImmUpdateUI = true);

        /// <summary>查询显示状态（已计入 forbid）。</summary>
        bool GetSysRedpointState(int sys);
    }

    /// <summary>
    /// 带等级禁显的扩展接口（原版 IXRedpointExMgr）。
    /// </summary>
    public interface IRedpointExMgr : IRedpointMgr
    {
        void SetCurrentLevel(uint level);
        void AddSysForbidLevels(int sys, uint level);
        void RemoveSysForbidLevels(int sys, uint level);
    }
}
