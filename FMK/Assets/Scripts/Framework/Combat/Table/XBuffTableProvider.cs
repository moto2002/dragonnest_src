using System.Collections.Generic;
using UnityEngine;
using NewFramework.Content;
using NewFramework.Table;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>
    /// Buff 表驱动（P9-4.7）：把 BuffTable 行转换成可直接施加到战斗实体的 XBuffData。
    ///
    /// 字段映射约定：
    ///   - BuffDuration → Duration；StackMaxCount → MaxStack（&lt;= 0 按 1）；
    ///   - BuffMergeType → 叠加规则：0 刷新时长 / 1 累加层数 / 2 独立实例，其他值按刷新处理；
    ///   - BuffName 为空时用 "Buff{ID}" 兜底；
    ///   - BuffChangeAttribute 每 3 个值为一组：(AttributeType 整型, 数值, 百分比标记)。
    ///     百分比标记 &gt; 0 表示按百分比修正，否则为加法修正；越界属性 id 直接跳过。
    ///
    /// 按 BuffID + BuffLevel 建索引；等级缺失时向下取最近等级，再退回该 Buff 的最低等级。
    /// </summary>
    public sealed class XBuffTableProvider
    {
        private readonly Dictionary<long, BuffTable.RowData> _rows =
            new Dictionary<long, BuffTable.RowData>();

        public int RowCount => this._rows.Count;

        /// <summary>从已解析的表建立索引。返回 false 表示表为空。</summary>
        public bool Load(BuffTable table)
        {
            this._rows.Clear();
            if (table?.Table == null) return false;

            for (int i = 0; i < table.Table.Count; i++)
            {
                BuffTable.RowData row = table.Table[i];
                if (row != null) this._rows[Key(row.BuffID, row.BuffLevel)] = row;
            }
            return this._rows.Count > 0;
        }

        /// <summary>直接注入一行（内置默认数据 / 单元测试）。</summary>
        public void SetRow(BuffTable.RowData row)
        {
            if (row == null) return;
            this._rows[Key(row.BuffID, row.BuffLevel)] = row;
        }

        /// <summary>按 BuffID + 等级取行；无精确等级时向下取最近等级，再退回最低等级。</summary>
        public BuffTable.RowData Get(int buffId, int level)
        {
            if (this._rows.Count == 0) return null;
            if (this._rows.TryGetValue(Key(buffId, level), out BuffTable.RowData exact)) return exact;

            BuffTable.RowData best = null;
            int bestLevel = int.MinValue;
            BuffTable.RowData lowest = null;
            int lowestLevel = int.MaxValue;

            foreach (KeyValuePair<long, BuffTable.RowData> pair in this._rows)
            {
                BuffTable.RowData row = pair.Value;
                if (row.BuffID != buffId) continue;

                if (row.BuffLevel <= level && row.BuffLevel > bestLevel)
                {
                    best = row;
                    bestLevel = row.BuffLevel;
                }
                if (row.BuffLevel < lowestLevel)
                {
                    lowest = row;
                    lowestLevel = row.BuffLevel;
                }
            }
            return best ?? lowest;
        }

        /// <summary>按表行创建 Buff；找不到行返回 null。applyOverrides=false 供编辑器取原始表行（绕过覆盖合并）。</summary>
        public XBuffData Create(int buffId, int level, bool applyOverrides = true)
        {
            BuffTable.RowData row = this.Get(buffId, level);
            if (row == null) return null;

            var data = new XBuffData
            {
                Id = row.BuffID,
                Name = string.IsNullOrEmpty(row.BuffName) ? "Buff" + row.BuffID : row.BuffName,
                Duration = row.BuffDuration,
                MaxStack = row.StackMaxCount > 0 ? (int)row.StackMaxCount : 1,
                StackRule = GetStackRule(row.BuffMergeType),

                // P9-4.12 扩展字段（缺列/空值安全回退）
                SubType = row.BuffSubType,
                IsDebuff = row.BuffSubType == 2, // 约定 BuffSubType=2 为减益
                States = row.BuffState,
                TriggerCondition = row.BuffTriggerCond,
                TriggerRate = row.BuffTriggerRate,
                TriggerParams = row.BuffTriggerParam,
                TriggerCooldown = (float)row.BuffTriggerCD,
                TriggerMaxCount = (int)row.BuffTriggerCount,
                AuraRange = GetAuraRange(row.AuraParams),
                AuraInterval = GetAuraInterval(row.AuraParams),
                DamageReduce = GetFirstValue(row.DamageReduce),
                ClearType = row.BuffClearType,
                ClearTypes = row.ClearTypes,
                DamageReflection = row.DamageReflection,
                LifeSteal = (float)row.LifeSteal,
                Tags = row.Tags,
                Icon = row.BuffIcon,
                Fx = string.IsNullOrEmpty(row.BuffFx) ? row.BuffEffectFx : row.BuffFx,
                TargetType = row.TargetType,
            };

            CVSReader.Seq3ListRef<float> attributes = row.BuffChangeAttribute;
            {
                for (int i = 0; i < attributes.Count; i++)
                {
                    int attributeId = (int)attributes[i, 0];
                    if (attributeId <= 0 || attributeId >= (int)AttributeType.Count) continue;

                    data.Modifiers.Add(new XBuffModifier(
                        (AttributeType)attributeId,
                        attributes[i, 1],
                        attributes[i, 2] > 0f));
                }
            }

            // BuffDOT 每 3 个值一组：(每跳伤害, 间隔秒, 跳数)；
            // 旧表未填间隔时按 1 秒处理，跳数 <= 0 表示持续到 Buff 结束。
            CVSReader.Seq3ListRef<int> dots = row.BuffDOT;
            if (dots.Count > 0)
            {
                for (int i = 0; i < dots.Count; i++)
                {
                    data.Dots.Add(new XBuffDot
                    {
                        Value = dots[i, 0],
                        Interval = dots[i, 1] > 0 ? dots[i, 1] : 1f,
                        Ticks = dots[i, 2],
                    });
                }
            }

            // BuffTriggerBuff / AuraAddBuffID 为 (buffId, level) 两列，取第一组。
            data.TriggerBuffId = GetPairId(row.BuffTriggerBuff, out int triggerLevel);
            data.TriggerBuffLevel = triggerLevel > 0 ? triggerLevel : 1;
            data.AuraBuffId = GetPairId(row.AuraAddBuffID, out int auraLevel);
            data.AuraBuffLevel = auraLevel > 0 ? auraLevel : 1;

            int triggerSkill;
            if (!string.IsNullOrEmpty(row.BuffTriggerSkill) && int.TryParse(row.BuffTriggerSkill, out triggerSkill))
                data.TriggerSkillId = triggerSkill;

            // ReduceSkillCD 每行 3 列：(技能 id 或 "All", 减少秒数, 保留列)，取第一行。
            CVSReader.Seq3ListRef<string> reduceCd = row.ReduceSkillCD;
            if (reduceCd.Count > 0)
            {
                int skillId;
                data.ReduceSkillCdId =
                    int.TryParse(reduceCd[0, 0], out skillId) ? skillId : 0;

                float seconds;
                if (float.TryParse(reduceCd[0, 1], out seconds)) data.ReduceSkillCdSeconds = seconds;
            }

            // P7-3 接线（Strangler）：BuffEditOverrides 覆盖合并，按实际命中的表行 (Id, Level)；
            // 无覆盖资产时零行为变化。
            if (applyOverrides) BuffEditOverrideStore.Apply(data, row.BuffID, row.BuffLevel);

            return data;
        }

        private static float GetAuraRange(float[] auraParams)
        {
            return auraParams != null && auraParams.Length > 0 ? auraParams[0] : 5f;
        }

        private static float GetAuraInterval(float[] auraParams)
        {
            return auraParams != null && auraParams.Length > 1 && auraParams[1] > 0f ? auraParams[1] : 1f;
        }

        private static float GetFirstValue(CVSReader.Seq2ListRef<double> values)
        {
            return values.Count > 0 ? (float)values[0, 1] : 0f;
        }

        private static int GetPairId(CVSReader.Seq2ListRef<int> pairs, out int level)
        {
            level = 0;
            if (pairs.Count == 0) return 0;
            level = pairs[0, 1];
            return pairs[0, 0];
        }

        /// <summary>创建并输出 Buff；找不到行返回 false。</summary>
        public bool TryCreate(int buffId, int level, out XBuffData data)
        {
            data = this.Create(buffId, level);
            return data != null;
        }

        /// <summary>BuffMergeType → 叠加规则（0 刷新 / 1 累层 / 2 独立，其他按刷新）。</summary>
        public static XBuffStackRule GetStackRule(int buffMergeType)
        {
            switch (buffMergeType)
            {
                case 1: return XBuffStackRule.AddStack;
                case 2: return XBuffStackRule.Independent;
                default: return XBuffStackRule.RefreshDuration;
            }
        }

        public void Clear()
        {
            this._rows.Clear();
        }

        private static long Key(int buffId, int level)
        {
            return ((long)buffId << 32) | (uint)Mathf.Max(0, level);
        }
    }
}
