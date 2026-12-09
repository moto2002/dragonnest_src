using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Combat;
using NewFramework.Combat.Presentation;
using NewFramework.OriginalRes;

namespace NewFramework.Content
{
    /// <summary>时间轴轨道类型（P7-2）：与运行时 XSkillEventType 的消费分组对应。</summary>
    public enum SkillTimelineTrack
    {
        /// <summary>命中判定（原版 Result/XResultData）。</summary>
        Result,
        /// <summary>特效触发（原版 Fx，含 At/End 时序）。</summary>
        Fx,
        /// <summary>技能音效。</summary>
        Audio,
        /// <summary>地面预警（BOSS/精英前摇）。</summary>
        Warning,
        /// <summary>连招接续窗口 / 技能链（Chain）。</summary>
        Ja,
        /// <summary>运镜与后效（CameraEffect / CameraPostEffect）。</summary>
        Camera,
        /// <summary>其余低频事件：Mob / Manipulation / Charge / Combined。</summary>
        Other,
    }

    /// <summary>时间轴事件条目（P7-2 编辑文档）：绝对时刻，可编辑/启停；引用键指向 FX/音效/下接技能。</summary>
    [Serializable]
    public sealed class SkillTimelineEventDoc
    {
        public SkillTimelineTrack Track;
        /// <summary>开始时刻（秒，相对技能时间轴）。</summary>
        public float At;
        /// <summary>结束时刻（秒）；0 = 瞬时事件。</summary>
        public float End;
        /// <summary>引用键（FX 路径 / 音效名 / 下接技能名）；判定类事件为空。</summary>
        public string Key;
        /// <summary>轨道内展示文本（时间轴块与 inspector 用）。</summary>
        public string Label;
        /// <summary>false = 编辑器停用（保存保留、预览不播）。</summary>
        public bool Enabled = true;
        /// <summary>构建顺序号，供窗口定位与稳定排序。</summary>
        public int Id;
    }

    /// <summary>段条目（P7-2 编辑文档）：单脚本一段，按首个判定点划分起手/生效/收招。</summary>
    [Serializable]
    public sealed class SkillTimelineSegmentDoc
    {
        public string Command;
        public float Start;
        public float End;
        /// <summary>起手结束时刻（首个判定点）。</summary>
        public float WindUp;
        /// <summary>生效窗口时长（对齐 SkillCompiler 的 0.08s Active）。</summary>
        public float Active;
    }

    /// <summary>
    /// 技能时间轴编辑文档（P7-2）：段 + 绝对事件轨道的可序列化快照。
    /// 编辑对象是 skillpackage 单脚本（ScriptKey）导出的时间轴，不是运行时 XSkillData；
    /// 保存为编辑器侧覆盖资产（Strangler），不回写 OriginalRes 源数据，运行时链路不动。
    /// </summary>
    [Serializable]
    public sealed class SkillTimelineDocument
    {
        public string ScriptKey;
        public string Name;
        public string Clip;
        public float TotalTime;
        public float CoolDown;
        public int TypeToken;
        /// <summary>原版 Logical/Exstring 扩展脚本标签（trap/callguys/aicommand 等，仅提示）。</summary>
        public string Exstring;
        public List<SkillTimelineSegmentDoc> Segments = new List<SkillTimelineSegmentDoc>();
        public List<SkillTimelineEventDoc> Events = new List<SkillTimelineEventDoc>();
    }

    /// <summary>
    /// 编辑器侧覆盖资产容器（P7-2 Strangler）：存于 Resources/Content/SkillTimelineOverrides/&lt;ScriptKey&gt;.asset。
    /// 运行时接线（加载时覆盖合并）留待后续阶段，本阶段不修改运行时行为。
    /// </summary>
    public sealed class SkillTimelineDocumentAsset : ScriptableObject
    {
        public SkillTimelineDocument Document;
    }

    /// <summary>
    /// Raw → 编辑文档构建器（P7-2）：把 SkillDataLoader 解析出的扁平原版数据翻译成
    /// 段 + 绝对事件轨道。纯转换、无 IO，供编辑器导入与单测复用。
    /// </summary>
    public static class SkillTimelineDocumentBuilder
    {
        /// <summary>由原版 Raw 构建编辑文档（raw 为 null 时返回仅含 ScriptKey 的空文档）。</summary>
        public static SkillTimelineDocument FromRaw(SkillDataLoader.XSkillData raw, string scriptKey)
        {
            var doc = new SkillTimelineDocument { ScriptKey = scriptKey ?? string.Empty };
            if (raw == null) return doc;

            doc.ScriptKey = scriptKey;
            doc.Name = raw.name;
            doc.Clip = raw.clip;
            doc.TotalTime = raw.time;
            doc.CoolDown = raw.coolDown;
            doc.TypeToken = raw.typeToken;
            doc.Exstring = raw.exstring;

            float total = raw.time > 0f ? raw.time : 0.6f;

            // 段：单脚本一段；起手取首个判定点（多段判定取第一条），与 SkillCompiler 的 WindUp 划分一致
            float firstAt = raw.results != null && raw.results.Count > 0 && raw.results[0] != null
                ? raw.results[0].At
                : raw.resultAt;
            if (firstAt <= 0f) firstAt = 0.2f;
            firstAt = Mathf.Clamp(firstAt, 0f, Mathf.Max(0f, total));
            doc.Segments.Add(new SkillTimelineSegmentDoc
            {
                Command = scriptKey,
                Start = 0f,
                End = total,
                WindUp = firstAt,
                Active = Mathf.Min(0.08f, Mathf.Max(0f, total - firstAt)),
            });

            int id = 0;

            // Result：命中判定；Loop 多段判定换算窗口结束时刻
            if (raw.results != null)
            {
                for (int i = 0; i < raw.results.Count; i++)
                {
                    XResultData r = raw.results[i];
                    if (r == null) continue;
                    float end = r.Loop && r.Cycle > 0f && r.Loop_Count > 1
                        ? r.At + r.Cycle * (r.Loop_Count - 1)
                        : 0f;
                    doc.Events.Add(new SkillTimelineEventDoc
                    {
                        Track = SkillTimelineTrack.Result,
                        At = r.At,
                        End = end > r.At ? end : 0f,
                        Label = "Result#" + i + (r.LongAttackEffect ? " 投射物" : string.Empty)
                            + " R=" + r.Range.ToString("0.#"),
                        Id = id++,
                    });
                }
            }

            // Fx：fxs / fxAts / fxEnds 平行数组；End 缺省（0）或早于 At 时按瞬时
            if (raw.fxs != null)
            {
                for (int i = 0; i < raw.fxs.Count; i++)
                {
                    string fx = raw.fxs[i];
                    if (string.IsNullOrEmpty(fx)) continue;
                    float at = raw.fxAts != null && i < raw.fxAts.Count ? raw.fxAts[i] : 0f;
                    float end = raw.fxEnds != null && i < raw.fxEnds.Count ? raw.fxEnds[i] : 0f;
                    doc.Events.Add(new SkillTimelineEventDoc
                    {
                        Track = SkillTimelineTrack.Fx,
                        At = at,
                        End = end > at ? end : 0f,
                        Key = fx,
                        Label = LastSegment(fx),
                        Id = id++,
                    });
                }
            }

            // Audio：技能音效（原版只给 Clip 名，起奏时刻脚本无数据，按 0 处理）
            if (!string.IsNullOrEmpty(raw.audioClip))
            {
                doc.Events.Add(new SkillTimelineEventDoc
                {
                    Track = SkillTimelineTrack.Audio,
                    At = 0f,
                    Key = raw.audioClip,
                    Label = LastSegment(raw.audioClip),
                    Id = id++,
                });
            }

            // Warning：地面预警窗口（结束 = 结算时刻）
            if (!string.IsNullOrEmpty(raw.warningFx))
            {
                doc.Events.Add(new SkillTimelineEventDoc
                {
                    Track = SkillTimelineTrack.Warning,
                    At = raw.warningAt,
                    End = raw.warningDuration > 0f ? raw.warningAt + raw.warningDuration : 0f,
                    Key = raw.warningFx,
                    Label = "预警 " + LastSegment(raw.warningFx),
                    Id = id++,
                });
            }

            // Ja：连招接续窗口 + 技能链（都是「到点接续另一个技能」语义）
            if (!string.IsNullOrEmpty(raw.jaNext))
            {
                doc.Events.Add(new SkillTimelineEventDoc
                {
                    Track = SkillTimelineTrack.Ja,
                    At = raw.jaAt,
                    End = raw.jaEnd > raw.jaAt ? raw.jaEnd : 0f,
                    Key = raw.jaNext,
                    Label = "JA→" + raw.jaNext,
                    Id = id++,
                });
            }
            if (raw.chain != null && !string.IsNullOrEmpty(raw.chain.Name))
            {
                doc.Events.Add(new SkillTimelineEventDoc
                {
                    Track = SkillTimelineTrack.Ja,
                    At = raw.chain.At,
                    Key = raw.chain.Name,
                    Label = "Chain→" + raw.chain.Name,
                    Id = id++,
                });
            }

            // Camera：运镜（At~At+Time 生效）与后效（RadialBlur/黑幕，按 End/Solid_End 窗口）
            if (raw.cameraEffects != null)
            {
                for (int i = 0; i < raw.cameraEffects.Count; i++)
                {
                    XCameraEffectData cam = raw.cameraEffects[i];
                    if (cam == null) continue;
                    doc.Events.Add(new SkillTimelineEventDoc
                    {
                        Track = SkillTimelineTrack.Camera,
                        At = cam.At,
                        End = cam.At + Mathf.Max(0.05f, cam.Time),
                        Label = "运镜 " + cam.Time.ToString("0.##") + "s",
                        Id = id++,
                    });
                }
            }
            if (raw.postEffects != null)
            {
                for (int i = 0; i < raw.postEffects.Count; i++)
                {
                    XCameraPostEffectData post = raw.postEffects[i];
                    if (post == null) continue;
                    if (string.IsNullOrEmpty(post.Effect) && post.Solid_End <= 0f) continue;
                    doc.Events.Add(new SkillTimelineEventDoc
                    {
                        Track = SkillTimelineTrack.Camera,
                        At = post.At,
                        End = Mathf.Max(post.End, post.Solid_End),
                        Key = post.Effect,
                        Label = "后效 " + post.Effect,
                        Id = id++,
                    });
                }
            }

            // Other：召唤 / 位移操控 / 蓄力冲锋 / 组合技阶段
            if (raw.mobs != null)
            {
                for (int i = 0; i < raw.mobs.Count; i++)
                {
                    XMobUnitData mob = raw.mobs[i];
                    if (mob == null) continue;
                    doc.Events.Add(new SkillTimelineEventDoc
                    {
                        Track = SkillTimelineTrack.Other,
                        At = mob.At,
                        Label = "召唤 " + mob.TemplateID,
                        Id = id++,
                    });
                }
            }
            if (raw.manipulations != null)
            {
                for (int i = 0; i < raw.manipulations.Count; i++)
                {
                    XManipulationData man = raw.manipulations[i];
                    if (man == null) continue;
                    doc.Events.Add(new SkillTimelineEventDoc
                    {
                        Track = SkillTimelineTrack.Other,
                        At = man.At,
                        End = man.End > man.At ? man.End : 0f,
                        Label = "位移操控",
                        Id = id++,
                    });
                }
            }
            if (raw.charges != null)
            {
                for (int i = 0; i < raw.charges.Count; i++)
                {
                    XChargeData charge = raw.charges[i];
                    if (charge == null) continue;
                    doc.Events.Add(new SkillTimelineEventDoc
                    {
                        Track = SkillTimelineTrack.Other,
                        At = charge.At,
                        End = charge.End > charge.At ? charge.End : 0f,
                        Label = "蓄力 " + charge.Offset.ToString("0.#") + "m",
                        Id = id++,
                    });
                }
            }
            if (raw.combined != null)
            {
                for (int i = 0; i < raw.combined.Count; i++)
                {
                    XCombinedData phase = raw.combined[i];
                    if (phase == null) continue;
                    doc.Events.Add(new SkillTimelineEventDoc
                    {
                        Track = SkillTimelineTrack.Other,
                        At = phase.At,
                        End = phase.End > phase.At ? phase.End : 0f,
                        Label = "组合 " + (string.IsNullOrEmpty(phase.Name) ? phase.Index.ToString() : phase.Name),
                        Id = id++,
                    });
                }
            }

            return doc;
        }

        /// <summary>路径末段（对齐 GameUIFlow.FxKeyOf 的查找语义）。</summary>
        public static string LastSegment(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            int k = path.LastIndexOf('/');
            return k >= 0 ? path.Substring(k + 1) : path;
        }
    }

    /// <summary>
    /// P7-2 运行时接线（Strangler）：把时间轴文档的可编辑字段（At/End/Key/Enabled）按轨道
    /// 顺序合并回 SkillDataLoader.XSkillData。文档事件与 Raw 条目按 FromRaw 的构建顺序
    /// 一一对应（槽位镜像），未编辑的文档应用后与 Raw 等值（恒等性）；覆盖资产不存在时
    /// 零行为变化。
    /// 不回写：头字段（Name/Clip/Time/CoolDown 等窗口不可编辑）；Result 的 End 由
    /// Loop/Cycle 语义决定，文档不回写避免歧义。
    /// </summary>
    public static class SkillTimelineOverrideApplier
    {
        public static void ApplyToRaw(SkillTimelineDocument doc, SkillDataLoader.XSkillData raw)
        {
            if (doc == null || raw == null || doc.Events == null || doc.Events.Count == 0) return;

            ApplyResults(doc, raw);
            ApplyFx(doc, raw);
            ApplyAudioWarningJa(doc, raw);
            ApplyCamera(doc, raw);
            ApplyOther(doc, raw);
        }

        // ---- Result：命中判定；hits 与 results 按 Index 对应，停用须同步删除保持对齐 ----
        private static void ApplyResults(SkillTimelineDocument doc, SkillDataLoader.XSkillData raw)
        {
            List<SkillTimelineEventDoc> events = Track(doc, SkillTimelineTrack.Result);
            if (events.Count == 0 || raw.results == null) return;

            List<int> slots = ValidSlots(raw.results.Count);
            List<int> removed = new List<int>();
            int n = Mathf.Min(events.Count, slots.Count);
            for (int j = 0; j < n; j++)
            {
                SkillTimelineEventDoc e = events[j];
                if (!e.Enabled) { removed.Add(slots[j]); continue; }
                raw.results[slots[j]].At = e.At;
            }
            if (removed.Count == 0)
            {
                // 首条派生：resultAt 始终跟随 results[0]（ParseFile 派生规则，恒等安全）
                if (raw.results.Count > 0) raw.resultAt = raw.results[0].At;
                return;
            }

            RemoveIndices(raw.results, removed);
            if (raw.hits != null)
                for (int i = removed.Count - 1; i >= 0; i--)
                    if (removed[i] < raw.hits.Count) raw.hits.RemoveAt(removed[i]);

            // 首条派生的扁平字段随新首条刷新（对齐 ParseFile 的派生规则）
            if (raw.results.Count > 0)
            {
                XResultData first = raw.results[0];
                raw.resultAt = first.At;
                raw.resultRange = first.Range;
                raw.resultScope = first.Scope;
                raw.resultLoop = first.Loop;
                raw.resultCycle = first.Cycle;
                raw.resultLoopCount = first.Loop_Count;
            }
            else
            {
                raw.resultAt = 0f;
                raw.resultRange = 0f;
                raw.resultScope = 0f;
                raw.resultLoop = false;
                raw.resultCycle = 0f;
                raw.resultLoopCount = 0;
            }
            if (raw.hits != null && raw.hits.Count > 0)
            {
                raw.hitState = raw.hits[0].State.ToString();
                raw.hitStateAnim = raw.hits[0].State_Animation.ToString();
                raw.hitFx = SkillTimelineDocumentBuilder.LastSegment(raw.hits[0].Fx);
            }
            else
            {
                raw.hitState = null;
                raw.hitStateAnim = null;
                raw.hitFx = null;
            }

            // 首条派生：resultAt 始终跟随 results[0]（ParseFile 派生规则，恒等安全）
            raw.resultAt = raw.results.Count > 0 ? raw.results[0].At : 0f;
        }

        // ---- Fx：fxs/fxAts/fxEnds 等 11 条平行数组，停用须整组同步删除 ----
        private static void ApplyFx(SkillTimelineDocument doc, SkillDataLoader.XSkillData raw)
        {
            List<SkillTimelineEventDoc> events = Track(doc, SkillTimelineTrack.Fx);
            if (events.Count == 0 || raw.fxs == null) return;

            List<int> slots = new List<int>();
            for (int i = 0; i < raw.fxs.Count; i++)
                if (!string.IsNullOrEmpty(raw.fxs[i])) slots.Add(i);

            List<int> removed = new List<int>();
            int n = Mathf.Min(events.Count, slots.Count);
            for (int j = 0; j < n; j++)
            {
                int idx = slots[j];
                SkillTimelineEventDoc e = events[j];
                if (!e.Enabled) { removed.Add(idx); continue; }
                if (raw.fxAts != null && idx < raw.fxAts.Count) raw.fxAts[idx] = e.At;
                if (raw.fxEnds != null && idx < raw.fxEnds.Count) raw.fxEnds[idx] = e.End;
                if (!string.IsNullOrEmpty(e.Key)) raw.fxs[idx] = e.Key;
            }
            if (removed.Count == 0) return;

            for (int i = removed.Count - 1; i >= 0; i--)
            {
                int idx = removed[i];
                raw.fxs.RemoveAt(idx);
                RemoveAt(raw.fxAts, idx);
                RemoveAt(raw.fxEnds, idx);
                RemoveAt(raw.fxBones, idx);
                RemoveAt(raw.fxFollows, idx);
                RemoveAt(raw.fxOffsets, idx);
                RemoveAt(raw.fxScales, idx);
                RemoveAt(raw.fxTargetBased, idx);
                RemoveAt(raw.fxStickToGround, idx);
                RemoveAt(raw.fxDestroyDelays, idx);
                RemoveAt(raw.fxCombined, idx);
            }
        }

        // ---- Audio / Warning / Ja（含 Chain）：单槽位轨道 ----
        private static void ApplyAudioWarningJa(SkillTimelineDocument doc, SkillDataLoader.XSkillData raw)
        {
            List<SkillTimelineEventDoc> audio = Track(doc, SkillTimelineTrack.Audio);
            if (audio.Count > 0)
            {
                SkillTimelineEventDoc e = audio[0];
                if (!e.Enabled) raw.audioClip = null;
                else if (!string.IsNullOrEmpty(e.Key)) raw.audioClip = e.Key;
            }

            List<SkillTimelineEventDoc> warning = Track(doc, SkillTimelineTrack.Warning);
            if (warning.Count > 0)
            {
                SkillTimelineEventDoc e = warning[0];
                if (!e.Enabled)
                {
                    raw.warningFx = null;
                    raw.warningDuration = 0f;
                }
                else
                {
                    if (!string.IsNullOrEmpty(e.Key)) raw.warningFx = e.Key;
                    raw.warningAt = e.At;
                    raw.warningDuration = e.End > e.At ? e.End - e.At : 0f;
                }
            }

            // 槽位顺序与 FromRaw 一致：jaNext（存在时）→ chain（存在时）；多余事件忽略。
            // 注意 jaEnd<=jaAt 时文档 End 为 0，回写为 0（语义等价：窗口关闭）。
            List<SkillTimelineEventDoc> ja = Track(doc, SkillTimelineTrack.Ja);
            int k = 0;
            if (!string.IsNullOrEmpty(raw.jaNext) && k < ja.Count)
            {
                SkillTimelineEventDoc e = ja[k++];
                if (!e.Enabled)
                {
                    raw.jaNext = null;
                    raw.jaAt = 0f;
                    raw.jaEnd = 0f;
                }
                else
                {
                    if (!string.IsNullOrEmpty(e.Key)) raw.jaNext = e.Key;
                    raw.jaAt = e.At;
                    raw.jaEnd = e.End;
                }
            }
            if (raw.chain != null && k < ja.Count)
            {
                SkillTimelineEventDoc e = ja[k++];
                if (!e.Enabled) raw.chain = null;
                else
                {
                    raw.chain.At = e.At;
                    if (!string.IsNullOrEmpty(e.Key)) raw.chain.Name = e.Key;
                }
            }
        }

        // ---- Camera：运镜（End 换算 Time）→ 后效（End=文档值，覆盖黑幕 max 语义） ----
        private static void ApplyCamera(SkillTimelineDocument doc, SkillDataLoader.XSkillData raw)
        {
            List<SkillTimelineEventDoc> events = Track(doc, SkillTimelineTrack.Camera);
            if (events.Count == 0) return;

            int k = 0;

            if (raw.cameraEffects != null)
            {
                List<int> slots = new List<int>();
                for (int i = 0; i < raw.cameraEffects.Count; i++)
                    if (raw.cameraEffects[i] != null) slots.Add(i);

                List<int> removed = new List<int>();
                int n = Mathf.Min(events.Count - k, slots.Count);
                for (int j = 0; j < n; j++)
                {
                    SkillTimelineEventDoc e = events[k + j];
                    if (!e.Enabled) { removed.Add(slots[j]); continue; }
                    XCameraEffectData cam = raw.cameraEffects[slots[j]];
                    cam.At = e.At;
                    // FromRaw 的 End = At + max(0.05, Time)，回写取窗口差（下限 0.05 同源）
                    if (e.End > e.At) cam.Time = Mathf.Max(0.05f, e.End - e.At);
                }
                RemoveIndices(raw.cameraEffects, removed);
                k += slots.Count;
            }

            if (raw.postEffects != null && k < events.Count)
            {
                List<int> slots = new List<int>();
                for (int i = 0; i < raw.postEffects.Count; i++)
                {
                    XCameraPostEffectData p = raw.postEffects[i];
                    if (p == null) continue;
                    if (string.IsNullOrEmpty(p.Effect) && p.Solid_End <= 0f) continue;
                    slots.Add(i);
                }

                List<int> removed = new List<int>();
                int n = Mathf.Min(events.Count - k, slots.Count);
                for (int j = 0; j < n; j++)
                {
                    SkillTimelineEventDoc e = events[k + j];
                    if (!e.Enabled) { removed.Add(slots[j]); continue; }
                    XCameraPostEffectData post = raw.postEffects[slots[j]];
                    post.At = e.At;
                    // 文档 End = max(End, Solid_End)（黑幕窗口），回写取文档值使 max 语义不变
                    if (e.End > e.At) post.End = e.End;
                    if (!string.IsNullOrEmpty(e.Key)) post.Effect = e.Key;
                }
                RemoveIndices(raw.postEffects, removed);
            }
        }

        // ---- Other：召唤 → 位移操控 → 蓄力 → 组合技阶段（槽位顺序与 FromRaw 一致） ----
        private static void ApplyOther(SkillTimelineDocument doc, SkillDataLoader.XSkillData raw)
        {
            List<SkillTimelineEventDoc> events = Track(doc, SkillTimelineTrack.Other);
            if (events.Count == 0) return;

            int k = 0;

            if (raw.mobs != null)
            {
                List<int> slots = ValidSlots(raw.mobs.Count);
                List<int> removed = new List<int>();
                int n = Mathf.Min(events.Count - k, slots.Count);
                for (int j = 0; j < n; j++)
                {
                    SkillTimelineEventDoc e = events[k + j];
                    if (!e.Enabled) { removed.Add(slots[j]); continue; }
                    raw.mobs[slots[j]].At = e.At;
                }
                RemoveIndices(raw.mobs, removed);
                k += slots.Count;
            }

            if (raw.manipulations != null)
            {
                List<int> slots = ValidSlots(raw.manipulations.Count);
                List<int> removed = new List<int>();
                int n = Mathf.Min(events.Count - k, slots.Count);
                for (int j = 0; j < n; j++)
                {
                    SkillTimelineEventDoc e = events[k + j];
                    if (!e.Enabled) { removed.Add(slots[j]); continue; }
                    raw.manipulations[slots[j]].At = e.At;
                    raw.manipulations[slots[j]].End = e.End;
                }
                RemoveIndices(raw.manipulations, removed);
                k += slots.Count;
            }

            if (raw.charges != null)
            {
                List<int> slots = ValidSlots(raw.charges.Count);
                List<int> removed = new List<int>();
                int n = Mathf.Min(events.Count - k, slots.Count);
                for (int j = 0; j < n; j++)
                {
                    SkillTimelineEventDoc e = events[k + j];
                    if (!e.Enabled) { removed.Add(slots[j]); continue; }
                    raw.charges[slots[j]].At = e.At;
                    raw.charges[slots[j]].End = e.End;
                }
                RemoveIndices(raw.charges, removed);
                k += slots.Count;
            }

            if (raw.combined != null)
            {
                List<int> slots = ValidSlots(raw.combined.Count);
                List<int> removed = new List<int>();
                int n = Mathf.Min(events.Count - k, slots.Count);
                for (int j = 0; j < n; j++)
                {
                    SkillTimelineEventDoc e = events[k + j];
                    if (!e.Enabled) { removed.Add(slots[j]); continue; }
                    XCombinedData phase = raw.combined[slots[j]];
                    phase.At = e.At;
                    phase.End = e.End;
                    if (!string.IsNullOrEmpty(e.Key)) phase.Name = e.Key;
                }
                RemoveIndices(raw.combined, removed);
            }
        }

        private static List<SkillTimelineEventDoc> Track(SkillTimelineDocument doc, SkillTimelineTrack track)
        {
            List<SkillTimelineEventDoc> list = new List<SkillTimelineEventDoc>();
            for (int i = 0; i < doc.Events.Count; i++)
            {
                SkillTimelineEventDoc e = doc.Events[i];
                if (e != null && e.Track == track) list.Add(e);
            }
            return list;
        }

        private static List<int> ValidSlots(int count)
        {
            List<int> slots = new List<int>();
            for (int i = 0; i < count; i++) slots.Add(i);
            return slots;
        }

        private static void RemoveIndices<T>(List<T> list, List<int> removed)
        {
            if (list == null || removed == null || removed.Count == 0) return;
            for (int i = removed.Count - 1; i >= 0; i--) list.RemoveAt(removed[i]);
        }

        private static void RemoveAt<T>(List<T> list, int idx)
        {
            if (list != null && idx >= 0 && idx < list.Count) list.RemoveAt(idx);
        }
    }

    /// <summary>
    /// P7-2 运行时接线（Strangler）：SkillTimelineOverrides 覆盖资产查找（key=ScriptKey 小写，
    /// 资产保存约定 &lt;ScriptKey&gt;.asset）。
    /// </summary>
    public static class SkillTimelineOverrideStore
    {
        private static Dictionary<string, SkillTimelineDocument> _docs;

        /// <summary>测试注入点：直接指定覆盖文档集合（传 null 等价清空）。生产路径走 Resources.LoadAll。</summary>
        public static void SetOverridesForTest(params SkillTimelineDocument[] docs)
        {
            _docs = new Dictionary<string, SkillTimelineDocument>();
            if (docs == null) return;
            for (int i = 0; i < docs.Length; i++)
            {
                SkillTimelineDocument d = docs[i];
                if (d != null && !string.IsNullOrEmpty(d.ScriptKey))
                    _docs[d.ScriptKey.ToLowerInvariant()] = d;
            }
        }

        /// <summary>清空注入的覆盖表（下次访问重新走 Resources.LoadAll）。</summary>
        public static void ClearOverridesForTest()
        {
            _docs = null;
        }

        /// <summary>P8-2：失效覆盖表缓存，下次访问重新走 Resources.LoadAll。
        /// 供编辑器在覆盖资产变更后主动调用；显式调用才生效，不改查找语义。</summary>
        public static void Reload()
        {
            _docs = null;
        }

        public static bool TryGet(string scriptKey, out SkillTimelineDocument doc)
        {
            doc = null;
            if (string.IsNullOrEmpty(scriptKey)) return false;
            EnsureLoaded();
            return _docs.TryGetValue(scriptKey.ToLowerInvariant(), out doc);
        }

        private static void EnsureLoaded()
        {
            if (_docs != null) return;
            _docs = new Dictionary<string, SkillTimelineDocument>();
            SkillTimelineDocumentAsset[] assets =
                Resources.LoadAll<SkillTimelineDocumentAsset>("Content/SkillTimelineOverrides");
            for (int i = 0; i < assets.Length; i++)
            {
                SkillTimelineDocumentAsset asset = assets[i];
                if (asset == null || asset.Document == null) continue;
                string key = !string.IsNullOrEmpty(asset.Document.ScriptKey)
                    ? asset.Document.ScriptKey
                    : asset.name;
                _docs[key.ToLowerInvariant()] = asset.Document;
            }
        }
    }
}
