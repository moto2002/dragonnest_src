using System.Collections.Generic;
using System.Text;
using NewFramework.Combat.Presentation;
using NewFramework.OriginalRes;

namespace NewFramework.Combat
{
    /// <summary>
    /// P1-1：SkillCompiler 自测（纯 C#，不依赖文件 IO）。
    /// 调用：NewFramework.Combat.SkillCompilerTest.RunAll()
    /// 覆盖：单段（Result/Hit/相机/后处理/Mob/Manipulation/Charge/Combined/Logical/运镜）、
    ///       多段 Combo（段/指令/Ja 窗口/倍率曲线/段 clip）、空链、无 Result 兜底、空 Raw。
    /// </summary>
    public static class SkillCompilerTest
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

        private static bool Near(float a, float b)
        {
            return UnityEngine.Mathf.Abs(a - b) < 0.0001f;
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            TestSingleArts();
            TestComboThreeSegments();
            TestComboEmptyRaws();
            TestFallbackResult();
            TestNullRawSingle();

            string result = "[P1-1] SkillCompiler 测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  用例
        // ============================================================

        /// <summary>主动技能：Result/Hit/相机/后处理/Mob/Manipulation/Charge/Combined/Logical/运镜全链路。</summary>
        private static void TestSingleArts()
        {
            var raw = new SkillDataLoader.XSkillData
            {
                name = "test_arts",
                clip = "test_clip",
                time = 1.0f,
                typeToken = 1, // Arts
                resultAt = 0.3f,
                resultRange = 3.0f,
                strickenMask = "Invincible",
                canCastAtQTE = 1 << 16,
                moveType = true,
                cameraMotion = "Animation/Main_Camera/test_cam",
                cameraMotionCoordinate = "Self",
                cameraMotionLookAt = false,
                cameraTurnBack = 1.5f,
                multipleAttackSupported = true,
                results = new List<XResultData>
                {
                    new XResultData { At = 0.3f, Range = 3.0f, Scope = 90f, Sector_Type = true, Offset_Z = 0.5f },
                    new XResultData { At = 0.7f, Range = 3.5f, Scope = 60f, Sector_Type = false, Offset_Z = 0f },
                },
                hits = new List<XHitData> { new XHitData(), new XHitData { Height = 1.2f } },
                cameraEffects = new List<XCameraEffectData> { new XCameraEffectData { At = 0.2f, Time = 0.3f } },
                postEffects = new List<XCameraPostEffectData>
                {
                    new XCameraPostEffectData { At = 0.1f, End = 0.5f, Effect = "RadialBlur" },
                },
                mobs = new List<XMobUnitData> { new XMobUnitData { At = 0.4f, TemplateID = 7 } },
                manipulations = new List<XManipulationData>
                {
                    new XManipulationData { At = 0.5f, End = 0.8f, OffsetZ = 1f },
                },
                charges = new List<XChargeData>
                {
                    // 曲线名为空：BuildCharge 保留脚本已给数值（无曲线回退）
                    new XChargeData { Offset = 2f, End = 0.4f },
                },
                combined = new List<XCombinedData>
                {
                    new XCombinedData { Index = 1, Name = "Phase1" },
                    new XCombinedData { Index = 0, Name = "Phase0" },
                },
            };

            SkillCompileResult result = SkillCompiler.Compile(new SkillCompileInput
            {
                SkillId = "test_arts",
                Category = SkillCategory.Arts,
                Rate = 2f,
                CoolDown = 5f,
                IsCombo = false,
                Raws = new List<SkillDataLoader.XSkillData> { raw },
            });

            XSkillData data = result.Data;
            Check(data != null, "单段：Data 非空");
            Check(data.Type == XSkillType.Arts, "单段：Type=Arts");
            Check(data.Name == "test_arts", "单段：Name");
            Check(Near(data.Cooldown, 5f), "单段：Cooldown 取输入");
            Check(Near(data.CameraTurnBack, 1.5f), "单段：CameraTurnBack");
            Check(data.MultipleAttackSupported, "单段：多方向攻击");
            Check(result.SegmentClips == null, "单段：SegmentClips 为 null");
            Check(data.SegmentCount == 1, "单段：1 段");

            XSkillSegment seg = data.Segments[0];
            Check(seg.Command == "ToSkill", "单段：指令 ToSkill");
            Check(Near(seg.WindUp, 0.3f), "单段：前摇=首个 Result.At");
            Check(Near(seg.Active, 0.08f), "单段：判定 0.08");
            Check(Near(seg.Recovery, 0.62f), "单段：后摇=总时长-前摇-判定");
            Check(Near(seg.DamageRate, 2f), "单段：主动技倍率=Rate");
            Check(Near(seg.Range, 3.0f), "单段：范围取首个 Result.Range");
            Check(Near(seg.Scope, 90f) && seg.SectorType && Near(seg.OffsetZ, 0.5f), "单段：首个 Result 的角度/扇形/偏移");

            Check(CountType(seg, XSkillEventType.Result) == 2, "单段：2 个 Result 事件");
            Check(CountType(seg, XSkillEventType.CameraEffect) == 1, "单段：1 个相机事件");
            Check(CountType(seg, XSkillEventType.CameraPostEffect) == 1, "单段：1 个后处理事件");
            Check(CountType(seg, XSkillEventType.Mob) == 1, "单段：1 个召唤事件");
            Check(CountType(seg, XSkillEventType.Manipulation) == 1, "单段：1 个操控事件");

            XSkillTimelineEvent firstResult = FindType(seg, XSkillEventType.Result);
            var resultPayload = firstResult != null ? firstResult.Payload as XResultData : null;
            Check(resultPayload != null && Near(resultPayload.DamageRate, 2f), "单段：Result 事件回填倍率");
            Check(resultPayload != null && resultPayload.Hit != null, "单段：Result 事件挂 Hit");
            var secondPayload = FindThirdResult(seg) as XResultData;
            Check(secondPayload != null && secondPayload.Hit != null && Near(secondPayload.Hit.Height, 1.2f),
                "单段：第二个 Result 用第二条 Hit");

            XSkillTimelineEvent cam = FindType(seg, XSkillEventType.CameraEffect);
            Check(cam != null && Near(cam.End, 0.5f), "单段：相机事件 End=At+Time");
            XSkillTimelineEvent post = FindType(seg, XSkillEventType.CameraPostEffect);
            Check(post != null && post.Key == "RadialBlur" && Near(post.End, 0.5f), "单段：后处理事件");
            XSkillTimelineEvent man = FindType(seg, XSkillEventType.Manipulation);
            Check(man != null && Near(man.End, 0.8f), "单段：操控事件 End");

            Check(data.Logical != null && data.Logical.StrickenMask == XStrickenResponse.Invincible, "单段：Logical 受击响应");
            Check(data.Logical != null && data.Logical.CanCastAt_QTE == (1 << 16), "单段：Logical QTE 掩码");
            Check(data.Logical != null && data.Logical.MoveType, "单段：Logical 移动攻击");

            Check(data.Charge != null && data.Charge.Count == 1 && Near(data.Charge[0].Offset, 2f)
                  && Near(data.Charge[0].End, 0.4f), "单段：Charge 数值保留");
            Check(data.Combined != null && data.Combined.Count == 2
                  && data.Combined[0].Index == 0 && data.Combined[1].Index == 1, "单段：Combined 按 Index 排序");

            Check(data.CameraMotion != null
                  && data.CameraMotion.Motion3D == "Animation/Main_Camera/test_cam"
                  && data.CameraMotion.Coordinate == NewFramework.CameraSystem.XCameraMotionSpace.Self
                  && !data.CameraMotion.LookAt_Target, "单段：运镜路径/空间/注视");
        }

        /// <summary>普攻链：3 段、指令/覆盖键、倍率曲线、Ja 窗口（按段累加）、段 clip。</summary>
        private static void TestComboThreeSegments()
        {
            var r1 = ComboRaw("A1", "clip1", 0.2f, 1.3f, jaAt: 0.3f, jaEnd: 0.45f);
            var r2 = ComboRaw("A2", "clip2", 0.2f, 1.3f, jaAt: 0.3f, jaEnd: 0.45f);
            var r3 = ComboRaw("A3", "clip3", 0.2f, 1.3f);

            SkillCompileResult result = SkillCompiler.Compile(new SkillCompileInput
            {
                SkillId = "test_combo",
                Category = SkillCategory.Combo,
                Rate = 1f,
                CoolDown = 0f,
                IsCombo = true,
                Raws = new List<SkillDataLoader.XSkillData> { r1, r2, r3 },
            });

            XSkillData data = result.Data;
            Check(data.Type == XSkillType.JACombo, "连段：Type=JACombo");
            Check(data.SegmentCount == 3, "连段：3 段");
            Check(Near(data.CameraTurnBack, 1.3f), "连段：CameraTurnBack 取首段");

            Check(data.Segments[0].OverrideKey == "A"
                  && data.Segments[1].OverrideKey == "AA"
                  && data.Segments[2].OverrideKey == "AAA", "连段：覆盖键 A/AA/AAA");
            Check(data.Segments[0].Command == "A1" && data.Segments[2].Command == "A3", "连段：指令取 Raw.name");

            Check(Near(data.Segments[0].DamageRate, 1.0f), "连段：段0 倍率 1.00");
            Check(Near(data.Segments[1].DamageRate, 1.15f), "连段：段1 倍率 1.15");
            Check(Near(data.Segments[2].DamageRate, 1.30f), "连段：段2 倍率 1.30");

            Check(result.SegmentClips != null && result.SegmentClips.Length == 3
                  && result.SegmentClips[0] == "clip1" && result.SegmentClips[2] == "clip3", "连段：段 clip 对齐");

            Check(data.SegmentLogical != null && data.SegmentLogical.Count == 3, "连段：每段 Logical");
            Check(data.SegmentCameraMotion != null && data.SegmentCameraMotion.Count == 3, "连段：每段运镜槽位");

            Check(data.Ja.Count == 2, "连段：2 个连招窗口");
            if (data.Ja.Count == 2)
            {
                Check(data.Ja[0].Name == "AA" && data.Ja[0].Next_Name == "A2", "连段：Ja0 名称/下一段");
                Check(Near(data.Ja[0].At, 0.3f) && Near(data.Ja[0].End, 0.45f), "连段：Ja0 窗口");
                // 段时长 = WindUp(0.2)+Active(0.08)+Recovery(0.22)=0.5，第二窗口整体后移
                Check(Near(data.Ja[1].At, 0.8f) && Near(data.Ja[1].End, 0.95f), "连段：Ja1 窗口累加前段时长");
            }

            // 无 Result 的段走兜底判定，每段 1 个 Result 事件
            Check(CountType(data.Segments[0], XSkillEventType.Result) == 1, "连段：段0 兜底 Result");
        }

        /// <summary>空链：仍返回 JACombo 空技能，SegmentClips 为 null（与原实现一致）。</summary>
        private static void TestComboEmptyRaws()
        {
            SkillCompileResult result = SkillCompiler.Compile(new SkillCompileInput
            {
                SkillId = "test_empty",
                Category = SkillCategory.Combo,
                Rate = 1f,
                CoolDown = 1f,
                IsCombo = true,
                Raws = new List<SkillDataLoader.XSkillData>(),
            });

            Check(result.Data != null && result.Data.Type == XSkillType.JACombo, "空链：Type=JACombo");
            Check(result.Data.SegmentCount == 0, "空链：0 段");
            Check(result.SegmentClips == null, "空链：SegmentClips 为 null");
        }

        /// <summary>无 Result：兜底判定（Attack_All、默认 120 度、倍率沿用）。</summary>
        private static void TestFallbackResult()
        {
            var raw = new SkillDataLoader.XSkillData
            {
                name = "test_fallback",
                time = 0.6f,
                typeToken = 0,
                resultAt = 0.2f,
                resultRange = 4f,
                results = null,
            };

            SkillCompileResult result = SkillCompiler.Compile(new SkillCompileInput
            {
                SkillId = "test_fallback",
                Category = SkillCategory.Arts,
                Rate = 3f,
                CoolDown = 1f,
                IsCombo = false,
                Raws = new List<SkillDataLoader.XSkillData> { raw },
            });

            XSkillSegment seg = result.Data.Segments[0];
            XSkillTimelineEvent ev = FindType(seg, XSkillEventType.Result);
            var payload = ev != null ? ev.Payload as XResultData : null;
            Check(payload != null, "兜底：生成 Result 事件");
            Check(payload != null && payload.Attack_All, "兜底：命中全场");
            Check(payload != null && Near(payload.Scope, 120f), "兜底：默认 120 度");
            Check(payload != null && Near(payload.Range, 4f), "兜底：沿用段范围");
            Check(payload != null && Near(payload.DamageRate, 3f), "兜底：倍率沿用段倍率");
            Check(Near(seg.WindUp, 0.2f), "兜底：前摇=resultAt");
        }

        /// <summary>Raw 缺失：不抛异常，返回默认 Arts + 兜底判定。</summary>
        private static void TestNullRawSingle()
        {
            SkillCompileResult result = SkillCompiler.Compile(new SkillCompileInput
            {
                SkillId = "test_null",
                Category = SkillCategory.Arts,
                Rate = 2f,
                CoolDown = 7f,
                IsCombo = false,
                Raws = new List<SkillDataLoader.XSkillData> { null },
            });

            XSkillData data = result.Data;
            Check(data != null && data.Type == XSkillType.Arts, "空 Raw：默认 Arts");
            Check(Near(data.Cooldown, 7f), "空 Raw：冷却取输入");
            Check(data.SegmentCount == 1, "空 Raw：1 段兜底");
            Check(CountType(data.Segments[0], XSkillEventType.Result) == 1, "空 Raw：兜底 Result");
            Check(data.Logical != null && data.Logical.StrickenMask == XStrickenResponse.Cease, "空 Raw：默认可打断");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static SkillDataLoader.XSkillData ComboRaw(string name, string clip, float resultAt, float cameraTurnBack,
                                                          float jaAt = 0f, float jaEnd = 0f)
        {
            return new SkillDataLoader.XSkillData
            {
                name = name,
                clip = clip,
                time = 0.5f,
                resultAt = resultAt,
                resultRange = 2.5f,
                cameraTurnBack = cameraTurnBack,
                jaAt = jaAt,
                jaEnd = jaEnd,
                results = null,
            };
        }

        private static int CountType(XSkillSegment seg, XSkillEventType type)
        {
            int count = 0;
            if (seg == null || seg.Events == null) return count;
            for (int i = 0; i < seg.Events.Count; i++)
                if (seg.Events[i] != null && seg.Events[i].Type == type) count++;
            return count;
        }

        private static XSkillTimelineEvent FindType(XSkillSegment seg, XSkillEventType type)
        {
            if (seg == null || seg.Events == null) return null;
            for (int i = 0; i < seg.Events.Count; i++)
                if (seg.Events[i] != null && seg.Events[i].Type == type) return seg.Events[i];
            return null;
        }

        private static object FindThirdResult(XSkillSegment seg)
        {
            if (seg == null || seg.Events == null) return null;
            int seen = 0;
            for (int i = 0; i < seg.Events.Count; i++)
            {
                if (seg.Events[i] == null || seg.Events[i].Type != XSkillEventType.Result) continue;
                seen++;
                if (seen == 2) return seg.Events[i].Payload;
            }
            return null;
        }
    }
}
