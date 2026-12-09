using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 实体战斗统计数据扩展（P9-4.12）。
    ///
    /// FMK 既有 <see cref="NewFramework.Table.EntityStatistics"/> 行只保留 Name/HP/Sight/Fightgroup 等
    /// 基础列，缺少原版超甲相关列，因此用本类承载超甲/仇恨字段；Fightgroup 可从原表行回填，
    /// 其余字段缺表时使用安全默认值（0 = 无超甲，不影响战斗）。
    /// </summary>
    public sealed class XEntityStatisticsEx
    {
        public int Id;
        public int MaxSuperArmor;
        public float SuperArmorRecoveryValue;
        public float SuperArmorRecoveryInterval = 1f;
        public float SuperArmorRecoveryMax;

        /// <summary>超甲击破时施加的 Buff id（0 = 不施加）。</summary>
        public int SuperArmorBrokenBuffId;
        public int SuperArmorBrokenBuffLevel = 1;

        /// <summary>破甲持续时间（秒），期间受击按完整受击响应处理。</summary>
        public float BrokenDuration = 2f;

        /// <summary>初始仇恨值（对齐 XEntityStatistics.InitEnmity）。</summary>
        public int InitEnmity;

        /// <summary>仇恨分组（对齐 XEntityStatistics.Fightgroup）。</summary>
        public int Fightgroup;

        public static XEntityStatisticsEx FromRow(NewFramework.Table.EntityStatistics.RowData row)
        {
            var data = new XEntityStatisticsEx();
            if (row == null) return data;

            data.Id = (int)row.ID;
            data.Fightgroup = row.Fightgroup;
            return data;
        }

        /// <summary>把恢复上限收敛到 [0, MaxSuperArmor]；未配置时等于 MaxSuperArmor。</summary>
        public void Normalize()
        {
            if (this.MaxSuperArmor < 0) this.MaxSuperArmor = 0;
            if (this.SuperArmorRecoveryInterval <= 0f) this.SuperArmorRecoveryInterval = 1f;
            if (this.SuperArmorRecoveryValue < 0f) this.SuperArmorRecoveryValue = 0f;
            if (this.SuperArmorRecoveryMax <= 0f || this.SuperArmorRecoveryMax > this.MaxSuperArmor)
                this.SuperArmorRecoveryMax = this.MaxSuperArmor;
            if (this.BrokenDuration < 0f) this.BrokenDuration = 0f;
        }
    }

    /// <summary>一次超甲受击结果。</summary>
    public struct XSuperArmorHitResult
    {
        /// <summary>本次输入的伤害量。</summary>
        public float Damage;

        /// <summary>被超甲吸收的量。</summary>
        public float Absorbed;

        /// <summary>本次之后是否处于破甲/无保护状态（true = 应走完整受击响应）。</summary>
        public bool Broken;

        /// <summary>本次是否刚刚击破。</summary>
        public bool JustBroken;
    }

    /// <summary>
    /// 超甲运行时（P9-4.12）：吸收伤害、击破/恢复、破甲 Buff 通知。
    /// 与 P9-4.8 受击响应联动：未破甲时把击飞/冻结/位移降级为轻微后仰；
    /// 破甲期间返回原始 XHitData，由 XBeHitStateMachine 走完整受击链路。
    /// </summary>
    public sealed class XSuperArmorRuntime
    {
        private float _recoveryTimer;
        private float _brokenTimer;

        public XEntityStatisticsEx Config { get; private set; } = new XEntityStatisticsEx();

        public float Current { get; private set; }

        /// <summary>当前是否处于破甲窗口。</summary>
        public bool IsBroken { get; private set; }

        /// <summary>是否配置了超甲（MaxSuperArmor &gt; 0）。</summary>
        public bool HasArmor => this.Config.MaxSuperArmor > 0;

        public int BrokenCount { get; private set; }
        public int RecoveredCount { get; private set; }

        /// <summary>击破：业务在此施加 SuperArmorBrokenBuff。</summary>
        public event Action<XSuperArmorRuntime> OnBroken;

        /// <summary>破甲窗口结束、开始恢复。</summary>
        public event Action<XSuperArmorRuntime> OnRecovered;

        public event Action<XSuperArmorRuntime> OnChanged;

        public void Configure(XEntityStatisticsEx config)
        {
            this.Config = config ?? new XEntityStatisticsEx();
            this.Config.Normalize();
            this.Reset();
        }

        /// <summary>回满超甲并清除破甲态（创建/复活/重开）。</summary>
        public void Reset()
        {
            this.Current = this.Config.MaxSuperArmor;
            this.IsBroken = false;
            this._recoveryTimer = this.Config.SuperArmorRecoveryInterval;
            this._brokenTimer = 0f;
            this.OnChanged?.Invoke(this);
        }

        /// <summary>受击时扣超甲。伤害本身仍由战斗系统结算，本方法只决定受击响应等级。</summary>
        public XSuperArmorHitResult Absorb(float damage)
        {
            var result = new XSuperArmorHitResult { Damage = damage };

            if (!this.HasArmor)
            {
                result.Broken = true;
                return result;
            }

            if (this.IsBroken)
            {
                result.Broken = true;
                return result;
            }

            if (damage <= 0f)
            {
                result.Broken = this.Current <= 0f;
                return result;
            }

            float absorbed = Mathf.Min(this.Current, damage);
            this.Current -= absorbed;
            result.Absorbed = absorbed;

            if (this.Current <= 0f)
            {
                this.Current = 0f;
                this.IsBroken = true;
                this.BrokenCount++;
                this._brokenTimer = this.Config.BrokenDuration;
                result.Broken = true;
                result.JustBroken = true;
                this.OnBroken?.Invoke(this);
            }

            this.OnChanged?.Invoke(this);
            return result;
        }

        /// <summary>
        /// 按超甲结果派生受击数据：
        ///   - 未破甲（伤害被吸收）：返回降级后的后仰（无击飞/冻结/位移）；
        ///   - 破甲/无超甲：返回原始数据，交给 XBeHitStateMachine 完整处理。
        /// </summary>
        public XHitData FilterHit(XHitData original, XSuperArmorHitResult result)
        {
            if (original == null || result.Broken) return original;

            XHitData downgraded = original.Clone();
            downgraded.State = XBeHitState.Hit_Back;
            downgraded.Height = 0f;
            downgraded.Offset = 0f;
            downgraded.FreezeDuration = 0f;
            downgraded.Additional_Hit_Count = 0;
            downgraded.Random_Range = 0f;
            return downgraded;
        }

        /// <summary>推进恢复/破甲计时。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || !this.HasArmor) return;

            if (this.IsBroken)
            {
                if (this.Config.BrokenDuration <= 0f)
                {
                    this.IsBroken = false;
                }
                else
                {
                    this._brokenTimer -= deltaTime;
                    if (this._brokenTimer > 0f) return;

                    this.IsBroken = false;
                    this._recoveryTimer = this.Config.SuperArmorRecoveryInterval;
                    this.RecoveredCount++;
                    this.OnRecovered?.Invoke(this);
                }
            }

            if (this.Config.SuperArmorRecoveryValue <= 0f) return;
            if (this.Current >= this.Config.SuperArmorRecoveryMax) return;

            this._recoveryTimer -= deltaTime;
            int guard = 0;
            while (this._recoveryTimer <= 0f && this.Current < this.Config.SuperArmorRecoveryMax && guard++ < 64)
            {
                this.Current = Mathf.Min(
                    this.Config.SuperArmorRecoveryMax,
                    this.Current + this.Config.SuperArmorRecoveryValue);
                this._recoveryTimer += this.Config.SuperArmorRecoveryInterval;
                this.OnChanged?.Invoke(this);
            }
        }
    }
}
