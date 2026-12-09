using System.Collections.Generic;
using System.Text;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.Content
{
    /// <summary>
    /// P7-2：技能时间轴文档与校验自测（纯 C#，合成 Raw，不读文件）。
    /// 调用：NewFramework.Content.SkillTimelineDocumentTest.RunAll()
    /// </summary>
    public static class SkillTimelineDocumentTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            TestBuildFromRawEvents();
            TestBuildSegments();
            TestBuildJaChainCameraOther();
            TestNullRaw();
            TestApplyToRawIdentity();
            TestApplyToRawEdits();
            TestApplyToRawDisable();
            TestStoreLookup();
            TestValidatorValid();
            TestValidatorNegativeAt();
            TestValidatorEndBeforeAt();
            TestValidatorOverflow();
            TestValidatorMissingKey();
            TestValidatorReferenceMissing();
            TestValidatorOverlapWarn();
            TestValidatorNullDoc();

            string result = "[P7-2] 技能时间轴测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        private static SkillDataLoader.XSkillData Raw()
        {
            return new SkillDataLoader.XSkillData { name = "test_skill", clip = "test_clip", time = 1.2f, coolDown = 0.5f };
        }

        private static void TestBuildFromRawEvents()
        {
            var raw = Raw();
            raw.fxs = new List<string> { "Fx/a/alpha", "Fx/beta" };
            raw.fxAts = new List<float> { 0.2f, 0.5f };
            raw.fxEnds = new List<float> { 0.8f, 0f };
            raw.audioClip = "Audio/skill/whoosh";
            raw.warningAt = 0.4f;
            raw.warningDuration = 0.6f;
            raw.warningFx = "Fx/warning/marker";

            var doc = SkillTimelineDocumentBuilder.FromRaw(raw, "test_skill");
            Check(doc.ScriptKey == "test_skill" && doc.Clip == "test_clip", "文档头字段应来自 Raw");
            Check(doc.TotalTime == 1.2f && doc.CoolDown == 0.5f, "时长/冷却应来自 Raw");

            int fx = 0, audio = 0, warning = 0;
            SkillTimelineEventDoc fxFirst = null, audioEvt = null, warnEvt = null;
            for (int i = 0; i < doc.Events.Count; i++)
            {
                SkillTimelineEventDoc e = doc.Events[i];
                if (e.Track == SkillTimelineTrack.Fx)
                {
                    if (fx == 0) fxFirst = e;
                    fx++;
                }
                else if (e.Track == SkillTimelineTrack.Audio) { audio++; audioEvt = e; }
                else if (e.Track == SkillTimelineTrack.Warning) { warning++; warnEvt = e; }
            }
            Check(fx == 2, "Fx 平行数组应映射 2 条事件");
            Check(fxFirst != null && fxFirst.At == 0.2f && fxFirst.End == 0.8f, "首条 Fx 应带 At/End 窗口");
            Check(fxFirst != null && fxFirst.Key == "Fx/a/alpha" && fxFirst.Label == "alpha", "Fx 应保留引用键与末段标签");
            SkillTimelineEventDoc fxSecond = doc.Events.Find(e => e.Track == SkillTimelineTrack.Fx && e.At == 0.5f);
            Check(fxSecond != null && fxSecond.End == 0f, "End 缺省（0）应按瞬时事件处理");
            Check(audio == 1 && audioEvt != null && audioEvt.At == 0f && audioEvt.Key == "Audio/skill/whoosh", "音效应映射为 0 时刻瞬时事件");
            Check(warning == 1 && warnEvt != null && Mathf.Approximately(warnEvt.At, 0.4f) && Mathf.Approximately(warnEvt.End, 1f), "预警应映射 At~At+Duration 窗口");
        }

        private static void TestBuildSegments()
        {
            var raw = Raw();
            raw.results = new List<Combat.XResultData>
            {
                new Combat.XResultData { At = 0.3f, Range = 2.5f },
                new Combat.XResultData { At = 0.9f, Range = 3f },
            };

            var doc = SkillTimelineDocumentBuilder.FromRaw(raw, "test_skill");
            Check(doc.Segments.Count == 1, "单脚本应构建一个段");
            Check(doc.Segments[0].WindUp == 0.3f, "段起手应取首个判定点");
            Check(doc.Segments[0].End == 1.2f, "段结束应取技能时长");
            Check(doc.Segments[0].Active > 0f && doc.Segments[0].WindUp + doc.Segments[0].Active <= doc.Segments[0].End, "生效窗口应落在段内");

            int result = 0;
            float loopEnd = -1f;
            for (int i = 0; i < doc.Events.Count; i++)
            {
                SkillTimelineEventDoc e = doc.Events[i];
                if (e.Track == SkillTimelineTrack.Result) result++;
            }
            Check(result == 2, "两个判定点应映射 2 条 Result 事件");

            // Loop 多段判定：End = At + Cycle*(Count-1)
            raw.results[0].Loop = true;
            raw.results[0].Cycle = 0.2f;
            raw.results[0].Loop_Count = 3;
            doc = SkillTimelineDocumentBuilder.FromRaw(raw, "test_skill");
            for (int i = 0; i < doc.Events.Count; i++)
            {
                SkillTimelineEventDoc e = doc.Events[i];
                if (e.Track == SkillTimelineTrack.Result && e.At == 0.3f) loopEnd = e.End;
            }
            Check(Mathf.Approximately(loopEnd, 0.7f), "Loop 多段判定应换算窗口结束时刻");
        }

        private static void TestBuildJaChainCameraOther()
        {
            var raw = Raw();
            raw.jaNext = "next_skill";
            raw.jaAt = 0.4f;
            raw.jaEnd = 0.9f;
            raw.chain = new Combat.XCastChain { At = 0.6f, Name = "chain_skill", TemplateID = 7 };
            raw.cameraEffects = new List<Combat.Presentation.XCameraEffectData> { new Combat.Presentation.XCameraEffectData { At = 0.1f, Time = 0.3f } };
            raw.postEffects = new List<Combat.Presentation.XCameraPostEffectData> { new Combat.Presentation.XCameraPostEffectData { At = 0.2f, End = 0.5f, Effect = "RadialBlur" } };
            raw.mobs = new List<Combat.Presentation.XMobUnitData> { new Combat.Presentation.XMobUnitData { At = 0.5f, TemplateID = 99 } };
            raw.manipulations = new List<Combat.Presentation.XManipulationData> { new Combat.Presentation.XManipulationData { At = 0.1f, End = 0.4f } };
            raw.charges = new List<Combat.XChargeData> { new Combat.XChargeData { At = 0f, End = 0.3f, Offset = 4f } };
            raw.combined = new List<Combat.XCombinedData> { new Combat.XCombinedData { Index = 0, Name = "Phase0", At = 0f, End = 0.5f } };

            var doc = SkillTimelineDocumentBuilder.FromRaw(raw, "test_skill");
            Check(doc.Events.Find(e => e.Track == SkillTimelineTrack.Ja && e.Key == "next_skill") != null
                && doc.Events.Find(e => e.Track == SkillTimelineTrack.Ja && e.Key == "chain_skill") != null,
                "JA 窗口与技能链都应进 Ja 轨道");
            Check(doc.Events.Find(e => e.Track == SkillTimelineTrack.Camera && e.Key == "RadialBlur") != null,
                "相机后效应进 Camera 轨道");
            Check(doc.Events.Find(e => e.Track == SkillTimelineTrack.Other && e.Label.Contains("99")) != null,
                "召唤应进 Other 轨道并带模板 ID");
            Check(doc.Events.Find(e => e.Track == SkillTimelineTrack.Other && e.At == 0.1f && e.End == 0.4f) != null,
                "位移操控窗口应保留 At/End");
            Check(doc.Events.Find(e => e.Track == SkillTimelineTrack.Other && e.Label.Contains("蓄力")) != null,
                "蓄力应进 Other 轨道");
            Check(doc.Events.Find(e => e.Track == SkillTimelineTrack.Other && e.Label.Contains("Phase0")) != null,
                "组合技阶段应进 Other 轨道");
        }

        private static void TestNullRaw()
        {
            var doc = SkillTimelineDocumentBuilder.FromRaw(null, "empty_key");
            Check(doc.ScriptKey == "empty_key" && doc.Events.Count == 0 && doc.Segments.Count == 0, "空 Raw 应返回空文档");
        }

        /// <summary>合成一份带全轨道的 Raw（扁平字段对齐 ParseFile 派生规则）。</summary>
        private static SkillDataLoader.XSkillData RichRaw()
        {
            var raw = Raw();
            raw.results = new List<Combat.XResultData>
            {
                new Combat.XResultData { At = 0.3f, Range = 2.5f },
                new Combat.XResultData { At = 0.9f, Range = 3f },
            };
            raw.resultAt = 0.3f;
            raw.resultRange = 2.5f;
            raw.hits = new List<Combat.XHitData>
            {
                new Combat.XHitData { Fx = "Fx/hit/a" },
                new Combat.XHitData { Fx = "Fx/hit/b" },
            };
            raw.hitFx = "a";
            raw.fxs = new List<string> { "Fx/a/alpha", "Fx/beta" };
            raw.fxAts = new List<float> { 0.2f, 0.5f };
            raw.fxEnds = new List<float> { 0.8f, 0f };
            raw.audioClip = "Audio/skill/whoosh";
            raw.warningAt = 0.4f;
            raw.warningDuration = 0.6f;
            raw.warningFx = "Fx/warning/marker";
            raw.jaNext = "next_skill";
            raw.jaAt = 0.4f;
            raw.jaEnd = 0.9f;
            raw.chain = new Combat.XCastChain { At = 0.6f, Name = "chain_skill", TemplateID = 7 };
            raw.cameraEffects = new List<Combat.Presentation.XCameraEffectData>
            {
                new Combat.Presentation.XCameraEffectData { At = 0.1f, Time = 0.3f },
            };
            raw.postEffects = new List<Combat.Presentation.XCameraPostEffectData>
            {
                new Combat.Presentation.XCameraPostEffectData { At = 0.2f, End = 0.5f, Effect = "RadialBlur" },
            };
            raw.mobs = new List<Combat.Presentation.XMobUnitData>
            {
                new Combat.Presentation.XMobUnitData { At = 0.5f, TemplateID = 99 },
            };
            raw.manipulations = new List<Combat.Presentation.XManipulationData>
            {
                new Combat.Presentation.XManipulationData { At = 0.1f, End = 0.4f },
            };
            raw.charges = new List<Combat.XChargeData>
            {
                new Combat.XChargeData { At = 0f, End = 0.3f, Offset = 4f },
            };
            raw.combined = new List<Combat.XCombinedData>
            {
                new Combat.XCombinedData { Index = 0, Name = "Phase0", At = 0f, End = 0.5f },
            };
            return raw;
        }

        private static void TestApplyToRawIdentity()
        {
            var raw = RichRaw();
            var doc = SkillTimelineDocumentBuilder.FromRaw(raw, "test_skill");
            SkillTimelineOverrideApplier.ApplyToRaw(doc, raw);

            Check(raw.results.Count == 2 && Mathf.Approximately(raw.results[0].At, 0.3f)
                && Mathf.Approximately(raw.results[1].At, 0.9f) && Mathf.Approximately(raw.resultAt, 0.3f),
                "恒等应用：判定条目与扁平派生不变");
            Check(raw.fxs.Count == 2 && raw.fxs[0] == "Fx/a/alpha"
                && Mathf.Approximately(raw.fxAts[0], 0.2f) && Mathf.Approximately(raw.fxEnds[0], 0.8f),
                "恒等应用：FX 平行数组不变");
            Check(raw.audioClip == "Audio/skill/whoosh", "恒等应用：音效不变");
            Check(Mathf.Approximately(raw.warningAt, 0.4f) && Mathf.Approximately(raw.warningDuration, 0.6f)
                && raw.warningFx == "Fx/warning/marker", "恒等应用：预警不变");
            Check(raw.jaNext == "next_skill" && Mathf.Approximately(raw.jaAt, 0.4f)
                && Mathf.Approximately(raw.jaEnd, 0.9f) && raw.chain != null
                && Mathf.Approximately(raw.chain.At, 0.6f) && raw.chain.Name == "chain_skill",
                "恒等应用：JA 窗口与技能链不变");
            Check(raw.cameraEffects.Count == 1 && Mathf.Approximately(raw.cameraEffects[0].At, 0.1f)
                && Mathf.Approximately(raw.cameraEffects[0].Time, 0.3f), "恒等应用：运镜不变");
            Check(raw.postEffects.Count == 1 && Mathf.Approximately(raw.postEffects[0].End, 0.5f)
                && raw.postEffects[0].Effect == "RadialBlur", "恒等应用：后效不变");
            Check(raw.mobs.Count == 1 && Mathf.Approximately(raw.mobs[0].At, 0.5f)
                && raw.manipulations.Count == 1 && Mathf.Approximately(raw.manipulations[0].End, 0.4f)
                && raw.charges.Count == 1 && Mathf.Approximately(raw.charges[0].End, 0.3f)
                && raw.combined.Count == 1 && raw.combined[0].Name == "Phase0",
                "恒等应用：Other 轨道条目不变");
        }

        private static void TestApplyToRawEdits()
        {
            var raw = RichRaw();
            var doc = SkillTimelineDocumentBuilder.FromRaw(raw, "test_skill");

            SkillTimelineEventDoc r0 = doc.Events.Find(e => e.Track == SkillTimelineTrack.Result);
            r0.At = 0.45f;
            List<SkillTimelineEventDoc> fx = doc.Events.FindAll(e => e.Track == SkillTimelineTrack.Fx);
            fx[0].At = 0.25f;
            fx[0].End = 1.0f;
            fx[0].Key = "Fx/replaced";
            doc.Events.Find(e => e.Track == SkillTimelineTrack.Audio).Key = "Audio/new/mute";

            SkillTimelineOverrideApplier.ApplyToRaw(doc, raw);

            Check(Mathf.Approximately(raw.results[0].At, 0.45f) && Mathf.Approximately(raw.resultAt, 0.45f),
                "编辑：判定时刻应回写并刷新扁平派生");
            Check(raw.fxAts[0] == 0.25f && raw.fxEnds[0] == 1.0f && raw.fxs[0] == "Fx/replaced",
                "编辑：FX 时刻与引用键应回写");
            Check(raw.audioClip == "Audio/new/mute", "编辑：音效应回写");
            Check(raw.fxs.Count == 2, "编辑：只改值不删条目");
        }

        private static void TestApplyToRawDisable()
        {
            var raw = RichRaw();
            var doc = SkillTimelineDocumentBuilder.FromRaw(raw, "test_skill");

            List<SkillTimelineEventDoc> fx = doc.Events.FindAll(e => e.Track == SkillTimelineTrack.Fx);
            fx[1].Enabled = false;
            doc.Events.Find(e => e.Track == SkillTimelineTrack.Result).Enabled = false;

            SkillTimelineOverrideApplier.ApplyToRaw(doc, raw);

            Check(raw.fxs.Count == 1 && raw.fxs[0] == "Fx/a/alpha" && raw.fxAts.Count == 1
                && raw.fxEnds.Count == 1, "停用：FX 整组平行数组应同步删除");
            Check(raw.results.Count == 1 && Mathf.Approximately(raw.results[0].At, 0.9f),
                "停用：判定条目应删除且剩余前移");
            Check(raw.hits.Count == 1 && raw.hitFx == "b",
                "停用：受击表现应与判定同步删除并刷新首条派生");
            Check(Mathf.Approximately(raw.resultAt, 0.9f), "停用：扁平派生应跟随新首条");
        }

        private static void TestStoreLookup()
        {
            SkillTimelineDocument hit;
            Check(!SkillTimelineOverrideStore.TryGet("test_skill", out hit), "无覆盖资产时不应命中");
            var doc = SkillTimelineDocumentBuilder.FromRaw(Raw(), "test_skill");
            SkillTimelineOverrideStore.SetOverridesForTest(doc);
            Check(SkillTimelineOverrideStore.TryGet("TEST_SKILL", out hit) && hit == doc,
                "注入覆盖应按小写键命中");
            SkillTimelineOverrideStore.ClearOverridesForTest();
            Check(!SkillTimelineOverrideStore.TryGet("test_skill", out hit), "清空注入后不应命中");

            // P8-2：Reload 失效后重新走 Resources（空表 → 不命中）
            SkillTimelineOverrideStore.SetOverridesForTest(doc);
            SkillTimelineOverrideStore.Reload();
            Check(!SkillTimelineOverrideStore.TryGet("test_skill", out hit), "Reload 后注入覆盖应失效");
            SkillTimelineOverrideStore.ClearOverridesForTest();
        }

        private static void TestValidatorValid()
        {
            var raw = Raw();
            raw.fxs = new List<string> { "Fx/a" };
            raw.fxAts = new List<float> { 0.2f };
            var doc = SkillTimelineDocumentBuilder.FromRaw(raw, "valid_skill");
            var report = SkillTimelineValidator.Validate(doc, new[] { "valid_skill" });
            Check(!report.HasErrors, "合法文档应无错误");
            Check(report.Warnings.Count == 0, "合法文档应无警告");
        }

        private static void TestValidatorNegativeAt()
        {
            var doc = RawDoc();
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Result, At = -0.1f, Id = 1 });
            Check(SkillTimelineValidator.Validate(doc).HasErrors, "负时刻应报错");
        }

        private static void TestValidatorEndBeforeAt()
        {
            var doc = RawDoc();
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Fx, At = 0.5f, End = 0.2f, Key = "Fx/a", Id = 1 });
            Check(SkillTimelineValidator.Validate(doc).HasErrors, "End<At 应报错");
        }

        private static void TestValidatorOverflow()
        {
            var doc = RawDoc();
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Result, At = 2f, Id = 1 });
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Fx, At = 1.0f, End = 1.6f, Key = "Fx/a", Id = 2 });
            var report = SkillTimelineValidator.Validate(doc);
            Check(report.HasErrors, "开始时刻越界应报错");
            Check(report.Warnings.Count > 0, "结束时刻越界应警告");

            // 零时长技能：只警告不阻断
            var zero = RawDoc();
            zero.TotalTime = 0f;
            Check(!SkillTimelineValidator.Validate(zero).HasErrors, "零时长应按运行时 0.6s 兜底只给警告");
        }

        private static void TestValidatorMissingKey()
        {
            var doc = RawDoc();
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Fx, At = 0.2f, Id = 1 });
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Ja, At = 0.4f, Id = 2 });
            var report = SkillTimelineValidator.Validate(doc);
            Check(report.Errors.Count == 2, "缺引用键的 Fx 与 JA 应各报一条错误");
        }

        private static void TestValidatorReferenceMissing()
        {
            var doc = RawDoc();
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Ja, At = 0.4f, Key = "ghost_skill", Id = 1 });
            var report = SkillTimelineValidator.Validate(doc, new[] { "other_skill" });
            Check(!report.HasErrors, "清单缺失引用应为警告而非错误");
            Check(report.Warnings.Count == 1, "清单缺失引用应给一条警告");
        }

        private static void TestValidatorOverlapWarn()
        {
            var doc = RawDoc();
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Fx, At = 0.1f, End = 0.5f, Key = "Fx/a", Id = 1 });
            doc.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Fx, At = 0.3f, End = 0.7f, Key = "Fx/b", Id = 2 });
            var report = SkillTimelineValidator.Validate(doc);
            Check(!report.HasErrors, "同轨重叠是警告不是错误");
            Check(report.Warnings.Count == 1, "同轨重叠应给一条警告");

            // 瞬时事件不参与重叠
            var instant = RawDoc();
            instant.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Fx, At = 0.3f, Key = "Fx/a", Id = 1 });
            instant.Events.Add(new SkillTimelineEventDoc { Track = SkillTimelineTrack.Fx, At = 0.3f, Key = "Fx/b", Id = 2 });
            Check(SkillTimelineValidator.Validate(instant).Warnings.Count == 0, "瞬时事件重叠不应警告");
        }

        private static void TestValidatorNullDoc()
        {
            Check(SkillTimelineValidator.Validate(null).HasErrors, "null 文档应报错");
        }

        private static SkillTimelineDocument RawDoc()
        {
            return new SkillTimelineDocument { ScriptKey = "v_skill", TotalTime = 1.2f };
        }
    }
}
