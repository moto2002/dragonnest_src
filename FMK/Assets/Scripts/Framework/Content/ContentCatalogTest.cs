using System.Text;
using NewFramework.Combat;

namespace NewFramework.Content
{
    /// <summary>
    /// P0：ContentCatalog 纯 C# 自测（内容目录索引 + 统一校验）。
    /// 调用：NewFramework.Content.ContentCatalogTest.RunAll()
    /// </summary>
    public static class ContentCatalogTest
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

            TestValidCatalog();
            TestDuplicateSkillName();
            TestDuplicateBuffId();
            TestFamilyValidation();
            TestBehaviorTreeBinding();

            string result = "[P0] 内容目录测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        private static XSkillData Skill(string name)
        {
            var data = new XSkillData { Name = name, Cooldown = 1f };
            data.Segments.Add(new XSkillSegment
            {
                Command = "ToSkill",
                WindUp = 0.1f,
                Active = 0.1f,
                Recovery = 0.1f,
                DamageRate = 1f,
                Range = 2.5f,
            });
            return data;
        }

        private static XBuffData Buff(int id, string name, float duration, int maxStack)
        {
            return new XBuffData { Id = id, Name = name, Duration = duration, MaxStack = maxStack };
        }

        private static XEnemyFamilyDef Family(string key, string[] models)
        {
            return new XEnemyFamilyDef
            {
                FamilyKey = key,
                Models = models,
                AttackInterval = 1.5f,
                AttackRange = 2.5f,
                MoveSpeed = 1.6f,
            };
        }

        private static void TestValidCatalog()
        {
            var catalog = new ContentCatalog();
            catalog.AddSkill(Skill("skill_a"));
            catalog.AddBuff(Buff(1, "buff_a", 5f, 1));
            catalog.AddFamily(Family("goblin", new[] { "monster_goblin_green" }));
            catalog.SetBehaviorTree("goblin", "AI/Enemy_Default");

            var report = catalog.Validate();
            Check(!report.HasErrors, "合法内容应无错误");

            XSkillData skill;
            Check(catalog.TryGetSkill("skill_a", out skill) && skill != null, "技能按名索引");
            XBuffData buff;
            Check(catalog.TryGetBuff(1, out buff) && buff != null, "Buff 按 Id 索引");
            Check(catalog.FindFamily("goblin") != null, "家族按 key 查找");
        }

        private static void TestDuplicateSkillName()
        {
            var catalog = new ContentCatalog();
            catalog.AddSkill(Skill("dup"));
            catalog.AddSkill(Skill("dup"));
            var report = catalog.Validate();
            Check(report.HasErrors, "重名技能应报错");
        }

        private static void TestDuplicateBuffId()
        {
            var catalog = new ContentCatalog();
            catalog.AddBuff(Buff(7, "b1", 5f, 1));
            catalog.AddBuff(Buff(7, "b2", 5f, 1));
            var report = catalog.Validate();
            Check(report.HasErrors, "重复 BuffId 应报错");
        }

        private static void TestFamilyValidation()
        {
            var catalog = new ContentCatalog();
            catalog.AddFamily(Family("", new[] { "m" }));
            catalog.AddFamily(Family("orc", new string[0]));
            var report = catalog.Validate();
            Check(report.HasErrors, "缺 FamilyKey / 缺模型应报错");

            var ok = new ContentCatalog();
            ok.AddFamily(Family("orc", new[] { "m" }));
            Check(!ok.Validate().HasErrors, "合法家族应无错误");
        }

        private static void TestBehaviorTreeBinding()
        {
            var catalog = new ContentCatalog();
            catalog.AddFamily(Family("goblin", new[] { "m" }));
            catalog.SetBehaviorTree("unknown_family", "AI/Enemy_Default");
            var report = catalog.Validate();
            Check(!report.HasErrors && report.Warnings.Count > 0, "绑定不存在的家族应给警告而非错误");

            string path;
            Check(catalog.TryGetBehaviorTree("unknown_family", out path) && path == "AI/Enemy_Default", "行为树绑定可查询");
        }
    }
}
