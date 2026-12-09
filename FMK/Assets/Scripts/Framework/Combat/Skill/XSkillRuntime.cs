using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>技能输入按键（P9-4.9）。</summary>
    public enum XSkillInputButton
    {
        /// <summary>A：普攻。</summary>
        Attack = 0,

        /// <summary>B：特殊/分支。</summary>
        Special = 1,

        /// <summary>QTE：窗口按键。</summary>
        QTE = 2,

        /// <summary>组合技阶段切换。</summary>
        Phase = 3,
    }

    /// <summary>技能输入（按键 + 方向 + QTE 键 + 阶段索引）。</summary>
    [Serializable]
    public struct XSkillInput
    {
        public XSkillInputButton Button;

        /// <summary>8 方向键（对齐 MultipleAttackOverrideMap），可空。</summary>
        public string Direction;

        public int QTEKey;

        public int PhaseIndex;

        public static XSkillInput Attack(string direction = null)
        {
            return new XSkillInput { Button = XSkillInputButton.Attack, Direction = direction };
        }

        public static XSkillInput Special(string direction = null)
        {
            return new XSkillInput { Button = XSkillInputButton.Special, Direction = direction };
        }

        public static XSkillInput Qte(int key)
        {
            return new XSkillInput { Button = XSkillInputButton.QTE, QTEKey = key };
        }

        public static XSkillInput Phase(int index)
        {
            return new XSkillInput { Button = XSkillInputButton.Phase, PhaseIndex = index };
        }
    }

    /// <summary>蓄力曲线采样器（P9-4.9）：按曲线名采样 0~1 的进度。</summary>
    public interface IXChargeCurveSampler
    {
        float Sample(string curveName, float t);

        /// <summary>
        /// 按"关键帧峰值"归一化采样（上抛曲线用）：起伏型曲线的末值往往不为峰值，
        /// 用末值归一化会让高度失真，上抛必须按峰值归一化。
        /// </summary>
        float SamplePeak(string curveName, float t);
    }

    /// <summary>默认线性采样（无曲线资源时使用）。</summary>
    public sealed class XLinearChargeCurveSampler : IXChargeCurveSampler
    {
        public float Sample(string curveName, float t)
        {
            return Mathf.Clamp01(t);
        }

        public float SamplePeak(string curveName, float t)
        {
            return Mathf.Clamp01(t);
        }
    }

    /// <summary>
    /// 统一技能运行时（P9-4.9）：由 XSkillRuntimeFactory 按 TypeToken 选择实现。
    /// 所有运行时共享状态机/时间轴能力；差异只在输入树（JA）、阶段（Combined）与表现。
    /// </summary>
    public interface ISkillRuntime
    {
        XSkillType Type { get; }

        XSkillData Data { get; }

        XSkillStateMachine Machine { get; }

        /// <summary>底层技能流程服务（P1-3：施法裁决应依赖此接口，而非具体状态机）。</summary>
        ISkillFlow Flow { get; }

        XSkillPhase Phase { get; }

        float CastTime { get; }

        bool IsCasting { get; }

        /// <summary>本次施法已接受的连招输入数（连击保留用）。</summary>
        int ComboStrength { get; }

        // ============================================================
        //  蓄力 / 冲锋（原版 XChargeData + Curve 曲线）
        // ============================================================

        bool IsCharging { get; }

        /// <summary>当前蓄力位移（本地空间：x=侧向，y=上抛，z=前向）。</summary>
        Vector3 ChargeOffset { get; }

        /// <summary>蓄力方向（AimTarget 时为瞄准方向，否则本地前向）。</summary>
        Vector3 ChargeDirection { get; }

        float ChargeProgress { get; }

        /// <summary>累计旋转角度（度）。</summary>
        float ChargeRotation { get; }

        XChargeData CurrentCharge { get; }

        /// <summary>瞄准方向（AimTarget 时由上层写入）。</summary>
        Vector3 AimDirection { get; set; }

        /// <summary>曲线采样器（原版曲线用 OriginalChargeCurveSampler）。</summary>
        IXChargeCurveSampler CurveSampler { get; set; }

        bool TryCast(out string reason);

        bool TryInput(XSkillInput input, out string reason);

        void Tick(float deltaTime);

        void Cancel(bool startCooldown);

        void AddEventSink(ISkillEventSink sink);

        void RemoveEventSink(ISkillEventSink sink);
    }

    /// <summary>
    /// 技能运行时基类（P1-2 起为 Adapter）：时序与蓄力/QTE/技能链机制由 SkillFlow 承载，
    /// 本类只做接口转发；子类差异保持在输入树（JA）、组合阶段等运行时表现上。
    /// </summary>
    public abstract class XSkillRuntimeBase : ISkillRuntime
    {
        protected XSkillRuntimeBase(XSkillData data)
        {
            this.Machine = new XSkillStateMachine(data ?? throw new ArgumentNullException(nameof(data)));
        }

        public abstract XSkillType Type { get; }

        public XSkillData Data => this.Machine.Data;

        public XSkillStateMachine Machine { get; }

        /// <summary>底层流程服务（时序 + 机制），由状态机 Adapter 暴露。</summary>
        public ISkillFlow Flow => this.Machine.Flow;

        public XSkillPhase Phase => this.Machine.Phase;

        public float CastTime => this.Machine.CastTime;

        public bool IsCasting => this.Machine.IsCasting;

        public int ComboStrength { get; protected set; }

        // ============================================================
        //  蓄力 / 冲锋
        // ============================================================

        public bool IsCharging => this.Flow.IsCharging;

        /// <summary>当前蓄力位移（本地空间：x=侧向，y=上抛，z=前向）。</summary>
        public Vector3 ChargeOffset => this.Flow.ChargeOffset;

        /// <summary>蓄力方向（AimTarget 时为瞄准方向，否则本地前向）。</summary>
        public Vector3 ChargeDirection => this.Flow.ChargeDirection;

        public float ChargeProgress => this.Flow.ChargeProgress;

        /// <summary>累计旋转角度（度），由 Rotation_Speed 积分。</summary>
        public float ChargeRotation => this.Flow.ChargeRotation;

        public XChargeData CurrentCharge => this.Flow.CurrentCharge;

        /// <summary>瞄准方向（AimTarget 时由上层写入）。</summary>
        public Vector3 AimDirection
        {
            get { return this.Flow.AimDirection; }
            set { this.Flow.AimDirection = value; }
        }

        /// <summary>曲线采样器（默认线性；后续可接 AnimationCurve 资源）。</summary>
        public IXChargeCurveSampler CurveSampler
        {
            get { return this.Flow.CurveSampler; }
            set { this.Flow.CurveSampler = value; }
        }

        public event Action<XChargeData> OnChargeStarted
        {
            add { this.Flow.OnChargeStarted += value; }
            remove { this.Flow.OnChargeStarted -= value; }
        }

        public event Action<XChargeData> OnChargeEnded
        {
            add { this.Flow.OnChargeEnded += value; }
            remove { this.Flow.OnChargeEnded -= value; }
        }

        // ============================================================
        //  QTE
        // ============================================================

        public bool IsQTEWindow => this.Flow.IsQTEWindow;

        public int CurrentQTEKey => this.Flow.CurrentQTEKey;

        public event Action<XQTEData> OnQTE
        {
            add { this.Flow.OnQTE += value; }
            remove { this.Flow.OnQTE -= value; }
        }

        // ============================================================
        //  技能链
        // ============================================================

        public event Action<XCastChain> OnChain
        {
            add { this.Flow.OnChain += value; }
            remove { this.Flow.OnChain -= value; }
        }

        // ============================================================
        //  入口
        // ============================================================

        public virtual bool TryCast(out string reason)
        {
            if (!this.Machine.TryCast(out reason)) return false;
            this.ResetMechanics();
            return true;
        }

        public virtual bool TryInput(XSkillInput input, out string reason)
        {
            if (input.Button == XSkillInputButton.QTE)
            {
                return this.TryQTE(input.QTEKey, out reason);
            }

            reason = "当前技能类型不支持该输入";
            return false;
        }

        public virtual void Tick(float deltaTime)
        {
            this.Machine.Tick(deltaTime);
        }

        public virtual void Cancel(bool startCooldown)
        {
            this.Machine.Cancel(startCooldown);
            this.ResetMechanics();
        }

        public void AddEventSink(ISkillEventSink sink)
        {
            this.Machine.AddEventSink(sink);
        }

        public void RemoveEventSink(ISkillEventSink sink)
        {
            this.Machine.RemoveEventSink(sink);
        }

        /// <summary>QTE 输入：窗口内且按键匹配才成功，每个窗口只触发一次。</summary>
        public bool TryQTE(int key, out string reason)
        {
            return this.Flow.TryQTE(key, out reason);
        }

        protected virtual void ResetMechanics()
        {
            this.Flow.ResetMechanics();
            this.ComboStrength = 0;
        }
    }

    /// <summary>按 TypeToken 选择运行时（P9-4.9）。</summary>
    public static class XSkillRuntimeFactory
    {
        public static ISkillRuntime Create(XSkillData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            switch ((XSkillType)data.TypeToken)
            {
                case XSkillType.JACombo:
                    return new XJAComboRuntime(data);
                case XSkillType.Arts:
                    return new XArtsRuntime(data);
                case XSkillType.Ultra:
                    return new XUltraRuntime(data);
                case XSkillType.Combined:
                    return new XCombinedRuntime(data);
                default:
                    throw new ArgumentOutOfRangeException(nameof(data), "未知 TypeToken: " + data.TypeToken);
            }
        }
    }
}
