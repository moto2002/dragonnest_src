using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.8 时间轴与逻辑窗口自测（固定步长、完全确定）。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Combat.XSkillTimelineTest.RunAll()
    /// 覆盖：事件顺序、End 回调、13 类事件分发、取消后不再触发、倍速、暂停、
    ///       状态机时间轴驱动、Logical 受击响应/移动转向窗口/可取消/连击保留。
    /// </summary>
    public static class XSkillTimelineTest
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

            TestEventOrderSameTime();
            TestEndCallback();
            TestAllEventTypes();
            TestCancelStopsEvents();
            TestSpeed();
            TestPauseResume();
            TestMachineTimelineEvents();
            TestMachineCancelStopsEvents();
            TestStrickenResponses();
            TestLogicalWindows();

            bool ok = _pass == _total;
            string summary = "[P9-4.8] 时间轴测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.8] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  时间轴用例
        // ============================================================

        /// <summary>同一时刻按注册顺序触发，回调与事件同刻时先事件后回调。</summary>
        private static void TestEventOrderSameTime()
        {
            var timeline = new XSkillTimeline();
            var order = new List<string>();

            timeline.AddEvent(XSkillEventType.Result, 0.1f, "R");
            timeline.AddEvent(XSkillEventType.Fx, 0.1f, "F");
            timeline.AddEvent(XSkillEventType.Audio, 0.1f, "A");
            timeline.AddCallback(0.1f, () => order.Add("callback"));

            timeline.OnEventBegin += e => order.Add(e.Key);
            timeline.Play();
            Step(timeline, 0.12f);

            string chain = string.Join(",", order.ToArray());
            Check(chain == "R,F,A,callback", "同刻顺序稳定（先注册先触发，事件先于回调）: " + chain);
        }

        /// <summary>持续事件在 At 触发 Begin、在 End 触发 End。</summary>
        private static void TestEndCallback()
        {
            var timeline = new XSkillTimeline();
            int begin = 0;
            int end = 0;
            timeline.AddEvent(XSkillEventType.Warning, 0.1f, "W", null).AddEvent(
                new XSkillTimelineEvent(XSkillEventType.Warning, 0.1f, "W2").WithEnd(0.3f));
            timeline.OnEventBegin += e => begin++;
            timeline.OnEventEnd += e => end++;

            timeline.Play();
            Step(timeline, 0.12f);
            Check(begin == 2, "At 时刻两个预警均开始，实际 " + begin);
            Check(end == 0, "未到 End 不触发结束回调");

            Step(timeline, 0.1f);
            Check(end == 0, "0.22s 仍未到 0.3s End");

            Step(timeline, 0.1f);
            Check(end == 1, "到达 End 触发一次结束回调，实际 " + end);
        }

        /// <summary>13 类事件全部能分发到 ISkillEventSink。</summary>
        private static void TestAllEventTypes()
        {
            var timeline = new XSkillTimeline();
            var sink = new RecordingSink();
            timeline.AddSink(sink);

            XSkillEventType[] types = (XSkillEventType[])Enum.GetValues(typeof(XSkillEventType));
            for (int i = 0; i < types.Length; i++)
            {
                timeline.AddEvent(types[i], 0.01f * (i + 1), types[i].ToString());
            }

            timeline.Play();
            Step(timeline, 0.2f);

            // 事件类型集合随功能扩展（当前含 CameraPostEffect 共 14 类），此处只需覆盖全部枚举值
            Check(types.Length == 14, "事件类型共 14 类，实际 " + types.Length);
            bool all = true;
            for (int i = 0; i < sink.ByType.Length; i++)
            {
                if (sink.ByType[i] != 1) all = false;
            }
            Check(all, "全部事件类型各分发一次: " + sink.ByTypeText());
            Check(sink.Begins.Count == types.Length, "Sink 共收到 " + types.Length + " 次 Begin，实际 " + sink.Begins.Count);
        }

        /// <summary>取消后未触发的事件不再触发，未完成的 End 也不再回调。</summary>
        private static void TestCancelStopsEvents()
        {
            var timeline = new XSkillTimeline();
            var sink = new RecordingSink();
            int cancelled = 0;
            timeline.AddSink(sink);
            timeline.AddEvent(XSkillEventType.Fx, 0.05f, "fx").AddEvent(
                new XSkillTimelineEvent(XSkillEventType.Audio, 0.05f, "au").WithEnd(0.3f));
            timeline.AddEvent(XSkillEventType.Script, 0.5f, "late");
            timeline.OnCancelled += () => cancelled++;

            timeline.Play();
            Step(timeline, 0.06f);
            Check(sink.Begins.Count == 2, "取消前已触发 2 个 Begin，实际 " + sink.Begins.Count);

            timeline.Cancel();
            Step(timeline, 1f);

            Check(cancelled == 1, "OnCancelled 只触发一次，实际 " + cancelled);
            Check(sink.Ends.Count == 0, "取消后不再触发 End 回调，实际 " + sink.Ends.Count);
            Check(sink.Begins.Count == 2, "取消后不再触发后续 Begin，实际 " + sink.Begins.Count);
            Check(sink.Find(XSkillEventType.Script) == 0, "取消后 0.5s 的 Script 事件未触发");
        }

        /// <summary>2 倍速下时间推进翻倍。</summary>
        private static void TestSpeed()
        {
            var timeline = new XSkillTimeline();
            int fired = 0;
            timeline.AddEvent(XSkillEventType.Ja, 0.4f, "ja");
            timeline.OnEventBegin += e => fired++;
            timeline.Speed = 2f;
            timeline.Play();

            timeline.Tick(0.25f);
            Check(fired == 1, "2 倍速下 0.25s 实际推进 0.5s，触发 0.4s 事件");
            Check(Mathf.Abs(timeline.Time - 0.5f) < 0.01f, "时间轴时间约 0.5s，实际 " + timeline.Time);
        }

        /// <summary>暂停期间不推进、不触发；恢复后继续。</summary>
        private static void TestPauseResume()
        {
            var timeline = new XSkillTimeline();
            int fired = 0;
            timeline.AddEvent(XSkillEventType.QTE, 0.2f, "qte");
            timeline.OnEventBegin += e => fired++;
            timeline.Play();

            Step(timeline, 0.1f);
            timeline.Pause();
            Step(timeline, 1f);
            Check(fired == 0, "暂停期间事件不触发");
            Check(Mathf.Abs(timeline.Time - 0.1f) < 0.01f, "暂停期间时间不推进，实际 " + timeline.Time);

            timeline.Resume();
            Step(timeline, 0.15f);
            Check(fired == 1, "恢复后事件正常触发");
        }

        // ============================================================
        //  技能流程集成（P1-5：直接测试 ISkillFlow 新 Seam）
        // ============================================================

        /// <summary>段内事件随时间轴触发，且早于同刻的 Hit。</summary>
        private static void TestMachineTimelineEvents()
        {
            XSkillData data = BuildData();
            data.Segments[0].Events.Add(new XSkillTimelineEvent(XSkillEventType.Fx, 0.02f, "fx0"));
            data.Segments[0].Events.Add(new XSkillTimelineEvent(XSkillEventType.Audio, 0.1f, "hitAudio"));

            ISkillFlow flow = new SkillFlow(data);
            var sink = new RecordingSink();
            flow.AddEventSink(sink);

            var order = new List<string>();
            sink.Order = order;
            flow.OnHit += (idx, seg) => order.Add("hit");

            string reason;
            flow.TryCast(out reason);
            Step(flow, 0.06f);
            Check(sink.Find(XSkillEventType.Fx) == 1, "段内 Fx 事件已触发");
            Check(sink.Find(XSkillEventType.Audio) == 0, "判定前的 Audio 事件未提前触发");

            Step(flow, 0.06f);
            Check(sink.Find(XSkillEventType.Audio) == 1, "判定时刻 Audio 事件触发");
            string chain = string.Join(",", order.ToArray());
            Check(chain == "fx0,hitAudio,hit", "事件与命中的先后顺序正确: " + chain);
        }

        /// <summary>受击取消后，段内未触发的后续事件不再触发。</summary>
        private static void TestMachineCancelStopsEvents()
        {
            XSkillData data = BuildData();
            data.Segments[0].Events.Add(
                new XSkillTimelineEvent(XSkillEventType.Warning, 0.05f, "warn").WithEnd(0.2f));
            data.Segments[0].Events.Add(new XSkillTimelineEvent(XSkillEventType.Script, 0.2f, "script"));

            ISkillFlow flow = new SkillFlow(data);
            var sink = new RecordingSink();
            flow.AddEventSink(sink);

            string reason;
            flow.TryCast(out reason);
            Step(flow, 0.06f);
            Check(flow.Interrupt(), "默认 Cease 可被受击打断");
            Step(flow, 0.6f);

            Check(sink.Ends.Count == 0, "取消后持续事件不再回调 End，实际 " + sink.Ends.Count);
            Check(sink.Find(XSkillEventType.Script) == 0, "取消后后续 Script 事件不触发");
            Check(flow.Phase == XSkillPhase.Idle, "打断后回到 Idle");
        }

        // ============================================================
        //  Logical 窗口
        // ============================================================

        /// <summary>4 级受击响应：仅 Cease 可打断。</summary>
        private static void TestStrickenResponses()
        {
            XStrickenResponse[] responses =
            {
                XStrickenResponse.Invincible,
                XStrickenResponse.Half_Endure,
                XStrickenResponse.Cease,
                XStrickenResponse.Full_Endure,
            };

            bool[] expected = { false, false, true, false };
            for (int i = 0; i < responses.Length; i++)
            {
                XSkillData data = BuildData();
                data.Logical = new XSkillLogicalData { StrickenMask = responses[i] };
                ISkillFlow flow = new SkillFlow(data);
                string reason;
                flow.TryCast(out reason);
                Step(flow, 0.05f);

                bool interrupted = flow.Interrupt();
                Check(interrupted == expected[i], responses[i] + " 打断结果应为 " + expected[i]);
                Check(flow.StrickenMask == responses[i], "当前受击响应读取正确");
            }

            Check((int)XStrickenResponse.Invincible == 0
                  && (int)XStrickenResponse.Half_Endure == 1
                  && (int)XStrickenResponse.Cease == 2
                  && (int)XStrickenResponse.Full_Endure == 3,
                  "受击响应枚举顺序对齐原版");
        }

        /// <summary>移动/转向窗口、CanCancelAt、SuppressPlayer、关联技能、连击保留。</summary>
        private static void TestLogicalWindows()
        {
            XSkillData data = BuildData();
            data.Logical = new XSkillLogicalData
            {
                StrickenMask = XStrickenResponse.Full_Endure,
                Not_Move_At = 0.05f,
                Not_Move_End = 0.2f,
                Rotate_At = 0.05f,
                Rotate_End = 0.12f,
                CanCancelAt = 0.15f,
                SuppressPlayer = true,
                Association = true,
                Association_Skill = "Sword_Assoc",
                PreservedStrength = 3,
                PreservedEndAt = 0.3f,
                AttackOnHitDown = false,
            };

            ISkillFlow flow = new SkillFlow(data);
            string reason;
            flow.TryCast(out reason);

            Step(flow, 0.06f);
            Check(flow.IsMoveLocked, "0.06s 处于不可移动窗口");
            Check(flow.IsTurnLocked, "0.06s 处于转向控制窗口");
            Check(!flow.CanCancelNow, "CanCancelAt 之前不可取消");
            Check(flow.SuppressPlayer, "压制玩家标记生效");
            Check(flow.AssociationSkill == "Sword_Assoc", "关联技能名读取正确");
            Check(flow.PreservedStrength == 3, "保留窗口内连击强度为 3");

            Step(flow, 0.1f);
            Check(!flow.IsTurnLocked, "0.16s 已离开转向控制窗口");
            Check(flow.IsMoveLocked, "0.16s 仍在不可移动窗口");

            Step(flow, 0.1f);
            Check(!flow.IsMoveLocked, "0.26s 已离开不可移动窗口");
            Check(flow.CanCancelNow, "0.26s 已到 CanCancelAt");
            Check(flow.PreservedStrength == 3, "0.26s 仍在连击保留窗口");

            Step(flow, 0.06f);
            Check(flow.PreservedStrength == 0, "超过 PreservedEndAt 后连击强度归零");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XSkillData BuildData()
        {
            XSkillData d = XSkillData.CreateThreeStageCombo(9101, "时间轴测试", 0.5f);
            d.ComboWindow = 0.3f;
            for (int i = 0; i < d.Segments.Count; i++)
            {
                d.Segments[i].WindUp = 0.1f;
                d.Segments[i].Active = 0.05f;
                d.Segments[i].Recovery = 0.1f;
            }
            return d;
        }

        private static void Step(XSkillTimeline timeline, float seconds)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(seconds / Dt));
            for (int i = 0; i < steps; i++) timeline.Tick(Dt);
        }

        private static void Step(ISkillFlow flow, float seconds)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(seconds / Dt));
            for (int i = 0; i < steps; i++) flow.Tick(Dt);
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.8] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.8] FAIL " + label);
            }
        }

        /// <summary>记录所有事件的测试 Sink。</summary>
        private sealed class RecordingSink : XSkillEventSinkBase
        {
            public readonly List<string> Begins = new List<string>();
            public readonly List<string> Ends = new List<string>();
            public readonly int[] ByType = new int[14];

            /// <summary>可选：与状态机 OnHit 共享的顺序列表。</summary>
            public List<string> Order;

            public int Find(XSkillEventType type)
            {
                return this.ByType[(int)type];
            }

            public string ByTypeText()
            {
                return string.Join(",", new[]
                {
                    this.ByType[0].ToString(), this.ByType[1].ToString(), this.ByType[2].ToString(),
                    this.ByType[3].ToString(), this.ByType[4].ToString(), this.ByType[5].ToString(),
                    this.ByType[6].ToString(), this.ByType[7].ToString(), this.ByType[8].ToString(),
                    this.ByType[9].ToString(), this.ByType[10].ToString(), this.ByType[11].ToString(),
                    this.ByType[12].ToString(), this.ByType[13].ToString(),
                });
            }

            private void Record(XSkillTimelineEvent e, bool isEnd)
            {
                if (isEnd)
                {
                    this.Ends.Add(e.ToString());
                    return;
                }

                this.Begins.Add(e.ToString());
                if (this.Order != null) this.Order.Add(e.Key);
                int index = (int)e.Type;
                if (index >= 0 && index < this.ByType.Length) this.ByType[index]++;
            }

            public override void OnResult(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnFx(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnAudio(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnCameraEffect(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnWarning(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnCharge(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnJa(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnQTE(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnCombined(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnMob(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnChain(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnManipulation(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnScript(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
            public override void OnCameraPostEffect(XSkillTimelineEvent e, bool isEnd) { this.Record(e, isEnd); }
        }
    }
}
