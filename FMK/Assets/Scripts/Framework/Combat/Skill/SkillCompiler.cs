using System.Collections.Generic;
using UnityEngine;
using NewFramework.Combat.Presentation;
using NewFramework.OriginalRes;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能编译输入（P1-1）：Raw 由调用方（原版脚本加载器）解析后注入，
    /// 编译器只负责把原版扁平数据翻译成运行时 XSkillData，不依赖文件 IO。
    /// </summary>
    public sealed class SkillCompileInput
    {
        /// <summary>技能标识（用于命名与兜底指令）。</summary>
        public string SkillId;

        /// <summary>技能分类（决定倍率曲线与编译分支）。</summary>
        public SkillCategory Category;

        /// <summary>基础倍率（主动技能用）。</summary>
        public float Rate;

        /// <summary>冷却（秒，已由调用方做过默认兜底）。</summary>
        public float CoolDown;

        /// <summary>true=按 Combo 链编译（Raws 为各段）；false=单段编译（取 Raws[0]）。</summary>
        public bool IsCombo;

        /// <summary>Combo 时为各段 Raw（按 Ja.Next 顺序）；单段时为单元素列表（可为 null）。</summary>
        public List<SkillDataLoader.XSkillData> Raws;
    }

    /// <summary>技能编译结果：运行时数据 + 与段对齐的动画 clip（主动技能为 null）。</summary>
    public sealed class SkillCompileResult
    {
        public XSkillData Data;
        public string[] SegmentClips;
    }

    /// <summary>
    /// SkillCompiler（P1-1）：原版技能 Raw → 运行时 XSkillData 的纯转换器。
    ///
    /// 行为等价于原 SkillLibrary.Compile 的编译部分：
    ///   普攻连招沿 Ja.Next 串成多段（最多 6 段）；主动/增益为单段；
    ///   把原版 Result/Hit/CameraEffect/PostEffect/Mob/Manipulation/Charge/Combined/
    ///   Logical/CameraMotion 等数据翻译成运行时技能视图。
    /// 静态 SkillDataLoader/SkillLibrary 降为 Adapter：前者负责 Raw 解析，后者负责名册与缓存。
    /// </summary>
    public static class SkillCompiler
    {
        /// <summary>把输入编译成运行时技能数据。</summary>
        public static SkillCompileResult Compile(SkillCompileInput input)
        {
            var result = new SkillCompileResult();
            if (input == null) return result;

            if (input.IsCombo)
            {
                string[] clips;
                result.Data = BuildCombo(input, out clips);
                result.SegmentClips = clips;
            }
            else
            {
                SkillDataLoader.XSkillData raw =
                    input.Raws != null && input.Raws.Count > 0 ? input.Raws[0] : null;
                result.Data = BuildSingle(input, raw);
            }
            return result;
        }

        /// <summary>普攻链：Raws 已按 Ja.Next 顺序解析（最多 6 段），逐段编译为多段技能。</summary>
        private static XSkillData BuildCombo(SkillCompileInput input, out string[] segmentClips)
        {
            var data = new XSkillData
            {
                Name = input.SkillId,
                Type = XSkillType.JACombo,
                Cooldown = input.CoolDown,
                ComboWindow = 0.5f,
            };

            segmentClips = null;
            var raws = input.Raws;
            if (raws == null || raws.Count == 0) return data;

            // 连段以首段脚本的 CameraTurnBack 为准（原版各段都是同职业同一档：1.3/1.5）
            data.CameraTurnBack = raws[0].cameraTurnBack;
            if (raws[0].chain != null) data.Chain = raws[0].chain;
            if (raws[0].script != null) data.Script = raws[0].script;
            data.MultipleAttackSupported = raws[0].multipleAttackSupported;

            for (int i = 0; i < raws.Count; i++)
            {
                var raw = raws[i];
                float total = raw.time > 0f ? raw.time : 0.6f;
                float hit = Mathf.Clamp(raw.resultAt > 0f ? raw.resultAt : 0.2f, 0.05f, Mathf.Max(0.06f, total - 0.05f));
                var seg = new XSkillSegment
                {
                    Command = string.IsNullOrEmpty(raw.name) ? input.SkillId : raw.name,
                    OverrideKey = new string('A', i + 1),
                    WindUp = hit,
                    Active = 0.08f,
                    Recovery = Mathf.Max(0.05f, total - hit - 0.08f),
                    // 段倍率跟随技能类别：普攻链走 Combo 曲线，冲锋斩等 Arts 接续走技能自身倍率
                    DamageRate = XSkillRateCurve.ForSkill(input.Category, i, input.Rate),
                    Range = raw.resultRange > 0f ? raw.resultRange : 2.5f,
                };

                // 原版 Result：段内每个判定点都注册成 Result 事件，由 XResultSkillSink 统一结算
                if (raw.results != null && raw.results.Count > 0)
                {
                    XResultData first = raw.results[0];
                    if (first.At > 0f)
                    {
                        seg.WindUp = Mathf.Clamp(first.At, 0.05f, Mathf.Max(0.06f, total - 0.05f));
                        seg.Recovery = Mathf.Max(0.05f, total - seg.WindUp - seg.Active);
                    }
                    if (first.Range > 0f) seg.Range = first.Range;
                    seg.Scope = first.Scope;
                    seg.SectorType = first.Sector_Type;
                    seg.OffsetZ = first.Offset_Z;
                    for (int r = 0; r < raw.results.Count; r++)
                        AddResultEvent(seg, raw, raw.results[r], r);
                }
                else
                {
                    AddFallbackResultEvent(seg);
                }
                AddCameraEvents(seg, raw);
                AddPostEffectEvents(seg, raw);
                AddMobEvents(seg, raw);
                AddManipulationEvents(seg, raw);
                data.Segments.Add(seg);
                // 每段自己的逻辑窗口：原版连段阶段位（A1→13、A2→14、A3→15…）靠它按段内时间判定
                XSkillLogicalData segLogical = BuildLogical(raw);
                if (raw.qtes != null) segLogical.QTEData = raw.qtes;
                data.SegmentLogical.Add(segLogical);
                data.SegmentCameraMotion.Add(BuildCameraMotion(raw));
            }

            segmentClips = new string[raws.Count];
            for (int i = 0; i < raws.Count; i++) segmentClips[i] = raws[i].clip;

            float offset = 0f;
            for (int i = 0; i + 1 < raws.Count; i++)
            {
                var raw = raws[i];
                var seg = data.Segments[i];
                if (raw.jaEnd > raw.jaAt)
                {
                    data.Ja.Add(new XJAData
                    {
                        Name = new string('A', i + 2),
                        Next_Name = data.Segments[i + 1].Command,
                        // 原版 Ja 窗口相对本段起手，Machine.CastTime 相对整段起手，需累加前段时长
                        At = offset + raw.jaAt,
                        End = offset + raw.jaEnd,
                    });
                }
                offset += seg.WindUp + seg.Active + seg.Recovery;
            }

            data.Logical = BuildLogical(raws[0]);
            if (raws[0].qtes != null) data.Logical.QTEData = raws[0].qtes;
            BuildCharge(data, raws[0]);
            AssignCombined(data, raws[0]);
            return data;
        }

        /// <summary>把原版 Result 编译成时间轴事件（挂上对应 Hit 受击反馈与伤害倍率）。</summary>
        private static void AddResultEvent(XSkillSegment seg, SkillDataLoader.XSkillData raw,
                                           XResultData result, int index)
        {
            if (seg == null || result == null) return;
            result.DamageRate = seg.DamageRate;
            result.Hit = FindHit(raw, index);
            // 投射物走 LongAttackData 结算，倍率/受击参数同样要带过去，否则弹丸命中按默认值算
            if (result.LongAttackData != null)
            {
                result.LongAttackData.DamageRate = result.DamageRate;
                result.LongAttackData.Hit = result.Hit;
            }
            seg.Events.Add(new XSkillTimelineEvent(XSkillEventType.Result, result.At, null, result));
        }

        /// <summary>把原版 CameraEffect 编译成时间轴事件（震屏/FOV，由表现层消费）。</summary>
        private static void AddCameraEvents(XSkillSegment seg, SkillDataLoader.XSkillData raw)
        {
            if (seg == null || raw == null || raw.cameraEffects == null) return;
            for (int i = 0; i < raw.cameraEffects.Count; i++)
            {
                XCameraEffectData cam = raw.cameraEffects[i];
                if (cam == null) continue;
                seg.Events.Add(new XSkillTimelineEvent(XSkillEventType.CameraEffect, cam.At, null, cam)
                    .WithEnd(cam.At + Mathf.Max(0.05f, cam.Time)));
            }
        }

        /// <summary>把原版 CameraPostEffect（RadialBlur 等）编译成时间轴事件，按 At~End 窗口生效。</summary>
        private static void AddPostEffectEvents(XSkillSegment seg, SkillDataLoader.XSkillData raw)
        {
            if (seg == null || raw == null || raw.postEffects == null) return;
            for (int i = 0; i < raw.postEffects.Count; i++)
            {
                XCameraPostEffectData post = raw.postEffects[i];
                if (post == null) continue;
                // 大招黑幕（Solid_End>0）可无 Effect（实测真空连爆），同样进时间轴
                if (string.IsNullOrEmpty(post.Effect) && post.Solid_End <= 0f) continue;
                seg.Events.Add(new XSkillTimelineEvent(XSkillEventType.CameraPostEffect, post.At, post.Effect, post)
                    .WithEnd(Mathf.Max(post.End, post.Solid_End)));
            }
        }

        /// <summary>
        /// 编译原版 Mob（召唤物）：到 At 时刻由表现层创建；LifewithinSkill=true 时随技能结束销毁。
        /// 原版 TemplateID 需怪物模板表才能还原模型，当前表现层用程序化占位体兜底。
        /// </summary>
        private static void AddMobEvents(XSkillSegment seg, SkillDataLoader.XSkillData raw)
        {
            if (seg == null || raw == null || raw.mobs == null) return;
            for (int i = 0; i < raw.mobs.Count; i++)
            {
                XMobUnitData mob = raw.mobs[i];
                if (mob == null) continue;
                seg.Events.Add(new XSkillTimelineEvent(XSkillEventType.Mob, mob.At, null, mob));
            }
        }

        /// <summary>
        /// 编译原版 Manipulation（位移操控）：At~End 持续事件，表现层按帧推进目标位移与旋转。
        /// 原版 Radius/Force 的消费语义在脚本层无实现可参考，当前仅作为位移倍率近似。
        /// </summary>
        private static void AddManipulationEvents(XSkillSegment seg, SkillDataLoader.XSkillData raw)
        {
            if (seg == null || raw == null || raw.manipulations == null) return;
            for (int i = 0; i < raw.manipulations.Count; i++)
            {
                XManipulationData man = raw.manipulations[i];
                if (man == null) continue;
                // End 缺省（0）时至少给一个极短生命周期，保证结束回调能清理运行时
                float end = Mathf.Max(man.At + 0.01f, man.End);
                seg.Events.Add(new XSkillTimelineEvent(XSkillEventType.Manipulation, man.At, null, man)
                    .WithEnd(end));
            }
        }

        /// <summary>脚本没有 Result 数据时的兜底判定（沿用段上的范围/角度，保证技能有伤害）。</summary>
        private static void AddFallbackResultEvent(XSkillSegment seg)
        {
            if (seg == null) return;
            var result = new XResultData
            {
                At = seg.WindUp,
                Range = seg.Range,
                Scope = seg.Scope > 0f ? seg.Scope : 120f,
                Sector_Type = seg.SectorType,
                Offset_Z = seg.OffsetZ,
                Attack_All = true,
                DamageRate = seg.DamageRate,
                Hit = new XHitData(),
            };
            seg.Events.Add(new XSkillTimelineEvent(XSkillEventType.Result, result.At, null, result));
        }

        /// <summary>按 Index 取原版 Hit；缺失时沿用最后一条，保证多段判定都有受击参数。</summary>
        private static XHitData FindHit(SkillDataLoader.XSkillData raw, int index)
        {
            if (raw == null || raw.hits == null || raw.hits.Count == 0) return new XHitData();
            return index >= 0 && index < raw.hits.Count ? raw.hits[index] : raw.hits[raw.hits.Count - 1];
        }

        /// <summary>主动/增益：单段编译。</summary>
        private static XSkillData BuildSingle(SkillCompileInput input, SkillDataLoader.XSkillData raw)
        {
            var data = new XSkillData
            {
                Name = input.SkillId,
                Type = ToType(raw),
                Cooldown = input.CoolDown,
                ComboWindow = 0.5f,
                CameraTurnBack = raw != null ? raw.cameraTurnBack : 1f,
            };

            float total = raw != null && raw.time > 0f ? raw.time : 0.6f;
            float hit = raw != null && raw.resultAt > 0f ? raw.resultAt : 0.2f;
            hit = Mathf.Clamp(hit, 0.05f, Mathf.Max(0.06f, total - 0.05f));

            var seg = new XSkillSegment
            {
                Command = "ToSkill",
                OverrideKey = null,
                WindUp = hit,
                Active = 0.08f,
                Recovery = Mathf.Max(0.05f, total - hit - 0.08f),
                DamageRate = XSkillRateCurve.ForSkill(input.Category, 0, input.Rate),
                Range = raw != null && raw.resultRange > 0f ? raw.resultRange : 2.5f,
            };

            // 原版 Result：多段判定（如惩罚攻击 0.33s/1.43s 两段）全部保留
            if (raw != null && raw.results != null && raw.results.Count > 0)
            {
                XResultData first = raw.results[0];
                if (first.At > 0f)
                {
                    seg.WindUp = Mathf.Clamp(first.At, 0.05f, Mathf.Max(0.06f, total - 0.05f));
                    seg.Recovery = Mathf.Max(0.05f, total - seg.WindUp - seg.Active);
                }
                if (first.Range > 0f) seg.Range = first.Range;
                seg.Scope = first.Scope;
                seg.SectorType = first.Sector_Type;
                seg.OffsetZ = first.Offset_Z;
                for (int i = 0; i < raw.results.Count; i++)
                    AddResultEvent(seg, raw, raw.results[i], i);
            }
            else
            {
                AddFallbackResultEvent(seg);
            }
            AddCameraEvents(seg, raw);
            AddPostEffectEvents(seg, raw);
            AddMobEvents(seg, raw);
            AddManipulationEvents(seg, raw);
            data.Segments.Add(seg);

            data.Logical = BuildLogical(raw);
            if (raw != null)
            {
                if (raw.qtes != null) data.Logical.QTEData = raw.qtes;
                BuildCharge(data, raw);
                AssignCombined(data, raw);
                // 技能链（原版 Chain）：At 时刻由运行时 OnChain 抛给宿主做表现层链式施放
                if (raw.chain != null) data.Chain = raw.chain;
                // 技能脚本钩子（原版 Script/XScriptData）
                if (raw.script != null) data.Script = raw.script;
                // 多方向攻击（原版 MultipleAttackSupported）：弓手/法师普攻链
                data.MultipleAttackSupported = raw.multipleAttackSupported;
                data.CameraMotion = BuildCameraMotion(raw);
            }
            return data;
        }

        /// <summary>编译原版 CameraMotion（技能运镜）：Motion3D 路径 + 偏移空间 + 是否注视目标。</summary>
        private static XCameraMotionData BuildCameraMotion(SkillDataLoader.XSkillData raw)
        {
            if (raw == null || string.IsNullOrEmpty(raw.cameraMotion)) return null;
            return new XCameraMotionData
            {
                Motion3D = raw.cameraMotion,
                Coordinate = ParseCameraMotionSpace(raw.cameraMotionCoordinate),
                LookAt_Target = raw.cameraMotionLookAt,
            };
        }

        /// <summary>原版 Coordinate 文本 → 运镜偏移空间（缺省 World）。</summary>
        private static NewFramework.CameraSystem.XCameraMotionSpace ParseCameraMotionSpace(string coordinate)
        {
            if (coordinate == "Self") return NewFramework.CameraSystem.XCameraMotionSpace.Self;
            if (coordinate == "Camera") return NewFramework.CameraSystem.XCameraMotionSpace.Camera;
            return NewFramework.CameraSystem.XCameraMotionSpace.World;
        }

        /// <summary>
        /// 编译原版 Charge（前冲/蓄力）：脚本只给曲线名，这里把曲线末值换算成位移距离、
        /// 曲线时长换算成 At/End，运行时由 OriginalChargeCurveSampler 采样还原。
        /// </summary>
        private static void BuildCharge(XSkillData data, SkillDataLoader.XSkillData raw)
        {
            if (data == null || raw == null || raw.charges == null || raw.charges.Count == 0) return;

            data.Charge = raw.charges;
            for (int i = 0; i < data.Charge.Count; i++)
            {
                XChargeData charge = data.Charge[i];
                if (charge == null) continue;

                float forward = OriginalChargeCurveSampler.EndValueOf(charge.Curve_Forward);
                float side = OriginalChargeCurveSampler.EndValueOf(charge.Curve_Side);
                float upPeak = OriginalChargeCurveSampler.PeakValueOf(charge.Curve_Up);
                float duration = Mathf.Max(
                    OriginalChargeCurveSampler.DurationOf(charge.Curve_Forward),
                    OriginalChargeCurveSampler.DurationOf(charge.Curve_Side));
                duration = Mathf.Max(duration, OriginalChargeCurveSampler.DurationOf(charge.Curve_Up));

                // 脚本未给数值时用原版曲线末值（Orientation：正=向前）
                if (charge.Offset <= 0f && forward != 0f) charge.Offset = Mathf.Abs(forward);
                if (charge.SideOffset <= 0f && side != 0f) charge.SideOffset = Mathf.Abs(side);
                // 上抛：曲线原值就是离地高度，Height 存峰值（运行时按峰值归一化还原）
                if (upPeak > 0f)
                {
                    charge.Height = upPeak;
                    charge.Using_Up = true;
                }

                // 只有脚本没给 At/End 时才用曲线时长（冲刺类脚本 End=60 是"按住持续"，不能覆盖）
                if (duration > 0f && charge.End <= 0f)
                {
                    charge.At = 0f;
                    charge.End = duration;
                }
            }
        }

        /// <summary>
        /// 组合技阶段：原版 XBaseData.Index 决定阶段顺序（缺省 0，XML 文档顺序已与之一致），
        /// 这里按 Index 稳定排序，保证 XCombinedRuntime 的 Phase 索引与脚本声明一致。
        /// </summary>
        private static void AssignCombined(XSkillData data, SkillDataLoader.XSkillData raw)
        {
            if (data == null || raw == null || raw.combined == null || raw.combined.Count == 0) return;
            data.Combined = raw.combined;
            data.Combined.Sort((a, b) => a.Index.CompareTo(b.Index));
        }

        private static XSkillType ToType(SkillDataLoader.XSkillData raw)
        {
            if (raw == null) return XSkillType.Arts;
            switch (raw.typeToken)
            {
                case 0: return XSkillType.JACombo;
                case 2: return XSkillType.Ultra;
                case 3: return XSkillType.Combined;
                default: return XSkillType.Arts;
            }
        }

        private static XSkillLogicalData BuildLogical(SkillDataLoader.XSkillData raw)
        {
            var logical = new XSkillLogicalData();
            if (raw == null) return logical;

            switch (raw.strickenMask)
            {
                case "Invincible": logical.StrickenMask = XStrickenResponse.Invincible; break;
                case "Half_Endure": logical.StrickenMask = XStrickenResponse.Half_Endure; break;
                case "Full_Endure": logical.StrickenMask = XStrickenResponse.Full_Endure; break;
                default: logical.StrickenMask = XStrickenResponse.Cease; break;
            }
            logical.CanReplacedby = raw.canReplacedby;
            logical.Not_Move_At = raw.notMoveAt;
            logical.Not_Move_End = raw.notMoveEnd;
            logical.Rotate_At = raw.rotateAt;
            logical.Rotate_End = raw.rotateEnd;
            logical.Rotate_Speed = raw.rotateSpeed;
            logical.CanCastAt_QTE = raw.canCastAtQTE;
            logical.CanCancelAt = raw.canCancelAt;
            logical.Not_Selected_At = raw.notSelectedAt;
            logical.Not_Selected_End = raw.notSelectedEnd;
            logical.QTE_Key = raw.qteKey;
            logical.Exstring = raw.exstring;
            logical.Exstring_At = raw.exstringAt;
            logical.Rotate_Server_Sync = raw.rotateServerSync;
            logical.SuppressPlayer = raw.suppressPlayer;
            logical.AttackOnHitDown = raw.attackOnHitDown;
            logical.Association = raw.association;
            logical.Association_Skill = raw.associationSkill;
            logical.PreservedStrength = Mathf.RoundToInt(raw.preservedStrength);
            logical.PreservedEndAt = raw.preservedEndAt;
            // 移动攻击（原版 MoveType，实测弓手/法师/学者 *_run 普攻链）
            logical.MoveType = raw.moveType;
            return logical;
        }
    }
}
