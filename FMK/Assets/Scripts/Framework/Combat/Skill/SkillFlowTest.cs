using System.Collections.Generic;
using System.Text;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Combat.Presentation;

namespace NewFramework.Combat
{
    /// <summary>
    /// P1-2：SkillFlow 自测（纯 C# + 假事件 sink，不需要启动完整战斗）。
    /// 调用：NewFramework.Combat.SkillFlowTest.RunAll()
    /// 覆盖：阶段/命中、多段推进、连招窗口、取消与冷却、打断/霸体、Logical 窗口、
    ///       QTE 窗口、蓄力位移、技能链、时间轴事件注入。
    /// </summary>
    public static class SkillFlowTest
    {
        private const float Dt = 0.02f;

        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestPhaseAndHit();
            TestEventSinkInjection();
            TestComboAdvance();
            TestCancelAndCooldown();
            TestInterruptAndSuperArmor();
            TestLogicalWindows();
            TestQteWindow();
            TestChargeDisplacement();
            TestChain();
            TestPresentationBackendSeam();

            bool ok = _pass == _total;
            string summary = "[P1-2] SkillFlow 测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P1-2] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  用例
        // ============================================================

        /// <summary>前摇不命中；前摇结束进入判定并命中。</summary>
        private static void TestPhaseAndHit()
        {
            SkillFlow flow = new SkillFlow(BuildCombo());
            int hits = 0;
            string lastCommand = null;
            flow.OnHit += (idx, seg) => hits++;
            flow.OnSegmentStarted += (idx, seg) => lastCommand = seg != null ? seg.Command : null;

            string reason;
            Check(flow.TryCast(out reason), "起手成功: " + reason);
            Check(lastCommand == "ToJA_1_0", "段开始回调带首段指令");
            Check(flow.Phase == XSkillPhase.WindUp, "起手进入前摇");

            Step(flow, 0.06f);
            Check(hits == 0, "前摇期间不产生命中");
            Step(flow, 0.06f);
            Check(hits == 1, "前摇结束后命中第 1 段");
            Check(flow.SegmentIndex == 0, "命中时处于第 1 段");
            Check(flow.Phase == XSkillPhase.Active, "命中后处于判定阶段");
        }

        /// <summary>时间轴事件注入假 sink：点事件只 Begin，持续事件 Begin+End。</summary>
        private static void TestEventSinkInjection()
        {
            XSkillData data = BuildSingle();
            XSkillSegment seg = data.Segments[0];
            seg.Events.Add(new XSkillTimelineEvent(XSkillEventType.Result, 0.02f));
            seg.Events.Add(new XSkillTimelineEvent(XSkillEventType.Fx, 0.05f).WithEnd(0.2f));

            SkillFlow flow = new SkillFlow(data);
            var sink = new RecordingSink();
            flow.AddEventSink(sink);
            int begins = 0;
            flow.OnSkillEventBegin += e => begins++;

            string reason;
            flow.TryCast(out reason);
            Step(flow, 0.3f);

            Check(sink.ResultCount == 1 && sink.ResultEnds == 0, "Result 点事件只 Begin 一次");
            Check(sink.FxCount == 1, "Fx 持续事件 Begin 一次");
            Check(sink.FxEnds == 1, "Fx 持续事件到 End 回调一次");
            Check(begins >= 2, "OnSkillEventBegin 透传，实际 " + begins);
            Check(flow.Phase == XSkillPhase.Idle, "段结束后回到 Idle");
        }

        /// <summary>多段推进：连招窗口内排队下一段。</summary>
        private static void TestComboAdvance()
        {
            SkillFlow flow = new SkillFlow(BuildCombo());
            var commands = new List<string>();
            flow.OnSegmentStarted += (idx, seg) => commands.Add(seg != null ? seg.Command : "null");

            string reason;
            flow.TryCast(out reason);
            Step(flow, 0.26f);
            Check(flow.Phase == XSkillPhase.ComboWait, "第 1 段后进入连招窗口");

            Check(flow.TryAdvanceCombo(out reason), "窗口内排队第 2 段: " + reason);
            Step(flow, 0.01f);
            Check(flow.SegmentIndex == 1, "已切到第 2 段");

            Step(flow, 0.26f);
            Check(flow.TryAdvanceCombo(out reason), "窗口内排队第 3 段: " + reason);
            Step(flow, 0.01f);
            Check(flow.SegmentIndex == 2, "已切到第 3 段");

            string chain = string.Join(",", commands.ToArray());
            Check(chain == "ToJA_1_0,ToJA_2_0,ToJA_3_0", "指令链正确: " + chain);
        }

        /// <summary>取消：startCooldown=false 不进冷却，true 进冷却。</summary>
        private static void TestCancelAndCooldown()
        {
            SkillFlow flow = new SkillFlow(BuildCombo());
            string reason;
            flow.TryCast(out reason);
            Step(flow, 0.05f);
            flow.Cancel(false);
            Check(flow.Phase == XSkillPhase.Idle, "取消回 Idle");
            Check(!flow.IsCoolingDown, "取消且不结算冷却");

            Check(flow.TryCast(out reason), "不结算冷却可立即再起手: " + reason);
            Step(flow, 0.05f);
            flow.Cancel(true);
            Check(flow.IsCoolingDown, "取消并结算冷却");
            Check(!flow.TryCast(out reason), "冷却期起手被拒绝");
            Check(reason == "冷却中", "拒绝原因是冷却中，实际 " + reason);
        }

        /// <summary>打断：非霸体可打断，霸体/无敌不可。</summary>
        private static void TestInterruptAndSuperArmor()
        {
            SkillFlow normal = new SkillFlow(BuildCombo());
            string reason;
            normal.TryCast(out reason);
            Step(normal, 0.05f);
            Check(normal.Interrupt(), "普通段受击可打断");
            Check(normal.Phase == XSkillPhase.Idle, "打断后回 Idle");

            XSkillData armoredData = BuildCombo();
            armoredData.Segments[0].SuperArmor = true;
            SkillFlow armored = new SkillFlow(armoredData);
            armored.TryCast(out reason);
            Step(armored, 0.05f);
            Check(!armored.Interrupt(), "霸体段受击不打断");

            XSkillData invincibleData = BuildCombo();
            invincibleData.Logical = new XSkillLogicalData { StrickenMask = XStrickenResponse.Invincible };
            SkillFlow invincible = new SkillFlow(invincibleData);
            invincible.TryCast(out reason);
            Step(invincible, 0.05f);
            Check(!invincible.Interrupt(), "无敌段受击不打断");
        }

        /// <summary>Logical 窗口：不可移动 / 转向锁定 / 可取消；MoveType 豁免移动锁。</summary>
        private static void TestLogicalWindows()
        {
            XSkillData data = BuildCombo();
            data.Logical = new XSkillLogicalData
            {
                Not_Move_At = 0f,
                Not_Move_End = 0.12f,
                Rotate_At = 0.05f,
                Rotate_End = 0.12f,
                CanCancelAt = 0.15f,
            };

            SkillFlow flow = new SkillFlow(data);
            string reason;
            flow.TryCast(out reason);
            Step(flow, 0.06f);
            Check(flow.IsMoveLocked, "0.06s 处于不可移动窗口");
            Check(flow.IsTurnLocked, "0.06s 处于转向控制窗口");
            Check(!flow.CanCancelNow, "0.06s 尚不可取消");

            Step(flow, 0.1f);
            Check(!flow.IsMoveLocked, "0.16s 已离开不可移动窗口");
            Check(!flow.IsTurnLocked, "0.16s 已离开转向窗口");
            Check(flow.CanCancelNow, "0.16s 已可取消");

            XSkillData moveData = BuildCombo();
            moveData.Logical = new XSkillLogicalData { Not_Move_At = 0f, Not_Move_End = 0.3f, MoveType = true };
            SkillFlow moveFlow = new SkillFlow(moveData);
            moveFlow.TryCast(out reason);
            Step(moveFlow, 0.06f);
            Check(!moveFlow.IsMoveLocked, "MoveType 移动攻击不锁移动");
        }

        /// <summary>QTE 窗口：窗口内按键匹配才成功，每窗口只触发一次。</summary>
        private static void TestQteWindow()
        {
            XSkillData data = BuildCombo();
            data.Logical = new XSkillLogicalData();
            data.Logical.QTEData = new List<XQTEData>
            {
                new XQTEData { QTE = 7, At = 0.1f, End = 0.3f },
            };

            SkillFlow flow = new SkillFlow(data);
            int qteFired = 0;
            flow.OnQTE += q => qteFired++;
            string reason;
            flow.TryCast(out reason);
            Step(flow, 0.12f);

            Check(flow.IsQTEWindow, "0.12s 处于 QTE 窗口");
            Check(flow.CurrentQTEKey == 7, "当前 QTE 键为 7");
            Check(!flow.TryQTE(8, out reason), "按键不符被拒绝");
            Check(flow.TryQTE(7, out reason), "按键匹配成功: " + reason);
            Check(!flow.TryQTE(7, out reason), "同一窗口不重复触发");
            Check(qteFired == 1, "OnQTE 只触发一次");
        }

        /// <summary>蓄力位移：按曲线进度推进位移与旋转，到 End 结束并回调一次。</summary>
        private static void TestChargeDisplacement()
        {
            XSkillData data = BuildCombo();
            data.ComboWindow = 1f;
            data.Charge = new List<XChargeData>
            {
                new XChargeData
                {
                    At = 0f,
                    End = 0.2f,
                    Offset = 4f,
                    Rotation_Speed = 90f,
                    StandOnAtEnd = true,
                },
            };

            SkillFlow flow = new SkillFlow(data);
            int started = 0, ended = 0;
            flow.OnChargeStarted += c => started++;
            flow.OnChargeEnded += c => ended++;
            string reason;
            flow.TryCast(out reason);
            // 机制层在核心 Tick 之前推进（与原 XSkillRuntimeBase 顺序一致），
            // 因此蓄力进度读到的是上一帧的 CastTime：6 帧后为 0.10s。
            Step(flow, 0.12f);

            Check(flow.IsCharging, "0.10s 蓄力中");
            Check(Near(flow.ChargeProgress, 0.5f), "进度 0.5，实际 " + flow.ChargeProgress);
            Check(Near(flow.ChargeOffset.z, 2f), "前向位移 2m，实际 " + flow.ChargeOffset.z);
            Check(flow.ChargeRotation > 0f, "旋转角度累计；实际 " + flow.ChargeRotation);
            Check(started == 1, "OnChargeStarted 一次");

            Step(flow, 0.14f);
            Check(!flow.IsCharging, "0.26s 蓄力结束");
            Check(ended == 1, "OnChargeEnded 一次");
        }

        /// <summary>技能链：到 At 时刻触发一次。</summary>
        private static void TestChain()
        {
            XSkillData data = BuildCombo();
            data.Chain = new XCastChain { At = 0.1f, Name = "next_skill" };
            SkillFlow flow = new SkillFlow(data);
            int chains = 0;
            flow.OnChain += c => chains++;
            string reason;
            flow.TryCast(out reason);
            Step(flow, 0.12f);
            Check(chains == 1, "技能链触发一次，实际 " + chains);
        }

        /// <summary>P1-5：SkillFlow 事件经注入的假表现后端播放（不启动完整战斗、不依赖单例）。</summary>
        private static void TestPresentationBackendSeam()
        {
            XSkillData data = BuildSingle();
            data.Segments[0].Events.Add(new XSkillTimelineEvent(XSkillEventType.Fx, 0.02f, "fx",
                new XFxData { Fx = "flow_fx" }));
            data.Segments[0].Events.Add(new XSkillTimelineEvent(XSkillEventType.Audio, 0.05f, null,
                new XAudioData { Clip = "flow_snd" }));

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
            var flow = new SkillFlow(data);
            flow.AddEventSink(sink);

            string reason;
            Check(flow.TryCast(out reason), "表现后端：起手成功");
            Step(flow, 0.3f);
            Check(fxKey == "flow_fx", "表现后端：SkillFlow 事件经注入 Fx 后端播放");
            Check(audioKey == "flow_snd", "表现后端：SkillFlow 事件经注入 Audio 后端播放");
        }

        // ============================================================
        //  工具
        // ============================================================

        /// <summary>短时长三段：前摇0.1/判定0.05/后摇0.1，窗口0.3，冷却0.5。</summary>
        private static XSkillData BuildCombo()
        {
            XSkillData d = XSkillData.CreateThreeStageCombo(9201, "流程测试三段", 0.5f);
            d.ComboWindow = 0.3f;
            for (int i = 0; i < d.Segments.Count; i++)
            {
                d.Segments[i].WindUp = 0.1f;
                d.Segments[i].Active = 0.05f;
                d.Segments[i].Recovery = 0.1f;
            }
            return d;
        }

        /// <summary>单段：前摇0.1/判定0.05/后摇0.1。</summary>
        private static XSkillData BuildSingle()
        {
            var d = new XSkillData
            {
                Name = "流程测试单段",
                Type = XSkillType.JACombo,
                Cooldown = 0.5f,
                ComboWindow = 0.2f,
            };
            d.Segments.Add(new XSkillSegment
            {
                Command = "ToJA_1_0",
                WindUp = 0.1f,
                Active = 0.05f,
                Recovery = 0.1f,
            });
            return d;
        }

        private static void Step(SkillFlow flow, float seconds)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(seconds / Dt));
            for (int i = 0; i < steps; i++) flow.Tick(Dt);
        }

        private static bool Near(float a, float b)
        {
            return Mathf.Abs(a - b) < 0.001f;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P1-2] FAIL " + label);
            }
        }

        /// <summary>记录 Result/Fx 计数的假 sink。</summary>
        private sealed class RecordingSink : XSkillEventSinkBase
        {
            public int ResultCount;
            public int ResultEnds;
            public int FxCount;
            public int FxEnds;

            public override void OnResult(XSkillTimelineEvent e, bool isEnd)
            {
                if (isEnd) this.ResultEnds++;
                else this.ResultCount++;
            }

            public override void OnFx(XSkillTimelineEvent e, bool isEnd)
            {
                if (isEnd) this.FxEnds++;
                else this.FxCount++;
            }
        }
    }
}
