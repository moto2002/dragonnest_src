using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 敌人技能执行层（从原 XEnemyBrain 抽出的"非决策"部分）：
    /// 技能状态机推进、冷却、出手选择（权重轮盘）、施法起手/命中/预警事件、取消与重置。
    ///
    /// 只负责"怎么放技能"，不负责"何时感知/追击/申请令牌"——后者由 Behavior Designer 行为树决策。
    /// </summary>
    public sealed class XEnemySkillRuntime
    {
        private const int MaxSlots = 6;

        private readonly XCombatEntity _self;
        private readonly XEnemySkillEntry[] _skills;
        private readonly XSkillStateMachine[] _machines;
        private readonly EnemyBrainConfig _config;
        private readonly Func<float> _random01;

        private float _sinceLastCast;
        private int _castSlot = -1;

        public XEnemySkillRuntime(XCombatEntity self, IReadOnlyList<XEnemySkillEntry> skills,
                                  EnemyBrainConfig config, Func<float> random01)
        {
            _self = self ?? throw new ArgumentNullException(nameof(self));
            _config = config;
            _random01 = random01 ?? (() => 0.5f);

            int count = skills != null ? Mathf.Min(skills.Count, MaxSlots) : 0;
            _skills = new XEnemySkillEntry[count];
            _machines = new XSkillStateMachine[count];
            for (int i = 0; i < count; i++)
            {
                _skills[i] = skills[i];
                if (_skills[i] == null || _skills[i].Data == null ||
                    _skills[i].Data.SegmentCount <= 0) continue;

                var machine = new XSkillStateMachine(_skills[i].Data);
                int slot = i;
                machine.OnHit += (segmentIndex, segment) =>
                {
                    // 只有当该槽仍是"当前施法槽"时才转发命中，避免冷却期旧回调串台
                    if (_castSlot != slot || CurrentSkill == null) return;
                    OnHit?.Invoke(_skills[slot], segment);
                };
                _machines[i] = machine;
            }

            _sinceLastCast = Mathf.Max(0f, config.MinAttackGap);
        }

        // ============================================================
        //  事件（由适配器转发给宿主）
        // ============================================================

        public event Action<XEnemySkillEntry> OnCastStarted;
        public event Action<XEnemySkillEntry, XSkillSegment> OnHit;
        public event Action<XEnemySkillEntry, float> OnWarning;

        // ============================================================
        //  查询
        // ============================================================

        /// <summary>当前施放技能（空闲为 null）。</summary>
        public XEnemySkillEntry CurrentSkill { get; private set; }

        /// <summary>当前是否处于施法中（状态机仍在推进）。</summary>
        public bool IsCasting =>
            _castSlot >= 0 && _castSlot < _machines.Length && _machines[_castSlot] != null &&
            _machines[_castSlot].IsCasting;

        /// <summary>当前施法状态机（未施法为 null）。</summary>
        public XSkillStateMachine Machine =>
            _castSlot >= 0 && _castSlot < _machines.Length ? _machines[_castSlot] : null;

        /// <summary>距离上次起手的时间是否已达到最小出手间隔。</summary>
        public bool GapReady => _sinceLastCast >= _config.MinAttackGap;

        /// <summary>当前目标/距离下是否有可用技能。</summary>
        public bool HasUsableSkill(float dist, XCombatEntity target, Vector3 forward)
        {
            for (int i = 0; i < _skills.Length; i++)
                if (CanUse(i, dist, target, forward)) return true;
            return false;
        }

        // ============================================================
        //  推进 / 起手 / 取消
        // ============================================================

        /// <summary>推进所有技能状态机与出手间隔计时。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            for (int i = 0; i < _machines.Length; i++)
                _machines[i]?.Tick(deltaTime);
            _sinceLastCast += deltaTime;
        }

        /// <summary>按权重轮盘选择并起手一个可用技能；成功返回 true。</summary>
        public bool TryCast(float dist, XCombatEntity target, Vector3 forward, out XEnemySkillEntry entry)
        {
            entry = null;
            if (!GapReady) return false;
            if (!TrySelectSkill(dist, target, forward, out XEnemySkillEntry selected, out int slot)) return false;

            if (!_machines[slot].TryCast(out _)) return false;

            _castSlot = slot;
            CurrentSkill = selected;
            _sinceLastCast = 0f;

            OnCastStarted?.Invoke(selected);
            if (selected.Kind == XEnemySkillKind.Warning)
                OnWarning?.Invoke(selected, WarningDelayOf(selected));

            entry = selected;
            return true;
        }

        /// <summary>施法自然结束后清空当前槽位（不改状态机，仅解除"当前施法"标记）。</summary>
        public void ClearFinishedCast()
        {
            if (IsCasting) return;
            _castSlot = -1;
            CurrentSkill = null;
        }

        /// <summary>取消当前施法（是否进入冷却由调用方决定）。</summary>
        public void CancelCast(bool startCooldown)
        {
            if (_castSlot >= 0 && _castSlot < _machines.Length)
                _machines[_castSlot]?.Cancel(startCooldown);
            _castSlot = -1;
            CurrentSkill = null;
        }

        /// <summary>重生/波次重置：取消施法、清冷却相关计时与当前技能（不改实体属性）。</summary>
        public void Reset()
        {
            for (int i = 0; i < _machines.Length; i++) _machines[i]?.Cancel(false);
            _castSlot = -1;
            CurrentSkill = null;
            _sinceLastCast = Mathf.Max(0f, _config.MinAttackGap);
        }

        // ============================================================
        //  内部选择
        // ============================================================

        private bool TrySelectSkill(float dist, XCombatEntity target, Vector3 forward,
                                    out XEnemySkillEntry entry, out int slot)
        {
            entry = null;
            slot = -1;

            float total = 0f;
            int candidateCount = 0;
            for (int i = 0; i < _skills.Length; i++)
            {
                if (!CanUse(i, dist, target, forward)) continue;
                total += Mathf.Max(0.01f, _skills[i].Weight);
                candidateCount++;
            }
            if (candidateCount == 0) return false;

            // 累加轮盘：注入 random01，确定性可测
            float roll = Mathf.Clamp01(_random01 == null ? 0.5f : _random01()) * total;
            float acc = 0f;
            int last = -1;
            for (int i = 0; i < _skills.Length; i++)
            {
                if (!CanUse(i, dist, target, forward)) continue;
                last = i;
                acc += Mathf.Max(0.01f, _skills[i].Weight);
                if (roll <= acc) break;
            }
            if (last < 0) return false;

            entry = _skills[last];
            slot = last;
            return true;
        }

        private bool CanUse(int index, float dist, XCombatEntity target, Vector3 forward)
        {
            XEnemySkillEntry entry = _skills[index];
            XSkillStateMachine machine = _machines[index];
            if (entry == null || machine == null) return false;
            if (machine.IsCoolingDown) return false;
            if (entry.Kind == XEnemySkillKind.Warning && !_config.AllowWarningSkills) return false;

            float radius = target != null ? target.Radius : 0f;
            // 出手距离：显式 Cast_Range_Upper 优先，否则沿用判定距离（命中结算仍按 entry.Range 校验）
            float castLimit = entry.CastRangeUpper > 0f ? entry.CastRangeUpper : entry.Range + radius;
            if (dist > castLimit) return false;

            // 原版 Cast_Scope：面向目标的张角容差（Scope=180/360 恒过；0 = 不限角）
            if (entry.CastScope > 0f && entry.CastScope < 360f && target != null)
            {
                Vector3 toTarget = target.Position - _self.Position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.0001f &&
                    Vector3.Angle(forward, toTarget.normalized) > entry.CastScope * 0.5f)
                    return false;
            }

            if (entry.Kind == XEnemySkillKind.Ranged && _config.MinCastRange > 0f &&
                dist < _config.MinCastRange) return false;
            return true;
        }

        private static float WarningDelayOf(XEnemySkillEntry entry)
        {
            if (entry == null || entry.Raw == null) return 0.5f;
            return Mathf.Max(0.1f, entry.Raw.warningAt) + Mathf.Max(0f, entry.Raw.warningDuration);
        }
    }
}
