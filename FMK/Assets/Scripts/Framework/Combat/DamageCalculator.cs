using System;
using UnityEngine;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>一次伤害结算的输入。</summary>
    public struct DamageInput
    {
        public XAttributes Attacker;
        public XAttributes Defender;

        /// <summary>攻击方等级（决定查哪一行 CombatParamTable）。</summary>
        public int AttackerLevel;

        /// <summary>技能倍率：1 = 100%。</summary>
        public float SkillRate;

        /// <summary>true 走魔法攻防，false 走物理攻防。</summary>
        public bool IsMagic;

        /// <summary>额外元素系数（技能自带元素加成），叠加到攻击方 ElementAttack。</summary>
        public float ElementFactor;
    }

    /// <summary>伤害结算结果（含各项中间值，便于战斗日志与调试）。</summary>
    public struct DamageResult
    {
        public float RawDamage;
        public float Damage;
        public bool IsCritical;
        public float CriticalChance;
        public float CriticalMultiplier;
        public float DefenseReduction;
        public float ElementMultiplier;
        public float FinalRate;
    }

    /// <summary>
    /// 伤害计算器（战斗数值收口的公式层）。
    ///
    /// 默认公式（可用表/代码替换，保持可解释）：
    ///   暴击率   = clamp01((Crit + CriticalBase) / (Crit + CriticalBase + CritResist + CritResistBase + 100))
    ///   暴击倍率 = 1 + CritDamageBase/10000 + 攻方CriticalDamage - 守方CriticalDamageResist（≥1）
    ///   防御减伤 = Def / (Def + K)，K 取表中该等级 PhysicalDef/MagicDef（≥1）
    ///   增伤系数 = 1 + 攻方FinalDamageRate - 守方FinalDamageReduce（≥0）
    ///   元素系数 = clamp(1 + (元素攻击 - 元素抗性) × 0.001, ≥0.1)
    ///   最终伤害 = 攻击 × 技能倍率 × (1 - 减伤) × 暴击倍率 × 增伤系数 × 元素系数（≥1）
    ///
    /// 随机源通过 <see cref="Random01"/> 注入，测试可完全确定化。
    /// </summary>
    public sealed class DamageCalculator
    {
        public const float MinDamage = 1f;

        /// <summary>等级参数表（CombatParamTable 驱动）。</summary>
        public CombatParamProvider Params { get; } = new CombatParamProvider();

        /// <summary>随机源：返回 [0,1)。默认 UnityEngine.Random。</summary>
        public Func<float> Random01 { get; set; } = () => UnityEngine.Random.value;

        /// <summary>直接注入等级参数行（内置默认值 / 测试）。</summary>
        public void SetLevelParam(CombatParamTable.RowData row) => Params.SetRow(row);

        public DamageResult Calculate(DamageInput input)
        {
            var result = new DamageResult();
            if (input.Attacker == null || input.Defender == null) return result;

            CombatParamTable.RowData p = Params.Get(input.AttackerLevel);

            AttributeType atkType = input.IsMagic ? AttributeType.MagicAttack : AttributeType.PhysicalAttack;
            AttributeType defType = input.IsMagic ? AttributeType.MagicDefense : AttributeType.PhysicalDefense;

            float attack = input.Attacker.GetFinal(atkType);
            float defense = input.Defender.GetFinal(defType);
            float skillRate = Mathf.Max(0f, input.SkillRate);

            result.RawDamage = attack * skillRate;
            if (result.RawDamage <= 0f) return result;

            // —— 暴击 ——
            float critBase = p != null ? p.CriticalBase : 0f;
            float critResBase = p != null ? p.CritResistBase : 0f;
            float crit = input.Attacker.GetFinal(AttributeType.Critical) + critBase;
            float critRes = input.Defender.GetFinal(AttributeType.CriticalResist) + critResBase;

            result.CriticalChance = Mathf.Clamp01(crit / Mathf.Max(1f, crit + critRes + 100f));
            result.IsCritical = Random01 != null && Random01() < result.CriticalChance;

            float critDmgBase = p != null ? p.CritDamageBase : 0f;
            result.CriticalMultiplier = 1f
                + critDmgBase * 0.0001f
                + input.Attacker.GetFinal(AttributeType.CriticalDamage)
                - input.Defender.GetFinal(AttributeType.CriticalDamageResist);
            result.CriticalMultiplier = Mathf.Max(1f, result.CriticalMultiplier);

            // —— 防御减伤 ——
            float k = p != null ? (input.IsMagic ? p.MagicDef : p.PhysicalDef) : 0f;
            k = Mathf.Max(1f, k);
            result.DefenseReduction = Mathf.Clamp01(defense / (defense + k));

            // —— 增伤/减伤 ——
            float finalRate = 1f
                + input.Attacker.GetFinal(AttributeType.FinalDamageRate)
                - input.Defender.GetFinal(AttributeType.FinalDamageReduce);
            result.FinalRate = Mathf.Max(0f, finalRate);

            // —— 元素 ——
            float elemAtkBase = p != null ? p.ElementAtk : 0f;
            float elemResBase = p != null ? p.ElementDef : 0f;
            float elemAtk = input.Attacker.GetFinal(AttributeType.ElementAttack) + elemAtkBase + input.ElementFactor;
            float elemRes = input.Defender.GetFinal(AttributeType.ElementResist) + elemResBase;
            result.ElementMultiplier = Mathf.Max(0.1f, 1f + (elemAtk - elemRes) * 0.001f);

            // —— 合成 ——
            float damage = result.RawDamage
                           * (1f - result.DefenseReduction)
                           * (result.IsCritical ? result.CriticalMultiplier : 1f)
                           * result.FinalRate
                           * result.ElementMultiplier;

            result.Damage = Mathf.Max(MinDamage, damage);
            return result;
        }
    }
}
