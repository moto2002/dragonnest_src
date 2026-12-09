using System.Collections.Generic;
using System.Text;

namespace NewFramework.Content
{
    /// <summary>
    /// P0：Buff 清单校验自测（纯 C#）。
    /// 调用：NewFramework.Content.BuffManifestTest.RunAll()
    /// </summary>
    public static class BuffManifestTest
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
            TestDuplicateIdLevel();
            TestInvalidId();
            TestInvalidStack();
            TestPermanentDurationWarn();
            TestMissingNameWarn();

            string result = "[P0] Buff 清单测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        private static BuffManifestEntry Entry(int id, int level, string name, float duration, int maxStack)
        {
            return new BuffManifestEntry
            {
                Id = id,
                Level = level,
                Name = name,
                Duration = duration,
                MaxStack = maxStack,
            };
        }

        private static void TestValid()
        {
            var list = new List<BuffManifestEntry> { Entry(1, 1, "buff_a", 5f, 3) };
            var report = BuffManifestValidator.Validate(list);
            Check(!report.HasErrors, "合法 Buff 清单应无错误");
            Check(report.Warnings.Count == 0, "合法 Buff 清单应无警告");
        }

        private static void TestDuplicateIdLevel()
        {
            var list = new List<BuffManifestEntry>
            {
                Entry(7, 1, "a", 5f, 1),
                Entry(7, 1, "b", 5f, 1),
            };
            Check(BuffManifestValidator.Validate(list).HasErrors, "重复 Id+等级应报错");
        }

        private static void TestInvalidId()
        {
            var list = new List<BuffManifestEntry> { Entry(0, 0, "a", 5f, 1) };
            Check(BuffManifestValidator.Validate(list).HasErrors, "非法 BuffId 应报错");
        }

        private static void TestInvalidStack()
        {
            var bad = new List<BuffManifestEntry> { Entry(2, 1, "a", 5f, 0) };
            Check(BuffManifestValidator.Validate(bad).HasErrors, "层数<1 应报错");
        }

        private static void TestPermanentDurationWarn()
        {
            // 原版 Duration<=0 表示永久/特殊时长，当前运行时不直接施加 → 警告而非错误
            var list = new List<BuffManifestEntry> { Entry(4, 1, "perm", -1f, 1) };
            var report = BuffManifestValidator.Validate(list);
            Check(!report.HasErrors && report.Warnings.Count > 0, "负时长应按永久/特殊警告而非错误");
        }

        private static void TestMissingNameWarn()
        {
            var list = new List<BuffManifestEntry> { Entry(3, 1, "", 5f, 1) };
            var report = BuffManifestValidator.Validate(list);
            Check(!report.HasErrors && report.Warnings.Count > 0, "缺名称应警告而非错误");
        }
    }
}
