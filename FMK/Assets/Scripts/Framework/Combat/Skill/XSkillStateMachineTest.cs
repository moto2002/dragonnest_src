using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.3 技能状态机场景级自测（固定步长、完全确定、不依赖场景物体）。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Combat.XSkillStateMachineTest.RunAll()
    /// 覆盖：前摇时序、连招窗口、三段指令推进、冷却拒绝/恢复、窗口超时、受击打断、霸体。
    /// </summary>
    public static class XSkillStateMachineTest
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

            TestWindUpBeforeHit();
            TestComboWindowReject();
            TestThreeStageAdvance();
            TestComboFinishAndCooldown();
            TestCooldownRejectAndRecover();
            TestWindowExpire();
            TestInterrupt();
            TestSuperArmor();
            TestDataConfig();

            bool ok = _pass == _total;
            string summary = "[P9-4.3] 技能测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.3] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  用例
        // ============================================================

        /// <summary>前摇期间不命中；前摇结束进入判定并命中。</summary>
        private static void TestWindUpBeforeHit()
        {
            XSkillStateMachine m = new XSkillStateMachine(BuildData());
            int hits = 0;
            m.OnHit += (idx, seg) => hits++;

            string reason;
            Check(m.TryCast(out reason), "起手成功: " + reason);
            Step(m, 0.06f);
            Check(hits == 0, "前摇期间不产生命中");
            Step(m, 0.06f);
            Check(hits == 1, "前摇结束后命中第 1 段");
            Check(m.SegmentIndex == 0, "命中时处于第 1 段");
            Check(m.Phase == XSkillPhase.Active, "命中后处于判定阶段");
        }

        /// <summary>前摇/判定阶段输入连招应被拒绝。</summary>
        private static void TestComboWindowReject()
        {
            XSkillStateMachine m = new XSkillStateMachine(BuildData());
            string reason;
            m.TryCast(out reason);
            Step(m, 0.05f);
            bool queued = m.TryAdvanceCombo(out reason);
            Check(!queued, "前摇阶段连招输入被拒绝");
            Check(reason != null && reason.Contains("窗口"), "拒绝原因指向窗口期");
        }

        /// <summary>三段按指令 ToJA_1_0 → ToJA_2_0 → ToJA_3_0 推进。</summary>
        private static void TestThreeStageAdvance()
        {
            XSkillStateMachine m = new XSkillStateMachine(BuildData());
            var commands = new List<string>();
            m.OnSegmentStarted += (idx, seg) => commands.Add(seg != null ? seg.Command : "null");

            string reason;
            m.TryCast(out reason);
            Step(m, 0.26f);
            Check(m.Phase == XSkillPhase.ComboWait, "第 1 段后摇结束进入连招窗口");

            Check(m.TryAdvanceCombo(out reason), "窗口内输入排队第 2 段: " + reason);
            Step(m, 0.01f);
            Check(m.SegmentIndex == 1, "已切换到第 2 段");

            Step(m, 0.26f);
            Check(m.Phase == XSkillPhase.ComboWait, "第 2 段后摇结束进入连招窗口");
            Check(m.TryAdvanceCombo(out reason), "窗口内输入排队第 3 段: " + reason);
            Step(m, 0.01f);
            Check(m.SegmentIndex == 2, "已切换到第 3 段");

            string chain = string.Join(",", commands.ToArray());
            Check(chain == "ToJA_1_0,ToJA_2_0,ToJA_3_0", "指令链正确: " + chain);
        }

        /// <summary>完整三连结束后回 Idle 并进入冷却；末段不进入连招窗口。</summary>
        private static void TestComboFinishAndCooldown()
        {
            XSkillData data = BuildData();
            XSkillStateMachine m = new XSkillStateMachine(data);
            int hits = 0;
            int finished = 0;
            m.OnHit += (idx, seg) => hits++;
            m.OnComboFinished += () => finished++;

            RunFullCombo(m);

            Check(m.Phase == XSkillPhase.Idle, "三连结束回到 Idle");
            Check(hits == 3, "三连共命中 3 次，实际 " + hits);
            Check(finished == 1, "OnComboFinished 只触发一次");
            Check(m.IsCoolingDown, "三连结束后进入冷却");
            Check(Mathf.Abs(m.CooldownRemaining - data.Cooldown) < 0.05f,
                  "冷却余量约等于配置值 " + data.Cooldown + "，实际 " + m.CooldownRemaining);
        }

        /// <summary>冷却期施法被拒绝；冷却结束后可再次起手。</summary>
        private static void TestCooldownRejectAndRecover()
        {
            XSkillData data = BuildData();
            XSkillStateMachine m = new XSkillStateMachine(data);
            RunFullCombo(m);

            string reason;
            Check(!m.TryCast(out reason), "冷却期起手被拒绝");
            Check(reason == "冷却中", "拒绝原因是冷却中，实际 " + reason);

            Step(m, data.Cooldown + 0.05f);
            Check(!m.IsCoolingDown, "冷却计时到期");
            Check(m.TryCast(out reason), "冷却结束后可以再次起手: " + reason);
        }

        /// <summary>连招窗口超时：未输入则整段结束，只命中第 1 段。</summary>
        private static void TestWindowExpire()
        {
            XSkillData data = BuildData();
            XSkillStateMachine m = new XSkillStateMachine(data);
            int hits = 0;
            m.OnHit += (idx, seg) => hits++;

            string reason;
            m.TryCast(out reason);
            Step(m, 0.26f);
            Check(m.Phase == XSkillPhase.ComboWait, "第 1 段后进入窗口");
            Step(m, data.ComboWindow + 0.05f);
            Check(m.Phase == XSkillPhase.Idle, "窗口超时回到 Idle");
            Check(hits == 1, "窗口超时只命中 1 次，实际 " + hits);
            Check(m.IsCoolingDown, "窗口超时后进入冷却");
        }

        /// <summary>受击打断：非霸体段立即回 Idle、本次无命中、进入冷却。</summary>
        private static void TestInterrupt()
        {
            XSkillData data = BuildData();
            XSkillStateMachine m = new XSkillStateMachine(data);
            int hits = 0;
            m.OnHit += (idx, seg) => hits++;

            string reason;
            m.TryCast(out reason);
            Step(m, 0.05f);
            Check(m.Interrupt(), "前摇阶段受击打断成功");
            Check(m.Phase == XSkillPhase.Idle, "打断后回到 Idle");

            Step(m, 0.2f);
            Check(hits == 0, "打断后不再产生命中");
            Check(m.IsCoolingDown, "打断后进入冷却");

            Step(m, data.Cooldown + 0.05f);
            Check(m.TryCast(out reason), "冷却结束后可重新起手: " + reason);
        }

        /// <summary>霸体段受击不打断，命中照常触发。</summary>
        private static void TestSuperArmor()
        {
            XSkillData data = BuildData();
            data.Segments[0].SuperArmor = true;
            XSkillStateMachine m = new XSkillStateMachine(data);
            int hits = 0;
            m.OnHit += (idx, seg) => hits++;

            string reason;
            m.TryCast(out reason);
            Step(m, 0.05f);
            Check(!m.Interrupt(), "霸体段受击不打断");
            Step(m, 0.06f);
            Check(hits == 1, "霸体段命中照常触发");
            Check(m.Phase == XSkillPhase.Active, "霸体段仍在判定阶段");
        }

        /// <summary>数据配置：类型、指令、段数、冷却。</summary>
        private static void TestDataConfig()
        {
            XSkillData d = XSkillData.CreateThreeStageCombo(9001, "三段连招", 1.2f);
            Check(d.SegmentCount == 3, "三段连招段数为 3");
            Check(d.Type == XSkillType.JACombo, "普攻连招类型为 JACombo");
            Check(d.Segments[0].Command == "ToJA_1_0" && d.Segments[2].Command == "ToJA_3_0",
                  "首尾指令对齐原版 JA_Command");
            Check(Mathf.Abs(d.Cooldown - 1.2f) < 0.001f, "冷却配置生效");
            Check((int)XSkillType.JACombo == 0 && (int)XSkillType.Arts == 1
                  && (int)XSkillType.Ultra == 2 && (int)XSkillType.Combined == 3,
                  "四类技能类型枚举对齐原版顺序");
            Check(d.Duration > 0f, "总时长按前后摇累加");
        }

        // ============================================================
        //  工具
        // ============================================================

        /// <summary>短时长测试数据：每段 前摇0.1 / 判定0.05 / 后摇0.1，窗口 0.3，冷却 0.5。</summary>
        private static XSkillData BuildData()
        {
            XSkillData d = XSkillData.CreateThreeStageCombo(9002, "测试三段", 0.5f);
            d.ComboWindow = 0.3f;
            for (int i = 0; i < d.Segments.Count; i++)
            {
                d.Segments[i].WindUp = 0.1f;
                d.Segments[i].Active = 0.05f;
                d.Segments[i].Recovery = 0.1f;
            }
            return d;
        }

        /// <summary>固定步长推进；每次处于后摇/窗口时输入连招，直到回 Idle 或超时。</summary>
        private static void RunFullCombo(XSkillStateMachine m)
        {
            string reason;
            m.TryCast(out reason);

            float elapsed = 0f;
            while (m.Phase != XSkillPhase.Idle && elapsed < 5f)
            {
                if (m.Phase == XSkillPhase.Recovery || m.Phase == XSkillPhase.ComboWait)
                    m.TryAdvanceCombo(out reason);
                m.Tick(Dt);
                elapsed += Dt;
            }
        }

        private static void Step(XSkillStateMachine m, float seconds)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(seconds / Dt));
            for (int i = 0; i < steps; i++) m.Tick(Dt);
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.3] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.3] FAIL " + label);
            }
        }
    }
}
