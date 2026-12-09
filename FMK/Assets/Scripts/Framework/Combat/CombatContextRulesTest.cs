using System;
using System.Text;

namespace NewFramework.Combat
{
    /// <summary>
    /// P2-4：Buff/超甲/仇恨规则自测（纯 C#，统一经 CombatContext 入口）。
    /// 调用：NewFramework.Combat.CombatContextRulesTest.RunAll()
    /// 覆盖：叠层规则、驱散、减 CD、超甲吸收/击破/恢复、仇恨累计/衰减/移除/死亡清理、嘲讽消费。
    /// </summary>
    public static class CombatContextRulesTest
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
            return Math.Abs(a - b) < 0.001f;
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            TestStackRules();
            TestDispel();
            TestReduceCooldown();
            TestSuperArmor();
            TestEnmity();
            TestTauntConsumption();

            string result = "[P2-4] Buff/超甲/仇恨规则测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  用例
        // ============================================================

        /// <summary>叠层：AddStack 累加封顶，RefreshDuration 始终 1 层。</summary>
        private static void TestStackRules()
        {
            var ctx = CombatContext.Create(AliveEntity(1));

            var add = new XBuffData { Id = 1, Duration = 5f, MaxStack = 3, StackRule = XBuffStackRule.AddStack };
            ctx.ApplyBuff(add);
            ctx.ApplyBuff(add);
            ctx.ApplyBuff(add);
            ctx.ApplyBuff(add);
            Check(ctx.GetStacks(1) == 3, "AddStack 累加封顶 MaxStack=3，实际 " + ctx.GetStacks(1));

            var refresh = new XBuffData { Id = 2, Duration = 5f, MaxStack = 3, StackRule = XBuffStackRule.RefreshDuration };
            ctx.ApplyBuff(refresh);
            ctx.ApplyBuff(refresh);
            ctx.ApplyBuff(refresh);
            Check(ctx.GetStacks(2) == 1, "RefreshDuration 只刷新不叠层，实际 " + ctx.GetStacks(2));
        }

        /// <summary>驱散：按类型与减益筛选移除，增益不受影响。</summary>
        private static void TestDispel()
        {
            var ctx = CombatContext.Create(AliveEntity(2));

            ctx.ApplyBuff(new XBuffData { Id = 301, Duration = 10f, IsDebuff = true, ClearType = 1 });
            ctx.ApplyBuff(new XBuffData { Id = 302, Duration = 10f });
            Check(ctx.Buffs.Dispel(1) == 1, "按 ClearType 驱散 1 条");
            Check(!ctx.Buffs.HasBuff(301) && ctx.Buffs.HasBuff(302), "驱散命中减益、保留增益");

            ctx.ApplyBuff(new XBuffData { Id = 303, Duration = 10f, IsDebuff = true });
            Check(ctx.Buffs.DispelDebuffs() == 1, "驱散全部减益 1 条");
            Check(ctx.Buffs.HasBuff(302), "增益仍在");
        }

        /// <summary>减 CD：全技能 Buff 与限定技能 Buff 的过滤/叠加。</summary>
        private static void TestReduceCooldown()
        {
            var ctx = CombatContext.Create(AliveEntity(3));

            ctx.ApplyBuff(new XBuffData { Id = 401, Duration = 10f, ReduceSkillCdSeconds = 0.25f });
            ctx.ApplyBuff(new XBuffData
            {
                Id = 402, Duration = 10f, ReduceSkillCdSeconds = 0.5f, ReduceSkillCdId = 2002,
            });

            Check(Near(ctx.Buffs.GetReduceSkillCdSeconds(1001), 0.25f), "技能 1001 只吃全技能减 CD");
            Check(Near(ctx.Buffs.GetReduceSkillCdSeconds(2002), 0.75f), "技能 2002 叠加限定减 CD");
            Check(Near(ctx.Buffs.GetReduceSkillCdSeconds(0), 0.75f), "skillId=0 视为全部技能");
        }

        /// <summary>超甲：吸收→击破→破甲窗口结束恢复→按间隔回复。</summary>
        private static void TestSuperArmor()
        {
            var entity = AliveEntity(4);
            var armor = new XSuperArmorRuntime();
            armor.Configure(new XEntityStatisticsEx
            {
                MaxSuperArmor = 50,
                SuperArmorRecoveryMax = 50,
                SuperArmorRecoveryValue = 10f,
                SuperArmorRecoveryInterval = 1f,
                BrokenDuration = 0.5f,
            });

            var ctx = new CombatContext(entity, new XBuffRuntime(entity), armor, new XEnmityRuntime());

            XSuperArmorHitResult first = ctx.SuperArmor.Absorb(30f);
            Check(!first.Broken && Near(ctx.SuperArmor.Current, 20f), "吸收 30 后剩余 20");

            XSuperArmorHitResult second = ctx.SuperArmor.Absorb(30f);
            Check(second.Broken && second.JustBroken && ctx.SuperArmor.IsBroken, "再受 30 击破超甲");
            Check(ctx.SuperArmor.BrokenCount == 1, "击破计数 1");

            ctx.Tick(0.6f);
            Check(!ctx.SuperArmor.IsBroken && ctx.SuperArmor.RecoveredCount == 1, "破甲窗口结束后恢复");

            ctx.Tick(2f);
            Check(ctx.SuperArmor.Current > 0f, "恢复期按间隔回填超甲，实际 " + ctx.SuperArmor.Current);
        }

        /// <summary>仇恨：累计取最高、衰减、移除、死亡清理。</summary>
        private static void TestEnmity()
        {
            var a = AliveEntity(10);
            var b = AliveEntity(11);
            var enmity = new XEnmityRuntime(0, 0, 0.5f);

            enmity.AddThreat(a, 100f);
            enmity.AddThreat(b, 60f);
            Check(ReferenceEquals(enmity.CurrentTarget, a), "仇恨最高者为当前目标");

            float before = enmity.GetThreat(a);
            enmity.Tick(1f);
            Check(enmity.GetThreat(a) < before, "仇恨按每秒比例衰减");

            enmity.Remove(a);
            Check(ReferenceEquals(enmity.CurrentTarget, b), "移除最高仇恨后切换目标");

            b.ApplyDamage(9999f);
            enmity.Tick(0.1f);
            Check(enmity.CurrentTarget == null, "目标死亡后仇恨清理");
        }

        /// <summary>嘲讽：Context.Taunter → 仇恨强制目标；解除后回退最高仇恨。</summary>
        private static void TestTauntConsumption()
        {
            var enemy = AliveEntity(20);
            var taunter = AliveEntity(21);
            var other = AliveEntity(22);

            var enmity = new XEnmityRuntime();
            enmity.AddThreat(other, 999f);
            var ctx = CombatContext.Create(enemy, null, null, enmity);

            ctx.ApplyBuff(new XBuffData
            {
                Id = 500, Duration = 5f, States = new[] { (int)XBuffStateFlags.Taunt },
            }, taunter);

            Check(ReferenceEquals(ctx.Taunter, taunter), "Context 解析嘲讽来源");
            enmity.SetTaunter(ctx.Taunter);
            Check(ReferenceEquals(enmity.CurrentTarget, taunter), "嘲讽期间强制指向嘲讽者");

            ctx.RemoveBuff(500);
            enmity.SetTaunter(ctx.Taunter);
            Check(ReferenceEquals(enmity.CurrentTarget, other), "解除嘲讽后回退最高仇恨");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XCombatEntity AliveEntity(int id)
        {
            var entity = new XCombatEntity(id, "entity_" + id, 0);
            entity.SetBaseAttribute(AttributeType.MaxHP, 100f);
            entity.ResetHp();
            return entity;
        }
    }
}
