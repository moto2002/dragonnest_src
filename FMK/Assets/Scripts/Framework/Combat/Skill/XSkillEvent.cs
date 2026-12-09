using System;
using NewFramework.Combat.Presentation;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能事件类型（P9-4.8）。
    /// 对齐原版 XSkillData 上按 At/End 调度的 13 组事件，具体消费者在后续任务接入。
    /// </summary>
    public enum XSkillEventType
    {
        /// <summary>判定：XResultData（命中范围/倍率/多段）。</summary>
        Result = 0,

        /// <summary>特效：XFxData。</summary>
        Fx,

        /// <summary>音效：XAudioData。</summary>
        Audio,

        /// <summary>镜头效果：XCameraEffectData（震动/FOV/后处理）。</summary>
        CameraEffect,

        /// <summary>预警：XWarningData（地面预警圈/矩形）。</summary>
        Warning,

        /// <summary>蓄力：XChargeData。</summary>
        Charge,

        /// <summary>连招指令：XJAData（指令树推进）。</summary>
        Ja,

        /// <summary>QTE 窗口：XQTEData。</summary>
        QTE,

        /// <summary>组合技阶段：XCombinedData。</summary>
        Combined,

        /// <summary>召唤物：XMobUnitData。</summary>
        Mob,

        /// <summary>链式技能：XCastChain。</summary>
        Chain,

        /// <summary>操控/位移：XManipulationData。</summary>
        Manipulation,

        /// <summary>脚本钩子：XScriptData（Start/Update/Result/Stop）。</summary>
        Script,

        /// <summary>镜头后处理：XCameraPostEffectData（原版 CameraPostEffect，RadialBlur 等）。</summary>
        CameraPostEffect,
    }

    /// <summary>
    /// 时间轴事件（P9-4.8 运行时容器）。
    /// 字段名对齐原版：At 为开始时刻；End &gt; At 表示有生命周期的持续事件（如 Fx/Warning）。
    /// </summary>
    [Serializable]
    public sealed class XSkillTimelineEvent
    {
        public XSkillEventType Type;

        /// <summary>开始时刻（秒，相对所在时间轴起点）。</summary>
        public float At;

        /// <summary>结束时刻（秒）；&lt;= At 表示点事件，不产生 End 回调。</summary>
        public float End = -1f;

        /// <summary>数据键：资源名 / 指令 / 技能 id 等，由消费者解释。</summary>
        public string Key;

        // —— 强类型负载（P1-4）：按 Type 只填充其一，消费者直接读取对应字段，无需 as 转换。——
        [NonSerialized] public XResultData Result;
        [NonSerialized] public XLongAttackResultData LongAttack;
        [NonSerialized] public XFxData Fx;
        [NonSerialized] public XAudioData Audio;
        [NonSerialized] public XCameraEffectData CameraEffect;
        [NonSerialized] public XWarningData Warning;
        [NonSerialized] public XChargeData Charge;
        [NonSerialized] public XJAData Ja;
        [NonSerialized] public XQTEData Qte;
        [NonSerialized] public XCombinedData Combined;
        [NonSerialized] public XMobUnitData Mob;
        [NonSerialized] public XCastChain Chain;
        [NonSerialized] public XManipulationData Manipulation;
        [NonSerialized] public XScriptData Script;
        [NonSerialized] public XCameraPostEffectData CameraPostEffect;

        /// <summary>注册序号（时间轴内部用于同刻稳定排序）。</summary>
        [NonSerialized]
        public int Sequence;

        /// <summary>是否为持续事件（有 End 回调）。</summary>
        public bool HasEnd => this.End > this.At;

        public XSkillTimelineEvent()
        {
        }

        public XSkillTimelineEvent(XSkillEventType type, float at, string key = null, object payload = null)
        {
            this.Type = type;
            this.At = at;
            this.Key = key;
            this.Payload = payload;
        }

        /// <summary>
        /// 兼容访问器（Strangler）：读写按 Type 映射到强类型字段。
        /// 新代码应直接使用 Result/Fx/Audio/... 字段。
        /// </summary>
        public object Payload
        {
            get
            {
                switch (this.Type)
                {
                    case XSkillEventType.Result:
                        return this.Result != null ? (object)this.Result : this.LongAttack;
                    case XSkillEventType.Fx: return this.Fx;
                    case XSkillEventType.Audio: return this.Audio;
                    case XSkillEventType.CameraEffect: return this.CameraEffect;
                    case XSkillEventType.CameraPostEffect: return this.CameraPostEffect;
                    case XSkillEventType.Warning: return this.Warning;
                    case XSkillEventType.Charge: return this.Charge;
                    case XSkillEventType.Ja: return this.Ja;
                    case XSkillEventType.QTE: return this.Qte;
                    case XSkillEventType.Combined: return this.Combined;
                    case XSkillEventType.Mob: return this.Mob;
                    case XSkillEventType.Chain: return this.Chain;
                    case XSkillEventType.Manipulation: return this.Manipulation;
                    case XSkillEventType.Script: return this.Script;
                    default: return null;
                }
            }
            set
            {
                switch (this.Type)
                {
                    case XSkillEventType.Result:
                        this.Result = value as XResultData;
                        this.LongAttack = value as XLongAttackResultData;
                        break;
                    case XSkillEventType.Fx: this.Fx = value as XFxData; break;
                    case XSkillEventType.Audio: this.Audio = value as XAudioData; break;
                    case XSkillEventType.CameraEffect: this.CameraEffect = value as XCameraEffectData; break;
                    case XSkillEventType.CameraPostEffect: this.CameraPostEffect = value as XCameraPostEffectData; break;
                    case XSkillEventType.Warning: this.Warning = value as XWarningData; break;
                    case XSkillEventType.Charge: this.Charge = value as XChargeData; break;
                    case XSkillEventType.Ja: this.Ja = value as XJAData; break;
                    case XSkillEventType.QTE: this.Qte = value as XQTEData; break;
                    case XSkillEventType.Combined: this.Combined = value as XCombinedData; break;
                    case XSkillEventType.Mob: this.Mob = value as XMobUnitData; break;
                    case XSkillEventType.Chain: this.Chain = value as XCastChain; break;
                    case XSkillEventType.Manipulation: this.Manipulation = value as XManipulationData; break;
                    case XSkillEventType.Script: this.Script = value as XScriptData; break;
                }
            }
        }

        /// <summary>设置结束时刻，返回自身便于链式构造。</summary>
        public XSkillTimelineEvent WithEnd(float end)
        {
            this.End = end;
            return this;
        }

        public override string ToString()
        {
            return this.Type + "@" + this.At + (this.HasEnd ? "-" + this.End : string.Empty)
                + (string.IsNullOrEmpty(this.Key) ? string.Empty : ":" + this.Key);
        }
    }

    /// <summary>
    /// 统一技能事件接口（P9-4.8）：覆盖 13 类事件。
    /// 参数 isEnd 为 true 表示持续事件的结束回调；点事件只会收到 false。
    /// </summary>
    public interface ISkillEventSink
    {
        void OnResult(XSkillTimelineEvent e, bool isEnd);

        void OnFx(XSkillTimelineEvent e, bool isEnd);

        void OnAudio(XSkillTimelineEvent e, bool isEnd);

        void OnCameraEffect(XSkillTimelineEvent e, bool isEnd);

        void OnWarning(XSkillTimelineEvent e, bool isEnd);

        void OnCharge(XSkillTimelineEvent e, bool isEnd);

        void OnJa(XSkillTimelineEvent e, bool isEnd);

        void OnQTE(XSkillTimelineEvent e, bool isEnd);

        void OnCombined(XSkillTimelineEvent e, bool isEnd);

        void OnMob(XSkillTimelineEvent e, bool isEnd);

        void OnChain(XSkillTimelineEvent e, bool isEnd);

        void OnManipulation(XSkillTimelineEvent e, bool isEnd);

        void OnScript(XSkillTimelineEvent e, bool isEnd);

        /// <summary>镜头后处理（RadialBlur 等），由表现层消费。</summary>
        void OnCameraPostEffect(XSkillTimelineEvent e, bool isEnd);
    }

    /// <summary>事件接收者基类：全部空实现，消费者只覆写关心的事件。</summary>
    public abstract class XSkillEventSinkBase : ISkillEventSink
    {
        public virtual void OnResult(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnFx(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnAudio(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnCameraEffect(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnWarning(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnCharge(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnJa(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnQTE(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnCombined(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnMob(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnChain(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnManipulation(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnScript(XSkillTimelineEvent e, bool isEnd)
        {
        }

        public virtual void OnCameraPostEffect(XSkillTimelineEvent e, bool isEnd)
        {
        }
    }

    /// <summary>事件分发器：把事件按类型投递给 ISkillEventSink。</summary>
    public static class XSkillEventDispatcher
    {
        public static void Dispatch(ISkillEventSink sink, XSkillTimelineEvent e, bool isEnd)
        {
            if (sink == null || e == null) return;

            switch (e.Type)
            {
                case XSkillEventType.Result:
                    sink.OnResult(e, isEnd);
                    break;
                case XSkillEventType.Fx:
                    sink.OnFx(e, isEnd);
                    break;
                case XSkillEventType.Audio:
                    sink.OnAudio(e, isEnd);
                    break;
                case XSkillEventType.CameraEffect:
                    sink.OnCameraEffect(e, isEnd);
                    break;
                case XSkillEventType.Warning:
                    sink.OnWarning(e, isEnd);
                    break;
                case XSkillEventType.Charge:
                    sink.OnCharge(e, isEnd);
                    break;
                case XSkillEventType.Ja:
                    sink.OnJa(e, isEnd);
                    break;
                case XSkillEventType.QTE:
                    sink.OnQTE(e, isEnd);
                    break;
                case XSkillEventType.Combined:
                    sink.OnCombined(e, isEnd);
                    break;
                case XSkillEventType.Mob:
                    sink.OnMob(e, isEnd);
                    break;
                case XSkillEventType.Chain:
                    sink.OnChain(e, isEnd);
                    break;
                case XSkillEventType.Manipulation:
                    sink.OnManipulation(e, isEnd);
                    break;
                case XSkillEventType.Script:
                    sink.OnScript(e, isEnd);
                    break;
                case XSkillEventType.CameraPostEffect:
                    sink.OnCameraPostEffect(e, isEnd);
                    break;
            }
        }
    }
}
