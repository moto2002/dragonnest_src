using System;
using System.Collections.Generic;
using NewFramework.Core;

namespace GameUI
{
    /// <summary>
    /// P9-5.9 游戏模块自测（背包 / 商店 / 任务进度），不读写 PlayerPrefs。
    ///
    /// Play 中：GameUI.GameModuleTest.RunAll()
    /// </summary>
    public static class GameModuleTest
    {
        private const string Tag = "[P9-5.9]";

        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            BagService bag = BagService.singleton;
            TaskService tasks = TaskService.singleton;
            ShopService shop = ShopService.singleton;

            bool oldBagPersist = bag.Persist;
            bool oldTaskPersist = tasks.Persist;
            bool oldAchievementPersist = AchievementService.singleton.Persist;
            Func<int> oldDiamondSource = shop.DiamondSource;
            Func<int, bool> oldSpend = shop.SpendDiamond;
            Func<int, bool> oldRefund = shop.RefundDiamond;

            try
            {
                bag.Persist = false;
                tasks.Persist = false;
                AchievementService.singleton.Persist = false;   // 商店购买会上报成就，测试不落盘
                AchievementService.singleton.Reset();
                bag.Clear();
                tasks.Reset();

                TestBag(bag);
                TestShop(bag, shop);
                TestTasks(tasks);
            }
            finally
            {
                shop.DiamondSource = oldDiamondSource;
                shop.SpendDiamond = oldSpend;
                shop.RefundDiamond = oldRefund;

                bag.Persist = oldBagPersist;
                bag.Clear();
                bag.ResetForAccount();

                tasks.Persist = oldTaskPersist;
                tasks.Reset();

                AchievementService.singleton.Persist = oldAchievementPersist;
                AchievementService.singleton.Reset();
            }

            bool ok = _pass == _total;
            string summary = Tag + " 游戏模块测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog(Tag + " 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  背包
        // ============================================================

        private static void TestBag(BagService bag)
        {
            bag.Clear();
            Check(bag.Count == 0, "背包初始为空");
            Check(!bag.Add(1, "生命药水", 0), "数量 0 被拒绝");

            Check(bag.Add(1, "生命药水", 5), "首次放入物品成功");
            Check(bag.Count == 1 && bag.Get(1).Count == 5, "首次放入数量 = 5");
            Check(bag.Add(1, "生命药水", 3), "同物品继续堆叠");
            Check(bag.Get(1).Count == 8, "堆叠后数量 = 8");

            Check(bag.Add(2, "强化石", 1), "放入第二种物品");
            Check(bag.Count == 2, "物品种类 = 2");

            Check(!bag.Remove(1, 9), "数量不足时移除失败");
            Check(bag.Remove(1, 8), "数量足够时移除成功");
            Check(bag.Find(1) == null && bag.Count == 1, "扣到 0 后移除该格");

            bag.Clear();
            for (int i = 0; i < BagService.Capacity; i++)
                bag.Add(1000 + i, "测试物品", 1);
            Check(bag.Count == BagService.Capacity, "背包可填满容量");
            Check(!bag.Add(2000, "溢出物品", 1), "容量满后拒绝新物品");
            Check(!bag.CanAdd(2000, 1), "容量满后 CanAdd = false");

            Check(bag.Add(1000, "测试物品", 200), "已存在物品仍可堆叠");
            Check(bag.Find(1000).Count == BagService.MaxStack, "堆叠封顶 MaxStack");
            Check(!bag.Add(1000, "测试物品", 1), "堆叠满后拒绝");

            bag.Clear();
        }

        // ============================================================
        //  商店
        // ============================================================

        private static void TestShop(BagService bag, ShopService shop)
        {
            var wallet = new int[] { 100 };
            shop.DiamondSource = () => wallet[0];
            shop.SpendDiamond = amount =>
            {
                if (wallet[0] < amount) return false;
                wallet[0] -= amount;
                return true;
            };
            shop.RefundDiamond = amount =>
            {
                wallet[0] += amount;
                return true;
            };

            bag.Clear();
            Check(shop.Items.Count == 3, "商店目录 3 件商品");
            Check(shop.Get(0) == null && shop.Get(4) == null, "越界商品返回 null");
            Check(shop.Items[0].Name == "生命药水" && shop.Items[0].Price == 50, "商品 1 名称与价格");

            string message;
            Check(shop.Buy(0, out message) == ShopBuyResult.InvalidIndex, "购买 0 号商品被拒绝");

            Check(shop.Buy(1, out message) == ShopBuyResult.Success, "购买成功");
            Check(wallet[0] == 50, "购买后扣钻 50");
            Check(bag.Find(1001) != null && bag.Find(1001).Count == 1, "购买后物品入包");

            Check(shop.Buy(1, out message) == ShopBuyResult.Success, "再次购买成功");
            Check(wallet[0] == 0, "再次购买后钻石为 0");
            Check(bag.Find(1001).Count == 2, "同商品入包堆叠");

            Check(shop.Buy(2, out message) == ShopBuyResult.InsufficientDiamond, "钻石不足被拒绝");
            Check(message.Contains("钻石不足"), "钻石不足提示");
            Check(wallet[0] == 0 && bag.Find(1002) == null, "钻石不足不扣费不入包");

            // 背包满：不扣费
            wallet[0] = 10000;
            bag.Clear();
            for (int i = 0; i < BagService.Capacity; i++)
                bag.Add(3000 + i, "占位", 1);
            Check(bag.Count == BagService.Capacity, "准备满包");
            Check(shop.Buy(3, out message) == ShopBuyResult.BagFull, "背包满购买被拒绝");
            Check(wallet[0] == 10000, "背包满不扣费");

            shop.Buy(0, out message);
            bag.Clear();
        }

        // ============================================================
        //  任务
        // ============================================================

        private static void TestTasks(TaskService tasks)
        {
            Check(tasks.Tasks.Count == 3, "任务列表 3 条");
            Check(tasks.Get(1).Completed, "登录任务自动完成");
            Check(!tasks.Get(2).Completed && tasks.Get(2).Progress == 0, "通关任务初始未完成");
            Check(!tasks.Get(3).Completed && tasks.Get(3).Target == 3, "击杀任务目标 = 3");

            Check(tasks.Claim(2).StartsWith("任务未完成"), "未完成任务不可领取");
            Check(!tasks.Get(2).Claimed, "未完成任务未标记已领取");

            Check(tasks.ReportProgress(TaskEvents.DungeonClear, 1), "通关事件推进进度");
            Check(tasks.Get(2).Completed, "通关任务完成");
            Check(tasks.Claim(2).StartsWith("已领取"), "完成任务领取成功");
            Check(tasks.Get(2).Claimed, "领取后标记 Claimed");
            Check(!tasks.ReportProgress(TaskEvents.DungeonClear, 1), "已领取任务不再推进");

            Check(tasks.ReportProgress(TaskEvents.Kill, 2), "击杀 2 个推进进度");
            Check(!tasks.Get(3).Completed && tasks.Get(3).Progress == 2, "击杀进度 = 2/3");
            Check(tasks.ReportProgress(TaskEvents.Kill, 1), "第 3 个击杀完成目标");
            Check(tasks.Get(3).Completed && tasks.Get(3).Progress == 3, "击杀进度封顶 3/3");
            Check(!tasks.ReportProgress(TaskEvents.Kill, 1), "完成后继续上报不变化");
            Check(tasks.Claim(3).StartsWith("已领取"), "击杀任务领取成功");

            Check(!tasks.ReportProgress(null, 1), "空事件键被忽略");
            Check(!tasks.ReportProgress(TaskEvents.Kill, 0), "数量 0 被忽略");
            Check(tasks.Claim(0) == "任务不存在", "越界任务领取提示");
        }

        // ============================================================
        //  断言
        // ============================================================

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
