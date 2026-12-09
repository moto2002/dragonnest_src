using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能流程服务（P1-2 Skill Flow）：技能从起手到结束的唯一时序模块。
    ///
    /// 职责：阶段（前摇/判定/后摇/连招窗口）、多段推进、连招窗口、取消、霸体/受击响应、
    /// Logical 窗口、冷却、QTE 窗口、蓄力/位移曲线、技能链，以及时间轴事件向
    /// <see cref="ISkillEventSink"/> 的注入。
    ///
    /// 边界：纯 C#、显式 Tick 驱动、不依赖 MonoBehaviour / 场景 / 表现单例；
    /// 只做时序，不做伤害公式与目标筛选。旧的 XSkillStateMachine / XSkillRuntimeBase
    /// 作为 Adapter 转发到本模块（Strangler），行为保持一致。
    /// </summary>
    public interface ISkillFlow
    {
        XSkillData Data { get; }

        XSkillPhase Phase { get; }

        /// <summary>当前段索引（0 起；-1 = 未在施法中）。</summary>
        int SegmentIndex { get; }

        /// <summary>流程内部累计时间（秒），用于冷却计时。</summary>
        float Clock { get; }

        /// <summary>当前阶段已持续时长（秒）。</summary>
        float PhaseTime { get; }

        /// <summary>本次施法已进行的时长（秒）。</summary>
        float CastTime { get; }

        /// <summary>当前段起点（CastTime 口径）。</summary>
        float SegmentStartTime { get; }

        /// <summary>当前段内已进行时长（秒）。</summary>
        float SegmentTime { get; }

        float CooldownEndTime { get; }

        bool IsCasting { get; }

        bool IsCoolingDown { get; }

        float CooldownRemaining { get; }

        XSkillSegment CurrentSegment { get; }

        bool ComboQueued { get; }

        /// <summary>当前时间轴（调试/测试读取；每次换段会替换）。</summary>
        XSkillTimeline Timeline { get; }

        // ============================================================
        //  Logical 窗口
        // ============================================================

        XStrickenResponse StrickenMask { get; }

        bool IsInvincible { get; }

        bool IsMoveLocked { get; }

        bool IsTurnLocked { get; }

        bool CanCancelNow { get; }

        /// <summary>是否处于"可被冲刺取消"窗口（原版 QTE=20 CanDash）。</summary>
        bool CanDashNow { get; }

        bool SuppressPlayer { get; }

        string AssociationSkill { get; }

        int PreservedStrength { get; }

        // ============================================================
        //  蓄力 / 冲锋（位移）
        // ============================================================

        bool IsCharging { get; }

        /// <summary>当前蓄力位移（本地空间：x=侧向，y=上抛，z=前向）。</summary>
        Vector3 ChargeOffset { get; }

        Vector3 ChargeDirection { get; }

        float ChargeProgress { get; }

        float ChargeRotation { get; }

        XChargeData CurrentCharge { get; }

        Vector3 AimDirection { get; set; }

        IXChargeCurveSampler CurveSampler { get; set; }

        // ============================================================
        //  QTE
        // ============================================================

        bool IsQTEWindow { get; }

        int CurrentQTEKey { get; }

        // ============================================================
        //  入口
        // ============================================================

        void AddEventSink(ISkillEventSink sink);

        void RemoveEventSink(ISkillEventSink sink);

        void ReduceCooldown(float seconds);

        bool TryCast(out string reason);

        bool TryAdvanceCombo(out string reason);

        bool TryAdvanceSegment(int index, out string reason);

        bool TryQTE(int key, out string reason);

        bool Interrupt();

        void Cancel(bool startCooldown);

        void Tick(float deltaTime);

        /// <summary>重置蓄力/QTE/技能链状态（起手与取消时由宿主调用）。</summary>
        void ResetMechanics();

        // ============================================================
        //  事件（时序与机制）
        // ============================================================

        event Action<int, XSkillSegment> OnHit;

        event Action<XSkillPhase, int> OnPhaseChanged;

        event Action<int, XSkillSegment> OnSegmentStarted;

        event Action OnComboFinished;

        event Action<XSkillTimelineEvent> OnSkillEventBegin;

        event Action<XSkillTimelineEvent> OnSkillEventEnd;

        event Action<XChargeData> OnChargeStarted;

        event Action<XChargeData> OnChargeEnded;

        event Action<XQTEData> OnQTE;

        event Action<XCastChain> OnChain;
    }

    /// <summary>
    /// SkillFlow 实现：把原 XSkillStateMachine 的时序逻辑与 XSkillRuntimeBase 的
    /// QTE/蓄力/技能链机制合并为一个纯 C# 深模块。
    /// </summary>
    public sealed class SkillFlow : ISkillFlow
    {
        /// <summary>单次 Tick 内最多推进的状态数，防止 0 时长配置导致死循环。</summary>
        private const int MaxTransitionsPerTick = 8;
        private const float Epsilon = 0.0001f;

        private readonly List<ISkillEventSink> _eventSinks = new List<ISkillEventSink>();

        private bool _comboQueued;
        private int _queuedSegment = -1;
        private XSkillTimeline _timeline;

        // 机制层（原 XSkillRuntimeBase）
        private bool _chargeStarted;
        private bool _chargeEnded;
        private bool _chainFired;
        private XChargeData _charge;
        private Vector3 _chargeOffset = Vector3.zero;
        private Vector3 _chargeDirection = Vector3.forward;
        private float _chargeProgress;
        private float _chargeRotation;
        private XQTEData _qteTriggered;

        public XSkillData Data { get; }

        public XSkillPhase Phase { get; private set; } = XSkillPhase.Idle;

        public int SegmentIndex { get; private set; } = -1;

        public float Clock { get; private set; }

        public float PhaseTime { get; private set; }

        public float CastTime { get; private set; }

        public float SegmentStartTime { get; private set; }

        public float SegmentTime => Mathf.Max(0f, this.CastTime - this.SegmentStartTime);

        public float CooldownEndTime { get; private set; }

        public bool IsCasting => this.Phase != XSkillPhase.Idle;

        public bool IsCoolingDown => this.Clock < this.CooldownEndTime;

        public float CooldownRemaining => Mathf.Max(0f, this.CooldownEndTime - this.Clock);

        public XSkillSegment CurrentSegment => this.Data.GetSegment(this.SegmentIndex);

        public bool ComboQueued => this._comboQueued;

        public XSkillTimeline Timeline => this._timeline;

        // ============================================================
        //  Logical 窗口
        // ============================================================

        public XStrickenResponse StrickenMask =>
            this.Data.Logical != null ? this.Data.Logical.StrickenMask : XStrickenResponse.Cease;

        public bool IsInvincible => this.StrickenMask == XStrickenResponse.Invincible;

        public bool IsMoveLocked => this.Data.Logical != null && this.Data.Logical.IsMoveLocked(this.CastTime);

        public bool IsTurnLocked => this.Data.Logical != null && this.Data.Logical.IsTurnLocked(this.CastTime);

        public bool CanCancelNow => this.Phase != XSkillPhase.Idle
            && this.Data.Logical != null
            && this.Data.Logical.CanCancel(this.CastTime);

        public bool CanDashNow => this.Phase != XSkillPhase.Idle
            && this.Data.Logical != null
            && this.Data.Logical.QTEActive((int)XQTEState.CanDash, this.CastTime);

        public bool SuppressPlayer => this.Data.Logical != null && this.Data.Logical.SuppressPlayer;

        public string AssociationSkill =>
            this.Data.Logical != null ? this.Data.Logical.Association_Skill : null;

        public int PreservedStrength => this.Data.Logical != null && this.Data.Logical.IsPreserved(this.CastTime)
            ? this.Data.Logical.PreservedStrength
            : 0;

        // ============================================================
        //  蓄力 / 冲锋
        // ============================================================

        public bool IsCharging => this._chargeStarted && !this._chargeEnded;

        public Vector3 ChargeOffset => this._chargeOffset;

        public Vector3 ChargeDirection => this._chargeDirection;

        public float ChargeProgress => this._chargeProgress;

        public float ChargeRotation => this._chargeRotation;

        public XChargeData CurrentCharge => this._charge;

        public Vector3 AimDirection { get; set; } = Vector3.forward;

        public IXChargeCurveSampler CurveSampler { get; set; } = new XLinearChargeCurveSampler();

        // ============================================================
        //  QTE
        // ============================================================

        public bool IsQTEWindow => this.CurrentQTE() != null;

        public int CurrentQTEKey
        {
            get
            {
                XQTEData window = this.CurrentQTE();
                return window != null ? window.QTE : -1;
            }
        }

        // ============================================================
        //  事件
        // ============================================================

        public event Action<int, XSkillSegment> OnHit;

        public event Action<XSkillPhase, int> OnPhaseChanged;

        public event Action<int, XSkillSegment> OnSegmentStarted;

        public event Action OnComboFinished;

        public event Action<XSkillTimelineEvent> OnSkillEventBegin;

        public event Action<XSkillTimelineEvent> OnSkillEventEnd;

        public event Action<XChargeData> OnChargeStarted;

        public event Action<XChargeData> OnChargeEnded;

        public event Action<XQTEData> OnQTE;

        public event Action<XCastChain> OnChain;

        public SkillFlow(XSkillData data)
        {
            this.Data = data ?? throw new ArgumentNullException(nameof(data));
        }

        // ============================================================
        //  事件接收者
        // ============================================================

        public void AddEventSink(ISkillEventSink sink)
        {
            if (sink == null || this._eventSinks.Contains(sink)) return;
            this._eventSinks.Add(sink);
        }

        public void RemoveEventSink(ISkillEventSink sink)
        {
            if (sink == null) return;
            this._eventSinks.Remove(sink);
        }

        /// <summary>减少冷却（Buff 减 CD）：按秒前移结束时刻，最低到当前时刻。</summary>
        public void ReduceCooldown(float seconds)
        {
            if (seconds <= 0f) return;
            this.CooldownEndTime = Mathf.Max(this.Clock, this.CooldownEndTime - seconds);
        }

        // ============================================================
        //  指令入口
        // ============================================================

        /// <summary>起手第 1 段。仅在 Idle 且不在冷却中时成功。</summary>
        public bool TryCast(out string reason)
        {
            if (this.Data.SegmentCount == 0)
            {
                reason = "技能无段数据";
                return false;
            }
            if (this.Phase != XSkillPhase.Idle)
            {
                reason = "状态机忙（" + this.Phase + "）";
                return false;
            }
            if (this.IsCoolingDown)
            {
                reason = "冷却中";
                return false;
            }

            this.CastTime = 0f;
            this.StartSegment(0);
            reason = null;
            return true;
        }

        /// <summary>连招输入：原版 Ja 窗口内可提前预排，窗口外仅后摇/连招窗口有效。</summary>
        public bool TryAdvanceCombo(out string reason)
        {
            if (!this.InJaWindow(this.CastTime) &&
                this.Phase != XSkillPhase.Recovery && this.Phase != XSkillPhase.ComboWait)
            {
                reason = "不在连招窗口";
                return false;
            }
            if (this._comboQueued)
            {
                reason = "下一段已排队";
                return false;
            }
            if (this.SegmentIndex + 1 >= this.Data.SegmentCount)
            {
                reason = "已是末段";
                return false;
            }

            this._comboQueued = true;
            this._queuedSegment = this.SegmentIndex + 1;
            reason = null;
            return true;
        }

        /// <summary>连招输入跳到指定段（JA 分支/8 方向覆盖），仅在后摇/连招窗口内有效。</summary>
        public bool TryAdvanceSegment(int index, out string reason)
        {
            if (this.Phase != XSkillPhase.Recovery && this.Phase != XSkillPhase.ComboWait)
            {
                reason = "不在连招窗口";
                return false;
            }
            if (index < 0 || index >= this.Data.SegmentCount)
            {
                reason = "段索引越界";
                return false;
            }
            if (index == this.SegmentIndex)
            {
                reason = "已是当前段";
                return false;
            }
            if (this._comboQueued)
            {
                reason = "下一段已排队";
                return false;
            }

            this._comboQueued = true;
            this._queuedSegment = index;
            reason = null;
            return true;
        }

        /// <summary>
        /// 受击打断：仅 StrickenMask=Cease 且当前段非霸体时生效，回 Idle 并进入冷却。
        /// 返回 true 表示已打断，false 表示无敌/霸体/本就空闲。
        /// </summary>
        public bool Interrupt()
        {
            if (this.Phase == XSkillPhase.Idle) return false;
            if (this.StrickenMask != XStrickenResponse.Cease) return false;

            XSkillSegment seg = this.CurrentSegment;
            if (seg != null && seg.SuperArmor) return false;

            this.Cancel(true);
            return true;
        }

        /// <summary>强制取消（副本结束/宿主死亡等），可选是否进入冷却。</summary>
        public void Cancel(bool startCooldown)
        {
            if (this._timeline != null)
            {
                this._timeline.Cancel();
                this._timeline = null;
            }

            this.Phase = XSkillPhase.Idle;
            this.SegmentIndex = -1;
            this.SegmentStartTime = 0f;
            this.PhaseTime = 0f;
            this.CastTime = 0f;
            this._comboQueued = false;
            this._queuedSegment = -1;
            if (startCooldown) this.CooldownEndTime = this.Clock + this.Data.Cooldown;
        }

        // ============================================================
        //  时间推进
        // ============================================================

        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;

            // 机制层先推进（与原 XSkillRuntimeBase.Tick 的顺序一致），再推进时间轴核心。
            this.UpdateCharge(deltaTime);
            this.UpdateChain();
            this.TickCore(deltaTime);
        }

        private void TickCore(float deltaTime)
        {
            this.Clock += deltaTime;

            if (this.Phase == XSkillPhase.Idle) return;

            this.PhaseTime += deltaTime;
            this.CastTime += deltaTime;

            // 连招输入在窗口内即时生效，不等待窗口超时。
            if (this.Phase == XSkillPhase.ComboWait && this._comboQueued)
            {
                int next = this.NextQueuedIndex();
                if (next >= 0) this.StartSegment(next);
            }

            float remaining = deltaTime;
            int guard = 0;
            bool firstPass = true;

            while ((firstPass || remaining > Epsilon)
                && this.Phase != XSkillPhase.Idle
                && guard++ < MaxTransitionsPerTick)
            {
                firstPass = false;

                XSkillTimeline timeline = this._timeline;
                if (timeline == null)
                {
                    this.FinishCombo();
                    break;
                }

                float before = timeline.Time;
                timeline.Tick(remaining);

                float consumed = timeline.Time - before;
                if (consumed > 0f) remaining -= consumed;

                // 回调内切换了时间轴（进入下一段/连招窗口），继续消化剩余时间。
                if (!ReferenceEquals(this._timeline, timeline)) continue;
                if (!timeline.IsFinished) break;

                break;
            }
        }

        // ============================================================
        //  机制层：QTE / 蓄力 / 技能链
        // ============================================================

        /// <summary>重置蓄力/QTE/技能链状态（起手与取消时由宿主调用）。</summary>
        public void ResetMechanics()
        {
            this._chargeStarted = false;
            this._chargeEnded = false;
            this._chainFired = false;
            this._charge = null;
            this._chargeOffset = Vector3.zero;
            this._chargeDirection = Vector3.forward;
            this._chargeProgress = 0f;
            this._chargeRotation = 0f;
            this._qteTriggered = null;
        }

        /// <summary>QTE 输入：窗口内且按键匹配才成功，每个窗口只触发一次。</summary>
        public bool TryQTE(int key, out string reason)
        {
            XQTEData window = this.CurrentQTE();
            if (window == null)
            {
                reason = "不在 QTE 窗口";
                return false;
            }
            if (window.QTE != key)
            {
                reason = "QTE 键不符";
                return false;
            }
            if (ReferenceEquals(window, this._qteTriggered))
            {
                reason = "本窗口已触发";
                return false;
            }

            this._qteTriggered = window;
            reason = null;
            this.OnQTE?.Invoke(window);
            return true;
        }

        private XQTEData CurrentQTE()
        {
            XSkillLogicalData logical = this.Data.Logical;
            if (logical == null || logical.QTEData == null) return null;

            float castTime = this.CastTime;
            for (int i = 0; i < logical.QTEData.Count; i++)
            {
                XQTEData q = logical.QTEData[i];
                if (q == null) continue;
                if (q.End > q.At && castTime >= q.At && castTime < q.End) return q;
            }
            return null;
        }

        private void UpdateCharge(float deltaTime)
        {
            if (!this.IsCasting) return;
            if (this.Data.Charge == null || this.Data.Charge.Count == 0) return;

            XChargeData charge = this.Data.Charge[0];
            if (charge == null) return;

            float castTime = this.CastTime;

            if (!this._chargeStarted)
            {
                if (castTime + Epsilon < charge.At) return;
                this._chargeStarted = true;
                this._charge = charge;
                this._chargeDirection = charge.AimTarget && this.AimDirection.sqrMagnitude > Epsilon
                    ? this.AimDirection.normalized
                    : Vector3.forward;
                this.OnChargeStarted?.Invoke(charge);
            }

            float span = charge.End - charge.At;
            float t = span > 0f ? Mathf.Clamp01((castTime - charge.At) / span) : 1f;
            this._chargeProgress = t;

            float forward = charge.Offset * this.Sample(charge.Curve_Forward, t, charge.Using_Curve);
            float side = charge.SideOffset * this.Sample(charge.Curve_Side, t, charge.Using_Curve);
            // 上抛：曲线是"离地高度的绝对值"，按峰值归一化，Height 存峰值 → 还原原版高度曲线
            float up = charge.Using_Up ? charge.Height * this.SamplePeak(charge.Curve_Up, t, charge.Using_Curve) : 0f;
            this._chargeOffset = new Vector3(side, up, forward);

            if (charge.Rotation_Speed != 0f)
            {
                this._chargeRotation += charge.Rotation_Speed * deltaTime;
            }

            if (!this._chargeEnded && castTime >= charge.End)
            {
                this._chargeEnded = true;
                if (charge.StandOnAtEnd) this._chargeOffset.y = 0f;
                this.OnChargeEnded?.Invoke(charge);
            }
        }

        private void UpdateChain()
        {
            if (this._chainFired || this.Data.Chain == null) return;
            if (!this.IsCasting) return;
            if (this.CastTime + Epsilon < this.Data.Chain.At) return;

            this._chainFired = true;
            this.OnChain?.Invoke(this.Data.Chain);
        }

        private float Sample(string curveName, float t, bool usingCurve)
        {
            if (!usingCurve || string.IsNullOrEmpty(curveName)) return t;
            if (this.CurveSampler == null) return t;
            return this.CurveSampler.Sample(curveName, t);
        }

        private float SamplePeak(string curveName, float t, bool usingCurve)
        {
            if (!usingCurve || string.IsNullOrEmpty(curveName)) return t;
            if (this.CurveSampler == null) return t;
            return this.CurveSampler.SamplePeak(curveName, t);
        }

        // ============================================================
        //  内部：时间轴构建
        // ============================================================

        /// <summary>CastTime 是否落在原版 Ja 接续窗口内（窗口已含段偏移，相对整段起手）。</summary>
        private bool InJaWindow(float castTime)
        {
            if (this.Data.Ja == null) return false;
            for (int i = 0; i < this.Data.Ja.Count; i++)
            {
                XJAData ja = this.Data.Ja[i];
                if (ja != null && castTime >= ja.At && castTime <= ja.End) return true;
            }
            return false;
        }

        private void StartSegment(int index)
        {
            this.SegmentIndex = index;
            this.SegmentStartTime = this.CastTime;
            this.PhaseTime = 0f;
            this._comboQueued = false;
            this._queuedSegment = -1;
            this.SetPhase(XSkillPhase.WindUp);
            this.OnSegmentStarted?.Invoke(index, this.CurrentSegment);

            this.BuildSegmentTimeline(this.CurrentSegment);
        }

        private void BuildSegmentTimeline(XSkillSegment seg)
        {
            var timeline = new XSkillTimeline();
            if (seg == null)
            {
                this.FinishCombo();
                return;
            }

            float windUp = Mathf.Max(0f, seg.WindUp);
            float active = Mathf.Max(0f, seg.Active);
            float recovery = Mathf.Max(0f, seg.Recovery);
            float hitAt = windUp;
            float recoveryAt = hitAt + active;
            float endAt = recoveryAt + recovery;

            // 先注册数据事件：同刻时消费者先收到 Result 等事件，再走旧 OnHit 回调。
            if (seg.Events != null)
            {
                for (int i = 0; i < seg.Events.Count; i++)
                {
                    timeline.AddEvent(seg.Events[i]);
                }
            }

            timeline.AddCallback(hitAt, this.EnterActive);
            timeline.AddCallback(recoveryAt, this.EnterRecovery);
            timeline.AddCallback(endAt, this.CompleteSegment);

            timeline.OnEventBegin += this.HandleEventBegin;
            timeline.OnEventEnd += this.HandleEventEnd;

            this._timeline = timeline;
            timeline.Play();
        }

        private void StartWindowTimeline()
        {
            var timeline = new XSkillTimeline();
            timeline.AddCallback(Mathf.Max(0f, this.Data.ComboWindow), this.FinishCombo);
            this._timeline = timeline;
            timeline.Play();
        }

        // ============================================================
        //  内部：时间轴回调
        // ============================================================

        private void EnterActive()
        {
            if (this.Phase == XSkillPhase.Idle) return;
            this.SetPhase(XSkillPhase.Active);
            this.OnHit?.Invoke(this.SegmentIndex, this.CurrentSegment);
        }

        private void EnterRecovery()
        {
            if (this.Phase == XSkillPhase.Idle) return;
            this.SetPhase(XSkillPhase.Recovery);
        }

        private void CompleteSegment()
        {
            if (this.Phase == XSkillPhase.Idle) return;

            if (this._comboQueued)
            {
                int next = this.NextQueuedIndex();
                if (next >= 0)
                {
                    this.StartSegment(next);
                    return;
                }
            }

            if (this.SegmentIndex + 1 >= this.Data.SegmentCount)
            {
                this.FinishCombo();
                return;
            }

            this.SetPhase(XSkillPhase.ComboWait);
            this.StartWindowTimeline();
        }

        private void HandleEventBegin(XSkillTimelineEvent evt)
        {
            for (int i = 0; i < this._eventSinks.Count; i++)
            {
                XSkillEventDispatcher.Dispatch(this._eventSinks[i], evt, false);
            }
            this.OnSkillEventBegin?.Invoke(evt);
        }

        private void HandleEventEnd(XSkillTimelineEvent evt)
        {
            for (int i = 0; i < this._eventSinks.Count; i++)
            {
                XSkillEventDispatcher.Dispatch(this._eventSinks[i], evt, true);
            }
            this.OnSkillEventEnd?.Invoke(evt);
        }

        private void FinishCombo()
        {
            if (this._timeline != null)
            {
                this._timeline.Cancel();
                this._timeline = null;
            }

            this.Phase = XSkillPhase.Idle;
            this.SegmentIndex = -1;
            this.SegmentStartTime = 0f;
            this.PhaseTime = 0f;
            this.CastTime = 0f;
            this._comboQueued = false;
            this._queuedSegment = -1;
            this.CooldownEndTime = this.Clock + this.Data.Cooldown;
            this.OnPhaseChanged?.Invoke(XSkillPhase.Idle, -1);
            this.OnComboFinished?.Invoke();
        }

        /// <summary>取已排队的下一段；未显式排队时默认顺序下一段。</summary>
        private int NextQueuedIndex()
        {
            if (this._queuedSegment >= 0 && this._queuedSegment < this.Data.SegmentCount)
            {
                return this._queuedSegment;
            }
            int next = this.SegmentIndex + 1;
            return next < this.Data.SegmentCount ? next : -1;
        }

        private void SetPhase(XSkillPhase phase)
        {
            this.Phase = phase;
            this.PhaseTime = 0f;
            this.OnPhaseChanged?.Invoke(phase, this.SegmentIndex);
        }
    }
}
