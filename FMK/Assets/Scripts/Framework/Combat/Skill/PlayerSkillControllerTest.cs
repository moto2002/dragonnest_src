using System.Collections.Generic;
using NewFramework.Core;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// S1 技能运行时自测（纯逻辑、固定步长、不依赖场景）。
    /// 调用：execute_code → NewFramework.Combat.PlayerSkillControllerTest.RunAll()
    /// </summary>
    public static class PlayerSkillControllerTest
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

            TestSlotsAndEmpty();
            TestCooldown();
            TestBusyAndBuffer();
            TestBufferExpire();
            TestTimeCancel();
            TestEarlyReplace();
            TestSuperArmor();
            TestMoveLock();
            TestCombo();

            bool ok = _pass == _total;
            string summary = "[S1] 技能运行时测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[S1] 失败: " + _failures[i]);
            return summary;
        }

        private static void TestSlotsAndEmpty()
        {
            var c = Build(Entry("a", XSkillType.Arts, 0.1f, 0.1f, 0.1f, 1f, 0, XStrickenResponse.Cease, 0f));
            Check(c.TryCastSlot(1, out var r1) == false && r1 == XSkillCastReject.EmptySlot, "空槽拒绝 EmptySlot");
            Check(c.TryCastSlot(0, out var r0) && r0 == XSkillCastReject.Ok, "有效槽释放成功");
        }

        private static void TestCooldown()
        {
            var c = Build(Entry("a", XSkillType.Arts, 0.05f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f));
            Check(c.TryCastSlot(0, out _), "释放成功");
            Step(c, 0.3f);
            Check(c.TryCastSlot(0, out var r) == false && r == XSkillCastReject.CoolingDown, "冷却中拒绝 CoolingDown");
            Check(c.CooldownRemaining(0) > 0f, "冷却剩余>0");
            Step(c, 1.1f);
            Check(c.TryCastSlot(0, out _), "冷却结束可再放");
        }

        private static void TestBusyAndBuffer()
        {
            var a = Entry("a", XSkillType.Arts, 0.1f, 0.1f, 0.3f, 1f, 0, XStrickenResponse.Cease, 0f);
            var b = Entry("b", XSkillType.Arts, 0.05f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c = Build(a, b);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.25f);
            Check(c.TryCastSlot(1, out var r) == false && r == XSkillCastReject.Busy, "后摇不可取消 → Busy");
            Step(c, 0.3f);
            Check(c.ActiveRuntime != null && c.ActiveRuntime.Data.Name == "b", "施法结束自动释放缓冲槽");
        }

        private static void TestBufferExpire()
        {
            var a = Entry("a", XSkillType.Arts, 0.1f, 0.1f, 2f, 1f, 0, XStrickenResponse.Cease, 0f);
            var b = Entry("b", XSkillType.Arts, 0.05f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c = Build(a, b);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.25f);
            c.TryCastSlot(1, out _);          // 入缓冲，0.25s 后过期
            Step(c, 2.1f);                    // A 总时长 2.2s，缓冲已过期
            Check(c.ActiveRuntime == null, "缓冲 0.25s 过期后不释放");
        }

        private static void TestTimeCancel()
        {
            var a = Entry("a", XSkillType.Arts, 0.2f, 0.1f, 0.5f, 1f, 0, XStrickenResponse.Cease, 0.1f);
            var b = Entry("b", XSkillType.Arts, 0.1f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c = Build(a, b);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.15f);
            Check(c.TryCastSlot(1, out _) && c.ActiveRuntime.Data.Name == "b", "CanCancelAt 后换槽成功");
            Check(c.CooldownRemaining(0) > 0f, "时间取消后旧技能进 CD");
        }

        private static void TestEarlyReplace()
        {
            var a = Entry("a", XSkillType.Arts, 0.2f, 0.1f, 0.5f, 1f, 2, XStrickenResponse.Cease, 0f);
            var b = Entry("b", XSkillType.Arts, 0.1f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c = Build(a, b);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.05f);
            Check(c.TryCastSlot(1, out _) && c.ActiveRuntime.Data.Name == "b", "CanReplacedby 命中前摇替换");
            Check(c.CooldownRemaining(0) <= 0f, "前摇替换不进 CD");
        }

        private static void TestSuperArmor()
        {
            var a = Entry("a", XSkillType.Arts, 0.2f, 0.1f, 0.5f, 1f, 0, XStrickenResponse.Full_Endure, 0f);
            var c = Build(a);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.05f);
            c.NotifyPlayerHit();
            Check(c.ActiveRuntime != null, "Full_Endure 受击不打断");

            var b = Entry("b", XSkillType.Arts, 0.2f, 0.1f, 0.5f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c2 = Build(b);
            Check(c2.TryCastSlot(0, out _), "B 释放");
            Step(c2, 0.05f);
            c2.NotifyPlayerHit();
            Check(c2.ActiveRuntime == null, "Cease 受击打断");
            Check(c2.CooldownRemaining(0) > 0f, "打断后进 CD");
        }

        private static void TestMoveLock()
        {
            var e = Entry("a", XSkillType.Arts, 0.1f, 0.1f, 0.3f, 1f, 0, XStrickenResponse.Cease, 0f);
            e.Data.Logical.Not_Move_At = 0f;
            e.Data.Logical.Not_Move_End = 0.3f;
            var c = Build(e);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.1f);
            Check(c.IsMoveLocked, "技能窗口内移动锁定");
            Step(c, 0.3f);
            Check(!c.IsMoveLocked, "窗口结束后解除移动锁定");
        }

        private static void TestCombo()
        {
            var a = Entry("a", XSkillType.JACombo, 0.1f, 0.05f, 0.1f, 5f, 0, XStrickenResponse.Cease, 0f, 3);
            var c = Build(a);
            Check(c.TryAttackInput(null, out _), "普攻起手");
            Step(c, 0.2f);                                          // 第 1 段后摇
            Check(c.TryAttackInput(null, out _), "连招输入推进");
            Step(c, 0.1f);
            Check(c.ActiveMachine != null && c.ActiveMachine.SegmentIndex == 1, "推进到第 2 段");
            Step(c, 2.0f);                                          // 连招窗口超时 → 整段结束
            Check(c.ActiveRuntime == null && c.CooldownRemaining(0) > 0f, "整段结束进入冷却");
        }

        // ============================================================
        //  辅助
        // ============================================================

        private static PlayerSkillController Build(params SkillEntry[] entries)
        {
            var slots = new SkillEntry[6];
            for (int i = 0; i < entries.Length && i < 6; i++) slots[i] = entries[i];
            var c = new PlayerSkillController();
            c.Bind(slots);
            return c;
        }

        private static SkillEntry Entry(string id, XSkillType type, float windUp, float active, float recovery,
            float cd, int replacedBy, XStrickenResponse mask, float cancelAt, int segments = 1)
        {
            var data = new XSkillData
            {
                Name = id,
                Type = type,
                Cooldown = cd,
                ComboWindow = 0.5f,
                Logical = new XSkillLogicalData
                {
                    StrickenMask = mask,
                    CanReplacedby = replacedBy,
                    CanCancelAt = cancelAt,
                },
            };
            for (int i = 0; i < segments; i++)
            {
                data.Segments.Add(new XSkillSegment
                {
                    Command = "ToJA_" + (i + 1) + "_0",
                    OverrideKey = new string('A', i + 1),
                    WindUp = windUp,
                    Active = active,
                    Recovery = recovery,
                    DamageRate = 1f,
                    Range = 2f,
                });
            }
            return new SkillEntry
            {
                SkillId = id,
                ClassTag = 1,
                Category = type == XSkillType.JACombo ? SkillCategory.Combo : SkillCategory.Arts,
                DisplayName = id,
                CoolDown = cd,
                Rate = 1f,
                Data = data,
            };
        }

        private static void Step(PlayerSkillController c, float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / Dt);
            for (int i = 0; i < steps; i++) c.Tick(Dt);
        }

        private static void Check(bool ok, string what)
        {
            _total++;
            if (ok) _pass++;
            else _failures.Add(what);
        }
    }
}
