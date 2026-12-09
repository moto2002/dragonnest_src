using System;
using System.Collections.Generic;

namespace NewFramework.Combat
{
    /// <summary>
    /// 战斗结算管线（P9-4.5）：实体 + 命中查询 + 伤害公式的串联层。
    ///
    /// 流程：几何筛选（XHitDetector）→ 阵营过滤 → DamageCalculator 计算 → 实体扣血 → 事件。
    /// 只依赖纯 C# 组件，副本、AI 与自测共用同一套结算路径。
    /// </summary>
    public sealed class XCombatSystem
    {
        private readonly List<XCombatEntity> _hits = new List<XCombatEntity>();

        public DamageCalculator Calculator { get; }

        /// <summary>一次伤害结算完成（攻击者、受击者、含中间值的结果）。</summary>
        public event Action<XCombatEntity, XCombatEntity, DamageResult> OnDamageResolved;

        /// <summary>实体被击杀（攻击者可能为 null；同一目标只触发一次）。</summary>
        public event Action<XCombatEntity, XCombatEntity> OnEntityDied;

        /// <summary>
        /// 伤害过滤钩子（P9-4.12）：在扣血前修正最终伤害，供 Buff 减伤/护盾等使用。
        /// 参数为（攻击者, 受击者, 原始伤害），返回修正后伤害；为空则不修正。
        /// </summary>
        public Func<XCombatEntity, XCombatEntity, float, float> DamageFilter;

        public XCombatSystem(DamageCalculator calculator = null)
        {
            this.Calculator = calculator ?? new DamageCalculator();
        }

        /// <summary>
        /// 单体结算。攻击者/受击者为空、受击者已死亡时返回零值结果且不触发事件。
        /// </summary>
        public DamageResult Resolve(XCombatEntity attacker, XCombatEntity defender,
                                    float skillRate, bool isMagic = false, float elementFactor = 0f)
        {
            if (attacker == null || defender == null || defender.IsDead) return default(DamageResult);

            DamageResult result = this.Calculator.Calculate(new DamageInput
            {
                Attacker = attacker.Attributes,
                Defender = defender.Attributes,
                AttackerLevel = attacker.Level,
                SkillRate = skillRate,
                IsMagic = isMagic,
                ElementFactor = elementFactor,
            });

            if (result.Damage <= 0f) return result;

            if (this.DamageFilter != null)
            {
                float filtered = this.DamageFilter(attacker, defender, result.Damage);
                if (filtered < 0f) filtered = 0f;
                result.Damage = filtered;
                if (result.Damage <= 0f) return result;
            }

            defender.ApplyDamage(result.Damage);
            this.OnDamageResolved?.Invoke(attacker, defender, result);
            if (defender.IsDead) this.OnEntityDied?.Invoke(attacker, defender);
            return result;
        }

        /// <summary>
        /// 范围结算：按查询形状筛选目标，跳过与攻击者同阵营的实体。
        /// 返回实际结算的目标数量（死亡目标不会进入）。
        /// </summary>
        public int ResolveArea(XCombatEntity attacker, in XHitQuery query, IReadOnlyList<XCombatEntity> targets,
                               float skillRate, bool isMagic = false, float elementFactor = 0f)
        {
            XHitDetector.Overlap(query, targets, this._hits);

            int count = 0;
            for (int i = 0; i < this._hits.Count; i++)
            {
                XCombatEntity target = this._hits[i];
                if (attacker != null && target.Team == attacker.Team) continue;

                this.Resolve(attacker, target, skillRate, isMagic, elementFactor);
                count++;
            }
            return count;
        }
    }
}
