using System;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能状态机（P9-4.3，P1-2 起为 Adapter）：
    ///   Idle → 前摇 → 判定 → 后摇 →（连招窗口）→ Idle。
    ///
    /// P1-2 Strangler：时序逻辑已迁入 <see cref="SkillFlow"/>（ISkillFlow），本类只做转发，
    /// 保持既有调用方（ISkillRuntime / PlayerSkillController / 敌人技能 / 测试）零改动。
    /// 新代码应直接依赖 <see cref="ISkillFlow"/>。
    /// </summary>
    public sealed class XSkillStateMachine
    {
        private readonly SkillFlow _flow;

        public XSkillStateMachine(XSkillData data)
        {
            this._flow = new SkillFlow(data ?? throw new ArgumentNullException(nameof(data)));
        }

        /// <summary>底层流程服务（运行时 Adapter 读取机制层状态用）。</summary>
        internal SkillFlow Flow => this._flow;

        public XSkillData Data => this._flow.Data;

        /// <summary>当前阶段。</summary>
        public XSkillPhase Phase => this._flow.Phase;

        /// <summary>当前段索引（0 起；-1 = 未在施法中）。</summary>
        public int SegmentIndex => this._flow.SegmentIndex;

        /// <summary>状态机内部累计时间（秒）。用于冷却计时，不依赖 Time.time。</summary>
        public float Clock => this._flow.Clock;

        /// <summary>当前阶段已持续时长（秒）。</summary>
        public float PhaseTime => this._flow.PhaseTime;

        /// <summary>本次施法已进行的时长（秒），用于 Logical 窗口判定。</summary>
        public float CastTime => this._flow.CastTime;

        /// <summary>当前段的起点（CastTime 口径）。</summary>
        public float SegmentStartTime => this._flow.SegmentStartTime;

        /// <summary>当前段内已进行时长（秒）。</summary>
        public float SegmentTime => this._flow.SegmentTime;

        /// <summary>冷却结束时刻（Clock 口径）。</summary>
        public float CooldownEndTime => this._flow.CooldownEndTime;

        public bool IsCasting => this._flow.IsCasting;

        public bool IsCoolingDown => this._flow.IsCoolingDown;

        public float CooldownRemaining => this._flow.CooldownRemaining;

        public XSkillSegment CurrentSegment => this._flow.CurrentSegment;

        /// <summary>是否已排队下一段（连招输入缓冲）。</summary>
        public bool ComboQueued => this._flow.ComboQueued;

        /// <summary>当前时间轴（调试/测试读取；每次换段会替换）。</summary>
        public XSkillTimeline Timeline => this._flow.Timeline;

        // ============================================================
        //  Logical 窗口
        // ============================================================

        public XStrickenResponse StrickenMask => this._flow.StrickenMask;

        public bool IsInvincible => this._flow.IsInvincible;

        public bool IsMoveLocked => this._flow.IsMoveLocked;

        public bool IsTurnLocked => this._flow.IsTurnLocked;

        public bool CanCancelNow => this._flow.CanCancelNow;

        public bool CanDashNow => this._flow.CanDashNow;

        public bool SuppressPlayer => this._flow.SuppressPlayer;

        public string AssociationSkill => this._flow.AssociationSkill;

        public int PreservedStrength => this._flow.PreservedStrength;

        // ============================================================
        //  事件（转发）
        // ============================================================

        public event Action<int, XSkillSegment> OnHit
        {
            add { this._flow.OnHit += value; }
            remove { this._flow.OnHit -= value; }
        }

        public event Action<XSkillPhase, int> OnPhaseChanged
        {
            add { this._flow.OnPhaseChanged += value; }
            remove { this._flow.OnPhaseChanged -= value; }
        }

        public event Action<int, XSkillSegment> OnSegmentStarted
        {
            add { this._flow.OnSegmentStarted += value; }
            remove { this._flow.OnSegmentStarted -= value; }
        }

        public event Action OnComboFinished
        {
            add { this._flow.OnComboFinished += value; }
            remove { this._flow.OnComboFinished -= value; }
        }

        public event Action<XSkillTimelineEvent> OnSkillEventBegin
        {
            add { this._flow.OnSkillEventBegin += value; }
            remove { this._flow.OnSkillEventBegin -= value; }
        }

        public event Action<XSkillTimelineEvent> OnSkillEventEnd
        {
            add { this._flow.OnSkillEventEnd += value; }
            remove { this._flow.OnSkillEventEnd -= value; }
        }

        // ============================================================
        //  指令入口（转发）
        // ============================================================

        public void AddEventSink(ISkillEventSink sink)
        {
            this._flow.AddEventSink(sink);
        }

        public void RemoveEventSink(ISkillEventSink sink)
        {
            this._flow.RemoveEventSink(sink);
        }

        public void ReduceCooldown(float seconds)
        {
            this._flow.ReduceCooldown(seconds);
        }

        public bool TryCast(out string reason)
        {
            return this._flow.TryCast(out reason);
        }

        public bool TryAdvanceCombo(out string reason)
        {
            return this._flow.TryAdvanceCombo(out reason);
        }

        public bool TryAdvanceSegment(int index, out string reason)
        {
            return this._flow.TryAdvanceSegment(index, out reason);
        }

        public bool Interrupt()
        {
            return this._flow.Interrupt();
        }

        public void Cancel(bool startCooldown)
        {
            this._flow.Cancel(startCooldown);
        }

        public void Tick(float deltaTime)
        {
            this._flow.Tick(deltaTime);
        }
    }
}
