using System.Collections.Generic;
using System.Text;

namespace NewFramework.Content
{
    /// <summary>
    /// P0：技能清单校验自测（纯 C#）。
    /// 调用：NewFramework.Content.SkillManifestTest.RunAll()
    /// </summary>
    public static class SkillManifestTest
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
            TestDuplicateNameWarn();
            TestMissingName();
            TestDuplicateScriptKey();
            TestZeroTimeWarn();
            TestInvalidCooldown();
            TestTypeTokenWarn();

            string result = "[P0] 技能清单测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        private static SkillManifestEntry Entry(string key, string name, string clip, float time, float cd, int typeToken)
        {
            return new SkillManifestEntry
            {
                ScriptKey = key,
                Name = name,
                Clip = clip,
                Time = time,
                Cooldown = cd,
                TypeToken = typeToken,
                ResultCount = 1,
            };
        }

        private static void TestValid()
        {
            var list = new List<SkillManifestEntry> { Entry("a", "a", "Monster_a_attack", 1.2f, 0.5f, 1) };
            var report = SkillManifestValidator.Validate(list);
            Check(!report.HasErrors, "合法技能清单应无错误");
            Check(report.Warnings.Count == 0, "合法技能清单应无警告");
        }

        private static void TestDuplicateNameWarn()
        {
            // 变体/别名脚本允许共享显示名，脚本键不同即可
            var list = new List<SkillManifestEntry>
            {
                Entry("k1", "dup", "c", 1f, 0f, 1),
                Entry("k2", "dup", "c", 1f, 0f, 1),
            };
            var report = SkillManifestValidator.Validate(list);
            Check(!report.HasErrors, "显示名重复不应报错");
            Check(report.Warnings.Count > 0, "显示名重复应给警告");
        }

        private static void TestMissingName()
        {
            var list = new List<SkillManifestEntry> { Entry("k", "", "c", 1f, 0f, 1) };
            Check(SkillManifestValidator.Validate(list).HasErrors, "缺少技能名应报错");
        }

        private static void TestDuplicateScriptKey()
        {
            var list = new List<SkillManifestEntry>
            {
                Entry("same", "a", "c", 1f, 0f, 1),
                Entry("same", "b", "c", 1f, 0f, 1),
            };
            Check(SkillManifestValidator.Validate(list).HasErrors, "脚本键重复应报错");
        }

        private static void TestZeroTimeWarn()
        {
            // 原版未写 <Time> 时运行时按 0.6s 兜底，属可接受数据
            var list = new List<SkillManifestEntry> { Entry("k", "a", "c", 0f, 0f, 1) };
            var report = SkillManifestValidator.Validate(list);
            Check(!report.HasErrors, "零时长不应报错");
            Check(report.Warnings.Count > 0, "零时长应给警告");
        }

        private static void TestInvalidCooldown()
        {
            var list = new List<SkillManifestEntry> { Entry("k", "a", "c", 1f, -1f, 1) };
            Check(SkillManifestValidator.Validate(list).HasErrors, "冷却为负应报错");
        }

        private static void TestTypeTokenWarn()
        {
            var list = new List<SkillManifestEntry> { Entry("k", "t", "c", 1f, 0f, 9) };
            var report = SkillManifestValidator.Validate(list);
            Check(!report.HasErrors && report.Warnings.Count > 0, "类型令牌越界应警告而非错误");
        }
    }
}
