using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 战斗实体（P9-4.5）：把属性、Buff、位置与生命值收口成一个可被命中/结算的对象。
    ///
    /// 职责边界：
    ///   - 纯 C#，不依赖 MonoBehaviour；位置由业务（副本/表现层）同步；
    ///   - 只负责"承伤/治疗/死亡判定/属性与 Buff 计时"，伤害公式在 DamageCalculator，
    ///     命中筛选在 XHitDetector，二者由 XCombatSystem 串起来；
    ///   - Buff 挂在实体自己的 XAttributes 上，实体的属性查询始终是最终值。
    ///
    /// 事件顺序：OnDamaged → OnHpChanged →（血量归零时）OnDied，死亡只触发一次。
    /// </summary>
    public sealed class XCombatEntity
    {
        /// <summary>实体唯一 id（副本内可用于回查表现对象，如同一份索引）。</summary>
        public int Id { get; }

        public string Name { get; set; }

        /// <summary>阵营：同队不会互相命中（0 玩家 / 1 敌方，业务可扩展）。</summary>
        public int Team { get; }

        /// <summary>等级（决定伤害结算查哪一行 CombatParamTable）。</summary>
        public int Level { get; set; } = 1;

        public XAttributes Attributes { get; } = new XAttributes();

        public XBuffContainer Buffs { get; }

        /// <summary>
        /// 战斗上下文（P2-1）：运行时战斗状态集合（Buff/超甲/仇恨/状态位/技能流程）。
        /// 由业务装配；未装配时为 null（既有代码仍直接使用各运行时）。
        /// </summary>
        public CombatContext Context { get; set; }

        /// <summary>世界坐标（命中判定用）。</summary>
        public Vector3 Position { get; set; }

        /// <summary>朝向（扇形/胶囊判定用），无需保证归一化。</summary>
        public Vector3 Forward { get; set; } = Vector3.forward;

        /// <summary>受击半径（米），命中判定时叠加到查询半径上。</summary>
        public float Radius { get; set; } = 0.5f;

        /// <summary>
        /// 不可选中谓词（原版 Logical.Not_Selected，潜地/隐身类技能施法期间无法被攻击选中）。
        /// 由业务层挂接（如敌方桥接：技能施法窗口内返回 true）；null 表示始终可选定。
        /// </summary>
        public Func<bool> IsUntargetable;

        /// <summary>当前是否不可被攻击选中（命中判定时跳过）。</summary>
        public bool Untargetable => this.IsUntargetable != null && this.IsUntargetable();

        public float CurrentHp { get; private set; }

        /// <summary>最大生命（含 Buff 修正，取属性最终值）。</summary>
        public float MaxHp => this.Attributes.GetFinal(AttributeType.MaxHP);

        public bool IsDead => this.CurrentHp <= 0f;

        /// <summary>受到伤害：参数为实际扣除量（溢出伤害被剩余血量截断）。</summary>
        public event Action<XCombatEntity, float> OnDamaged;

        /// <summary>被治疗：参数为实际回复量。</summary>
        public event Action<XCombatEntity, float> OnHealed;

        /// <summary>血量变化：当前值 + 最大值。</summary>
        public event Action<XCombatEntity, float, float> OnHpChanged;

        /// <summary>死亡（只触发一次，复活需调用 ResetHp）。</summary>
        public event Action<XCombatEntity> OnDied;

        public XCombatEntity(int id, string name, int team)
        {
            this.Id = id;
            this.Name = name;
            this.Team = team;
            this.Buffs = new XBuffContainer(this.Attributes);
        }

        /// <summary>便捷设置基础属性（等级成长/副本配置用）。</summary>
        public void SetBaseAttribute(AttributeType type, float value)
        {
            this.Attributes.SetBase(type, value);
        }

        /// <summary>按比例设置生命（默认回满）；升级/换职业保留血量百分比。</summary>
        public void ResetHp(float ratio = 1f)
        {
            this.CurrentHp = this.MaxHp * Mathf.Clamp01(ratio);
            this.OnHpChanged?.Invoke(this, this.CurrentHp, this.MaxHp);
        }

        /// <summary>
        /// 受到伤害。返回实际扣除量；已死亡或伤害非正返回 0 且不触发事件。
        /// </summary>
        public float ApplyDamage(float damage)
        {
            if (this.IsDead || damage <= 0f) return 0f;

            float actual = Mathf.Min(damage, this.CurrentHp);
            this.CurrentHp -= actual;
            if (this.CurrentHp < 0f) this.CurrentHp = 0f;

            this.OnDamaged?.Invoke(this, actual);
            this.OnHpChanged?.Invoke(this, this.CurrentHp, this.MaxHp);
            if (this.CurrentHp <= 0f) this.OnDied?.Invoke(this);
            return actual;
        }

        /// <summary>治疗。返回实际回复量；已死亡或数值非正返回 0。</summary>
        public float Heal(float amount)
        {
            if (this.IsDead || amount <= 0f) return 0f;

            float before = this.CurrentHp;
            this.CurrentHp = Mathf.Min(this.MaxHp, this.CurrentHp + amount);
            float healed = this.CurrentHp - before;
            if (healed <= 0f) return 0f;

            this.OnHealed?.Invoke(this, healed);
            this.OnHpChanged?.Invoke(this, this.CurrentHp, this.MaxHp);
            return healed;
        }

        /// <summary>推进 Buff 计时（副本 TickManager 或测试固定步长调用）。</summary>
        public void Tick(float deltaTime)
        {
            this.Buffs.Tick(deltaTime);
        }
    }
}
