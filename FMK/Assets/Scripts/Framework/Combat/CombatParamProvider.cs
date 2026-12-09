using System.Collections.Generic;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>
    /// 等级战斗参数提供者（驱动 CombatParamTable）。
    ///
    /// 表按 PlayerLevel 一行；运行时按等级精确查询，缺失则向下取最近等级（首行兜底）。
    /// 对应原版 XMainClient 中按等级取 CriticalBase / CritResistBase 等基础值的逻辑。
    /// </summary>
    public sealed class CombatParamProvider
    {
        private readonly Dictionary<int, CombatParamTable.RowData> _rows =
            new Dictionary<int, CombatParamTable.RowData>();
        private readonly List<int> _levels = new List<int>();

        public int RowCount => _rows.Count;

        /// <summary>从已解析的配置表建立索引。返回 false 表示表为空。</summary>
        public bool Load(CombatParamTable table)
        {
            _rows.Clear();
            _levels.Clear();

            if (table?.Table == null) return false;

            for (int i = 0; i < table.Table.Count; i++)
            {
                CombatParamTable.RowData row = table.Table[i];
                if (row == null) continue;
                _rows[row.PlayerLevel] = row;
            }

            _levels.AddRange(_rows.Keys);
            _levels.Sort();
            return _rows.Count > 0;
        }

        /// <summary>直接注入一行（内置默认值 / 单元测试）。</summary>
        public void SetRow(CombatParamTable.RowData row)
        {
            if (row == null) return;

            _rows[row.PlayerLevel] = row;
            if (!_levels.Contains(row.PlayerLevel))
            {
                _levels.Add(row.PlayerLevel);
                _levels.Sort();
            }
        }

        /// <summary>按等级取行；无精确匹配时取不高于该等级的最大行，再退回最低等级。</summary>
        public CombatParamTable.RowData Get(int level)
        {
            if (_rows.Count == 0) return null;
            if (_rows.TryGetValue(level, out CombatParamTable.RowData exact)) return exact;

            int best = -1;
            for (int i = 0; i < _levels.Count; i++)
            {
                if (_levels[i] <= level) best = _levels[i];
                else break;
            }
            if (best < 0) best = _levels[0];
            return _rows[best];
        }

        public void Clear()
        {
            _rows.Clear();
            _levels.Clear();
        }
    }
}
