using System;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.4 Buff / 属性修正 / 伤害结算自测（纯 C#、固定时间、随机源注入）。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Combat.XBuffCombatTest.RunAll()
    /// 覆盖：增删、层数、封顶、刷新、到期回滚、独立实例、叠加顺序、
    ///       伤害基线、加攻 Buff 提升、到期回滚、增伤/减伤、暴击、防御链路。
    /// </summary>
    public static class XBuffCombatTest
    {
        private static int _pass;
        private static int _total;
        private static readonly System.Collections.Generic.List<string> _failures =
            new System.Collections.Generic.List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestApplyAndPercent();
            TestRefreshDuration();
            TestAddStackAndCap();
            TestExpireRollback();
            TestIndependentStacks();
            TestRemoveAndEvents();
            TestMultiBuffOrder();
            TestDamageBaseline();
            TestDamageWithAttackBuffs();
            TestDamageAfterBuffExpire();
            TestDamageAmpAndReduce();
            TestCriticalChain();
            TestDefenseChain();

            bool ok = _pass == _total;
            string summary = "[P9-4.4] Buff/伤害测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.4] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  Buff 基础
        // ============================================================

        private static void TestApplyAndPercent()
        {
            XAttributes attrs = NewAttacker();
            var buffs = new XBuffContainer(attrs);
            XBuffData buff = XBuffData.Create(1, "攻击+20%", 5f,
                AttributeType.PhysicalAttack, 0.2f, true);

            Check(buffs.Apply(buff), "百分比 Buff 施加成功");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 120f), "百分比修正生效: 100 → 120");
            Check(buffs.GetStacks(1) == 1, "施加后层数为 1");
            Check(buffs.Count == 1, "容器条目数为 1");
        }

        private static void TestRefreshDuration()
        {
            XAttributes attrs = NewAttacker();
            var buffs = new XBuffContainer(attrs);
            XBuffData buff = XBuffData.Create(2, "攻击+20%", 5f,
                AttributeType.PhysicalAttack, 0.2f, true);

            buffs.Apply(buff);
            buffs.Tick(3f);
            Check(Near(buffs.GetRemaining(2), 2f), "3 秒后剩余 2 秒");

            buffs.Apply(buff);
            Check(Near(buffs.GetRemaining(2), 5f), "RefreshDuration 重复施加刷新持续时间");
            Check(buffs.GetStacks(2) == 1, "RefreshDuration 保持 1 层");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 120f), "刷新不重复叠加属性");
        }

        private static void TestAddStackAndCap()
        {
            XAttributes attrs = NewAttacker();
            var buffs = new XBuffContainer(attrs);
            XBuffData buff = XBuffData.Create(3, "攻击+10", 5f,
                AttributeType.PhysicalAttack, 10f, false);
            buff.StackRule = XBuffStackRule.AddStack;
            buff.MaxStack = 3;

            buffs.Apply(buff);
            buffs.Apply(buff);
            Check(buffs.GetStacks(3) == 2, "AddStack 两层");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 120f), "两层 +10 生效: 100 → 120");

            buffs.Apply(buff);
            Check(buffs.GetStacks(3) == 3, "AddStack 三层");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 130f), "三层 +10 生效: 100 → 130");

            buffs.Apply(buff);
            Check(buffs.GetStacks(3) == 3, "超过 MaxStack 不再加层");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 130f), "封顶后属性不再提升");
        }

        private static void TestExpireRollback()
        {
            XAttributes attrs = NewAttacker();
            var buffs = new XBuffContainer(attrs);
            XBuffData buff = XBuffData.Create(4, "攻击+50", 5f,
                AttributeType.PhysicalAttack, 50f, false);

            buffs.Apply(buff);
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 150f), "生效期间攻击 150");

            buffs.Tick(4.9f);
            Check(buffs.HasBuff(4), "未到期仍存在");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 150f), "未到期属性维持");

            buffs.Tick(0.2f);
            Check(!buffs.HasBuff(4), "到期自动移除");
            Check(buffs.Count == 0, "到期后容器为空");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 100f), "到期属性精确回滚到 100");
        }

        private static void TestIndependentStacks()
        {
            XAttributes attrs = NewAttacker();
            var buffs = new XBuffContainer(attrs);
            XBuffData buff = XBuffData.Create(5, "攻击+10(独立)", 2f,
                AttributeType.PhysicalAttack, 10f, false);
            buff.StackRule = XBuffStackRule.Independent;
            buff.MaxStack = 3;

            buffs.Apply(buff);
            Check(buffs.Count == 1 && Near(attrs.GetFinal(AttributeType.PhysicalAttack), 110f),
                  "独立实例第 1 层");

            buffs.Tick(1f);
            buffs.Apply(buff);
            Check(buffs.Count == 2 && Near(attrs.GetFinal(AttributeType.PhysicalAttack), 120f),
                  "独立实例第 2 层（各自计时）");

            buffs.Tick(1.1f);
            Check(buffs.Count == 1, "第一实例到期移除");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 110f), "部分回滚到 110");

            buffs.Tick(1f);
            Check(buffs.Count == 0, "第二实例到期移除");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 100f), "全部回滚到 100");
        }

        private static void TestRemoveAndEvents()
        {
            XAttributes attrs = NewAttacker();
            var buffs = new XBuffContainer(attrs);
            int added = 0, changed = 0, removed = 0;
            buffs.OnBuffAdded += (d, s) => added++;
            buffs.OnBuffChanged += (d, s) => changed++;
            buffs.OnBuffRemoved += d => removed++;

            XBuffData buff = XBuffData.Create(6, "攻击+20", 5f,
                AttributeType.PhysicalAttack, 20f, false);
            buffs.Apply(buff);
            Check(added == 1, "OnBuffAdded 触发一次");

            buffs.Apply(buff);
            Check(changed == 1, "重复施加触发 OnBuffChanged");

            Check(buffs.Remove(6), "Remove 返回成功");
            Check(removed == 1, "OnBuffRemoved 触发一次");
            Check(Near(attrs.GetFinal(AttributeType.PhysicalAttack), 100f), "手动移除后属性回滚");
            Check(!buffs.Remove(6), "重复移除返回 false");
        }

        private static void TestMultiBuffOrder()
        {
            // 定义：(基础 + Σ加法) × (1 + Σ百分比)，与施加顺序无关
            XAttributes a1 = NewAttacker();
            var c1 = new XBuffContainer(a1);
            c1.Apply(XBuffData.Create(10, "加法+50", 5f, AttributeType.PhysicalAttack, 50f, false));
            c1.Apply(XBuffData.Create(11, "百分比+20%", 5f, AttributeType.PhysicalAttack, 0.2f, true));

            XAttributes a2 = NewAttacker();
            var c2 = new XBuffContainer(a2);
            c2.Apply(XBuffData.Create(11, "百分比+20%", 5f, AttributeType.PhysicalAttack, 0.2f, true));
            c2.Apply(XBuffData.Create(10, "加法+50", 5f, AttributeType.PhysicalAttack, 50f, false));

            float v1 = a1.GetFinal(AttributeType.PhysicalAttack);
            float v2 = a2.GetFinal(AttributeType.PhysicalAttack);
            Check(Near(v1, 180f), "先加法后百分比结果为 180");
            Check(Near(v2, 180f), "先百分比后加法结果同为 180");
            Check(Near(v1, v2), "两种叠加顺序结果一致");
        }

        // ============================================================
        //  伤害结算
        // ============================================================

        private static void TestDamageBaseline()
        {
            DamageCalculator calc = NewCalculator(() => 1f);
            DamageResult r = Calc(calc, NewAttacker(), NewDefender(100f));
            Check(Near(r.RawDamage, 100f), "基础伤害 Raw=100");
            Check(Near(r.DefenseReduction, 0.5f), "防御减伤 100/(100+100)=0.5");
            Check(Near(r.Damage, 50f), "基线伤害 50");
            Check(!r.IsCritical, "随机源 1 不暴击");
        }

        private static void TestDamageWithAttackBuffs()
        {
            DamageCalculator calc = NewCalculator(() => 1f);
            XAttributes attacker = NewAttacker();
            XAttributes defender = NewDefender(100f);
            var buffs = new XBuffContainer(attacker);

            XBuffData percent = XBuffData.Create(20, "攻击+20%", 5f,
                AttributeType.PhysicalAttack, 0.2f, true);
            buffs.Apply(percent);
            Check(Near(Calc(calc, attacker, defender).Damage, 60f), "+20% 攻击后伤害 50 → 60");

            buffs.Clear();
            buffs.Apply(XBuffData.Create(21, "攻击+50", 5f,
                AttributeType.PhysicalAttack, 50f, false));
            Check(Near(Calc(calc, attacker, defender).Damage, 75f), "+50 攻击后伤害 50 → 75");

            buffs.Apply(percent);
            Check(Near(Calc(calc, attacker, defender).Damage, 90f),
                  "加法+百分比同时生效: (100+50)×1.2×0.5=90");

            buffs.Clear();
            Check(Near(Calc(calc, attacker, defender).Damage, 50f), "清空 Buff 后回到 50");
        }

        private static void TestDamageAfterBuffExpire()
        {
            DamageCalculator calc = NewCalculator(() => 1f);
            XAttributes attacker = NewAttacker();
            XAttributes defender = NewDefender(100f);
            var buffs = new XBuffContainer(attacker);

            buffs.Apply(XBuffData.Create(22, "攻击+20%", 2f,
                AttributeType.PhysicalAttack, 0.2f, true));
            Check(Near(Calc(calc, attacker, defender).Damage, 60f), "Buff 期间伤害 60");

            buffs.Tick(2.1f);
            Check(Near(Calc(calc, attacker, defender).Damage, 50f), "Buff 到期后伤害回滚到 50");
            Check(Near(attacker.GetFinal(AttributeType.PhysicalAttack), 100f),
                  "到期后攻击属性回滚到 100");
        }

        private static void TestDamageAmpAndReduce()
        {
            DamageCalculator calc = NewCalculator(() => 1f);
            XAttributes attacker = NewAttacker();
            XAttributes defender = NewDefender(100f);
            var attackerBuffs = new XBuffContainer(attacker);
            var defenderBuffs = new XBuffContainer(defender);

            attackerBuffs.Apply(XBuffData.Create(23, "增伤+30%", 5f,
                AttributeType.FinalDamageRate, 0.3f, false));
            Check(Near(Calc(calc, attacker, defender).Damage, 65f), "增伤 30%: 50 → 65");
            attackerBuffs.Clear();

            defenderBuffs.Apply(XBuffData.Create(24, "减伤+20%", 5f,
                AttributeType.FinalDamageReduce, 0.2f, false));
            Check(Near(Calc(calc, attacker, defender).Damage, 40f), "减伤 20%: 50 → 40");
        }

        private static void TestCriticalChain()
        {
            XAttributes attacker = NewAttacker();
            attacker.SetBase(AttributeType.Critical, 100f);
            attacker.SetBase(AttributeType.CriticalDamage, 0.5f);
            XAttributes defender = NewDefender(100f);

            DamageCalculator critCalc = NewCalculator(() => 0f);
            DamageResult crit = Calc(critCalc, attacker, defender);
            Check(Near(crit.CriticalChance, 0.5f), "暴击率 100/(100+100)=0.5");
            Check(crit.IsCritical, "随机源 0 触发暴击");
            Check(Near(crit.CriticalMultiplier, 1.5f), "暴击倍率 1 + 0.5 = 1.5");
            Check(Near(crit.Damage, 75f), "暴击伤害 50×1.5=75");

            DamageCalculator noCritCalc = NewCalculator(() => 1f);
            DamageResult noCrit = Calc(noCritCalc, attacker, defender);
            Check(!noCrit.IsCritical, "随机源 1 不暴击");
            Check(Near(noCrit.Damage, 50f), "不暴击伤害 50");
        }

        private static void TestDefenseChain()
        {
            DamageCalculator calc = NewCalculator(() => 1f);
            DamageResult low = Calc(calc, NewAttacker(), NewDefender(100f));
            DamageResult high = Calc(calc, NewAttacker(), NewDefender(300f));

            Check(Near(high.DefenseReduction, 0.75f), "防御 300 减伤 300/(300+100)=0.75");
            Check(Near(high.Damage, 25f), "高防御伤害 25");
            Check(high.Damage < low.Damage, "防御越高伤害越低");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XAttributes NewAttacker()
        {
            var attrs = new XAttributes();
            attrs.SetBase(AttributeType.PhysicalAttack, 100f);
            return attrs;
        }

        private static XAttributes NewDefender(float defense)
        {
            var attrs = new XAttributes();
            attrs.SetBase(AttributeType.PhysicalDefense, defense);
            return attrs;
        }

        private static DamageCalculator NewCalculator(Func<float> random01)
        {
            var calc = new DamageCalculator { Random01 = random01 };
            calc.SetLevelParam(new CombatParamTable.RowData
            {
                PlayerLevel = 1,
                PhysicalDef = 100,
                MagicDef = 100,
            });
            return calc;
        }

        private static DamageResult Calc(DamageCalculator calc, XAttributes attacker, XAttributes defender)
        {
            return calc.Calculate(new DamageInput
            {
                Attacker = attacker,
                Defender = defender,
                AttackerLevel = 1,
                SkillRate = 1f,
            });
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
                XDebug.singleton.AddLog("[P9-4.4] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.4] FAIL " + label);
            }
        }
    }
}
