using System;

namespace NewFramework.Combat
{
    /// <summary>
    /// 战斗上下文（P2-1）：单个战斗实体的运行时战斗状态集合。
    ///
    /// 收拢 Buff 运行时、超甲、仇恨、控制状态位与当前技能流程引用，
    /// 作为后续 Buff/超甲/仇恨规则的唯一入口。
    ///
    /// Strangler：P2-1 只建立容器与装配（实体持有 + 业务双写），
    /// 既有宿主数组（_enemyBuffRuntimes 等）仍是读取路径，P2-3 再切换。
    /// </summary>
    public sealed class CombatContext
    {
        public XCombatEntity Entity { get; }

        public XBuffRuntime Buffs { get; }

        public XSuperArmorRuntime SuperArmor { get; }

        public XEnmityRuntime Enmity { get; }

        /// <summary>控制状态位（眩晕/沉默/定身/无敌/霸体/嘲讽），由 Buff 运行时汇总。</summary>
        public XBuffStateComponent State => this.Buffs != null ? this.Buffs.State : null;

        /// <summary>当前技能流程（未施法为 null）；玩家/敌人施法时由宿主写入。</summary>
        public ISkillFlow SkillFlow { get; set; }

        /// <summary>用既有运行时装配上下文（不重建实例，保证与宿主数组共享同一份状态）。</summary>
        public CombatContext(XCombatEntity entity, XBuffRuntime buffs,
                             XSuperArmorRuntime superArmor = null, XEnmityRuntime enmity = null)
        {
            this.Entity = entity ?? throw new ArgumentNullException(nameof(entity));
            this.Buffs = buffs;
            this.SuperArmor = superArmor;
            this.Enmity = enmity;
        }

        /// <summary>按需新建运行时并装配（Buff 默认解析走 provider）。</summary>
        public static CombatContext Create(XCombatEntity entity, XBuffTableProvider provider = null,
                                           XSuperArmorRuntime superArmor = null, XEnmityRuntime enmity = null)
        {
            if (entity == null) throw new ArgumentNullException(nameof(entity));
            return new CombatContext(entity, new XBuffRuntime(entity, provider), superArmor, enmity);
        }

        /// <summary>当前嘲讽来源（Buff 状态位 Taunt 的施法者）；无则 null。</summary>
        public XCombatEntity Taunter => this.Buffs != null ? this.Buffs.GetTaunter() : null;

        /// <summary>统一施加 Buff（来源/层数/时间轴唯一由 XBuffRuntime 计算）。</summary>
        public bool ApplyBuff(XBuffData data, XCombatEntity caster = null)
        {
            return this.Buffs != null && this.Buffs.Apply(data, caster);
        }

        public bool RemoveBuff(int buffId)
        {
            return this.Buffs != null && this.Buffs.Remove(buffId);
        }

        public int GetStacks(int buffId)
        {
            return this.Buffs != null ? this.Buffs.GetStacks(buffId) : 0;
        }

        /// <summary>技能施放通知（触发 OnSkillCast 类 Buff）。</summary>
        public void NotifySkillCast(int skillId)
        {
            this.Buffs?.NotifySkillCast(skillId);
        }

        /// <summary>击杀通知（触发 OnKill 类 Buff）。</summary>
        public void NotifyKill(XCombatEntity victim)
        {
            this.Buffs?.NotifyKill(victim);
        }

        /// <summary>推进上下文内的 Buff/超甲/仇恨计时（不含技能流程与实体血量）。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            this.Buffs?.Tick(deltaTime);
            this.SuperArmor?.Tick(deltaTime);
            this.Enmity?.Tick(deltaTime);
        }
    }
}
