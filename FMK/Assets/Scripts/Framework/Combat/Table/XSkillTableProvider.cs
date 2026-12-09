using System.Collections.Generic;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能表驱动（P9-4.7）：把 BattleCommandTable 的指令行转换成 XSkillData。
    ///
    /// 语义约定：
    ///   - 每行对应一段连招，行序按 id 升序；content 为指令名（如 ToJA_1_0），为空时退回 name；
    ///   - BattleCommandTable 只描述"有哪些指令"，不携带时序/倍率，因此时序用框架默认值，
    ///     倍率按段序取默认曲线（1.0 / 1.2 / 1.5，超出后每段 +0.2），保证与原三段连招一致；
    ///   - 表为空或未加载时回退 XSkillData.CreateThreeStageCombo，副本可在无表环境下运行。
    /// </summary>
    public sealed class XSkillTableProvider
    {
        private static readonly float[] DefaultRates = { 1.0f, 1.2f, 1.5f };

        private readonly List<BattleCommandTable.RowData> _rows = new List<BattleCommandTable.RowData>();

        public int RowCount => this._rows.Count;

        /// <summary>从已解析的表建立索引（按 id 升序）。返回 false 表示表为空。</summary>
        public bool Load(BattleCommandTable table)
        {
            this._rows.Clear();
            if (table?.Table == null) return false;

            for (int i = 0; i < table.Table.Count; i++)
            {
                BattleCommandTable.RowData row = table.Table[i];
                if (row != null) this._rows.Add(row);
            }

            this._rows.Sort((a, b) => a.id.CompareTo(b.id));
            return this._rows.Count > 0;
        }

        /// <summary>直接注入一行（内置默认数据 / 单元测试）。</summary>
        public void SetRow(BattleCommandTable.RowData row)
        {
            if (row == null) return;
            this._rows.Add(row);
            this._rows.Sort((a, b) => a.id.CompareTo(b.id));
        }

        /// <summary>按表行生成连招技能；表为空时回退标准三段。</summary>
        public XSkillData Create(int skillId, string name, float cooldown, float comboWindow = 0.5f)
        {
            if (this._rows.Count == 0)
                return XSkillData.CreateThreeStageCombo(skillId, name, cooldown);

            var data = new XSkillData
            {
                Id = skillId,
                Name = name,
                Type = XSkillType.JACombo,
                Cooldown = cooldown,
                ComboWindow = comboWindow,
            };

            for (int i = 0; i < this._rows.Count; i++)
            {
                BattleCommandTable.RowData row = this._rows[i];
                data.Segments.Add(new XSkillSegment
                {
                    Command = string.IsNullOrEmpty(row.content) ? row.name : row.content,
                    DamageRate = i < DefaultRates.Length
                        ? DefaultRates[i]
                        : DefaultRates[DefaultRates.Length - 1] + 0.2f * (i - DefaultRates.Length + 1),
                });
            }
            return data;
        }

        public void Clear()
        {
            this._rows.Clear();
        }
    }
}
