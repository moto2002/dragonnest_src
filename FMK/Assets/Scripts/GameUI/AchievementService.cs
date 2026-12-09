using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using GameLogin;

namespace GameUI
{
    /// <summary>成就进度事件键（与任务事件共用的直接复用任务常量，避免漂移）。</summary>
    public static class AchievementEvents
    {
        public const string Login = TaskEvents.Login;
        public const string DungeonClear = TaskEvents.DungeonClear;
        public const string Kill = TaskEvents.Kill;
        public const string ShopBuy = "shop_buy";
    }

    /// <summary>一条成就定义。</summary>
    public sealed class AchievementItem
    {
        public int Id;
        public string Title;
        public string Description;
        public string EventKey;
        public int RewardDiamond;
        public int Target;
        public int Progress;
        public bool Claimed;

        public bool Unlocked => Progress >= Target;
    }

    /// <summary>
    /// 成就数据与奖励结算（业务层示例）。
    ///
    /// 与任务共用一套“事件上报”模型：
    ///   登录/通关/击杀/商店购买 → ReportProgress → 达成解锁（OnUnlocked）
    ///   → Claim（需已解锁且未领取）→ LoginService.AddDiamond → 按账号持久化。
    ///
    /// 进度与领取记录分 key 保存；真实项目里的解锁与发奖应交给服务器校验。
    /// </summary>
    public sealed class AchievementService : Singleton<AchievementService>
    {
        private const string ClaimPrefPrefix = "dn.achievement.claimed.";
        private const string ProgressPrefPrefix = "dn.achievement.progress.";

        private readonly List<AchievementItem> _items = new List<AchievementItem>();

        /// <summary>是否读写 PlayerPrefs（自动化测试置 false）。</summary>
        public bool Persist = true;

        public IReadOnlyList<AchievementItem> Items => _items;

        /// <summary>达成任意成就时触发（可用于弹 Toast）。</summary>
        public event Action<AchievementItem> OnUnlocked;

        public AchievementService() => Reset();

        public int TotalCount => _items.Count;

        public int UnlockedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _items.Count; i++)
                {
                    if (_items[i].Unlocked) count++;
                }
                return count;
            }
        }

        /// <summary>重建成就列表并载入当前账号的进度/领取记录（每次登录后调用）。</summary>
        public void Reset()
        {
            _items.Clear();
            Add(1, "初入江湖", "登录游戏 1 次", AchievementEvents.Login, 50, 1);
            Add(2, "副本新星", "通关副本 1 次", AchievementEvents.DungeonClear, 100, 1);
            Add(3, "以小博大", "击败 5 个目标", AchievementEvents.Kill, 150, 5);
            Add(4, "挥金如土", "在商店购买 1 次", AchievementEvents.ShopBuy, 80, 1);

            LoadClaimed();
            LoadProgress();
            ReportProgress(AchievementEvents.Login, 1);
        }

        /// <summary>按 1 基下标取成就（越界返回 null）。</summary>
        public AchievementItem Get(int index)
        {
            int i = index - 1;
            return i >= 0 && i < _items.Count ? _items[i] : null;
        }

        /// <summary>上报进度；返回是否有成就进度变化。</summary>
        public bool ReportProgress(string eventKey, int amount)
        {
            if (string.IsNullOrEmpty(eventKey) || amount <= 0) return false;

            bool changed = false;
            for (int i = 0; i < _items.Count; i++)
            {
                AchievementItem item = _items[i];
                if (item.Claimed || item.EventKey != eventKey) continue;
                if (item.Progress >= item.Target) continue;

                int next = Mathf.Min(item.Target, item.Progress + amount);
                if (next == item.Progress) continue;

                item.Progress = next;
                changed = true;
                if (item.Unlocked)
                {
                    XDebug.singleton.AddLog("[AchievementService] 成就解锁: ", item.Title);
                    OnUnlocked?.Invoke(item);
                }
            }

            if (changed) SaveProgress();
            return changed;
        }

        /// <summary>登录后补记已领取成就的奖励（演示服不回传历史结算）。</summary>
        public void ApplyClaimedRewards()
        {
            int total = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Claimed) total += _items[i].RewardDiamond;
            }

            if (total > 0) LoginService.singleton.AddDiamond(total);
        }

        /// <summary>领取成就奖励：需已解锁且未领取。返回提示文案。</summary>
        public string Claim(int index)
        {
            AchievementItem item = Get(index);
            if (item == null) return "成就不存在";
            if (item.Claimed) return "已领取: " + item.Title;
            if (!item.Unlocked) return "成就未达成: " + item.Title + "（" + item.Progress + "/" + item.Target + "）";

            item.Claimed = true;
            LoginService.singleton.AddDiamond(item.RewardDiamond);
            SaveClaimed();

            string message = "成就奖励已领取: " + item.Title + " +" + item.RewardDiamond + " 钻石";
            XDebug.singleton.AddLog("[AchievementService] ", message);
            return message;
        }

        private void Add(int id, string title, string description, string eventKey, int rewardDiamond, int target)
        {
            _items.Add(new AchievementItem
            {
                Id = id,
                Title = title,
                Description = description,
                EventKey = eventKey,
                RewardDiamond = rewardDiamond,
                Target = target,
            });
        }

        // ============================================================
        //  持久化（按账号）
        // ============================================================

        private static string ClaimKey
        {
            get
            {
                string account = PlayerSession.Account;
                return string.IsNullOrEmpty(account) ? null : ClaimPrefPrefix + account;
            }
        }

        private static string ProgressKey
        {
            get
            {
                string account = PlayerSession.Account;
                return string.IsNullOrEmpty(account) ? null : ProgressPrefPrefix + account;
            }
        }

        private void LoadClaimed()
        {
            if (!Persist) return;
            string key = ClaimKey;
            if (key == null) return;

            string raw = PlayerPrefs.GetString(key, string.Empty);
            if (string.IsNullOrEmpty(raw)) return;

            string[] ids = raw.Split(',');
            for (int i = 0; i < ids.Length; i++)
            {
                int id;
                if (!int.TryParse(ids[i], out id)) continue;

                for (int j = 0; j < _items.Count; j++)
                {
                    if (_items[j].Id == id) _items[j].Claimed = true;
                }
            }
        }

        private void SaveClaimed()
        {
            if (!Persist) return;
            string key = ClaimKey;
            if (key == null) return;

            var ids = new List<string>();
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Claimed) ids.Add(_items[i].Id.ToString());
            }

            PlayerPrefs.SetString(key, string.Join(",", ids.ToArray()));
            PlayerPrefs.Save();
        }

        private void LoadProgress()
        {
            if (!Persist) return;
            string key = ProgressKey;
            if (key == null) return;

            string raw = PlayerPrefs.GetString(key, string.Empty);
            if (string.IsNullOrEmpty(raw)) return;

            string[] rows = raw.Split(',');
            for (int i = 0; i < rows.Length; i++)
            {
                string[] cols = rows[i].Split(':');
                if (cols.Length < 2) continue;

                int id;
                int progress;
                if (!int.TryParse(cols[0], out id) || !int.TryParse(cols[1], out progress)) continue;

                for (int j = 0; j < _items.Count; j++)
                {
                    if (_items[j].Id != id) continue;
                    _items[j].Progress = Mathf.Clamp(progress, 0, _items[j].Target);
                }
            }
        }

        private void SaveProgress()
        {
            if (!Persist) return;
            string key = ProgressKey;
            if (key == null) return;

            var rows = new List<string>();
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Progress > 0) rows.Add(_items[i].Id + ":" + _items[i].Progress);
            }

            PlayerPrefs.SetString(key, string.Join(",", rows.ToArray()));
            PlayerPrefs.Save();
        }
    }
}
