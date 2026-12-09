using System.Text;

namespace NewFramework.Combat
{
    /// <summary>
    /// P2-2：Buff 统一自测（纯 C#）。
    /// 调用：NewFramework.Combat.XBuffUnifyTest.RunAll()
    /// 覆盖：来源(caster)记录、嘲讽来源解析、仇恨嘲讽优先、Context 统一施加/层数、NotifySkillCast/NotifyKill 触发。
    /// </summary>
    public static class XBuffUnifyTest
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

            TestCasterAndTaunter();
            TestEnmityTauntPriority();
            TestContextApplyAndStacks();
            TestNotifyTriggers();

            string result = "[P2-2] Buff 统一测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  用例
        // ============================================================

        /// <summary>来源记录与嘲讽来源解析（来源死亡后失效）。</summary>
        private static void TestCasterAndTaunter()
        {
            var owner = AliveEntity(1, "enemy", 1);
            var taunter = AliveEntity(0, "player", 0);
            var runtime = new XBuffRuntime(owner);

            var taunt = new XBuffData
            {
                Id = 100,
                Duration = 5f,
                States = new[] { (int)XBuffStateFlags.Taunt },
            };

            Check(runtime.Apply(taunt, taunter), "嘲讽 Buff 施加成功");
            Check(ReferenceEquals(runtime.GetBuffCaster(100), taunter), "来源(caster)记录正确");
            Check(ReferenceEquals(runtime.GetTaunter(), taunter), "嘲讽来源解析为施法者");

            taunter.ApplyDamage(9999f);
            Check(runtime.GetTaunter() == null, "嘲讽来源死亡后不再返回");

            runtime.Remove(100);
            Check(runtime.GetTaunter() == null, "移除嘲讽 Buff 后来源清空");
        }

        /// <summary>仇恨在嘲讽期间强制指向嘲讽者，清除后恢复最高威胁。</summary>
        private static void TestEnmityTauntPriority()
        {
            var a = AliveEntity(0, "a", 0);
            var b = AliveEntity(1, "b", 0);
            var taunter = AliveEntity(2, "taunter", 0);

            var enmity = new XEnmityRuntime(0, 0);
            enmity.AddThreat(a, 100f);
            enmity.AddThreat(b, 50f);
            Check(ReferenceEquals(enmity.CurrentTarget, a), "无嘲讽时取最高威胁目标");

            enmity.SetTaunter(taunter);
            Check(ReferenceEquals(enmity.CurrentTarget, taunter), "嘲讽期间强制指向嘲讽者");

            enmity.SetTaunter(null);
            Check(ReferenceEquals(enmity.CurrentTarget, a), "清除嘲讽后恢复最高威胁");

            enmity.SetTaunter(taunter);
            taunter.ApplyDamage(9999f);
            enmity.Tick(0.1f);
            Check(ReferenceEquals(enmity.CurrentTarget, a), "嘲讽者死亡后回退最高威胁");
        }

        /// <summary>Context 统一施加 Buff，层数计算唯一（AddStack 封顶）。</summary>
        private static void TestContextApplyAndStacks()
        {
            var entity = AliveEntity(1, "player", 0);
            var ctx = CombatContext.Create(entity);

            var data = new XBuffData
            {
                Id = 200,
                Duration = 5f,
                MaxStack = 3,
                StackRule = XBuffStackRule.AddStack,
            };

            Check(ctx.ApplyBuff(data, entity), "Context 施加 Buff 成功");
            Check(ctx.GetStacks(200) == 1, "首层层数为 1");
            ctx.ApplyBuff(data, entity);
            Check(ctx.GetStacks(200) == 2, "重复施加按 AddStack 累加到 2");
            ctx.ApplyBuff(data, entity);
            ctx.ApplyBuff(data, entity);
            Check(ctx.GetStacks(200) == 3, "层数封顶 MaxStack=3");
            Check(ReferenceEquals(ctx.Buffs.GetBuffCaster(200), entity), "Context 施法来源记录正确");

            Check(ctx.RemoveBuff(200), "Context 移除 Buff 成功");
            Check(ctx.GetStacks(200) == 0, "移除后层数归零");
        }

        /// <summary>NotifySkillCast / NotifyKill 触发对应条件的 Buff。</summary>
        private static void TestNotifyTriggers()
        {
            var entity = AliveEntity(1, "player", 0);
            var victim = AliveEntity(2, "enemy", 1);
            var ctx = CombatContext.Create(entity);

            var castBuff = new XBuffData { Id = 201, Duration = 5f };
            var killBuff = new XBuffData { Id = 202, Duration = 5f };
            ctx.Buffs.BuffResolver = (id, level) =>
            {
                if (id == castBuff.Id) return castBuff;
                if (id == killBuff.Id) return killBuff;
                return null;
            };

            ctx.ApplyBuff(new XBuffData
            {
                Id = 300,
                Duration = 5f,
                TriggerCondition = (int)XBuffTriggerCondition.OnSkillCast,
                TriggerBuffId = castBuff.Id,
            }, entity);
            ctx.NotifySkillCast(1);
            Check(ctx.Buffs.HasBuff(castBuff.Id), "NotifySkillCast 触发 OnSkillCast Buff");

            ctx.ApplyBuff(new XBuffData
            {
                Id = 301,
                Duration = 5f,
                TriggerCondition = (int)XBuffTriggerCondition.OnKill,
                TriggerBuffId = killBuff.Id,
            }, entity);
            ctx.NotifyKill(victim);
            Check(ctx.Buffs.HasBuff(killBuff.Id), "NotifyKill 触发 OnKill Buff");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XCombatEntity AliveEntity(int id, string name, int team)
        {
            var entity = new XCombatEntity(id, name, team);
            entity.SetBaseAttribute(AttributeType.MaxHP, 100f);
            entity.ResetHp();
            return entity;
        }
    }
}
