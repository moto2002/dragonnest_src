using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Combat.Presentation;
using NewFramework.OriginalRes;

namespace NewFramework.Combat
{
    /// <summary>敌方 FX 派发事件（字段对齐原版 XFxData，纯数据）。</summary>
    public sealed class XEnemyFxEvent
    {
        /// <summary>特效资源键（Effects/FX_Particle/...）。</summary>
        public string Fx;

        /// <summary>挂点骨骼名（空=实体根）。</summary>
        public string Bone;

        /// <summary>持续时间（原版 End - At，秒）。</summary>
        public float Duration;

        /// <summary>是否跟随实体（原版 Follow，缺省 true）。</summary>
        public bool Follow;

        /// <summary>挂点/世界偏移。</summary>
        public Vector3 Offset;

        /// <summary>缩放（ScaleX/Y/Z）。</summary>
        public Vector3 Scale = Vector3.one;

        /// <summary>落点为目标位置（原版 Type=TargetBased）。</summary>
        public bool TargetBased;

        /// <summary>贴地（原版 StickToGround）。</summary>
        public bool StickToGround;
    }

    /// <summary>
    /// 敌方施放表现桥接（S3）：skillpackage 原版数据 → 表现派发（纯 C#，可单测）。
    ///
    /// 震屏（CameraEffect/XCameraEffectData）：按 At 延迟派发；Combined 蓄力震屏仅
    /// Combined 技能（TypeToken=3）施放窗口内播放（对齐玩家 sink 门控），其余跳过并计数。
    /// 黑幕（CameraPostEffect：Effect 缺失但 Solid_End&gt;0）：施放开始即派发，时长 SolidDuration
    /// （原版 Solid_At 恒 0；实测 monster 脚本暂无该数据，通道保留）。
    /// 后处理（CameraPostEffect：RadialBlur 等）：按 At 延迟派发。
    /// 不可选中（Logical.Not_Selected）：施法窗口内成立，由宿主接到 XCombatEntity.IsUntargetable。
    /// </summary>
    public sealed class XEnemyCastPresentation
    {
        /// <summary>待派发表现项（震屏/后处理/FX/蓄力/召唤/操控共用，按 At 延迟）。</summary>
        private struct PendingEffect
        {
            public XCameraEffectData Camera;
            public XCameraPostEffectData Post;
            public XEnemyFxEvent Fx;
            public XChargeData Charge;
            public XMobUnitData Mob;
            public XManipulationData Manipulation;
            public float At;
            public float Elapsed;
        }

        private readonly List<PendingEffect> _pending = new List<PendingEffect>();

        /// <summary>到期震屏派发（宿主接 XCameraEffectService.Play，测试可替换）。</summary>
        public Action<XCameraEffectData> CameraPlay;

        /// <summary>到期后处理派发（宿主接 XCameraEffectService.PlayPostProcess，测试可替换）。</summary>
        public Action<XCameraPostEffectData> PostProcessPlay;

        /// <summary>黑幕派发（宿主接 XCameraEffectService.PlaySolidCurtain，测试可替换）。</summary>
        public Action<float> SolidCurtainPlay;

        /// <summary>
        /// 组合技子阶段动画切换（原版 XCombinedData.Override_Presentation）：
        /// 参数为子阶段脚本动画名；主脚本段回调 entry.Clip。无接线时仅记录状态。
        /// </summary>
        public Action<string> PhaseAnimPlay;

        /// <summary>到期 FX 派发（宿主接 FxService，测试可替换）。</summary>
        public Action<XEnemyFxEvent> FxPlay;

        /// <summary>技能音效派发（原版 Audio/XAudioData：施放开始即播，无 At 数据）。</summary>
        public Action<string> AudioPlay;

        /// <summary>
        /// 蓄力曲线位移派发（原版 Charge/XChargeData）：At 到期派发一次，
        /// 宿主按曲线采样在 At~End 窗口内位移施法者实体；冲撞（Dash）技能的位移
        /// 已由宿主 EnemyDash 结算，跳过派发（防双位移）。
        /// </summary>
        public Action<XChargeData> ChargePlay;

        /// <summary>召唤物派发（原版 Mob/XMobUnitData）：At 到期派发，宿主生成视觉。</summary>
        public Action<XMobUnitData> MobPlay;

        /// <summary>位移操控派发（原版 Manipulation/XManipulationData）：At 到期派发，
        /// 宿主按原版语义把目标实体沿施法者朝向平铺（复用 XManipulationRuntime）。</summary>
        public Action<XManipulationData> ManipulationPlay;

        /// <summary>FX 派发次数。</summary>
        public int FxPlayCount { get; private set; }

        /// <summary>被跳过的组合阶段 FX 次数（非 Combined 技能施放期间）。</summary>
        public int SkippedCombinedFxCount { get; private set; }

        /// <summary>技能音效派发次数。</summary>
        public int AudioPlayCount { get; private set; }

        /// <summary>最近派发的技能音效键（Clip 末段）。</summary>
        public string LastAudioClip { get; private set; }

        /// <summary>蓄力位移派发次数（Dash 类跳过不计）。</summary>
        public int ChargePlayCount { get; private set; }

        /// <summary>被跳过的冲撞类蓄力位移次数（宿主 EnemyDash 已结算）。</summary>
        public int SkippedChargeDashCount { get; private set; }

        /// <summary>召唤物派发次数。</summary>
        public int MobsSpawned { get; private set; }

        /// <summary>位移操控派发次数。</summary>
        public int ManipulationsStarted { get; private set; }

        /// <summary>组合技子阶段表现项（Override_Presentation=true 且子脚本含动画）。</summary>
        private struct CombinedPhase
        {
            public float At;
            public float End;
            public string Clip;
        }

        private readonly List<CombinedPhase> _phases = new List<CombinedPhase>();

        /// <summary>当前生效的子阶段动画名（null=主脚本段）。</summary>
        public string ActivePhaseClip { get; private set; }

        /// <summary>子阶段动画切换次数（含切回主脚本段）。</summary>
        public int PhaseSwitchCount { get; private set; }

        /// <summary>震屏派发次数。</summary>
        public int CameraPlayCount { get; private set; }

        /// <summary>后处理派发次数。</summary>
        public int PostProcessPlayCount { get; private set; }

        /// <summary>黑幕派发次数。</summary>
        public int SolidCurtainPlayCount { get; private set; }

        /// <summary>被跳过的蓄力阶段震屏次数（非 Combined 技能施放期间）。</summary>
        public int SkippedCombinedCameraCount { get; private set; }

        /// <summary>当前施放技能（未施放为 null）。</summary>
        public XEnemySkillEntry CurrentEntry { get; private set; }

        /// <summary>是否处于施放窗口（BeginCast → EndCast）。</summary>
        public bool IsCasting { get; private set; }

        /// <summary>施放经过时间（秒）。</summary>
        public float CastTime { get; private set; }

        /// <summary>施放开始：登记本技能的表现时间轴（震屏/后处理按 At 排队，黑幕即派发，
        /// 组合技子阶段按 Override_Presentation 窗口切换动画）。</summary>
        public void BeginCast(XEnemySkillEntry entry)
        {
            if (entry == null) return;
            this.EndCast();
            this.CurrentEntry = entry;
            this.IsCasting = true;
            this.CastTime = 0f;

            SkillDataLoader.XSkillData raw = entry.Raw;
            if (raw == null) return;

            // 原版 Audio/XAudioData：技能音效施放开始即播（实测 XML 无 At 字段）
            if (!string.IsNullOrEmpty(raw.audioClip))
            {
                this.AudioPlayCount++;
                this.LastAudioClip = raw.audioClip;
                if (this.AudioPlay != null) this.AudioPlay(raw.audioClip);
            }

            bool combinedCast = entry.Data != null && entry.Data.Type == XSkillType.Combined;

            // 原版 XCombinedData：Override_Presentation=true 的子阶段以子脚本动画覆盖主脚本表现。
            // At 缺省（恒 0）表示串接：窗口 = [前阶段 End，本阶段 End)；显式 At>0 时优先
            if (combinedCast && entry.Data.Combined != null)
            {
                float prevEnd = 0f;
                for (int i = 0; i < entry.Data.Combined.Count; i++)
                {
                    XCombinedData phase = entry.Data.Combined[i];
                    if (phase == null || !phase.Override_Presentation || string.IsNullOrEmpty(phase.Name)) continue;
                    SkillDataLoader.XSkillData phaseRaw = SkillDataLoader.Load(phase.Name);
                    if (phaseRaw == null || string.IsNullOrEmpty(phaseRaw.clip)) continue;
                    float at = phase.At > 0f ? phase.At : prevEnd;
                    this._phases.Add(new CombinedPhase
                    {
                        At = at,
                        End = Mathf.Max(at, phase.End),
                        Clip = phaseRaw.clip,
                    });
                    prevEnd = phase.End;
                }
                this._phases.Sort((a, b) => a.At.CompareTo(b.At));
            }

            if (raw.cameraEffects != null)
            {
                for (int i = 0; i < raw.cameraEffects.Count; i++)
                {
                    XCameraEffectData cam = raw.cameraEffects[i];
                    if (cam == null) continue;
                    // 原版 XCameraEffectData.Combined：蓄力阶段震屏，与 XFxData.Combined 同规则，
                    // 仅组合技施放窗口内有效；敌方管线无组合阶段，非 Combined 技能一律跳过
                    if (cam.Combined && !combinedCast)
                    {
                        this.SkippedCombinedCameraCount++;
                        continue;
                    }
                    this._pending.Add(new PendingEffect { Camera = cam, At = Mathf.Max(0f, cam.At), Elapsed = 0f });
                }
            }

            if (raw.postEffects != null)
            {
                for (int i = 0; i < raw.postEffects.Count; i++)
                {
                    XCameraPostEffectData post = raw.postEffects[i];
                    if (post == null) continue;
                    // 原版大招黑幕（Effect 缺失但 Solid_End>0）：Solid_At 恒 0，施放即派发
                    if (string.IsNullOrEmpty(post.Effect) && post.Solid_End > 0f)
                    {
                        this.SolidCurtainPlayCount++;
                        if (this.SolidCurtainPlay != null) this.SolidCurtainPlay(post.SolidDuration);
                        continue;
                    }
                    this._pending.Add(new PendingEffect { Post = post, At = Mathf.Max(0f, post.At), Elapsed = 0f });
                }
            }

            // 原版 XFxData：按 At 排队到期派发；Combined 阶段 FX 仅组合技施放窗口内有效
            // （对齐玩家管线门控；施法被打断时 pending 随 EndCast 清空，阶段 FX 不补播）
            if (raw.fxs != null)
            {                for (int i = 0; i < raw.fxs.Count; i++)
                {
                    if (string.IsNullOrEmpty(raw.fxs[i])) continue;
                    if (raw.fxCombined != null && i < raw.fxCombined.Count && raw.fxCombined[i] && !combinedCast)
                    {
                        this.SkippedCombinedFxCount++;
                        continue;
                    }
                    Vector3 scale = raw.fxScales != null && i < raw.fxScales.Count
                        ? raw.fxScales[i] : Vector3.one;
                    if (scale.sqrMagnitude <= 0.0001f) scale = Vector3.one;
                    this._pending.Add(new PendingEffect
                    {
                        Fx = new XEnemyFxEvent
                        {
                            Fx = raw.fxs[i],
                            Bone = raw.fxBones != null && i < raw.fxBones.Count ? raw.fxBones[i] : null,
                            Duration = Mathf.Max(0.05f, (raw.fxEnds != null && i < raw.fxEnds.Count ? raw.fxEnds[i] : 0f)
                                - (raw.fxAts != null && i < raw.fxAts.Count ? raw.fxAts[i] : 0f)),
                            Follow = raw.fxFollows == null || i >= raw.fxFollows.Count || raw.fxFollows[i],
                            Offset = raw.fxOffsets != null && i < raw.fxOffsets.Count ? raw.fxOffsets[i] : Vector3.zero,
                            Scale = scale,
                            TargetBased = raw.fxTargetBased != null && i < raw.fxTargetBased.Count && raw.fxTargetBased[i],
                            StickToGround = raw.fxStickToGround != null && i < raw.fxStickToGround.Count && raw.fxStickToGround[i],
                        },
                        At = raw.fxAts != null && i < raw.fxAts.Count ? raw.fxAts[i] : 0f,
                        Elapsed = 0f,
                    });
                }
            }

            // 原版 Charge：非冲撞技的蓄力曲线位移按 At 派发（冲撞技位移由宿主 EnemyDash 结算）
            if (raw.charges != null)
            {
                for (int i = 0; i < raw.charges.Count; i++)
                {
                    XChargeData charge = raw.charges[i];
                    if (charge == null) continue;
                    if (entry.Kind == XEnemySkillKind.Dash)
                    {
                        this.SkippedChargeDashCount++;
                        continue;
                    }
                    this._pending.Add(new PendingEffect
                    {
                        Charge = charge,
                        At = Mathf.Max(0f, charge.At),
                        Elapsed = 0f,
                    });
                }
            }

            // 原版 Mob：召唤物按 At 派发（TemplateID + 施法者位置偏移，宿主生成视觉）
            if (raw.mobs != null)
            {
                for (int i = 0; i < raw.mobs.Count; i++)
                {
                    XMobUnitData mob = raw.mobs[i];
                    if (mob == null) continue;
                    this._pending.Add(new PendingEffect { Mob = mob, At = Mathf.Max(0f, mob.At), Elapsed = 0f });
                }
            }

            // 原版 Manipulation：位移操控按 At 派发（宿主把目标实体沿施法者朝向平铺）
            if (raw.manipulations != null)
            {
                for (int i = 0; i < raw.manipulations.Count; i++)
                {
                    XManipulationData man = raw.manipulations[i];
                    if (man == null) continue;
                    this._pending.Add(new PendingEffect
                    {
                        Manipulation = man,
                        At = Mathf.Max(0f, man.At),
                        Elapsed = 0f,
                    });
                }
            }
        }

        /// <summary>施放结束/被打断：清空表现时间轴与当前技能。</summary>
        public void EndCast()
        {
            this._pending.Clear();
            this._phases.Clear();
            this.CurrentEntry = null;
            this.IsCasting = false;
            this.CastTime = 0f;
            this.ActivePhaseClip = null;
        }

        /// <summary>推进施法时间并派发到期表现项（仅施放窗口内生效）。</summary>
        public void Tick(float deltaTime)
        {
            if (!this.IsCasting) return;
            this.CastTime += Mathf.Max(0f, deltaTime);
            this.TickCombinedPhases();

            for (int i = this._pending.Count - 1; i >= 0; i--)
            {
                PendingEffect item = this._pending[i];
                item.Elapsed += Mathf.Max(0f, deltaTime);
                if (item.Elapsed < item.At)
                {
                    this._pending[i] = item;
                    continue;
                }

                if (item.Camera != null)
                {
                    this.CameraPlayCount++;
                    if (this.CameraPlay != null) this.CameraPlay(item.Camera);
                }
                else if (item.Fx != null)
                {
                    this.FxPlayCount++;
                    if (this.FxPlay != null) this.FxPlay(item.Fx);
                }
                else if (item.Charge != null)
                {
                    this.ChargePlayCount++;
                    if (this.ChargePlay != null) this.ChargePlay(item.Charge);
                }
                else if (item.Mob != null)
                {
                    this.MobsSpawned++;
                    if (this.MobPlay != null) this.MobPlay(item.Mob);
                }
                else if (item.Manipulation != null)
                {
                    this.ManipulationsStarted++;
                    if (this.ManipulationPlay != null) this.ManipulationPlay(item.Manipulation);
                }
                else if (item.Post != null)
                {
                    this.PostProcessPlayCount++;
                    if (this.PostProcessPlay != null) this.PostProcessPlay(item.Post);
                }
                this._pending.RemoveAt(i);
            }
        }

        /// <summary>
        /// 推进组合技子阶段：取 CastTime 落入 [At,End) 的最新窗口，阶段切换时回调宿主
        /// （离开阶段回主脚本段时回调 entry.Clip）。
        /// </summary>
        private void TickCombinedPhases()
        {
            if (this._phases.Count == 0) return;

            string target = null;
            for (int i = 0; i < this._phases.Count; i++)
            {
                CombinedPhase phase = this._phases[i];
                if (this.CastTime >= phase.At && this.CastTime < phase.End) target = phase.Clip;
            }
            if (target == this.ActivePhaseClip) return;

            this.ActivePhaseClip = target;
            this.PhaseSwitchCount++;
            if (this.PhaseAnimPlay == null) return;
            string clip = target ?? (this.CurrentEntry != null ? this.CurrentEntry.Clip : null);
            if (!string.IsNullOrEmpty(clip)) this.PhaseAnimPlay(clip);
        }

        /// <summary>当前施放是否处于不可选中窗口（原版 Logical.Not_Selected，潜地/隐身类）。</summary>
        public bool IsUntargetableNow
        {
            get
            {
                if (!this.IsCasting || this.CurrentEntry == null ||
                    this.CurrentEntry.Data == null || this.CurrentEntry.Data.Logical == null) return false;
                return this.CurrentEntry.Data.Logical.IsNotSelected(this.CastTime);
            }
        }
    }
}
