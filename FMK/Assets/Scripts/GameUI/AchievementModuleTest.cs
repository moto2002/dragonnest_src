using System;
using System.Collections.Generic;
using NewFramework.Core;

namespace GameUI
{
    /// <summary>
    /// P9-5.10 成就模块自测（进度 / 解锁 / 领取 / 事件），不读写 PlayerPrefs。
    ///
    /// Play 中：GameUI.AchievementModuleTest.RunAll()
    /// </summary>
    public static class AchievementModuleTest
    {
        private const string Tag = "[P9-5.10]";

        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            AchievementService achievements = AchievementService.singleton;
            bool oldPersist = achievements.Persist;

            var unlocked = new List<string>();
            Action<AchievementItem> handler = item => unlocked.Add(item.Title);
            achievements.OnUnlocked += handler;

            try
            {
                achievements.Persist = false;
                achievements.Reset();

                Check(achievements.TotalCount == 4, "成就列表 4 条");
                Check(achievements.Get(1).Unlocked && achievements.Get(1).Progress == 1, "登录成就自动解锁");
                Check(!achievements.Get(2).Unlocked && achievements.Get(3).Target == 5, "副本/击杀成就初始未解锁");
                Check(achievements.UnlockedCount == 1, "初始已解锁数量 = 1");
                Check(unlocked.Count == 1 && unlocked[0] == "初入江湖", "登录解锁事件已触发");

                // —— 领取门禁 ——
                Check(achievements.Claim(2).StartsWith("成就未达成"), "未解锁不可领取");
                Check(!achievements.Get(2).Claimed, "未解锁未标记已领取");

                Check(achievements.Claim(1).StartsWith("成就奖励已领取"), "已解锁可领取");
                Check(achievements.Get(1).Claimed, "领取后标记 Claimed");
                Check(achievements.Claim(1).StartsWith("已领取"), "重复领取被拒绝");

                // —— 副本 ——
                Check(achievements.ReportProgress(AchievementEvents.DungeonClear, 1), "通关事件推进进度");
                Check(achievements.Get(2).Unlocked && achievements.UnlockedCount == 2, "副本成就解锁");
                Check(unlocked.Contains("副本新星"), "副本解锁事件已触发");
                Check(achievements.Claim(2).StartsWith("成就奖励已领取"), "副本成就领取成功");

                // —— 击杀（5 次封顶） ——
                Check(achievements.ReportProgress(AchievementEvents.Kill, 3), "击杀 3 次推进进度");
                Check(achievements.Get(3).Progress == 3 && !achievements.Get(3).Unlocked, "击杀进度 3/5 未解锁");
                Check(achievements.ReportProgress(AchievementEvents.Kill, 2), "补足 2 次后解锁");
                Check(achievements.Get(3).Progress == 5 && achievements.Get(3).Unlocked, "击杀进度 5/5");
                Check(unlocked.Contains("以小博大"), "击杀解锁事件已触发");
                Check(!achievements.ReportProgress(AchievementEvents.Kill, 1), "解锁后继续上报不变化");
                Check(achievements.Get(3).Progress == 5, "进度不超上限");
                Check(achievements.Claim(3).StartsWith("成就奖励已领取"), "击杀成就领取成功");

                // —— 商店购买（由 ShopService 上报） ——
                Check(achievements.ReportProgress(AchievementEvents.ShopBuy, 1), "购买事件推进进度");
                Check(achievements.Get(4).Unlocked, "购买成就解锁");
                Check(achievements.UnlockedCount == 4, "全部成就已解锁");
                Check(unlocked.Count == 4, "解锁事件共 4 次");
                Check(achievements.Claim(4).StartsWith("成就奖励已领取"), "购买成就领取成功");

                // —— 边界 ——
                Check(!achievements.ReportProgress(null, 1), "空事件键被忽略");
                Check(!achievements.ReportProgress(AchievementEvents.Kill, 0), "数量 0 被忽略");
                Check(!achievements.ReportProgress("unknown", 1), "未知事件键无影响");
                Check(achievements.Claim(0) == "成就不存在", "越界成就领取提示");
                Check(achievements.Get(0) == null && achievements.Get(5) == null, "越界成就返回 null");
            }
            finally
            {
                achievements.OnUnlocked -= handler;
                achievements.Persist = oldPersist;
                achievements.Reset();
            }

            bool ok = _pass == _total;
            string summary = Tag + " 成就模块测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog(Tag + " 失败: " + _failures[i]);
            return summary;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog(Tag + " PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog(Tag + " FAIL " + label);
            }
        }
    }
}
