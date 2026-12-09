using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能伤害倍率曲线（S3）：Combo 段固定曲线，主动技沿用编译期基础倍率；
    /// 技能等级 1 时结果与 S1 写死值完全一致。
    /// </summary>
    public static class XSkillRateCurve
    {
        /// <summary>技能等级每提升 1 级的伤害加成。</summary>
        public const float PerLevelBonus = 0.08f;

        public static float LevelMultiplier(int skillLevel)
        {
            return skillLevel <= 1 ? 1f : 1f + PerLevelBonus * (skillLevel - 1);
        }

        public static float ForSkill(SkillCategory category, int segmentIndex, float legacyRate, int skillLevel = 1)
        {
            float baseRate;
            switch (category)
            {
                case SkillCategory.Combo:
                    baseRate = 1f + 0.15f * Mathf.Max(0, segmentIndex);
                    break;
                case SkillCategory.Buff:
                    return 0f;
                default:
                    baseRate = legacyRate;
                    break;
            }
            return baseRate * LevelMultiplier(skillLevel);
        }
    }
}
