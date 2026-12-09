using System.Collections.Generic;
using UnityEngine;
using NewFramework.Table;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>一次成长计算的快照（全部为归一化后的最终基础值）。</summary>
    public struct XGrowthValues
    {
        public int Level;
        public int ProfessionId;
        public float Strength, Agility, Intelligence, Vitality;
        public float MaxHP, MaxMP;
        public float PhysicalAttack, MagicAttack, PhysicalDefense, MagicDefense;
        public float Critical, CriticalResist, CriticalDamage;
        public float Stun, StunResist, Paralyze, ParalyzeResist;
    }

    /// <summary>
    /// 玩家数值成长层（S3）：真实表 playerlevel / professiongrowthpercent /
    /// professionconversionparameter / combatparamlist → 战斗属性。
    /// 公式：主属性 = 等级基础值 × 职业权重 / 1000；战斗属性 = Σ(主属性 × 换算系数)，
    /// 再按职业在 10 级的锚点归一化（HP 1000 / 物攻 34 / MP 300）。
    /// </summary>
    public sealed class XPlayerGrowth
    {
        public const int MaxLevel = 100;
        public const int ReferenceLevel = 10;
        public const float BaselineMaxHP = 1000f;
        public const float BaselinePhysicalAttack = 34f;
        public const float BaselineMaxMP = 300f;

        private readonly Dictionary<int, PlayerLevelTable.RowData> _levelRows = new Dictionary<int, PlayerLevelTable.RowData>();
        private readonly Dictionary<int, ProfessionGrowthPercentTable.RowData> _growthRows = new Dictionary<int, ProfessionGrowthPercentTable.RowData>();
        private readonly Dictionary<int, List<ProfessionConvertTable.RowData>> _convertRows = new Dictionary<int, List<ProfessionConvertTable.RowData>>();
        private readonly Dictionary<int, Anchor> _anchors = new Dictionary<int, Anchor>();
        private CombatParamTable _combat;

        private struct Anchor { public float HP, ATK, MP; }

        public bool Loaded { get; private set; }
        public int LevelRows { get; private set; }
        public int GrowthRows { get; private set; }
        public int ConvertRows { get; private set; }
        public int CombatRows { get; private set; }
        public CombatParamTable CombatParams => _combat;

        public bool Load()
        {
            Loaded = false;
            var levels = new PlayerLevelTable();
            var growth = new ProfessionGrowthPercentTable();
            var convert = new ProfessionConvertTable();
            _combat = new CombatParamTable();

            bool ok = LoadOne("playerlevel", levels);
            ok &= LoadOne("professiongrowthpercent", growth);
            ok &= LoadOne("professionconversionparameter", convert);
            ok &= LoadOne("combatparamlist", _combat);
            if (!ok) return false;

            _levelRows.Clear();
            _growthRows.Clear();
            _convertRows.Clear();
            _anchors.Clear();
            foreach (var r in levels.Table) if (r != null) _levelRows[r.Level] = r;
            foreach (var r in growth.Table) if (r != null) _growthRows[r.ProfessionID] = r;
            foreach (var r in convert.Table)
            {
                if (r == null) continue;
                if (!_convertRows.TryGetValue(r.ProfessionID, out var list))
                {
                    list = new List<ProfessionConvertTable.RowData>();
                    _convertRows[r.ProfessionID] = list;
                }
                list.Add(r);
            }

            if (_levelRows.Count == 0 || _growthRows.Count == 0 || _convertRows.Count == 0) return false;

            LevelRows = _levelRows.Count;
            GrowthRows = _growthRows.Count;
            ConvertRows = convert.Table.Count;
            CombatRows = _combat.Table.Count;
            BuildAnchors();
            Loaded = true;
            return true;
        }

        private static bool LoadOne(string name, CVSReader table)
        {
            bool ok = OriginalTableLoader.TryLoad(name, table, out _, out string error);
            if (!ok) Debug.LogWarning("[XPlayerGrowth] 表加载失败 " + name + ": " + error);
            return ok;
        }

        /// <summary>等级基础值：&lt;15 用 InitialAttr，15~49 用 Trans1Attr，≥50 用 Trans2Attr。</summary>
        public float BaseAttr(int level)
        {
            var row = GetLevelRow(level);
            if (row == null) return 0f;
            if (level >= 50) return (float)row.Trans2Attr;
            if (level >= 15) return (float)row.Trans1Attr;
            return (float)row.InitialAttr;
        }

        /// <summary>等级战力比例（相对 10 级），用于敌人数值缩放。</summary>
        public float LevelRatio(int level)
        {
            float base10 = BaseAttr(ReferenceLevel);
            return base10 > 0f ? BaseAttr(level) / base10 : 1f;
        }

        public long ExpToNext(int level)
        {
            if (level >= MaxLevel) return 0;
            var row = GetLevelRow(level + 1);
            return row != null ? row.Exp : 0;
        }

        public int SkillPointGain(int level)
        {
            var row = GetLevelRow(level);
            return row != null ? row.AddSkillPoint : 0;
        }

        public int SkillPointsAt(int level)
        {
            int sum = 0;
            for (int i = 2; i <= level; i++) sum += SkillPointGain(i);
            return sum;
        }

        public bool ApplyTo(DamageCalculator calculator)
        {
            if (calculator == null || _combat == null || _combat.Table.Count == 0) return false;
            return calculator.Params.Load(_combat);
        }

        public static bool IsMagicProfession(int professionId)
        {
            return professionId >= 3 && professionId <= 5;
        }

        public XGrowthValues Evaluate(int professionId, int level)
        {
            level = Mathf.Clamp(level, 1, MaxLevel);
            var value = new XGrowthValues { Level = level, ProfessionId = professionId };
            if (!ComputeRaw(professionId, level, out Raw raw)) return value;

            Anchor anchor = GetAnchor(professionId);
            value.Strength = raw.Str;
            value.Agility = raw.Agi;
            value.Intelligence = raw.Int;
            value.Vitality = raw.Vit;
            value.MaxHP = raw.HP * anchor.HP;
            value.MaxMP = raw.MP * anchor.MP;
            value.PhysicalAttack = raw.PA * anchor.ATK;
            value.MagicAttack = raw.MA * anchor.ATK;
            value.PhysicalDefense = raw.PD * anchor.ATK;
            value.MagicDefense = raw.MD * anchor.ATK;
            value.Critical = raw.Crit * anchor.ATK;
            value.CriticalResist = raw.CritRes * anchor.ATK;
            value.CriticalDamage = raw.CritDmg * anchor.ATK;
            value.Stun = raw.Stun * anchor.ATK;
            value.StunResist = raw.StunRes * anchor.ATK;
            value.Paralyze = raw.Para * anchor.ATK;
            value.ParalyzeResist = raw.ParaRes * anchor.ATK;
            return value;
        }

        private struct Raw
        {
            public float Str, Agi, Int, Vit;
            public float HP, MP, PA, MA, PD, MD;
            public float Crit, CritRes, CritDmg, Stun, StunRes, Para, ParaRes;
        }

        private bool ComputeRaw(int professionId, int level, out Raw raw)
        {
            raw = default;
            ProfessionGrowthPercentTable.RowData growth = GetGrowthRow(professionId);
            float baseAttr = BaseAttr(level);
            if (growth == null || baseAttr <= 0f) return false;

            raw.Str = baseAttr * growth.Strength / 1000f;
            raw.Agi = baseAttr * growth.Agility / 1000f;
            raw.Int = baseAttr * growth.Intelligence / 1000f;
            raw.Vit = baseAttr * growth.Vitality / 1000f;

            if (!_convertRows.TryGetValue(professionId, out var rows))
            {
                if (!_convertRows.TryGetValue(1, out rows)) return false;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                float stat;
                switch (r.AttributeID)
                {
                    case 1: stat = raw.Str; break;
                    case 2: stat = raw.Agi; break;
                    case 3: stat = raw.Int; break;
                    case 4: stat = raw.Vit; break;
                    default: continue;
                }
                raw.PA += stat * (float)r.PhysicalAtk;
                raw.MA += stat * (float)r.MagicAtk;
                raw.PD += stat * (float)r.PhysicalDef;
                raw.MD += stat * (float)r.MagicDef;
                raw.HP += stat * (float)r.MaxHP;
                raw.MP += stat * (float)r.MaxMP;
                raw.Crit += stat * (float)r.Critical;
                raw.CritRes += stat * (float)r.CritResist;
                raw.CritDmg += stat * (float)r.CritDamage;
                raw.Stun += stat * (float)r.Stun;
                raw.StunRes += stat * (float)r.StunResist;
                raw.Para += stat * (float)r.Paralyze;
                raw.ParaRes += stat * (float)r.ParaResist;
            }
            return true;
        }

        private void BuildAnchors()
        {
            foreach (int prof in _convertRows.Keys)
            {
                if (!ComputeRaw(prof, ReferenceLevel, out Raw raw)) continue;
                _anchors[prof] = new Anchor
                {
                    HP = raw.HP > 0f ? BaselineMaxHP / raw.HP : 1f,
                    ATK = raw.PA > 0f ? BaselinePhysicalAttack / raw.PA : 1f,
                    MP = raw.MP > 0f ? BaselineMaxMP / raw.MP : 1f,
                };
            }
        }

        private Anchor GetAnchor(int professionId)
        {
            if (_anchors.TryGetValue(professionId, out Anchor anchor)) return anchor;
            return _anchors.TryGetValue(1, out anchor) ? anchor : new Anchor { HP = 1f, ATK = 1f, MP = 1f };
        }

        private ProfessionGrowthPercentTable.RowData GetGrowthRow(int professionId)
        {
            if (_growthRows.TryGetValue(professionId, out var row)) return row;
            return _growthRows.TryGetValue(1, out row) ? row : null;
        }

        private PlayerLevelTable.RowData GetLevelRow(int level)
        {
            if (_levelRows.Count == 0) return null;
            if (_levelRows.TryGetValue(level, out var exact)) return exact;
            int best = -1;
            foreach (int key in _levelRows.Keys)
            {
                if (key <= level && key > best) best = key;
            }
            if (best < 0) return null;
            return _levelRows[best];
        }
    }
}
