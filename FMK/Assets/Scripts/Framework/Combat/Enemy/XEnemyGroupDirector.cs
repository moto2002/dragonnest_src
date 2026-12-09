using System.Collections.Generic;
using NewFramework.AI;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 敌人群体协调（S2）：攻击令牌错峰 + 近战/远程站位环。纯 C#，不操作 GameObject。
    /// 成员通过 <see cref="IXAIGroupMember"/> 接入，旧 brain 与 BD agent 可共用同一仲裁器
    /// （便于影子对比与逐步迁移）。
    /// </summary>
    public sealed class XEnemyGroupDirector
    {
        private readonly List<IXAIGroupMember> _members = new List<IXAIGroupMember>();
        private float _sinceLastGrant = 999f;

        /// <summary>同时出手上限（D3 默认 2）。</summary>
        public int MaxConcurrentAttackers = 2;

        /// <summary>两次发放令牌的最小时间差（秒）。</summary>
        public float MinStartGap = 0.3f;

        public IReadOnlyList<IXAIGroupMember> Brains => _members;

        public void Register(IXAIGroupMember member)
        {
            if (member == null || _members.Contains(member)) return;
            _members.Add(member);
        }

        public void Unregister(IXAIGroupMember member)
        {
            if (member == null) return;
            _members.Remove(member);
            if (member.HasToken) member.SetAttackToken(false);
        }

        public bool HasToken(IXAIGroupMember member)
        {
            return member != null && member.HasToken;
        }

        /// <summary>站位偏移：同组（近战/远程分开）按序号均分圆周；远程偏后 90°。</summary>
        public Vector3 GetSlotOffset(IXAIGroupMember member)
        {
            if (member == null) return Vector3.zero;

            int meleeIndex = -1, meleeCount = 0, rangedIndex = -1, rangedCount = 0;
            for (int i = 0; i < _members.Count; i++)
            {
                IXAIGroupMember b = _members[i];
                if (b == null || b.IsDead) continue;
                if (b.IsRanged)
                {
                    if (ReferenceEquals(b, member)) rangedIndex = rangedCount;
                    rangedCount++;
                }
                else
                {
                    if (ReferenceEquals(b, member)) meleeIndex = meleeCount;
                    meleeCount++;
                }
            }

            bool rangedSelf = member.IsRanged;
            int index = rangedSelf ? rangedIndex : meleeIndex;
            int count = rangedSelf ? rangedCount : meleeCount;
            if (index < 0 || count <= 0) return Vector3.zero;

            float angle = 2f * Mathf.PI * index / count + (rangedSelf ? Mathf.PI * 0.5f : 0f);
            float radius = member.PreferredRange;
            return new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }

        /// <summary>每帧统一发放/回收令牌（请求来自上一帧，最多 1 帧延迟）。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            _sinceLastGrant += deltaTime;

            // 1) 站位槽重排（死亡自动退出）
            for (int i = 0; i < _members.Count; i++)
            {
                IXAIGroupMember b = _members[i];
                if (b != null) b.SlotOffset = GetSlotOffset(b);
            }

            // 2) 回收：未施法且不再申请 → 归还令牌
            int active = 0;
            for (int i = 0; i < _members.Count; i++)
            {
                IXAIGroupMember b = _members[i];
                if (b == null) continue;
                if (!b.HasToken) continue;
                if (!b.IsCasting && !b.AttackRequested) b.SetAttackToken(false);
                else active++;
            }
            if (active >= MaxConcurrentAttackers) return;

            // 3) 收集申请，按距离目标由近到远
            var requests = new List<IXAIGroupMember>();
            for (int i = 0; i < _members.Count; i++)
            {
                IXAIGroupMember b = _members[i];
                if (b == null || b.HasToken || !b.AttackRequested) continue;
                if (b.IsDeadOrIdle) continue;
                requests.Add(b);
            }
            requests.Sort((a, b) => a.DistanceToTarget.CompareTo(b.DistanceToTarget));

            // 4) 发放：受并发上限与最小错峰间隔约束
            for (int i = 0; i < requests.Count && active < MaxConcurrentAttackers; i++)
            {
                if (_sinceLastGrant < MinStartGap) break;
                requests[i].SetAttackToken(true);
                active++;
                _sinceLastGrant = 0f;
            }
        }
    }
}
