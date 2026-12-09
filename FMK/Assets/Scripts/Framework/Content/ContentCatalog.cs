using System;
using System.Collections.Generic;
using NewFramework.Combat;

namespace NewFramework.Content
{
    /// <summary>
    /// 内容目录（P0 内容层核心）：统一收敛技能 / Buff / 敌人家族 / 行为树绑定的
    /// 查询、索引与校验入口，隐藏“技能来自 XML、Buff 来自二进制表、家族来自 C#/资产、
    /// 行为树来自 BD 资产”这四种来源差异。
    ///
    /// 纯 C#（除内容类型外不依赖 Unity 运行时），编辑器与运行时共用；
    /// 资产/文件的装配由外部 Adapter 负责（Strangler：旧来源可继续作为 Adapter）。
    /// </summary>
    public sealed class ContentCatalog
    {
        private readonly List<XSkillData> _allSkills = new List<XSkillData>();
        private readonly Dictionary<string, XSkillData> _skills = new Dictionary<string, XSkillData>(StringComparer.Ordinal);
        private readonly List<XBuffData> _allBuffs = new List<XBuffData>();
        private readonly Dictionary<int, XBuffData> _buffs = new Dictionary<int, XBuffData>();
        private readonly List<XEnemyFamilyDef> _families = new List<XEnemyFamilyDef>();
        private readonly Dictionary<string, string> _treeBindings = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>敌人家族（按编成槽位顺序）。</summary>
        public IReadOnlyList<XEnemyFamilyDef> Families { get { return _families; } }

        /// <summary>技能名 → 技能（同名后注册覆盖查询）。</summary>
        public IReadOnlyDictionary<string, XSkillData> Skills { get { return _skills; } }

        /// <summary>BuffId → Buff。</summary>
        public IReadOnlyDictionary<int, XBuffData> Buffs { get { return _buffs; } }

        // ============================================================
        //  注册（Adapter 将各来源数据灌入）
        // ============================================================

        public void AddSkill(XSkillData skill)
        {
            if (skill == null) return;
            _allSkills.Add(skill);
            _skills[skill.Name ?? string.Empty] = skill;
        }

        public void AddBuff(XBuffData buff)
        {
            if (buff == null) return;
            _allBuffs.Add(buff);
            _buffs[buff.Id] = buff;
        }

        public void AddFamily(XEnemyFamilyDef family)
        {
            if (family == null) return;
            _families.Add(family);
        }

        /// <summary>登记“家族 key → 行为树资源路径”（相对 Resources，如 AI/Enemy_Default）。</summary>
        public void SetBehaviorTree(string familyKey, string resourcePath)
        {
            if (string.IsNullOrEmpty(familyKey)) return;
            _treeBindings[familyKey] = resourcePath ?? string.Empty;
        }

        // ============================================================
        //  查询
        // ============================================================

        public bool TryGetSkill(string name, out XSkillData skill)
        {
            return _skills.TryGetValue(name ?? string.Empty, out skill);
        }

        public bool TryGetBuff(int id, out XBuffData buff)
        {
            return _buffs.TryGetValue(id, out buff);
        }

        /// <summary>按编成槽位取家族（越界返回 null）。</summary>
        public XEnemyFamilyDef GetFamily(int index)
        {
            return index >= 0 && index < _families.Count ? _families[index] : null;
        }

        /// <summary>按 FamilyKey 取第一个匹配家族（同 key 允许普通/精英变体，故可能多匹配）。</summary>
        public XEnemyFamilyDef FindFamily(string familyKey)
        {
            if (string.IsNullOrEmpty(familyKey)) return null;
            for (int i = 0; i < _families.Count; i++)
                if (string.Equals(_families[i].FamilyKey, familyKey, StringComparison.Ordinal))
                    return _families[i];
            return null;
        }

        public bool TryGetBehaviorTree(string familyKey, out string resourcePath)
        {
            return _treeBindings.TryGetValue(familyKey ?? string.Empty, out resourcePath);
        }

        // ============================================================
        //  校验
        // ============================================================

        /// <summary>统一校验：ID 唯一、必填字段、数值合法、行为树绑定引用存在。</summary>
        public ContentValidationReport Validate()
        {
            var report = new ContentValidationReport();

            ValidateSkills(report);
            ValidateBuffs(report);
            ValidateFamilies(report);
            ValidateBindings(report);

            return report;
        }

        private void ValidateSkills(ContentValidationReport report)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _allSkills.Count; i++)
            {
                XSkillData skill = _allSkills[i];
                if (skill == null) continue;
                string name = skill.Name ?? string.Empty;
                if (string.IsNullOrEmpty(name)) report.Error("技能缺少 Name（index=" + i + "）");
                else if (!seen.Add(name)) report.Error("技能名重复：" + name);
                if (skill.SegmentCount <= 0) report.Error("技能无段：" + name);
                if (skill.Cooldown < 0f) report.Error("技能冷却为负：" + name);
            }
        }

        private void ValidateBuffs(ContentValidationReport report)
        {
            var seen = new HashSet<int>();
            for (int i = 0; i < _allBuffs.Count; i++)
            {
                XBuffData buff = _allBuffs[i];
                if (buff == null) continue;
                if (buff.Id <= 0) report.Error("BuffId 非法：" + buff.Id + "（" + (buff.Name ?? string.Empty) + "）");
                else if (!seen.Add(buff.Id)) report.Error("BuffId 重复：" + buff.Id);
                if (buff.Duration < 0f) report.Error("Buff 时长为负：" + buff.Id);
                if (buff.MaxStack < 1) report.Error("Buff 最大层数 < 1：" + buff.Id);
            }
        }

        private void ValidateFamilies(ContentValidationReport report)
        {
            if (_families.Count == 0)
            {
                report.Warn("未配置敌人家族");
                return;
            }

            for (int i = 0; i < _families.Count; i++)
            {
                XEnemyFamilyDef fam = _families[i];
                if (fam == null) { report.Error("敌人家族槽位为空（index=" + i + "）"); continue; }
                string tag = (fam.FamilyKey ?? string.Empty) + "#" + i;
                if (string.IsNullOrEmpty(fam.FamilyKey)) report.Error("敌人家族缺少 FamilyKey（index=" + i + "）");
                if (fam.Models == null || fam.Models.Length == 0) report.Error("敌人家族缺少模型：" + tag);
                if (fam.AttackInterval <= 0f) report.Error("敌人家族攻击间隔非法：" + tag);
                if (fam.AttackRange <= 0f) report.Error("敌人家族攻击距离非法：" + tag);
                if (fam.MoveSpeed <= 0f) report.Error("敌人家族移速非法：" + tag);
                if (fam.Elite && string.IsNullOrEmpty(fam.EliteSkill)) report.Warn("精英家族未配置 EliteSkill：" + tag);
            }
        }

        private void ValidateBindings(ContentValidationReport report)
        {
            foreach (KeyValuePair<string, string> pair in _treeBindings)
            {
                if (string.IsNullOrEmpty(pair.Value))
                    report.Warn("行为树绑定为空：" + pair.Key);
                if (FindFamily(pair.Key) == null)
                    report.Warn("行为树绑定的家族不存在：" + pair.Key);
            }
        }
    }
}
