using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Table.Config;
using GameLogin;

namespace GameUI
{
    /// <summary>任务进度事件键（业务侧上报，任务定义按 key 匹配）。</summary>
    public static class TaskEvents
    {
        public const string Login = "login";
        public const string DungeonClear = "dungeon_clear";
        public const string Kill = "kill";
    }

    /// <summary>一条任务定义（本地演示数据；真实项目由服务器下发）。</summary>
    public sealed class TaskItem
    {
        public int Id;
        public string Title;
        public string EventKey;
        public int RewardDiamond;
        public int Target;
        public int Progress;
        public bool Claimed;

        public bool Completed => Progress >= Target;
    }

    /// <summary>
    /// 任务数据与奖励结算（业务层示例）。
    ///
    /// 结算链路：
    ///   事件上报（登录/通关/击杀）→ ReportProgress 推进进度
    ///   → 完成后 Claim（未完成不允许领取）→ LoginService.AddDiamond（真实加钻）
    ///   → PlayerSession 同步落盘（下次自动登录钻石不丢）
    ///   → Lua 读取 Game_GetPlayerDiamond() 刷新界面
    ///
    /// 领取记录与进度按账号持久化到 PlayerPrefs，避免重复领取与进度丢失。
    /// 真实项目里“任务是否完成/奖励是否可领”应由服务器校验，这里只做客户端演示。
    /// </summary>
    public sealed class TaskService : Singleton<TaskService>
    {
        private const string ClaimPrefPrefix = "dn.task.claimed.";
        private const string ProgressPrefPrefix = "dn.task.progress.";

        private readonly List<TaskItem> _tasks = new List<TaskItem>();

        /// <summary>是否读写 PlayerPrefs（自动化测试置 false，避免污染真实存档）。</summary>
        public bool Persist = true;

        public IReadOnlyList<TaskItem> Tasks => _tasks;

        public TaskService() => Reset();

        /// <summary>重建任务列表并载入当前账号的领取记录/进度（每次登录后调用）。</summary>
        public void Reset()
        {
            _tasks.Clear();
            Add(1, "每日登录", TaskEvents.Login, 100, 1);
            Add(2, "通关副本 1 次", TaskEvents.DungeonClear, 200, 1);
            Add(3, "击败 3 个目标", TaskEvents.Kill, 300, 3);

            LoadPersisted();
        }

        /// <summary>
        /// 用 RandomTaskTable 行重建任务目录（P9-6.2 表驱动）。
        /// 空表/全行无效时返回 false 并保留当前目录，避免覆盖演示数据。
        /// 奖励取 TaskReward 首组 (itemId, count) 的 count；目标取 TaskParam（&lt;=0 按 1）。
        /// </summary>
        public bool LoadTable(IList<RandomTaskTable.RowData> rows)
        {
            if (rows == null || rows.Count == 0) return false;

            var loaded = new List<TaskItem>();
            for (int i = 0; i < rows.Count; i++)
            {
                RandomTaskTable.RowData row = rows[i];
                if (row == null) continue;

                string eventKey = MapCondition(row.TaskCondition);
                if (eventKey == null) continue;

                int reward = row.TaskReward.Count > 0 ? row.TaskReward[0, 1] : 0;
                int target = row.TaskParam > 0 ? row.TaskParam : 1;
                string title = string.IsNullOrEmpty(row.TaskTitle) ? "任务" + row.TaskID : row.TaskTitle;

                loaded.Add(new TaskItem
                {
                    Id = row.TaskID,
                    Title = title,
                    EventKey = eventKey,
                    RewardDiamond = reward,
                    Target = target,
                });
            }

            if (loaded.Count == 0) return false;

            _tasks.Clear();
            _tasks.AddRange(loaded);
            LoadPersisted();
            return true;
        }

        /// <summary>TaskCondition → 进度事件键；未知条件返回 null（跳过该行）。</summary>
        public static string MapCondition(int condition)
        {
            switch (condition)
            {
                case 1: return TaskEvents.Login;
                case 2: return TaskEvents.DungeonClear;
                case 3: return TaskEvents.Kill;
                default: return null;
            }
        }

        /// <summary>目录重建后统一载入持久化并上报登录事件。</summary>
        private void LoadPersisted()
        {
            LoadClaimed();
            LoadProgress();
            ReportProgress(TaskEvents.Login, 1);
        }

        /// <summary>按 1 基下标取任务（越界返回 null）。</summary>
        public TaskItem Get(int index)
        {
            int i = index - 1;
            return i >= 0 && i < _tasks.Count ? _tasks[i] : null;
        }

        /// <summary>上报任务进度（如通关/击杀）。返回是否有任务进度发生变化。</summary>
        public bool ReportProgress(string eventKey, int amount)
        {
            if (string.IsNullOrEmpty(eventKey) || amount <= 0) return false;

            bool changed = false;
            for (int i = 0; i < _tasks.Count; i++)
            {
                TaskItem task = _tasks[i];
                if (task.Claimed || task.EventKey != eventKey) continue;
                if (task.Progress >= task.Target) continue;

                int next = Mathf.Min(task.Target, task.Progress + amount);
                if (next == task.Progress) continue;

                task.Progress = next;
                changed = true;
                if (task.Completed)
                    XDebug.singleton.AddLog("[TaskService] 任务完成: ", task.Title);
            }

            if (changed) SaveProgress();
            return changed;
        }

        /// <summary>
        /// 登录后把已领取任务的奖励补记到玩家数据。
        /// 演示服每次登录固定返回初始钻石，不会带出任务结算结果；
        /// 真实项目应改由服务器在登录包里直接下发结算后的数值。
        /// </summary>
        public void ApplyClaimedRewards()
        {
            int total = 0;
            for (int i = 0; i < _tasks.Count; i++)
            {
                if (_tasks[i].Claimed) total += _tasks[i].RewardDiamond;
            }

            if (total > 0) LoginService.singleton.AddDiamond(total);
        }

        /// <summary>领取任务奖励：需已完成且未领取。返回提示文案。</summary>
        public string Claim(int index)
        {
            TaskItem task = Get(index);
            if (task == null) return "任务不存在";
            if (task.Claimed) return "已领取: " + task.Title;
            if (!task.Completed) return "任务未完成: " + task.Title + "（" + task.Progress + "/" + task.Target + "）";

            task.Claimed = true;
            LoginService.singleton.AddDiamond(task.RewardDiamond);
            SaveClaimed();

            string message = "已领取: " + task.Title + " +" + task.RewardDiamond + " 钻石";
            XDebug.singleton.AddLog("[TaskService] ", message,
                "，当前钻石=", LoginService.singleton.Player.Diamond.ToString());
            return message;
        }

        private void Add(int id, string title, string eventKey, int rewardDiamond, int target)
        {
            _tasks.Add(new TaskItem
            {
                Id = id,
                Title = title,
                EventKey = eventKey,
                RewardDiamond = rewardDiamond,
                Target = target,
            });
        }

        // ============================================================
        //  领取记录 / 进度持久化（按账号）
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

                for (int j = 0; j < _tasks.Count; j++)
                {
                    if (_tasks[j].Id == id) _tasks[j].Claimed = true;
                }
            }
        }

        private void SaveClaimed()
        {
            if (!Persist) return;
            string key = ClaimKey;
            if (key == null) return;

            var ids = new List<string>();
            for (int i = 0; i < _tasks.Count; i++)
            {
                if (_tasks[i].Claimed) ids.Add(_tasks[i].Id.ToString());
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

                for (int j = 0; j < _tasks.Count; j++)
                {
                    if (_tasks[j].Id != id) continue;
                    _tasks[j].Progress = Mathf.Clamp(progress, 0, _tasks[j].Target);
                }
            }
        }

        private void SaveProgress()
        {
            if (!Persist) return;
            string key = ProgressKey;
            if (key == null) return;

            var rows = new List<string>();
            for (int i = 0; i < _tasks.Count; i++)
            {
                TaskItem task = _tasks[i];
                if (task.Progress > 0) rows.Add(task.Id + ":" + task.Progress);
            }

            PlayerPrefs.SetString(key, string.Join(",", rows.ToArray()));
            PlayerPrefs.Save();
        }
    }
}
