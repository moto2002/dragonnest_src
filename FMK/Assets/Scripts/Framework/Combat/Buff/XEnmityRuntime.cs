using System;
using System.Collections.Generic;

namespace NewFramework.Combat
{
    /// <summary>
    /// 仇恨运行时（P9-4.12）：维护目标威胁值、初始仇恨与 Fightgroup 分组，
    /// 按最高威胁选择当前目标，并在目标切换时发事件（AI 行为树/表现层订阅）。
    ///
    /// 与 AI 的 XAIEntityState.HartedList 是"数据契约 vs 运行时"的关系：
    /// 业务可把 CurrentTarget 写回感知层，或直接由本类驱动。
    /// </summary>
    public sealed class XEnmityRuntime
    {
        private sealed class Entry
        {
            public XCombatEntity Target;
            public float Threat;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private XCombatEntity _current;

        /// <summary>首个目标加入时附带的初始仇恨。</summary>
        public int InitEnmity { get; private set; }

        /// <summary>仇恨分组（同组共享/继承仇恨，业务侧使用）。</summary>
        public int Fightgroup { get; private set; }

        /// <summary>每秒威胁衰减比例（0 = 不衰减）。</summary>
        public float DecayPerSecond { get; private set; }

        public XCombatEntity CurrentTarget => this._current;

        /// <summary>嘲讽来源（P2-2）：非空且存活时强制成为当前目标。</summary>
        public XCombatEntity Taunter { get; private set; }

        public int SwitchCount { get; private set; }

        /// <summary>目标切换：（旧目标, 新目标），可能为 null。</summary>
        public event Action<XCombatEntity, XCombatEntity> OnTargetChanged;

        public XEnmityRuntime(int initEnmity = 0, int fightgroup = 0, float decayPerSecond = 0f)
        {
            this.InitEnmity = initEnmity;
            this.Fightgroup = fightgroup;
            this.DecayPerSecond = decayPerSecond;
        }

        public void Configure(int initEnmity, int fightgroup, float decayPerSecond = 0f)
        {
            this.InitEnmity = initEnmity;
            this.Fightgroup = fightgroup;
            this.DecayPerSecond = decayPerSecond;
        }

        /// <summary>设置/清除嘲讽来源；变化时立即重算当前目标。</summary>
        public void SetTaunter(XCombatEntity taunter)
        {
            if (ReferenceEquals(this.Taunter, taunter)) return;
            this.Taunter = taunter;
            this.Recompute();
        }

        public void Clear()
        {
            this._entries.Clear();
            this.Taunter = null;
            this.SetCurrent(null);
        }

        /// <summary>增加威胁（首个目标额外附加 InitEnmity）。</summary>
        public void AddThreat(XCombatEntity target, float threat)
        {
            if (target == null || target.IsDead || threat <= 0f) return;

            Entry entry = this.Find(target);
            if (entry == null)
            {
                entry = new Entry { Target = target };
                if (this._entries.Count == 0) entry.Threat += this.InitEnmity;
                this._entries.Add(entry);
            }
            entry.Threat += threat;
            this.Recompute();
        }

        /// <summary>按伤害折算仇恨（当前框架 1:1）。</summary>
        public void AddFromDamage(XCombatEntity target, float damage)
        {
            this.AddThreat(target, damage);
        }

        public void Remove(XCombatEntity target)
        {
            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                if (this._entries[i].Target != target) continue;
                this._entries.RemoveAt(i);
            }
            if (ReferenceEquals(this.Taunter, target)) this.Taunter = null;
            this.Recompute();
        }

        public float GetThreat(XCombatEntity target)
        {
            Entry entry = this.Find(target);
            return entry != null ? entry.Threat : 0f;
        }

        /// <summary>推进威胁衰减（死亡目标自动清理）。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            // 嘲讽来源死亡则立即失效
            if (this.Taunter != null && this.Taunter.IsDead) this.Taunter = null;

            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                Entry entry = this._entries[i];
                if (entry.Target == null || entry.Target.IsDead)
                {
                    this._entries.RemoveAt(i);
                    continue;
                }

                if (this.DecayPerSecond > 0f)
                    entry.Threat = Math.Max(0f, entry.Threat - entry.Threat * this.DecayPerSecond * deltaTime);
            }
            this.Recompute();
        }

        private Entry Find(XCombatEntity target)
        {
            for (int i = 0; i < this._entries.Count; i++)
                if (this._entries[i].Target == target) return this._entries[i];
            return null;
        }

        private void Recompute()
        {
            // P2-2：嘲讽优先——来源存活时强制为目标
            if (this.Taunter != null && !this.Taunter.IsDead)
            {
                this.SetCurrent(this.Taunter);
                return;
            }
            if (this.Taunter != null && this.Taunter.IsDead) this.Taunter = null;

            Entry best = null;
            for (int i = 0; i < this._entries.Count; i++)
            {
                Entry entry = this._entries[i];
                if (entry.Target == null || entry.Target.IsDead) continue;
                if (best == null || entry.Threat > best.Threat) best = entry;
            }

            XCombatEntity next = best != null ? best.Target : null;
            this.SetCurrent(next);
        }

        private void SetCurrent(XCombatEntity target)
        {
            if (this._current == target) return;

            XCombatEntity previous = this._current;
            this._current = target;
            if (previous != null || target != null) this.SwitchCount++;
            this.OnTargetChanged?.Invoke(previous, target);
        }
    }
}
