using System;
using System.Collections.Generic;

namespace NewFramework.Combat
{
    /// <summary>
    /// Buff 容器（P9-4.4）：增删、层数、持续时间、刷新规则，并负责属性修正与回滚。
    ///
    /// 设计：
    ///   - 纯 C#，由 Tick(deltaTime) 显式驱动（业务可在 TickManager 或实体 Update 中调用）；
    ///   - 每条 Buff 修正直接作用在绑定的 XAttributes（ADD / PERCENT 层），
    ///     移除时按相同数值反向操作，保证到期精确回滚；
    ///   - 叠加顺序定义：同属性先累加所有 ADD，再累加所有 PERCENT，
    ///     最终值 = (基础 + ΣADD) × (1 + ΣPERCENT)，与施加顺序无关。
    /// </summary>
    public sealed class XBuffContainer
    {
        private sealed class Entry
        {
            public XBuffData Data;
            public int Stacks;
            public float EndTime;
        }

        private readonly XAttributes _attributes;
        private readonly List<Entry> _entries = new List<Entry>();

        public XBuffContainer(XAttributes attributes)
        {
            this._attributes = attributes ?? throw new ArgumentNullException(nameof(attributes));
        }

        /// <summary>容器内部累计时间（秒），不依赖 Time.time，便于测试确定化。</summary>
        public float Time { get; private set; }

        /// <summary>当前 Buff 条目数（AddStack 的多层算 1 条）。</summary>
        public int Count => this._entries.Count;

        public event Action<XBuffData, int> OnBuffAdded;

        /// <summary>层数或持续时间变化：参数为 Buff 与当前总层数。</summary>
        public event Action<XBuffData, int> OnBuffChanged;

        public event Action<XBuffData> OnBuffRemoved;

        // ============================================================
        //  增删
        // ============================================================

        /// <summary>施加 Buff。返回 false 表示配置非法（空/时长为 0）。</summary>
        public bool Apply(XBuffData data)
        {
            if (data == null || data.Duration <= 0f) return false;

            int maxStack = data.MaxStack > 0 ? data.MaxStack : 1;

            if (data.StackRule == XBuffStackRule.Independent)
            {
                int same = this.CountEntries(data.Id);
                if (same >= maxStack)
                {
                    // 超出上限：刷新最早到期的一个实例，不再新增
                    Entry oldest = this.FindOldest(data.Id);
                    if (oldest != null)
                    {
                        oldest.EndTime = this.Time + data.Duration;
                        this.OnBuffChanged?.Invoke(data, this.GetStacks(data.Id));
                        return true;
                    }
                }

                this.AddEntry(data, 1);
                return true;
            }

            Entry existing = this.FindEntry(data.Id);
            if (existing != null)
            {
                if (data.StackRule == XBuffStackRule.AddStack && existing.Stacks < maxStack)
                {
                    existing.Stacks++;
                    this.ApplyModifiers(data, 1, 1f);
                }
                // RefreshDuration 只刷新；AddStack 封顶后也只刷新
                existing.EndTime = this.Time + data.Duration;
                this.OnBuffChanged?.Invoke(data, this.GetStacks(data.Id));
                return true;
            }

            this.AddEntry(data, 1);
            return true;
        }

        /// <summary>移除指定 id 的全部条目并回滚属性，返回是否有移除。</summary>
        public bool Remove(int buffId)
        {
            bool removed = false;
            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                Entry e = this._entries[i];
                if (e.Data.Id != buffId) continue;
                this.RemoveEntryAt(i);
                removed = true;
            }
            return removed;
        }

        /// <summary>清空全部 Buff 并回滚属性。</summary>
        public void Clear()
        {
            for (int i = this._entries.Count - 1; i >= 0; i--) this.RemoveEntryAt(i);
        }

        // ============================================================
        //  查询
        // ============================================================

        public bool HasBuff(int buffId) => this.FindEntry(buffId) != null;

        /// <summary>指定 Buff 的总层数（无则 0）。</summary>
        public int GetStacks(int buffId)
        {
            int total = 0;
            for (int i = 0; i < this._entries.Count; i++)
            {
                if (this._entries[i].Data.Id == buffId) total += this._entries[i].Stacks;
            }
            return total;
        }

        /// <summary>指定 Buff 的剩余时间（同 id 取最大剩余；无则 0）。</summary>
        public float GetRemaining(int buffId)
        {
            float best = 0f;
            for (int i = 0; i < this._entries.Count; i++)
            {
                Entry e = this._entries[i];
                if (e.Data.Id != buffId) continue;
                float remain = e.EndTime - this.Time;
                if (remain > best) best = remain;
            }
            return best;
        }

        // ============================================================
        //  时间推进
        // ============================================================

        /// <summary>推进时间，处理到期移除与属性回滚。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            this.Time += deltaTime;

            for (int i = this._entries.Count - 1; i >= 0; i--)
            {
                if (this._entries[i].EndTime > this.Time) continue;
                this.RemoveEntryAt(i);
            }
        }

        // ============================================================
        //  内部
        // ============================================================

        private void AddEntry(XBuffData data, int stacks)
        {
            var entry = new Entry
            {
                Data = data,
                Stacks = stacks,
                EndTime = this.Time + data.Duration,
            };
            this._entries.Add(entry);
            this.ApplyModifiers(data, stacks, 1f);
            this.OnBuffAdded?.Invoke(data, stacks);
        }

        private void RemoveEntryAt(int index)
        {
            Entry e = this._entries[index];
            this._entries.RemoveAt(index);
            this.ApplyModifiers(e.Data, e.Stacks, -1f);
            this.OnBuffRemoved?.Invoke(e.Data);
        }

        private void ApplyModifiers(XBuffData data, int stacks, float sign)
        {
            if (data.Modifiers == null) return;
            for (int i = 0; i < data.Modifiers.Count; i++)
            {
                XBuffModifier mod = data.Modifiers[i];
                float value = mod.Value * stacks * sign;
                if (mod.IsPercent) this._attributes.AddPercent(mod.Attribute, value);
                else this._attributes.Add(mod.Attribute, value);
            }
        }

        private Entry FindEntry(int buffId)
        {
            for (int i = 0; i < this._entries.Count; i++)
            {
                if (this._entries[i].Data.Id == buffId) return this._entries[i];
            }
            return null;
        }

        private Entry FindOldest(int buffId)
        {
            Entry oldest = null;
            for (int i = 0; i < this._entries.Count; i++)
            {
                Entry e = this._entries[i];
                if (e.Data.Id != buffId) continue;
                if (oldest == null || e.EndTime < oldest.EndTime) oldest = e;
            }
            return oldest;
        }

        private int CountEntries(int buffId)
        {
            int count = 0;
            for (int i = 0; i < this._entries.Count; i++)
            {
                if (this._entries[i].Data.Id == buffId) count++;
            }
            return count;
        }
    }
}
