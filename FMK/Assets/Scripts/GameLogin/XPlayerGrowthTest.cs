using GameLogin;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>调用：execute_code → NewFramework.Combat.XPlayerGrowthTest.RunAll()</summary>
    public static class XPlayerGrowthTest
    {
        private static int _pass;
        private static int _fail;

        public static string RunAll()
        {
            _pass = 0;
            _fail = 0;
            TestLoadAndBaseline();
            TestCurve();
            TestTier();
            TestProfession();
            TestProgression();
            TestPersistence();
            TestRateCurve();
            TestMana();
            return "[S3] 数值成长测试 PASS " + _pass + "/" + (_pass + _fail)
                   + (_fail > 0 ? " FAIL " + _fail : string.Empty);
        }

        private static void Check(bool ok, string name)
        {
            if (ok) _pass++;
            else { _fail++; Debug.LogError("[S3][FAIL] " + name); }
        }

        private static void TestLoadAndBaseline()
        {
            var growth = new XPlayerGrowth();
            Check(growth.Load(), "4 张真实表加载成功");
            Check(growth.LevelRows == 100, "playerlevel 100 行");
            Check(growth.GrowthRows == 35, "professiongrowthpercent 35 行");
            Check(growth.ConvertRows == 20, "professionconversionparameter 20 行");
            Check(growth.CombatRows == 100, "combatparamlist 100 行");

            var v = growth.Evaluate(1, 10);
            Check(Mathf.Abs(v.MaxHP - 1000f) < 0.5f, "战士10级 MaxHP=1000");
            Check(Mathf.Abs(v.PhysicalAttack - 34f) < 0.01f, "战士10级 PhysicalAttack=34");
            Check(Mathf.Abs(v.MaxMP - 300f) < 0.5f, "战士10级 MaxMP=300");
            Check(v.Critical > 0f && v.CriticalDamage > 0f, "战士10级暴击/暴伤非零");
        }

        private static void TestCurve()
        {
            var growth = new XPlayerGrowth();
            growth.Load();
            float hp1 = growth.Evaluate(1, 1).MaxHP;
            float hp100 = growth.Evaluate(1, 100).MaxHP;
            // 1 级基础值 200，10 级 488 → 0.41 倍
            Check(Mathf.Abs(hp1 / 1000f - 200f / 488f) < 0.005f, "1级 ≈0.41×");
            // 100 级进入 Trans2 档：基础值 6560 → 13.44 倍
            Check(Mathf.Abs(hp100 / 1000f - 6560f / 488f) < 0.02f, "100级 ≈13.4×（转职档）");
        }

        private static void TestTier()
        {
            var growth = new XPlayerGrowth();
            growth.Load();
            Check(growth.BaseAttr(14) == 616f, "14级 InitialAttr=616");
            Check(growth.BaseAttr(15) == 800f, "15级 Trans1Attr=800");
            Check(growth.BaseAttr(50) == 2560f, "50级 Trans2Attr=2560");
        }

        private static void TestProfession()
        {
            var growth = new XPlayerGrowth();
            growth.Load();
            var warrior = growth.Evaluate(1, 10);
            var mage = growth.Evaluate(3, 10);
            Check(warrior.PhysicalAttack > warrior.MagicAttack, "战士物攻>魔攻");
            Check(mage.MagicAttack > mage.PhysicalAttack, "法师魔攻>物攻");
            Check(Mathf.Abs(mage.PhysicalAttack - 34f) < 0.01f, "法师物攻同样锚定 34");
        }

        private static void TestProgression()
        {
            var growth = new XPlayerGrowth();
            growth.Load();

            var p = new XPlayerProgression();
            Check(p.Init(growth, 1, 10, 0L), "Progression 初始化");
            Check(p.Level == 10 && p.ExpToNext == 1600L, "10级下一级需 1600");

            Check(p.AddExp(1600L) == 1 && p.Level == 11, "加 1600 升到 11 级");
            Check(p.AddExp(1760L) == 1 && p.Level == 12, "再加 1760 升到 12 级");

            var multi = new XPlayerProgression();
            multi.Init(growth, 1, 10, 0L);
            Check(multi.AddExp(1600L + 1760L) == 2 && multi.Level == 12, "一次跨 2 级");

            var capped = new XPlayerProgression();
            capped.Init(growth, 1, 100, 0L);
            Check(capped.AddExp(99999999L) == 0 && capped.Level == 100, "100 级封顶");
        }

        private static void TestPersistence()
        {
            int oldLevel = PlayerSession.SavedLevel;
            long oldExp = PlayerSession.SavedExp;
            PlayerSession.SetProgress(12, 345L);
            Check(PlayerSession.SavedLevel == 12 && PlayerSession.SavedExp == 345L, "进度持久化读回");
            PlayerSession.SetProgress(oldLevel, oldExp);
        }

        private static void TestRateCurve()
        {
            Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Combo, 0, 0f), 1f), "Combo 第1段 1.0");
            Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Combo, 2, 0f), 1.3f), "Combo 第3段 1.3");
            Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Arts, 0, 2f), 2f), "Arts 2.0");
            Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Buff, 0, 2f), 0f), "Buff 0");
            Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Arts, 0, 2f, 2), 2.16f), "2级 +8%");
        }

        private static void TestMana()
        {
            var pool = new XManaPool();
            pool.SetMax(300f, true);
            Check(Mathf.Approximately(pool.Current, 300f), "MP 初始满");
            Check(pool.TrySpend(25f) && Mathf.Approximately(pool.Current, 275f), "扣蓝 25");
            Check(!pool.TrySpend(1000f), "MP 不足拒绝");
            pool.Tick(1f);
            Check(pool.Current > 275f && pool.Current <= 300f, "MP 回复且不超上限");
            float before = pool.Current;
            pool.SetMax(600f, false);
            Check(Mathf.Approximately(pool.Current, before), "扩容保留当前值");
            Check(Mathf.Approximately(XManaPool.DefaultCost(SkillCategory.Arts), 25f), "主动技 25 MP");
        }
    }
}
