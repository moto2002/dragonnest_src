using System.Collections.Generic;
using System.Text;
using UnityEngine;
using NewFramework.Combat.Presentation;
using NewFramework.OriginalRes;

namespace NewFramework.Combat
{
    /// <summary>
    /// P1-4：技能事件强类型化 + 表现后端注入自测（纯 C#）。
    /// 调用：NewFramework.Combat.XSkillEventTypedTest.RunAll()
    /// 覆盖：编译器产出的强类型负载、Payload 兼容访问器、假表现后端注入（不依赖单例服务）。
    /// </summary>
    public static class XSkillEventTypedTest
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

            TestCompilerTypedPayloads();
            TestPayloadCompatMapping();
            TestBackendsInjection();

            string result = "[P1-4] 事件强类型测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  用例
        // ============================================================

        /// <summary>编译器产出的 Result/相机/后处理/Mob/Manipulation 事件均填充强类型字段。</summary>
        private static void TestCompilerTypedPayloads()
        {
            var raw = new SkillDataLoader.XSkillData
            {
                name = "typed_test",
                time = 1f,
                typeToken = 1,
                resultAt = 0.2f,
                resultRange = 3f,
                results = new List<XResultData> { new XResultData { At = 0.2f, Range = 3f } },
                cameraEffects = new List<XCameraEffectData> { new XCameraEffectData { At = 0.1f, Time = 0.2f } },
                postEffects = new List<XCameraPostEffectData>
                {
                    new XCameraPostEffectData { At = 0.1f, End = 0.4f, Effect = "RadialBlur" },
                },
                mobs = new List<XMobUnitData> { new XMobUnitData { At = 0.3f, TemplateID = 9 } },
                manipulations = new List<XManipulationData>
                {
                    new XManipulationData { At = 0.4f, End = 0.6f, OffsetZ = 1f },
                },
            };

            SkillCompileResult result = SkillCompiler.Compile(new SkillCompileInput
            {
                SkillId = "typed_test",
                Category = SkillCategory.Arts,
                Rate = 2f,
                CoolDown = 1f,
                IsCombo = false,
                Raws = new List<SkillDataLoader.XSkillData> { raw },
            });

            XSkillSegment seg = result.Data.Segments[0];

            XSkillTimelineEvent resultEvt = Find(seg, XSkillEventType.Result);
            Check(resultEvt != null && resultEvt.Result != null, "Result 事件填充强类型 Result 字段");
            Check(resultEvt != null && ReferenceEquals(resultEvt.Payload, resultEvt.Result), "Payload 兼容访问器返回同一 Result");

            XSkillTimelineEvent camEvt = Find(seg, XSkillEventType.CameraEffect);
            Check(camEvt != null && camEvt.CameraEffect != null, "CameraEffect 事件填充强类型字段");

            XSkillTimelineEvent postEvt = Find(seg, XSkillEventType.CameraPostEffect);
            Check(postEvt != null && postEvt.CameraPostEffect != null
                  && postEvt.CameraPostEffect.Effect == "RadialBlur", "CameraPostEffect 事件填充强类型字段");

            XSkillTimelineEvent mobEvt = Find(seg, XSkillEventType.Mob);
            Check(mobEvt != null && mobEvt.Mob != null && mobEvt.Mob.TemplateID == 9, "Mob 事件填充强类型字段");

            XSkillTimelineEvent manEvt = Find(seg, XSkillEventType.Manipulation);
            Check(manEvt != null && manEvt.Manipulation != null, "Manipulation 事件填充强类型字段");
        }

        /// <summary>对象初始化器 / 构造器的 Payload 赋值按 Type 映射到强类型字段。</summary>
        private static void TestPayloadCompatMapping()
        {
            var fx = new XFxData { Fx = "Fx/A" };
            var evt = new XSkillTimelineEvent { Type = XSkillEventType.Fx, Payload = fx };
            Check(evt.Fx == fx && ReferenceEquals(evt.Payload, fx), "对象初始化器 Fx 映射");

            var warningData = new XWarningData { Fx = "Fx/W" };
            var warn = new XSkillTimelineEvent(XSkillEventType.Warning, 0f, null, warningData);
            Check(warn.Warning == warningData, "构造器 Warning 映射");

            var longAttack = new XLongAttackResultData();
            var resultEvt = new XSkillTimelineEvent(XSkillEventType.Result, 0f, null, longAttack);
            Check(resultEvt.LongAttack == longAttack && resultEvt.Result == null, "Result 类型投射物负载映射到 LongAttack");
            Check(ReferenceEquals(resultEvt.Payload, longAttack), "Payload 对外返回 LongAttack");
        }

        /// <summary>表现 sink 使用注入的假后端，不触碰 FxService/AudioService 单例。</summary>
        private static void TestBackendsInjection()
        {
            string fxKey = null;
            string audioKey = null;
            var backends = new XSkillPresentationBackends
            {
                FxPlay = (key, parent, offset, scale, duration, followTarget, followRotation) =>
                {
                    fxKey = key;
                    return null;
                },
                AudioPlay = (key, channel, worldPos, spatial) => { audioKey = key; },
            };

            var sink = new XSkillPresentationSink(null, () => (Transform)null, null, null, null, backends);

            sink.OnFx(new XSkillTimelineEvent(XSkillEventType.Fx, 0f, "fx", new XFxData { Fx = "test_fx" }), false);
            sink.OnAudio(new XSkillTimelineEvent(XSkillEventType.Audio, 0f, null, new XAudioData { Clip = "test_snd" }), false);

            Check(fxKey == "test_fx", "注入的 FxPlay 被调用");
            Check(sink.FxPlayCount == 1 && sink.LastFxKey == "test_fx", "Fx 计数与最近键正确");
            Check(audioKey == "test_snd", "注入的 AudioPlay 被调用");
            Check(sink.AudioPlayCount == 1 && sink.LastAudioKey == "test_snd", "Audio 计数与最近键正确");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XSkillTimelineEvent Find(XSkillSegment seg, XSkillEventType type)
        {
            if (seg == null || seg.Events == null) return null;
            for (int i = 0; i < seg.Events.Count; i++)
            {
                if (seg.Events[i] != null && seg.Events[i].Type == type) return seg.Events[i];
            }
            return null;
        }
    }
}
