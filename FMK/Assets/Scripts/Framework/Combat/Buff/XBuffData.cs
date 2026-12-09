using System;
using System.Collections.Generic;

namespace NewFramework.Combat
{
    /// <summary>Buff 触发条件（对齐原版 BuffTriggerCond 的常用集合，P9-4.12）。</summary>
    public enum XBuffTriggerCondition
    {
        None = 0,
        OnDamageDealt = 1,
        OnDamageTaken = 2,
        OnKill = 3,
        OnSkillCast = 4,
        HpBelowPercent = 5,
    }

    /// <summary>
    /// Buff 控制状态位（P9-4.12）。
    /// 与属性修正分离：属性走 XAttributes/XBuffContainer，状态位由 XBuffStateComponent 汇总。
    /// </summary>
    [Flags]
    public enum XBuffStateFlags
    {
        None = 0,
        Stun = 1 << 0,
        Silence = 1 << 1,
        Root = 1 << 2,
        Disarm = 1 << 3,
        Invincible = 1 << 4,
        Unyielding = 1 << 5,
        Taunt = 1 << 6,
    }

    /// <summary>Buff 持续伤害配置（P9-4.12）：固定值或按施法者属性折算。</summary>
    [Serializable]
    public sealed class XBuffDot
    {
        /// <summary>每跳固定伤害（FromCasterAttributeId &lt; 0 时使用）。</summary>
        public float Value;

        /// <summary>跳伤间隔（秒）。</summary>
        public float Interval = 1f;

        /// <summary>跳伤次数；&lt;= 0 表示持续到 Buff 结束。</summary>
        public int Ticks;

        /// <summary>按施法者属性折算时的属性 id（-1 = 固定值）。</summary>
        public int FromCasterAttributeId = -1;

        /// <summary>属性折算系数（最终伤害 = 属性最终值 × 系数）。</summary>
        public float FromCasterFactor = 1f;
    }

    /// <summary>Buff 叠加规则。</summary>
    public enum XBuffStackRule
    {
        /// <summary>重复施加只刷新持续时间，始终 1 层。</summary>
        RefreshDuration = 0,

        /// <summary>重复施加累加层数（封顶 MaxStack），所有层共享一个到期时间，到期全部移除。</summary>
        AddStack = 1,

        /// <summary>每次施放生成独立实例、独立计时，按到期时间逐个移除。</summary>
        Independent = 2,
    }

    /// <summary>单条属性修正。IsPercent 为 true 时 Value 用小数（0.2 = +20%）。</summary>
    [Serializable]
    public struct XBuffModifier
    {
        public AttributeType Attribute;

        public float Value;

        public bool IsPercent;

        public XBuffModifier(AttributeType attribute, float value, bool isPercent)
        {
            this.Attribute = attribute;
            this.Value = value;
            this.IsPercent = isPercent;
        }
    }

    /// <summary>
    /// Buff 配置（P9-4.4）。
    ///
    /// 语义：
    ///   - Duration 必填且 &gt; 0（本阶段不做永久 Buff）；
    ///   - MaxStack &lt;= 0 按 1 处理；
    ///   - 加减攻等属性修正通过 XBuffContainer 施加到 XAttributes 的 ADD/PERCENT 层，
    ///     最终值仍走 (基础 + 加法) × (1 + 百分比)，因此多 Buff 叠加顺序不影响结果。
    /// </summary>
    [Serializable]
    public class XBuffData
    {
        public int Id;

        public string Name;

        /// <summary>持续时间（秒）。</summary>
        public float Duration = 5f;

        /// <summary>最大层数（&lt;= 0 按 1 处理）。</summary>
        public int MaxStack = 1;

        public XBuffStackRule StackRule = XBuffStackRule.RefreshDuration;

        /// <summary>减益标记（仅用于表现/筛选，不影响属性计算）。</summary>
        public bool IsDebuff;

        public List<XBuffModifier> Modifiers = new List<XBuffModifier>();

        // ============================================================
        //  P9-4.12 扩展：状态/持续伤害/触发/光环/减伤/驱散/反射/吸血/减 CD
        // ============================================================

        /// <summary>Buff 子类型（数据保留，对齐 BuffSubType）。</summary>
        public int SubType;

        /// <summary>控制状态位（按 XBuffStateFlags 聚合，多个值按位或）。</summary>
        public int[] States;

        /// <summary>持续伤害配置（对齐 BuffDOT）。</summary>
        public List<XBuffDot> Dots = new List<XBuffDot>();

        /// <summary>触发条件（XBuffTriggerCondition）。</summary>
        public int TriggerCondition;

        /// <summary>触发概率（0~1）。</summary>
        public float TriggerRate = 1f;

        /// <summary>触发条件参数（如 HP 百分比阈值，0~1）。</summary>
        public string[] TriggerParams;

        /// <summary>触发时对自己施加的 Buff id（0 = 不施加）。</summary>
        public int TriggerBuffId;

        public int TriggerBuffLevel = 1;

        /// <summary>触发时抛出的技能 id（0 = 不触发技能），由业务监听执行。</summary>
        public int TriggerSkillId;

        /// <summary>触发冷却（秒）。</summary>
        public float TriggerCooldown;

        /// <summary>最大触发次数（&lt;= 0 表示不限）。</summary>
        public int TriggerMaxCount;

        /// <summary>光环：周期性给范围内目标施加的 Buff id（0 = 无）。</summary>
        public int AuraBuffId;

        public int AuraBuffLevel = 1;

        /// <summary>光环间隔（秒）。</summary>
        public float AuraInterval = 1f;

        /// <summary>光环范围（米）。</summary>
        public float AuraRange = 5f;

        /// <summary>减伤（0~1，按乘法叠加）。</summary>
        public float DamageReduce;

        /// <summary>驱散类型（对齐 BuffClearType；0 = 不可驱散）。</summary>
        public int ClearType;

        /// <summary>附加驱散类型。</summary>
        public int[] ClearTypes;

        /// <summary>伤害反射比例（0~1）。</summary>
        public float DamageReflection;

        /// <summary>吸血比例（0~1）。</summary>
        public float LifeSteal;

        /// <summary>减少技能冷却的秒数。</summary>
        public float ReduceSkillCdSeconds;

        /// <summary>限定减少冷却的技能 id（0 = 全部）。</summary>
        public int ReduceSkillCdId;

        /// <summary>Buff 标签（筛选/驱散用）。</summary>
        public uint[] Tags;

        /// <summary>图标资源键（UI 展示）。</summary>
        public string Icon;

        /// <summary>特效资源键（表现层挂点播放）。</summary>
        public string Fx;

        /// <summary>光环目标类型：0 = 自身，1 = 同阵营，2 = 敌对。</summary>
        public int TargetType;

        /// <summary>控制状态位聚合。</summary>
        public XBuffStateFlags StateFlags
        {
            get
            {
                XBuffStateFlags flags = XBuffStateFlags.None;
                if (this.States == null) return flags;
                for (int i = 0; i < this.States.Length; i++)
                    flags |= (XBuffStateFlags)this.States[i];
                return flags;
            }
        }

        /// <summary>是否带有指定标签。</summary>
        public bool HasTag(uint tag)
        {
            if (this.Tags == null) return false;
            for (int i = 0; i < this.Tags.Length; i++)
                if (this.Tags[i] == tag) return true;
            return false;
        }

        /// <summary>是否可被指定驱散类型移除。</summary>
        public bool IsDispellableBy(int clearType)
        {
            if (clearType <= 0) return false;
            if (this.ClearType == clearType) return true;
            if (this.ClearTypes == null) return false;
            for (int i = 0; i < this.ClearTypes.Length; i++)
                if (this.ClearTypes[i] == clearType) return true;
            return false;
        }

        /// <summary>便捷构造：单属性加法修正。</summary>
        public static XBuffData Create(int id, string name, float duration, AttributeType attribute, float value, bool isPercent)
        {
            var data = new XBuffData
            {
                Id = id,
                Name = name,
                Duration = duration,
            };
            data.Modifiers.Add(new XBuffModifier(attribute, value, isPercent));
            return data;
        }
    }
}
