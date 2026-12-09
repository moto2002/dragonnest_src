using System;

namespace NewFramework.Combat
{
    /// <summary>受击响应等级（对齐原版 XStrickenResponse，顺序一致）。</summary>
    public enum XStrickenResponse
    {
        /// <summary>无敌：不受击、不打断。</summary>
        Invincible = 0,

        /// <summary>半霸体：受击但硬直减半、不打断。</summary>
        Half_Endure = 1,

        /// <summary>可被打断（默认）。</summary>
        Cease = 2,

        /// <summary>全霸体：受击不打断。</summary>
        Full_Endure = 3,
    }

    /// <summary>
    /// 技能逻辑窗口（P9-4.8 运行时容器）。
    /// 字段名对齐原版 XLogicalData；时间均为相对技能起手（CastTime）。
    /// </summary>
    [Serializable]
    public sealed class XSkillLogicalData
    {
        /// <summary>受击响应等级，默认可打断。</summary>
        public XStrickenResponse StrickenMask = XStrickenResponse.Cease;

        /// <summary>可被哪个技能替换（0 = 不替换）。</summary>
        public int CanReplacedby;

        /// <summary>不可移动窗口起点（秒）。</summary>
        public float Not_Move_At;

        /// <summary>不可移动窗口终点（秒）。</summary>
        public float Not_Move_End;

        /// <summary>转向控制窗口起点（秒）：原版 Rotate_* 为施法强制转向窗口。</summary>
        public float Rotate_At;

        /// <summary>转向控制窗口终点（秒）。</summary>
        public float Rotate_End;

        /// <summary>强制转向速度（度/秒）。</summary>
        public float Rotate_Speed;

        /// <summary>转向是否服务器同步。</summary>
        public bool Rotate_Server_Sync;

        /// <summary>允许施放的 QTE 状态位掩码（位序号 = <see cref="XQTEState"/> 值；0=仅普通状态）。</summary>
        public int CanCastAt_QTE;

        /// <summary>QTE 按键。</summary>
        public int QTE_Key;

        /// <summary>QTE 窗口列表（P9-4.9），字段名对齐原版。</summary>
        public System.Collections.Generic.List<XQTEData> QTEData = new System.Collections.Generic.List<XQTEData>();

        /// <summary>可取消起始时刻（秒）；0 表示不可取消。</summary>
        public float CanCancelAt;

        /// <summary>压制玩家输入。</summary>
        public bool SuppressPlayer;

        /// <summary>命中倒地目标才触发（原版默认 true）。</summary>
        public bool AttackOnHitDown = true;

        /// <summary>是否触发关联技能。</summary>
        public bool Association;

        /// <summary>关联技能名。</summary>
        public string Association_Skill;

        /// <summary>保留的连击强度值。</summary>
        public int PreservedStrength;

        /// <summary>连击强度保留截止时刻（秒）。</summary>
        public float PreservedEndAt;

        /// <summary>扩展脚本名。</summary>
        public string Exstring;

        /// <summary>扩展脚本触发时刻（秒）。</summary>
        public float Exstring_At;

        /// <summary>不可选中窗口起点（秒）。</summary>
        public float Not_Selected_At;

        /// <summary>不可选中窗口终点（秒）。</summary>
        public float Not_Selected_End;

        /// <summary>是否处于不可移动窗口。</summary>
        public bool IsMoveLocked(float castTime)
        {
            // 原版 MoveType=true（移动攻击，如弓手/法师/学者 *_run 普攻链）：施法期间不锁移动
            if (this.MoveType) return false;
            return this.Not_Move_End > this.Not_Move_At
                && castTime >= this.Not_Move_At
                && castTime < this.Not_Move_End;
        }

        /// <summary>移动攻击（原版 MoveType）：true 时 Not_Move 窗口不生效。</summary>
        public bool MoveType;

        /// <summary>是否处于转向控制窗口（此期间不能自由转向）。</summary>
        public bool IsTurnLocked(float castTime)
        {
            return this.Rotate_End > this.Rotate_At
                && castTime >= this.Rotate_At
                && castTime < this.Rotate_End;
        }

        /// <summary>当前是否允许取消。</summary>
        public bool CanCancel(float castTime)
        {
            return this.CanCancelAt > 0f && castTime >= this.CanCancelAt;
        }

        /// <summary>
        /// 当前 QTE 状态下是否允许施放本技能（原版 CanCastAt_QTE 是位掩码：
        /// 位序号 = <see cref="XQTEState"/> 的取值，如 bit22=ChargeState 表示冲锋中可接此技能、
        /// bit23=DashAttackState 表示冲锋攻击后可接、bit20=CanDash 表示冲刺窗口内可用）。
        /// 掩码为 0 表示只能在普通状态下施放。
        /// </summary>
        public bool CanCastAtQTE(int state)
        {
            if (state <= 0 || state >= 31) return false;
            return (this.CanCastAt_QTE & (1 << state)) != 0;
        }

        /// <summary>
        /// 当前一组 QTE 状态（位集合，如"浮空受击 + 冲锋中"同时成立）是否与掩码有交集。
        /// 原版玩家可同时处于多个 QTE 状态，施放许可按位与判断。
        /// </summary>
        public bool CanCastAtQTEAny(int stateMask)
        {
            return stateMask != 0 && (this.CanCastAt_QTE & stateMask) != 0;
        }

        /// <summary>
        /// 指定 QTE 状态是否在窗口内（原版 QTE 字段的取值见 <see cref="XQTEState"/>，
        /// 如 20=CanDash 表示该技能在此期间可被冲刺取消）。
        /// </summary>
        public bool QTEActive(int qte, float castTime)
        {
            if (this.QTEData == null) return false;
            for (int i = 0; i < this.QTEData.Count; i++)
            {
                XQTEData q = this.QTEData[i];
                if (q == null || q.QTE != qte) continue;
                if (q.End > q.At && castTime >= q.At && castTime < q.End) return true;
            }
            return false;
        }

        /// <summary>是否处于连击强度保留窗口。</summary>
        public bool IsPreserved(float castTime)
        {
            return this.PreservedEndAt > 0f && castTime < this.PreservedEndAt;
        }

        /// <summary>是否处于不可选中窗口。</summary>
        public bool IsNotSelected(float castTime)
        {
            return this.Not_Selected_End > this.Not_Selected_At
                && castTime >= this.Not_Selected_At
                && castTime < this.Not_Selected_End;
        }
    }
}
