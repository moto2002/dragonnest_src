using System.Collections.Generic;
using System.Text;

namespace NewFramework.Content
{
    /// <summary>
    /// P0：内容校验汇总服务自测（纯 C#）。
    /// 调用：NewFramework.Content.ContentValidationServiceTest.RunAll()
    /// </summary>
    public static class ContentValidationServiceTest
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

            TestValidSummary();
            TestDomainPrefix();
            TestNullInputs();

            string result = "[P0] 内容校验汇总测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        private static XEnemyFamilyDef Family()
        {
            return new XEnemyFamilyDef
            {
                FamilyKey = "goblin",
                Models = new[] { "monster_goblin_green" },
                AttackInterval = 1.5f,
                AttackRange = 2.5f,
                MoveSpeed = 1.6f,
            };
        }

        private static SkillManifestEntry Skill(string name)
        {
            return new SkillManifestEntry
            {
                Name = name,
                ScriptKey = name,
                Clip = "clip",
                Time = 1f,
                Cooldown = 0.5f,
                TypeToken = 1,
                ResultCount = 1,
            };
        }

        private static BuffManifestEntry Buff(int id, string name)
        {
            return new BuffManifestEntry
            {
                Id = id,
                Level = 1,
                Name = name,
                Duration = 5f,
                MaxStack = 1,
            };
        }

        private static void TestValidSummary()
        {
            var families = new List<XEnemyFamilyDef> { Family() };
            var skills = new List<SkillManifestEntry> { Skill("s1") };
            var buffs = new List<BuffManifestEntry> { Buff(1, "b1") };

            var summary = ContentValidationService.Validate(families, skills, buffs);
            Check(summary.FamilyCount == 1, "家族计数");
            Check(summary.SkillCount == 1, "技能计数");
            Check(summary.BuffCount == 1, "Buff 计数");
            Check(!summary.HasErrors, "合法内容汇总应无错误");
        }

        private static void TestDomainPrefix()
        {
            var families = new List<XEnemyFamilyDef> { Family() };
            var skills = new List<SkillManifestEntry> { Skill("dup"), Skill("dup") };
            var buffs = new List<BuffManifestEntry> { Buff(1, "b1") };

            var summary = ContentValidationService.Validate(families, skills, buffs);
            Check(summary.HasErrors, "重复脚本键应使汇总报错");
            bool prefixed = false;
            for (int i = 0; i < summary.Report.Errors.Count; i++)
                if (summary.Report.Errors[i].Contains("[技能]")) { prefixed = true; break; }
            Check(prefixed, "汇总错误应带域前缀 [技能]");
        }

        private static void TestNullInputs()
        {
            var summary = ContentValidationService.Validate(null, null, null);
            Check(summary.FamilyCount == 0 && summary.SkillCount == 0 && summary.BuffCount == 0, "空输入计数为 0");
            Check(summary.HasWarnings, "空家族应产生警告");
        }
    }
}
