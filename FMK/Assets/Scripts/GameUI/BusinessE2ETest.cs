using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Table;
using NewFramework.Table.Config;
using NewFramework.UI;
using GameLogin;

namespace GameUI
{
    /// <summary>
    /// P9-6.2 业务域端到端自测（任务 + 商店）：
    ///   配置表 RowData → 服务 → UI 窗口 → PlayerPrefs 持久化 → 模拟重登；
    ///   覆盖非法参数 / 不足货币 / 重复领取等异常路径。
    ///
    /// Play 中：GameUI.BusinessE2ETest.RunAll()
    /// </summary>
    public static class BusinessE2ETest
    {
        private const string Tag = "[P9-6.2]";
        private const string TestAccount = "p962_e2e";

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
            AchievementService achievements = AchievementService.singleton;

            bool oldBagPersist = bag.Persist;
            bool oldTaskPersist = tasks.Persist;
            bool oldAchievementPersist = achievements.Persist;

            Func<int> oldDiamondSource = shop.DiamondSource;
            Func<int, bool> oldSpend = shop.SpendDiamond;
            Func<int, bool> oldRefund = shop.RefundDiamond;

            // 无登录态时 PlayerId=0，AddDiamond 会直接返回；用例需要有效玩家才能验证奖励结算。
            PlayerInfo oldLoginPlayer = LoginService.singleton.Player;
            SetLoginPlayer(new PlayerInfo { PlayerId = 962, Level = 10, Diamond = 0, Name = TestAccount });

            int diamondBefore = LoginService.singleton.Player.Diamond;

            bool hadSession = PlayerSession.HasSession;
            string oldAccount = PlayerSession.Account;
            PlayerInfo oldPlayer = PlayerSession.Player;
            string oldHost = PlayerSession.Host;
            int oldPort = PlayerSession.Port;

            try
            {
                bag.Persist = false;
                tasks.Persist = false;
                achievements.Persist = false;
                achievements.Reset();

                TestTaskTable(tasks);
                TestShopTable(shop);
                TestTaskUi(tasks);
                TestShopUi(bag, shop);
                TestPersistence(bag, tasks, shop);
            }
            finally
            {
                shop.DiamondSource = oldDiamondSource;
                shop.SpendDiamond = oldSpend;
                shop.RefundDiamond = oldRefund;
                shop.ResetCatalog();

                // 清理测试账号存档，避免污染真实账号
                DeleteAccountPrefs(TestAccount);
                if (hadSession) PlayerSession.Save(oldAccount, oldPlayer, oldHost, oldPort);
                else PlayerSession.Clear();

                bag.Persist = oldBagPersist;
                bag.Clear();
                bag.ResetForAccount();

                tasks.Persist = oldTaskPersist;
                tasks.Reset();

                achievements.Persist = oldAchievementPersist;
                achievements.Reset();

                int delta = diamondBefore - LoginService.singleton.Player.Diamond;
                if (delta != 0) LoginService.singleton.AddDiamond(delta);
                SetLoginPlayer(oldLoginPlayer);
            }

            bool ok = _pass == _total;
            string summary = Tag + " 业务域端到端测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog(Tag + " 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  表 → 服务
        // ============================================================

        private static void TestTaskTable(TaskService tasks)
        {
            tasks.Reset();
            int demoCount = tasks.Tasks.Count;

            Check(!tasks.LoadTable(null), "任务空表(null)被拒绝");
            Check(!tasks.LoadTable(new List<RandomTaskTable.RowData>()), "任务空表(0 行)被拒绝");
            Check(tasks.Tasks.Count == demoCount, "空表回退后保留演示目录");

            var rows = new List<RandomTaskTable.RowData>
            {
                Row(501, "表任务-登录", 1, 1, 9001, 111),
                Row(502, "表任务-通关", 2, 2, 9001, 222),
                Row(503, "表任务-击杀", 3, 4, 9001, 333),
                Row(504, "未知条件", 99, 1, 9001, 444),
            };

            Check(tasks.LoadTable(rows), "RandomTaskTable 行装载成功");
            Check(tasks.Tasks.Count == 3, "未知条件行被跳过（3/4）");
            Check(tasks.Get(1).Title == "表任务-登录" && tasks.Get(1).EventKey == TaskEvents.Login, "登录任务映射正确");
            Check(tasks.Get(1).RewardDiamond == 111, "登录任务奖励取 TaskReward 首组 count");
            Check(tasks.Get(3).Target == 4 && tasks.Get(3).EventKey == TaskEvents.Kill, "击杀任务目标/事件映射正确");
            Check(tasks.Get(1).Completed, "装载后登录事件自动完成登录任务");
        }

        private static void TestShopTable(ShopService shop)
        {
            Check(!shop.LoadTable(null), "商店空表(null)被拒绝");
            Check(!shop.LoadTable(new List<ShopTable.RowData>()), "商店空表(0 行)被拒绝");

            var rows = new List<ShopTable.RowData>
            {
                ShopRow(1, 2001, 1, 70, 2),
                ShopRow(2, 2002, 2, 120, 1),
                ShopRow(3, 0, 1, 50, 1),   // ItemId/ID 均无效 → 跳过
            };

            Check(shop.LoadTable(rows), "ShopTable 行装载成功");
            Check(shop.Items.Count == 2, "无效 ItemId 行被跳过（2/3）");
            Check(shop.Get(1).Id == 2001 && shop.Get(1).Price == 70 && shop.Get(1).Count == 2, "价格/数量映射正确");
            Check(shop.Get(2).Id == 2002 && shop.Get(2).Price == 120, "第二件商品映射正确");
            Check(shop.Get(3) == null, "越界商品为 null");
        }

        // ============================================================
        //  服务 → UI
        // ============================================================

        private static void TestTaskUi(TaskService tasks)
        {
            UIMgr ui = UIMgr.singleton;
            if (!ui.IsOpen(GameUIFlow.TaskPrefab))
            {
                TaskWindow window = ui.Open<TaskWindow>(GameUIFlow.TaskPrefab, UILayer.Popup);
                if (window == null)
                {
                    Check(false, "任务窗口打开失败（Prefab 未注册？）");
                    return;
                }

                Check(window.GetItemText(1).Contains("表任务-登录"), "任务条目 1 渲染标题");
                Check(window.GetItemText(1).Contains("111"), "任务条目 1 渲染奖励");
                Check(window.GetClaimText(1) == "领取", "完成任务按钮文案=领取");
                Check(window.GetClaimText(2) == "未完成", "未完成任务按钮文案=未完成");

                string message = window.ClickClaim(1);
                Check(message.StartsWith("已领取"), "点击领取返回成功提示");
                Check(window.GetClaimText(1) == "已领取", "领取后按钮文案=已领取");
                Check(window.GetTip().Contains("已领取"), "领取提示写入 Tip");

                string again = window.ClickClaim(1);
                Check(again.StartsWith("已领取: ") && again.Contains("已领取"), "重复领取保持幂等提示");
                Check(tasks.Get(1).Claimed, "服务侧已标记 Claimed");

                Check(window.ClickClaim(0) == "任务不存在", "非法下标提示");

                ui.Close(window);
            }
            else
            {
                Check(true, "任务窗口已被外部打开，UI 用例跳过（服务侧仍覆盖）");
            }
        }

        private static void TestShopUi(BagService bag, ShopService shop)
        {
            var wallet = new int[] { 1000 };
            shop.DiamondSource = () => wallet[0];
            shop.SpendDiamond = amount =>
            {
                if (wallet[0] < amount) return false;
                wallet[0] -= amount;
                return true;
            };
            shop.RefundDiamond = amount => { wallet[0] += amount; return true; };

            bag.Clear();

            UIMgr ui = UIMgr.singleton;
            if (!ui.IsOpen(GameUIFlow.ShopPrefab))
            {
                ShopWindow window = ui.Open<ShopWindow>(GameUIFlow.ShopPrefab, UILayer.Popup);
                if (window == null)
                {
                    Check(false, "商店窗口打开失败（Prefab 未注册？）");
                    return;
                }

                Check(window.GetItemText(1).Contains("70 钻"), "商品条目 1 渲染价格");
                Check(window.GetItemText(1).Contains("x2"), "商品条目 1 渲染数量");

                string message = window.ClickBuy(1);
                Check(message.StartsWith("购买成功"), "点击购买返回成功提示");
                Check(window.GetTip().Contains("购买成功"), "购买提示写入 Tip");
                Check(wallet[0] == 930, "购买后钱包扣 70");
                Check(bag.Find(2001) != null && bag.Find(2001).Count == 2, "购买物品入包 x2");

                wallet[0] = 0;
                string poor = window.ClickBuy(2);
                Check(poor.Contains("钻石不足"), "钻石不足提示");
                Check(bag.Find(2002) == null, "钻石不足不入包");

                Check(window.ClickBuy(0).Contains("商品不存在"), "非法商品下标提示");

                ui.Close(window);
            }
            else
            {
                Check(true, "商店窗口已被外部打开，UI 用例跳过（服务侧仍覆盖）");
            }

            bag.Clear();
        }

        // ============================================================
        //  持久化 → 重登一致性
        // ============================================================

        private static void TestPersistence(BagService bag, TaskService tasks, ShopService shop)
        {
            // 切到独立测试账号并启用落盘，避免动真实存档
            DeleteAccountPrefs(TestAccount);
            PlayerSession.Save(TestAccount,
                new PlayerInfo { PlayerId = 962, Level = 10, Diamond = 0, Name = TestAccount },
                string.Empty, 0);

            bag.Persist = true;
            tasks.Persist = true;

            bag.ResetForAccount();
            tasks.Reset();   // 演示目录 + 登录事件

            Check(tasks.Get(1).Completed && !tasks.Get(1).Claimed, "新账号登录任务待领取");

            var wallet = new int[] { 1000 };
            shop.DiamondSource = () => wallet[0];
            shop.SpendDiamond = amount => { if (wallet[0] < amount) return false; wallet[0] -= amount; return true; };
            shop.RefundDiamond = amount => { wallet[0] += amount; return true; };

            string claim = tasks.Claim(1);
            Check(claim.StartsWith("已领取"), "测试账号领取成功");

            Check(shop.Buy(1).StartsWith("购买成功"), "测试账号购买成功");
            Check(bag.Find(2001) != null && bag.Find(2001).Count == 2, "购买结果已入包[" + BagInfo(bag) + "]");

            int claimedReward = tasks.Get(1).RewardDiamond;

            // 模拟重登：服务按账号重建
            tasks.Reset();
            bag.ResetForAccount();

            Check(tasks.Get(1).Claimed, "重登后领取记录保持");
            Check(bag.Find(2001) != null && bag.Find(2001).Count == 2, "重登后背包物品保持[" + BagInfo(bag) + "]");
            Check(tasks.Claim(1).StartsWith("已领取"), "重登后重复领取被拒绝");

            int before = LoginService.singleton.Player.Diamond;
            tasks.ApplyClaimedRewards();
            Check(LoginService.singleton.Player.Diamond == before + claimedReward, "重登补记已领取奖励");
        }

        // ============================================================
        //  构造辅助
        // ============================================================

        private static RandomTaskTable.RowData Row(int id, string title, int condition, int param, int rewardId, int rewardCount)
        {
            return new RandomTaskTable.RowData
            {
                TaskID = id,
                TaskTitle = title,
                TaskCondition = condition,
                TaskParam = param,
                TaskReward = new CVSReader.Seq2ListRef<int> { Items = new[] { rewardId, rewardCount } },
            };
        }

        private static ShopTable.RowData ShopRow(uint id, uint itemId, uint currency, uint price, uint count)
        {
            return new ShopTable.RowData
            {
                ID = id,
                ItemId = itemId,
                Price = new CVSReader.Seq2ListRef<uint> { Items = new[] { currency, price } },
                Benefit = new CVSReader.Seq2Ref<uint> { V0 = itemId, V1 = count },
            };
        }

        /// <summary>测试需要有效玩家（PlayerId &gt; 0）才能触发 AddDiamond 结算。</summary>
        private static void SetLoginPlayer(PlayerInfo info)
        {
            PropertyInfo property = typeof(LoginService).GetProperty(
                "Player", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (property != null) property.SetValue(LoginService.singleton, info);
        }

        private static string BagInfo(BagService bag)
        {
            string text = string.Empty;
            for (int i = 0; i < bag.Items.Count; i++)
                text += bag.Items[i].Id + "x" + bag.Items[i].Count + ";";
            return string.IsNullOrEmpty(text) ? "empty" : text;
        }

        private static void DeleteAccountPrefs(string account)
        {
            PlayerPrefs.DeleteKey("dn.task.claimed." + account);
            PlayerPrefs.DeleteKey("dn.task.progress." + account);
            PlayerPrefs.DeleteKey("dn.bag." + account);
            PlayerPrefs.Save();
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
