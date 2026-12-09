using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// Buff 运行时（P9-4.12）：在 <see cref="XBuffContainer"/>（属性修正）之上补齐
    /// 持续伤害、触发、光环、减伤、驱散、伤害反射、吸血、减少技能冷却等机制。
    ///
    /// 边界：
    ///   - 属性增减仍由 XBuffContainer 负责，本类只做"机制与事件"；
    ///   - 控制状态由 <see cref="XBuffStateComponent"/> 汇总，业务只查 IsStunned 等；
    ///   - 由 Tick(dt) 统一推进容器与机制计时（不要同时调用 XCombatEntity.Tick，避免双计时）；
    ///   - 资源缺失（触发 Buff id 无法解析等）只告警并跳过，不阻塞战斗。
    /// </summary>
    public sealed class XBuffRuntime
    {
        private sealed class DotState
        {
            public XBuffDot Data;
            public float Timer;
            public int Fired;
            public bool Done;
        }

        private sealed class Entry
        {
            public XBuffData Data;
            public XCombatEntity Caster;
            public int Stacks;
            public float Remaining;
            public float AuraTimer;
            public float TriggerCooldown;
            public int TriggerCount;
            public readonly List<DotState> Dots = new List<DotState>();
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly XCombatEntity _owner;
        private readonly XBuffTableProvider _provider;

        private int _triggerDepth;
        private readonly HashSet<int> _warnedBuffIds = new HashSet<int>();

        public XBuffRuntime(XCombatEntity owner, XBuffTableProvider provider = null)
        {
            this._owner = owner;
            this._provider = provider;
        }

        public XCombatEntity Owner => this._owner;

        /// <summary>控制状态（眩晕/沉默/定身/无敌/霸体/嘲讽）。</summary>
        public XBuffStateComponent State { get; } = new XBuffStateComponent();

        /// <summary>触发链最大深度（防止 A 触发 B、B 再触发 A 的死循环）。</summary>
        public int MaxTriggerDepth = 4;

        /// <summary>随机源（测试可确定化）。</summary>
        public Func<float> Random01 = () => UnityEngine.Random.value;

        /// <summary>按 id 解析 Buff 数据（默认走表提供者）。</summary>
        public Func<int, int, XBuffData> BuffResolver;

        /// <summary>光环候选目标（为空时只作用自身）。</summary>
        public Func<IReadOnlyList<XCombatEntity>> TargetsProvider;

        /// <summary>光环施加回调（业务可转交给目标的 Buff 运行时）。</summary>
        public Action<XCombatEntity, XBuffData> AuraApply;

        public event Action<XBuffData, int> OnBuffApplied;
        public event Action<XBuffData> OnBuffRemoved;
        public event Action<XBuffData, float> OnDotTick;
        public event Action<XBuffData, int> OnTriggered;
        public event Action<XBuffData, int> OnTriggerSkill;
        public event Action<XBuffData, XCombatEntity, float> OnDamageReflected;
        public event Action<XBuffData, XCombatEntity, float> OnLifeStolen;
        public event Action<XBuffData, XCombatEntity> OnAuraApplied;

        public int ActiveCount => this._entries.Count;

        public int DotTickCount { get; private set; }
        public float DotDamageTotal { get; private set; }
        public int TriggerCount { get; private set; }
        public int TriggerDepthBlockedCount { get; private set; }
        public int AuraAppliedCount { get; private set; }
        public int DispelledCount { get; private set; }
        public float ReflectedDamageTotal { get; private set; }
        public float LifeStealHealedTotal { get; private set; }

        // ============================================================
        //  施加 / 移除
        // ============================================================

        /// <summary>施加 Buff；返回 false 表示配置非法（空/时长 &lt;= 0）。</summary>
        public bool Apply(XBuffData data, XCombatEntity caster = null)
        {
            if (data == null || data.Duration <= 0f) return false;

            Entry entry = this.Find(data.Id);
            int stacks = 1;
            if (entry == null)
            {
                entry = new Entry();
                this._entries.Add(entry);
            }
            else
            {
                stacks = Math.Min(data.MaxStack > 0 ? data.MaxStack : 1, entry.Stacks + 1);
                if (data.StackRule == XBuffStackRule.RefreshDuration) stacks = entry.Stacks;
            }

            entry.Data = data;
            entry.Caster = caster;
            entry.Stacks = stacks;
            entry.Remaining = data.Duration;
            entry.AuraTimer = data.AuraInterval > 0f ? data.AuraInterval : 1f;
            this.RebuildDots(entry);

            this._owner.Buffs.Apply(data);
            this.State.Add(data, stacks);
            this.OnBuffApplied?.Invoke(data, stacks);
            return true;
        }

        /// <summary>按 id/等级施加（触发、光环用）；解析失败只告警跳过。</summary>
        public bool ApplyById(int buffId, int level = 1, XCombatEntity caster = null)
        {
            XBuffData data = this.ResolveBuff(buffId, level);
            if (data == null) return false;
            return this.Apply(data, caster);
        }

        /// <summary>移除指定 Buff（属性与状态一起回滚）。</summary>
        public bool Remove(int buffId)
        {
            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                if (this._entries[i].Data.Id != buffId) continue;
                Entry entry = this._entries[i];
                this._entries.RemoveAt(i);
                this._owner.Buffs.Remove(buffId);
                this.State.Remove(buffId);
                this.OnBuffRemoved?.Invoke(entry.Data);
                return true;
            }
            return false;
        }

        /// <summary>按驱散类型移除（对齐 BuffClearType）。</summary>
        public int Dispel(int clearType)
        {
            if (clearType <= 0) return 0;
            return this.RemoveWhere(data => data.IsDispellableBy(clearType));
        }

        /// <summary>驱散全部减益 Buff。</summary>
        public int DispelDebuffs()
        {
            return this.RemoveWhere(data => data.IsDebuff);
        }

        /// <summary>按标签移除。</summary>
        public int RemoveByTag(uint tag)
        {
            return this.RemoveWhere(data => data.HasTag(tag));
        }

        public void Clear()
        {
            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                XBuffData data = this._entries[i].Data;
                this._entries.RemoveAt(i);
                this.State.Remove(data.Id);
                this.OnBuffRemoved?.Invoke(data);
            }
            this._owner.Buffs.Clear();
            this.State.Clear();
        }

        private int RemoveWhere(Predicate<XBuffData> match)
        {
            int removed = 0;
            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                XBuffData data = this._entries[i].Data;
                if (!match(data)) continue;

                this._entries.RemoveAt(i);
                this._owner.Buffs.Remove(data.Id);
                this.State.Remove(data.Id);
                this.OnBuffRemoved?.Invoke(data);
                removed++;
            }
            this.DispelledCount += removed;
            return removed;
        }

        // ============================================================
        //  时间推进
        // ============================================================

        /// <summary>推进 Buff 容器与 DoT/光环/触发冷却计时。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            this._owner.Buffs.Tick(deltaTime);

            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                Entry entry = this._entries[i];
                entry.Remaining -= deltaTime;
                if (entry.Remaining <= 0f)
                {
                    // 容器已到期移除，这里只收口机制状态并通知。
                    this._entries.RemoveAt(i);
                    this.State.Remove(entry.Data.Id);
                    this.OnBuffRemoved?.Invoke(entry.Data);
                    continue;
                }

                if (entry.TriggerCooldown > 0f)
                    entry.TriggerCooldown = Mathf.Max(0f, entry.TriggerCooldown - deltaTime);

                this.TickDots(entry, deltaTime);
                if (this._owner.IsDead) return;
                this.TickAura(entry, deltaTime);
                this.CheckHpTrigger(entry);
            }
        }

        private void TickDots(Entry entry, float deltaTime)
        {
            for (int i = 0; i < entry.Dots.Count; i++)
            {
                DotState dot = entry.Dots[i];
                if (dot.Done) continue;

                dot.Timer -= deltaTime;
                float interval = dot.Data.Interval > 0f ? dot.Data.Interval : 1f;
                int guard = 0;

                while (dot.Timer <= 0f && !dot.Done && guard++ < 32)
                {
                    float damage = this.ResolveDotDamage(dot.Data, entry.Caster);
                    if (damage > 0f)
                    {
                        float actual = this._owner.ApplyDamage(damage);
                        this.DotTickCount++;
                        this.DotDamageTotal += actual;
                        this.OnDotTick?.Invoke(entry.Data, actual);
                        if (this._owner.IsDead) return;
                    }

                    dot.Fired++;
                    if (dot.Data.Ticks > 0 && dot.Fired >= dot.Data.Ticks)
                    {
                        dot.Done = true;
                        break;
                    }
                    dot.Timer += interval;
                }
            }
        }

        private void TickAura(Entry entry, float deltaTime)
        {
            if (entry.Data.AuraBuffId <= 0) return;

            entry.AuraTimer -= deltaTime;
            if (entry.AuraTimer > 0f) return;

            float interval = entry.Data.AuraInterval > 0f ? entry.Data.AuraInterval : 1f;
            entry.AuraTimer += interval;
            this.ApplyAura(entry);
        }

        private void ApplyAura(Entry entry)
        {
            XBuffData aura = this.ResolveBuff(entry.Data.AuraBuffId, entry.Data.AuraBuffLevel);
            if (aura == null) return;

            if (this.AuraApply == null || this.TargetsProvider == null)
            {
                // 无目标源时退化为自身光环。
                this.AuraAppliedCount++;
                this.OnAuraApplied?.Invoke(aura, this._owner);
                this.Apply(aura, this._owner);
                return;
            }

            IReadOnlyList<XCombatEntity> targets = this.TargetsProvider();
            if (targets == null) return;

            float range = entry.Data.AuraRange;
            for (int i = 0; i < targets.Count; i++)
            {
                XCombatEntity target = targets[i];
                if (target == null || target.IsDead) continue;
                if (!this.IsValidAuraTarget(target, entry.Data.TargetType)) continue;
                if (range > 0f && Vector3.Distance(target.Position, this._owner.Position) > range) continue;

                this.AuraAppliedCount++;
                this.OnAuraApplied?.Invoke(aura, target);
                this.AuraApply(target, aura);
            }
        }

        private bool IsValidAuraTarget(XCombatEntity target, int targetType)
        {
            switch (targetType)
            {
                case 1: return target.Team == this._owner.Team;
                case 2: return target.Team != this._owner.Team;
                default: return target == this._owner;
            }
        }

        private void CheckHpTrigger(Entry entry)
        {
            if (entry.Data.TriggerCondition != (int)XBuffTriggerCondition.HpBelowPercent) return;
            if (!this.CanTrigger(entry)) return;

            float threshold = 0.3f;
            if (entry.Data.TriggerParams != null && entry.Data.TriggerParams.Length > 0)
            {
                float parsed;
                if (float.TryParse(entry.Data.TriggerParams[0], out parsed)) threshold = parsed;
            }

            float maxHp = this._owner.MaxHp;
            if (maxHp <= 0f) return;
            if (this._owner.CurrentHp / maxHp > threshold) return;

            this.ProcTrigger(entry);
        }

        // ============================================================
        //  触发
        // ============================================================

        public void NotifyDamageDealt(XCombatEntity target, float damage)
        {
            this.Notify(XBuffTriggerCondition.OnDamageDealt);
        }

        public void NotifyDamageTaken(XCombatEntity attacker, float damage)
        {
            this.Notify(XBuffTriggerCondition.OnDamageTaken);
        }

        public void NotifyKill(XCombatEntity victim)
        {
            this.Notify(XBuffTriggerCondition.OnKill);
        }

        public void NotifySkillCast(int skillId)
        {
            this.Notify(XBuffTriggerCondition.OnSkillCast);
        }

        private void Notify(XBuffTriggerCondition condition)
        {
            if (this._triggerDepth > this.MaxTriggerDepth)
            {
                this.TriggerDepthBlockedCount++;
                return;
            }

            int conditionValue = (int)condition;
            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                if (i >= this._entries.Count) continue;
                Entry entry = this._entries[i];
                if (entry.Data.TriggerCondition != conditionValue) continue;
                if (!this.CanTrigger(entry)) continue;
                this.ProcTrigger(entry);
            }
        }

        private bool CanTrigger(Entry entry)
        {
            if (entry.TriggerCooldown > 0f) return false;
            if (entry.Data.TriggerMaxCount > 0 && entry.TriggerCount >= entry.Data.TriggerMaxCount) return false;
            return true;
        }

        private void ProcTrigger(Entry entry)
        {
            XBuffData data = entry.Data;
            float rate = Mathf.Clamp01(data.TriggerRate);
            if (rate < 1f && this.Random01 != null && this.Random01() > rate) return;

            entry.TriggerCount++;
            entry.TriggerCooldown = Mathf.Max(0f, data.TriggerCooldown);
            this.TriggerCount++;

            // 深度在回调前置位：事件处理器若再次触发 Notify，会在超过 MaxTriggerDepth 时被拦截。
            this._triggerDepth++;
            try
            {
                this.OnTriggered?.Invoke(data, entry.TriggerCount);

                if (data.TriggerBuffId > 0)
                    this.ApplyById(data.TriggerBuffId, data.TriggerBuffLevel, entry.Caster ?? this._owner);

                if (data.TriggerSkillId > 0)
                    this.OnTriggerSkill?.Invoke(data, data.TriggerSkillId);
            }
            finally
            {
                this._triggerDepth--;
            }
        }

        // ============================================================
        //  伤害链路（减伤/反射/吸血）
        // ============================================================

        /// <summary>受击前修正伤害（乘法叠加，多个 Buff 各算一次）。</summary>
        public float ModifyIncomingDamage(float damage)
        {
            if (damage <= 0f) return 0f;

            float factor = 1f;
            for (int i = 0; i < this._entries.Count; i++)
            {
                float reduce = Mathf.Clamp01(this._entries[i].Data.DamageReduce);
                factor *= 1f - reduce;
            }
            return damage * Mathf.Max(0f, factor);
        }

        /// <summary>反射比例总和（0~1）。</summary>
        public float GetDamageReflection()
        {
            float total = 0f;
            for (int i = 0; i < this._entries.Count; i++)
                total += Mathf.Clamp01(this._entries[i].Data.DamageReflection);
            return Mathf.Clamp01(total);
        }

        /// <summary>吸血比例总和（0~1）。</summary>
        public float GetLifeSteal()
        {
            float total = 0f;
            for (int i = 0; i < this._entries.Count; i++)
                total += Mathf.Clamp01(this._entries[i].Data.LifeSteal);
            return Mathf.Clamp01(total);
        }

        /// <summary>减少技能冷却的秒数（skillId=0 表示全部技能）。</summary>
        public float GetReduceSkillCdSeconds(int skillId = 0)
        {
            float total = 0f;
            for (int i = 0; i < this._entries.Count; i++)
            {
                XBuffData data = this._entries[i].Data;
                if (data.ReduceSkillCdSeconds <= 0f) continue;
                if (data.ReduceSkillCdId != 0 && skillId != 0 && data.ReduceSkillCdId != skillId) continue;
                total += data.ReduceSkillCdSeconds;
            }
            return total;
        }

        /// <summary>
        /// 结算完成后调用（由战斗系统事件转发）：处理本实体的反射/吸血/触发。
        /// 同一实体既是攻击者又是受击者时两项都会处理。
        /// </summary>
        public void HandleResolved(XCombatEntity attacker, XCombatEntity defender, DamageResult result)
        {
            float damage = result.Damage;

            if (this._owner == defender)
            {
                XBuffData reflectSource = this.FindFirst(data => data.DamageReflection > 0f);
                float reflection = this.GetDamageReflection();
                if (reflection > 0f && attacker != null && !attacker.IsDead && damage > 0f)
                {
                    float actual = attacker.ApplyDamage(damage * reflection);
                    if (actual > 0f)
                    {
                        this.ReflectedDamageTotal += actual;
                        this.OnDamageReflected?.Invoke(reflectSource, attacker, actual);
                    }
                }
                this.NotifyDamageTaken(attacker, damage);
            }

            if (this._owner == attacker)
            {
                XBuffData lifeStealSource = this.FindFirst(data => data.LifeSteal > 0f);
                float lifeSteal = this.GetLifeSteal();
                if (lifeSteal > 0f && damage > 0f)
                {
                    float healed = this._owner.Heal(damage * lifeSteal);
                    if (healed > 0f)
                    {
                        this.LifeStealHealedTotal += healed;
                        this.OnLifeStolen?.Invoke(lifeStealSource, this._owner, healed);
                    }
                }
                this.NotifyDamageDealt(defender, damage);
            }
        }

        // ============================================================
        //  查询
        // ============================================================

        public bool HasBuff(int buffId) => this.Find(buffId) != null;

        /// <summary>取指定 Buff 的来源（施法者）；未找到返回 null。</summary>
        public XCombatEntity GetBuffCaster(int buffId)
        {
            Entry entry = this.Find(buffId);
            return entry != null ? entry.Caster : null;
        }

        /// <summary>
        /// 取当前嘲讽来源（P2-2）：携带 Taunt 状态位且来源存活的 Buff 的施法者。
        /// 多个嘲讽时按条目倒序取最近施加的一个。
        /// </summary>
        public XCombatEntity GetTaunter()
        {
            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                Entry entry = this._entries[i];
                if (entry.Caster == null || entry.Caster.IsDead) continue;
                if ((entry.Data.StateFlags & XBuffStateFlags.Taunt) != 0) return entry.Caster;
            }
            return null;
        }

        public int GetStacks(int buffId)
        {
            Entry entry = this.Find(buffId);
            return entry != null ? entry.Stacks : 0;
        }

        public float GetRemaining(int buffId)
        {
            Entry entry = this.Find(buffId);
            return entry != null ? entry.Remaining : 0f;
        }

        /// <summary>收集当前 Buff 数据（UI 图标/驱散筛选）。</summary>
        public void CollectActiveBuffs(List<XBuffData> result)
        {
            if (result == null) return;
            for (int i = 0; i < this._entries.Count; i++)
                result.Add(this._entries[i].Data);
        }

        public void CollectActiveBuffs(List<XBuffData> result, List<int> stacks)
        {
            if (result == null) return;
            for (int i = 0; i < this._entries.Count; i++)
            {
                result.Add(this._entries[i].Data);
                if (stacks != null) stacks.Add(this._entries[i].Stacks);
            }
        }

        // ============================================================
        //  内部
        // ============================================================

        private Entry Find(int buffId)
        {
            for (int i = 0; i < this._entries.Count; i++)
                if (this._entries[i].Data.Id == buffId) return this._entries[i];
            return null;
        }

        private XBuffData FindFirst(Predicate<XBuffData> match)
        {
            for (int i = 0; i < this._entries.Count; i++)
                if (match(this._entries[i].Data)) return this._entries[i].Data;
            return null;
        }

        private void RebuildDots(Entry entry)
        {
            entry.Dots.Clear();
            if (entry.Data.Dots == null) return;

            for (int i = 0; i < entry.Data.Dots.Count; i++)
            {
                XBuffDot dot = entry.Data.Dots[i];
                if (dot == null) continue;

                float interval = dot.Interval > 0f ? dot.Interval : 1f;
                entry.Dots.Add(new DotState
                {
                    Data = dot,
                    Timer = interval,
                    Fired = 0,
                });
            }
        }

        private float ResolveDotDamage(XBuffDot dot, XCombatEntity caster)
        {
            if (dot.FromCasterAttributeId < 0 || caster == null)
                return Mathf.Max(0f, dot.Value);

            float attribute = caster.Attributes.GetFinal((AttributeType)dot.FromCasterAttributeId);
            return Mathf.Max(0f, attribute * dot.FromCasterFactor);
        }

        private XBuffData ResolveBuff(int buffId, int level)
        {
            if (buffId <= 0) return null;

            if (this.BuffResolver != null)
            {
                XBuffData resolved = this.BuffResolver(buffId, level);
                if (resolved != null) return resolved;
            }

            if (this._provider != null)
            {
                XBuffData fromTable = this._provider.Create(buffId, Mathf.Max(1, level));
                if (fromTable != null) return fromTable;
            }

            if (this._warnedBuffIds.Add(buffId))
                Debug.LogWarning("[XBuffRuntime] 无法解析 Buff id=" + buffId + "（缺表/缺行，已跳过）");
            return null;
        }
    }
}
