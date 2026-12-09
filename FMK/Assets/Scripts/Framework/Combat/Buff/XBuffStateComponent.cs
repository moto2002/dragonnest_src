using System;
using System.Collections.Generic;

namespace NewFramework.Combat
{
    /// <summary>
    /// Buff 控制状态组件（P9-4.12）：只维护状态位与层数，不参与属性计算。
    ///
    /// 设计：
    ///   - 属性修正仍走 XBuffContainer → XAttributes；
    ///   - 状态/控制（眩晕/沉默/定身/缴械/无敌/霸体/嘲讽）由本组件按 BuffState 聚合，
    ///     业务（技能状态机/AI/输入）只查这里的 IsStunned 等布尔值；
    ///   - 同一状态多个 Buff 按层数计数，全部移除后才清除状态位。
    /// </summary>
    public sealed class XBuffStateComponent
    {
        private sealed class Entry
        {
            public XBuffData Data;
            public int Stacks;
        }

        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();

        public XBuffStateFlags Flags { get; private set; }

        /// <summary>当前带状态的 Buff 条目数。</summary>
        public int Count => this._entries.Count;

        public bool IsStunned => this.Has(XBuffStateFlags.Stun);

        public bool IsSilenced => this.Has(XBuffStateFlags.Silence);

        public bool IsRooted => this.Has(XBuffStateFlags.Root);

        public bool IsDisarmed => this.Has(XBuffStateFlags.Disarm);

        public bool IsInvincible => this.Has(XBuffStateFlags.Invincible);

        public bool IsUnyielding => this.Has(XBuffStateFlags.Unyielding);

        public bool IsTaunted => this.Has(XBuffStateFlags.Taunt);

        public event Action OnChanged;

        public bool Has(XBuffStateFlags flag) => (this.Flags & flag) != 0;

        public int GetStacks(int buffId)
        {
            Entry entry;
            return this._entries.TryGetValue(buffId, out entry) ? entry.Stacks : 0;
        }

        /// <summary>收集当前 Buff 数据（供 UI 图标/驱散筛选）。</summary>
        public void CollectBuffs(List<XBuffData> result)
        {
            if (result == null) return;
            foreach (KeyValuePair<int, Entry> pair in this._entries)
                result.Add(pair.Value.Data);
        }

        /// <summary>添加/刷新一条 Buff 的状态（层数取较大值，避免刷新时重复累加）。</summary>
        public void Add(XBuffData data, int stacks)
        {
            if (data == null || data.StateFlags == XBuffStateFlags.None) return;

            Entry entry;
            if (!this._entries.TryGetValue(data.Id, out entry))
            {
                entry = new Entry { Data = data };
                this._entries[data.Id] = entry;
            }

            entry.Data = data;
            entry.Stacks = Math.Max(entry.Stacks, Math.Max(1, stacks));
            this.Recompute();
        }

        /// <summary>移除指定 Buff 的状态。</summary>
        public void Remove(int buffId)
        {
            if (this._entries.Remove(buffId)) this.Recompute();
        }

        public void Clear()
        {
            if (this._entries.Count == 0) return;
            this._entries.Clear();
            this.Recompute();
        }

        private void Recompute()
        {
            XBuffStateFlags flags = XBuffStateFlags.None;
            foreach (KeyValuePair<int, Entry> pair in this._entries)
                flags |= pair.Value.Data.StateFlags;

            if (flags == this.Flags) return;
            this.Flags = flags;
            this.OnChanged?.Invoke();
        }
    }
}
