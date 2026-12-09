using UnityEngine;

namespace NewFramework.AI
{
    /// <summary>通用 AI 状态（与具体项目战斗内核解耦）。</summary>
    public enum XAIBrainState
    {
        Idle = 0,
        Alert = 1,
        Chase = 2,
        Cast = 3,
        Stagger = 4,
        Dead = 5,
    }

    /// <summary>
    /// AI 行为宿主契约：BD Task 只依赖本接口，不依赖具体战斗实体/表现层。
    /// 项目侧用适配组件实现（如 XDungeonEnemyAgent），换项目时只需重写适配器。
    /// </summary>
    public interface IXAIBrainHost
    {
        XAIBrainState State { get; }

        bool IsDead { get; }
        bool IsStaggered { get; }
        bool ExternalBusy { get; }
        bool IsCasting { get; }
        bool HasTarget { get; }
        bool HasToken { get; }
        bool GapReady { get; }
        bool HasUsableSkill { get; }
        bool NeedsRetreat { get; }
        bool ShouldMove { get; }
        bool CanDetect { get; }
        bool AlertReady { get; }
        bool LosingTarget { get; }
        float DistanceToTarget { get; }

        void RequestToken();
        void ReleaseToken();
        void EnterAlert();
        void EnterChase();
        void Stop();
        void FaceTarget();
        void MoveToSlot();
        void Retreat();
        bool TryCastBest();
    }

    /// <summary>
    /// 群体协调契约（攻击令牌 / 站位槽）。由 XEnemyGroupDirector 统一仲裁，
    /// 不关心成员是旧 brain 还是 BD agent，便于影子对比与逐步迁移。
    /// </summary>
    public interface IXAIGroupMember
    {
        /// <summary>仅死亡（站位环只排除死亡成员；Idle/Alert 仍占位）。</summary>
        bool IsDead { get; }

        /// <summary>死亡或未进入战斗（令牌申请时排除）。</summary>
        bool IsDeadOrIdle { get; }
        bool IsStaggered { get; }
        bool IsCasting { get; }
        bool HasToken { get; }
        bool AttackRequested { get; }
        bool IsRanged { get; }
        float PreferredRange { get; }
        float DistanceToTarget { get; }
        Vector3 SlotOffset { get; set; }

        void SetAttackToken(bool granted);
    }
}
