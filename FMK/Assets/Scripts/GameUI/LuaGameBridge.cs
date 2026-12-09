using System;
using NewFramework.Lua;

namespace GameUI
{
    /// <summary>
    /// Lua ↔ 游戏数据桥：把只读的玩家信息暴露给脚本，
    /// 避免 Lua 通过读 UI 文本反推数据。
    ///
    /// 可用函数：
    ///   Game_GetAccount()        → string
    ///   Game_GetPlayerName()     → string
    ///   Game_GetPlayerLevel()    → number
    ///   Game_GetPlayerDiamond()  → number
    ///   Game_GetTaskCount()      → number
    ///   Game_GetTaskTitle(i)     → string   （i 从 1 开始）
    ///   Game_GetTaskReward(i)    → number
    ///   Game_IsTaskClaimed(i)    → bool
    ///   Game_IsTaskCompleted(i)  → bool
    ///   Game_GetTaskProgress(i)  → number
    ///   Game_GetTaskTarget(i)    → number
    ///   Game_ClaimTask(i)        → string   （领取并真实结算，返回提示文案）
    ///   Game_GetBagCount()       → number
    ///   Game_GetBagItemName(i)   → string
    ///   Game_GetBagItemCount(i)  → number
    ///   Game_GetShopCount()      → number
    ///   Game_GetShopItemName(i)  → string
    ///   Game_GetShopItemPrice(i) → number
    ///   Game_BuyShopItem(i)      → string   （扣钻 + 入包，返回提示文案）
    ///   Game_GetAchievementCount()      → number
    ///   Game_GetAchievementTitle(i)     → string
    ///   Game_GetAchievementDesc(i)      → string
    ///   Game_GetAchievementProgress(i)  → number
    ///   Game_GetAchievementTarget(i)    → number
    ///   Game_IsAchievementUnlocked(i)   → bool
    ///   Game_IsAchievementClaimed(i)    → bool
    ///   Game_ClaimAchievement(i)        → string
    /// </summary>
    public static class LuaGameBridge
    {
        public static void Register(LuaScriptService lua)
        {
            if (lua == null) return;

            lua.SetGlobalFunction("Game_GetAccount", args =>
            {
                return GameLogin.PlayerSession.Account ?? string.Empty;
            });

            lua.SetGlobalFunction("Game_GetPlayerName", args =>
            {
                return GameLogin.LoginService.singleton.Player.Name ?? string.Empty;
            });

            lua.SetGlobalFunction("Game_GetPlayerLevel", args =>
            {
                return GameLogin.LoginService.singleton.Player.Level;
            });

            lua.SetGlobalFunction("Game_GetPlayerDiamond", args =>
            {
                return GameLogin.LoginService.singleton.Player.Diamond;
            });

            // —— 任务（数据在 C#，Lua 只负责展示与交互） ——

            lua.SetGlobalFunction("Game_GetTaskCount", args =>
            {
                return TaskService.singleton.Tasks.Count;
            });

            lua.SetGlobalFunction("Game_GetTaskTitle", args =>
            {
                TaskItem task = TaskService.singleton.Get(ArgInt(args, 0));
                return task != null ? task.Title : string.Empty;
            });

            lua.SetGlobalFunction("Game_GetTaskReward", args =>
            {
                TaskItem task = TaskService.singleton.Get(ArgInt(args, 0));
                return task != null ? task.RewardDiamond : 0;
            });

            lua.SetGlobalFunction("Game_IsTaskClaimed", args =>
            {
                TaskItem task = TaskService.singleton.Get(ArgInt(args, 0));
                return task != null && task.Claimed;
            });

            lua.SetGlobalFunction("Game_IsTaskCompleted", args =>
            {
                TaskItem task = TaskService.singleton.Get(ArgInt(args, 0));
                return task != null && task.Completed;
            });

            lua.SetGlobalFunction("Game_GetTaskProgress", args =>
            {
                TaskItem task = TaskService.singleton.Get(ArgInt(args, 0));
                return task != null ? task.Progress : 0;
            });

            lua.SetGlobalFunction("Game_GetTaskTarget", args =>
            {
                TaskItem task = TaskService.singleton.Get(ArgInt(args, 0));
                return task != null ? task.Target : 0;
            });

            lua.SetGlobalFunction("Game_ClaimTask", args =>
            {
                return TaskService.singleton.Claim(ArgInt(args, 0));
            });

            // —— 背包 ——

            lua.SetGlobalFunction("Game_GetBagCount", args =>
            {
                return BagService.singleton.Count;
            });

            lua.SetGlobalFunction("Game_GetBagItemName", args =>
            {
                BagItem item = BagService.singleton.Get(ArgInt(args, 0));
                return item != null ? item.Name : string.Empty;
            });

            lua.SetGlobalFunction("Game_GetBagItemCount", args =>
            {
                BagItem item = BagService.singleton.Get(ArgInt(args, 0));
                return item != null ? item.Count : 0;
            });

            // —— 商店 ——

            lua.SetGlobalFunction("Game_GetShopCount", args =>
            {
                return ShopService.singleton.Items.Count;
            });

            lua.SetGlobalFunction("Game_GetShopItemName", args =>
            {
                ShopItem item = ShopService.singleton.Get(ArgInt(args, 0));
                return item != null ? item.Name : string.Empty;
            });

            lua.SetGlobalFunction("Game_GetShopItemPrice", args =>
            {
                ShopItem item = ShopService.singleton.Get(ArgInt(args, 0));
                return item != null ? item.Price : 0;
            });

            lua.SetGlobalFunction("Game_BuyShopItem", args =>
            {
                return ShopService.singleton.Buy(ArgInt(args, 0));
            });

            // —— 成就 ——

            lua.SetGlobalFunction("Game_GetAchievementCount", args =>
            {
                return AchievementService.singleton.TotalCount;
            });

            lua.SetGlobalFunction("Game_GetAchievementTitle", args =>
            {
                AchievementItem item = AchievementService.singleton.Get(ArgInt(args, 0));
                return item != null ? item.Title : string.Empty;
            });

            lua.SetGlobalFunction("Game_GetAchievementDesc", args =>
            {
                AchievementItem item = AchievementService.singleton.Get(ArgInt(args, 0));
                return item != null ? item.Description : string.Empty;
            });

            lua.SetGlobalFunction("Game_GetAchievementProgress", args =>
            {
                AchievementItem item = AchievementService.singleton.Get(ArgInt(args, 0));
                return item != null ? item.Progress : 0;
            });

            lua.SetGlobalFunction("Game_GetAchievementTarget", args =>
            {
                AchievementItem item = AchievementService.singleton.Get(ArgInt(args, 0));
                return item != null ? item.Target : 0;
            });

            lua.SetGlobalFunction("Game_IsAchievementUnlocked", args =>
            {
                AchievementItem item = AchievementService.singleton.Get(ArgInt(args, 0));
                return item != null && item.Unlocked;
            });

            lua.SetGlobalFunction("Game_IsAchievementClaimed", args =>
            {
                AchievementItem item = AchievementService.singleton.Get(ArgInt(args, 0));
                return item != null && item.Claimed;
            });

            lua.SetGlobalFunction("Game_ClaimAchievement", args =>
            {
                return AchievementService.singleton.Claim(ArgInt(args, 0));
            });
        }

        /// <summary>Lua 数字是 double，这里统一转 int。</summary>
        private static int ArgInt(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return 0;

            try
            {
                return Convert.ToInt32(args[index]);
            }
            catch
            {
                return 0;
            }
        }
    }
}

