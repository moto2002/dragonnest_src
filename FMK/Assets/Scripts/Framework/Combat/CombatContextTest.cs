using System;
using System.Text;

namespace NewFramework.Combat
{
    /// <summary>
    /// P2-1：CombatContext 自测（纯 C#）。
    /// 调用：NewFramework.Combat.CombatContextTest.RunAll()
    /// 覆盖：既有运行时装配共享、Create 默认装配、状态位/技能流程引用、实体持有、Tick 冒烟。
    /// </summary>
    public static class CombatContextTest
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

            TestAssemblySharesInstances();
            TestCreateDefaults();
            TestStateAndSkillFlow();
            TestEntityOwnsContext();
            TestNullEntityRejected();

            string result = "[P2-1] CombatContext 测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  用例
        // ============================================================

        /// <summary>用既有运行时装配时共享同一实例（不重建，避免状态分叉）。</summary>
        private static void TestAssemblySharesInstances()
        {
            var entity = new XCombatEntity(1, "player", 0);
            var buffs = new XBuffRuntime(entity);
            var armor = new XSuperArmorRuntime();
            var enmity = new XEnmityRuntime(10, 1);

            var ctx = new CombatContext(entity, buffs, armor, enmity);

            Check(ReferenceEquals(ctx.Entity, entity), "装配：Entity 引用一致");
            Check(ReferenceEquals(ctx.Buffs, buffs), "装配：Buffs 共享同一实例");
            Check(ReferenceEquals(ctx.SuperArmor, armor), "装配：SuperArmor 共享同一实例");
            Check(ReferenceEquals(ctx.Enmity, enmity), "装配：Enmity 共享同一实例");
            Check(ReferenceEquals(ctx.State, buffs.State), "装配：State 取自 Buffs");
        }

        /// <summary>Create 默认新建 Buff 运行时并绑定 Owner。</summary>
        private static void TestCreateDefaults()
        {
            var entity = new XCombatEntity(2, "enemy", 1);
            var armor = new XSuperArmorRuntime();
            var enmity = new XEnmityRuntime(10, 1);

            var ctx = CombatContext.Create(entity, null, armor, enmity);

            Check(ctx.Buffs != null && ReferenceEquals(ctx.Buffs.Owner, entity), "Create：Buffs 绑定 Owner");
            Check(ReferenceEquals(ctx.SuperArmor, armor) && ReferenceEquals(ctx.Enmity, enmity), "Create：保留传入运行时");
            Check(ctx.State != null, "Create：State 可用");
        }

        /// <summary>状态位与当前技能流程引用可读写。</summary>
        private static void TestStateAndSkillFlow()
        {
            var entity = new XCombatEntity(3, "enemy", 1);
            var ctx = CombatContext.Create(entity);
            Check(ctx.SkillFlow == null, "流程引用：初始为 null");

            var flow = new SkillFlow(XSkillData.CreateThreeStageCombo(1, "ctx", 0.5f));
            ctx.SkillFlow = flow;
            Check(ReferenceEquals(ctx.SkillFlow, flow) && ctx.SkillFlow.IsCasting == false, "流程引用：可写入并读取");

            ctx.Tick(0.1f); // Buff/超甲/仇恨推进冒烟（不应抛异常）
            Check(true, "Tick：上下文推进不抛异常");
        }

        /// <summary>实体持有 Context 引用。</summary>
        private static void TestEntityOwnsContext()
        {
            var entity = new XCombatEntity(4, "enemy", 1);
            Check(entity.Context == null, "实体：默认未装配 Context");

            var ctx = CombatContext.Create(entity);
            entity.Context = ctx;
            Check(ReferenceEquals(entity.Context, ctx), "实体：Context 装配后可读回");
        }

        /// <summary>空实体显式拒绝。</summary>
        private static void TestNullEntityRejected()
        {
            bool ctorThrew = false;
            try { new CombatContext(null, null); }
            catch (ArgumentNullException) { ctorThrew = true; }
            Check(ctorThrew, "空实体：构造器抛 ArgumentNullException");

            bool createThrew = false;
            try { CombatContext.Create(null); }
            catch (ArgumentNullException) { createThrew = true; }
            Check(createThrew, "空实体：Create 抛 ArgumentNullException");
        }
    }
}
