using System.Collections.Generic;
using NewFramework.Combat;
using UnityEngine;

namespace NewFramework.AI
{
    /// <summary>
    /// AI 宿主状态组件（P9-4.2 感知层数据契约）。
    ///
    /// 挂在 AI 宿主（怪物/玩家/NPC）GameObject 上，承载感知接口（IXAIGeneralMgr）所需的
    /// 全部运行时状态：HP/MP、存活、施法、CD、晕眩、QTE、状态机、仇恨列表等。
    ///
    /// 设计约束：
    ///   - 这是"宿主状态契约"，不是 AI 实现——感知层（XAIRealGeneralMgr）只读本组件，
    ///     不依赖任何行为树/技能系统；P9-4.3 技能状态机将直接读写本组件对接真战斗。
    ///   - 数值默认 0，测试与业务通过属性注入（SetHP/RegisterSkill/ApplyStun 等）。
    ///   - 状态机 id 沿用原版约定（由 Status* 业务 Task 反推）：
    ///     0=Idle 1=Move 4=Freeze 5=BeHit 6=Death。
    /// </summary>
    public sealed class XAIEntityState : MonoBehaviour
    {
        /// <summary>阵营 id。0 表示未显式指定——感知层会按 Tag fallback（"Player"→1，其余→2）。</summary>
        [Tooltip("阵营 id；0 = 未指定，按 Tag fallback")]
        public int FactionId;

        /// <summary>战斗属性容器（MaxHP/MaxMP/MoveSpeed 等最终值供感知层读取）。</summary>
        public readonly XAttributes Attributes = new XAttributes();

        // —— 生命/资源 ——
        public float CurHP;
        public float CurMP;

        /// <summary>外部强制死亡标记（死亡演出期间 HP 可能尚未归零）。</summary>
        public bool ForceDead;

        /// <summary>无敌标记（FindTargetByDistance filterImmortal / IsTargetImmortal）。</summary>
        public bool Immortal;

        // —— 施法 ——
        /// <summary>当前施法技能 id（-1 = 无）。</summary>
        public int CastingSkillId = -1;
        /// <summary>当前施法结束时刻（Time.time）。</summary>
        public float CastingEndTime;
        /// <summary>最近一次施法的技能 id / 结束时刻（供行为树读取"刚施放过什么"）。</summary>
        public int LastCastSkillId = -1;
        public float LastCastEndTime;

        /// <summary>施法默认时长（秒）。P9-4.3 接技能配置后由前后摇覆盖。</summary>
        public float DefaultCastDuration = 0.5f;

        // —— 技能注册与 CD ——
        /// <summary>已注册技能 id 列表（SelectSkill 的候选池；IsFixedInCd 依据）。</summary>
        public readonly List<int> RegisteredSkills = new List<int>();
        /// <summary>技能 CD 表：skillId → 就绪时刻（Time.time）。</summary>
        public readonly Dictionary<int, float> SkillReadyTime = new Dictionary<int, float>();
        /// <summary>技能 CD 时长表：skillId → CD 秒数（RegisterSkill 写入）。</summary>
        public readonly Dictionary<int, float> SkillCDs = new Dictionary<int, float>();
        /// <summary>未注册技能的默认 CD（DoCastSkill 未带 skillId 时使用）。</summary>
        public float DefaultSkillCD = 1f;
        /// <summary>未注册技能的默认技能 id。</summary>
        public const int DefaultSkillId = 1;

        // —— 控制/特殊状态 ——
        /// <summary>晕眩截止时刻（Time.time）。</summary>
        public float StunUntil;
        /// <summary>QTE 状态（原版 XQTEState）。</summary>
        public XQTEState QTEState = XQTEState.None;
        /// <summary>状态机状态 id（0=Idle 1=Move 4=Freeze 5=BeHit 6=Death）。</summary>
        public int StateId;

        // —— 其他布尔感知 ——
        /// <summary>旋转动作进行中（IsRotate）。</summary>
        public bool Rotating;
        /// <summary>已选出技能（SelectSkill/IsSkillChoosed）。</summary>
        public bool SkillChoosed;
        /// <summary>命中过对手标记（IsHurtOppo；由伤害结算置位）。</summary>
        public bool HurtOppo;

        /// <summary>当前选中技能 id（SelectSkill 结果）。</summary>
        public int SelectedSkillId = -1;

        // —— 仇恨 ——
        /// <summary>仇恨列表（Harted = Hatred 原版拼写）。</summary>
        public readonly List<GameObject> HartedList = new List<GameObject>();

        // ============================================================
        //  派生状态
        // ============================================================

        /// <summary>是否存活：未被强制死亡且 HP > 0。</summary>
        public bool Alive => !this.ForceDead && this.CurHP > 0f;

        public bool IsCasting => Time.time < this.CastingEndTime;
        public bool IsStunned => Time.time < this.StunUntil;

        public float MaxHP => this.Attributes.GetFinal(AttributeType.MaxHP);
        public float MaxMP => this.Attributes.GetFinal(AttributeType.MaxMP);

        /// <summary>HP 百分比（0-100）。</summary>
        public float HPPercent => this.MaxHP <= 0f ? 0f : this.CurHP / this.MaxHP * 100f;
        public float MPPercent => this.MaxMP <= 0f ? 0f : this.CurMP / this.MaxMP * 100f;

        // ============================================================
        //  注入 / 操作 API（测试与 P9-4.3 战斗系统使用）
        // ============================================================

        /// <summary>设置 HP（自动夹在 0..MaxHP 之间；MaxHP 未配置时按传入值原样记录）。</summary>
        public void SetHP(float cur, float max)
        {
            this.Attributes.SetBase(AttributeType.MaxHP, max);
            this.CurHP = max > 0f ? Mathf.Clamp(cur, 0f, max) : cur;
        }

        public void SetMP(float cur, float max)
        {
            this.Attributes.SetBase(AttributeType.MaxMP, max);
            this.CurMP = max > 0f ? Mathf.Clamp(cur, 0f, max) : cur;
        }

        /// <summary>注册技能及其 CD（秒）。重复注册覆盖 CD；cd &lt;= 0 表示沿用旧值/DefaultSkillCD。</summary>
        public void RegisterSkill(int skillId, float cd)
        {
            if (!this.RegisteredSkills.Contains(skillId)) this.RegisteredSkills.Add(skillId);
            if (cd > 0f) this.SkillCDs[skillId] = cd;
            this.SkillReadyTime[skillId] = 0f; // 注册即可用
        }

        public bool IsInCooldown(int skillId)
        {
            return Time.time < this.GetSkillReadyTime(skillId);
        }

        public float GetSkillReadyTime(int skillId)
        {
            float t;
            return this.SkillReadyTime.TryGetValue(skillId, out t) ? t : 0f;
        }

        /// <summary>启动 CD（注册表有 CD 用注册值，否则用 DefaultSkillCD）。</summary>
        public void StartCooldown(int skillId)
        {
            float cd;
            this.SkillCDs.TryGetValue(skillId, out cd);
            if (cd <= 0f) cd = this.DefaultSkillCD;
            this.SkillReadyTime[skillId] = Time.time + cd;
        }

        /// <summary>施法开始（写施法状态 + 最近施法记录）。</summary>
        public void BeginCast(int skillId, float duration)
        {
            this.CastingSkillId = skillId;
            this.CastingEndTime = Time.time + duration;
            this.LastCastSkillId = skillId;
            this.LastCastEndTime = this.CastingEndTime;
        }

        /// <summary>停止施法。</summary>
        public void EndCast()
        {
            this.CastingSkillId = -1;
            this.CastingEndTime = 0f;
        }

        /// <summary>施加晕眩（取更晚截止时刻）。</summary>
        public void ApplyStun(float duration)
        {
            this.StunUntil = Mathf.Max(this.StunUntil, Time.time + duration);
        }

        /// <summary>加入仇恨（去重，死亡目标不加入）。</summary>
        public void AddHarted(GameObject target)
        {
            if (target == null || this.HartedList.Contains(target)) return;
            this.HartedList.Add(target);
        }

        // ============================================================
        //  静态工具
        // ============================================================

        /// <summary>取宿主状态组件（可能为 null——感知层需按 Tag fallback 处理阵营）。</summary>
        public static XAIEntityState Get(GameObject go)
        {
            return go == null ? null : go.GetComponent<XAIEntityState>();
        }

        /// <summary>解析阵营：显式 FactionId > 0 用之；否则 Tag "Player"→1，其余→2。</summary>
        public static int ResolveFaction(GameObject go)
        {
            var st = Get(go);
            if (st != null && st.FactionId > 0) return st.FactionId;
            return go != null && go.CompareTag("Player") ? 1 : 2;
        }
    }
}
