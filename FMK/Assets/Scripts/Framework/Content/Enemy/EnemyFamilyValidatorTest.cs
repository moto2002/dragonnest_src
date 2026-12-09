using System.Text;

namespace NewFramework.Content
{
    /// <summary>
    /// P7-4：敌人家族校验自测（纯 C#，合成 def + 假谓词，不读文件）。
    /// 调用：NewFramework.Content.EnemyFamilyValidatorTest.RunAll()
    /// </summary>
    public static class EnemyFamilyValidatorTest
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

            TestValid();
            TestPrimaryKey();
            TestModels();
            TestNumbers();
            TestPoolRates();
            TestElite();
            TestTreeBinding();
            TestPredicates();
            TestNull();

            string result = "[P7-4] 敌人家族校验测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        /// <summary>合成一份合法家族（与 XBattleDefLibrary 真实数据同构）。</summary>
        private static XEnemyFamilyDef Valid()
        {
            return new XEnemyFamilyDef
            {
                Models = new[] { "goblin" },
                FamilyKey = "goblin",
                AttackInterval = 1.5f,
                AttackRange = 2.5f,
                DetectRadius = 8f,
                LoseRadius = 14f,
                MoveSpeed = 1.6f,
                MaxConcurrentAttackers = 2,
                AttackPool = new[] { "attack1", "attack2" },
                AttackRates = new[] { 1f, 1.5f },
                SndAttack = "goblin_atk",
                FxKey = "Fx/goblin_slash",
            };
        }

        private static void TestValid()
        {
            var report = EnemyFamilyValidator.Validate(new[] { Valid() });
            Check(!report.HasErrors, "合法家族应无错误");
            Check(report.Warnings.Count == 0, "合法家族应无警告");
        }

        private static void TestPrimaryKey()
        {
            var noKey = Valid();
            noKey.FamilyKey = null;
            var report = EnemyFamilyValidator.Validate(new[] { noKey });
            Check(report.HasErrors, "缺 FamilyKey 应报错");

            var a = Valid();
            a.FamilyKey = "goblin";
            var b = Valid();
            b.FamilyKey = "goblin";
            var shared = EnemyFamilyValidator.Validate(new[] { a, b });
            Check(!shared.HasErrors, "共享 FamilyKey 不阻断");
            Check(shared.Warnings.Count == 1, "共享 FamilyKey 应给一条警告");
        }

        private static void TestModels()
        {
            var empty = Valid();
            empty.Models = null;
            Check(EnemyFamilyValidator.Validate(new[] { empty }).HasErrors, "缺模型应报错");

            var blank = Valid();
            blank.Models = new[] { "goblin", "" };
            var report = EnemyFamilyValidator.Validate(new[] { blank });
            Check(report.HasErrors, "模型空名应报错");
            Check(!report.HasErrors || report.Errors[0].Contains("空项"), "模型空名错误信息应含「空项」");
        }

        private static void TestNumbers()
        {
            var bad = Valid();
            bad.AttackInterval = 0f;
            bad.AttackRange = -1f;
            bad.DetectRadius = 0f;
            bad.LoseRadius = 0f;
            bad.MoveSpeed = 0f;
            bad.MaxConcurrentAttackers = 0;
            var report = EnemyFamilyValidator.Validate(new[] { bad });
            Check(report.Errors.Count == 6, "六个数值字段非法应各报一条错误");

            var jitter = Valid();
            jitter.LoseRadius = 6f; // 小于 DetectRadius=8
            var report2 = EnemyFamilyValidator.Validate(new[] { jitter });
            Check(!report2.HasErrors && report2.Warnings.Count == 1, "脱战<=发现距离应只给警告");
        }

        private static void TestPoolRates()
        {
            var extra = Valid();
            extra.AttackRates = new[] { 1f, 1.5f, 2f, 2.5f }; // 4 项 > pool 2 项（真实数据如此，多余项不生效）
            var report = EnemyFamilyValidator.Validate(new[] { extra });
            Check(!report.HasErrors, "Rates 多于 Pool 应合法（1f 兜底语义）");
            Check(report.Warnings.Count == 1, "Rates 多于 Pool 应给一条警告");

            var negative = Valid();
            negative.AttackRates = new[] { 1f, -0.5f };
            Check(EnemyFamilyValidator.Validate(new[] { negative }).HasErrors, "负倍率应报错");

            var shortRates = Valid();
            shortRates.AttackRates = new[] { 1f };
            var report2 = EnemyFamilyValidator.Validate(new[] { shortRates });
            Check(report2.Errors.Count == 0 && report2.Warnings.Count == 0, "Rates 短于 Pool 应合法（缺项 1f 兜底）");

            var blankSeg = Valid();
            blankSeg.AttackPool = new[] { "attack1", "" };
            Check(EnemyFamilyValidator.Validate(new[] { blankSeg }).HasErrors, "攻击池空段名应报错");

            var extraFxs = Valid();
            extraFxs.AttackPoolFxs = new[] { "fx1", "fx2", "fx3" };
            var report3 = EnemyFamilyValidator.Validate(new[] { extraFxs });
            Check(!report3.HasErrors && report3.Warnings.Count == 1, "段级 FX 多于 Pool 应只给警告");
        }

        private static void TestElite()
        {
            var elite = Valid();
            elite.Elite = true;
            elite.EliteSkill = null;
            var report = EnemyFamilyValidator.Validate(new[] { elite });
            Check(!report.HasErrors && report.Warnings.Count == 1, "精英缺 EliteSkill 应只给警告");
        }

        private static void TestTreeBinding()
        {
            var badPath = Valid();
            badPath.BehaviorTree = "Enemy_Goblin"; // 缺 AI/ 前缀
            var report = EnemyFamilyValidator.Validate(new[] { badPath });
            Check(!report.HasErrors && report.Warnings.Count == 1, "树路径缺 AI/ 前缀应只给警告");

            var missing = Valid();
            missing.BehaviorTree = "AI/Enemy_Ghost";
            var report2 = EnemyFamilyValidator.Validate(new[] { missing }, null, null, null,
                path => path == "AI/Enemy_Default");
            Check(report2.HasErrors, "树资产缺失应报错");

            var exists = Valid();
            exists.BehaviorTree = "AI/Enemy_Default";
            var report3 = EnemyFamilyValidator.Validate(new[] { exists }, null, null, null,
                path => path == "AI/Enemy_Default");
            Check(!report3.HasErrors, "树资产存在应通过");
        }

        private static void TestPredicates()
        {
            var withRes = Valid();
            withRes.SndDead = "ghost_snd";
            withRes.FxKey = "Fx/ghost";
            var report = EnemyFamilyValidator.Validate(new[] { withRes },
                model => model == "goblin",
                fx => fx != "Fx/ghost",
                snd => snd != "ghost_snd");
            Check(!report.HasErrors, "资源缺失是警告不是错误");
            Check(report.Warnings.Count == 2, "FX 与音效缺失应各一条警告");

            var modelMissing = Valid();
            var report2 = EnemyFamilyValidator.Validate(new[] { modelMissing },
                model => false, null, null);
            Check(report2.HasErrors, "模型缺失应报错");
        }

        private static void TestNull()
        {
            Check(EnemyFamilyValidator.Validate(null).HasErrors, "null 列表应报错");

            var report = EnemyFamilyValidator.Validate(new XEnemyFamilyDef[] { null });
            Check(report.HasErrors && report.Errors[0].Contains("槽位为空"), "null 家族应报槽位空错误");
        }
    }
}
