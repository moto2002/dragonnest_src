using System;
using System.Collections.Generic;
using NewFramework.Core;

namespace NewFramework.UI
{
    /// <summary>
    /// 多语言字符串表：key → 各语言文本。内置 zh/en 两列，
    /// 运行前可由业务 / 热更层通过 <see cref="Add"/> 追加或覆盖词条。
    /// </summary>
    public static class StringTable
    {
        public const string Zh = "zh";
        public const string En = "en";

        /// <summary>key → (lang → text)。</summary>
        private static readonly Dictionary<string, Dictionary<string, string>> _table =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        /// <summary>表内词条总数（调试 / 测试用）。</summary>
        public static int Count => _table.Count;

        /// <summary>追加或覆盖一条词条。</summary>
        public static void Add(string key, string lang, string text)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(lang)) return;

            Dictionary<string, string> row;
            if (!_table.TryGetValue(key, out row))
            {
                row = new Dictionary<string, string>(StringComparer.Ordinal);
                _table[key] = row;
            }
            row[lang] = text ?? string.Empty;
        }

        /// <summary>按 zh/en 顺序一次性追加（缺省语言自动用 zh 补齐）。</summary>
        public static void AddEntry(string key, string zh, string en)
        {
            Add(key, Zh, zh);
            Add(key, En, en ?? zh);
        }

        /// <summary>查询词条（不做回退，回退逻辑由 Localization 负责）。</summary>
        public static bool TryGet(string lang, string key, out string text)
        {
            text = null;
            if (string.IsNullOrEmpty(key)) return false;

            Dictionary<string, string> row;
            if (!_table.TryGetValue(key, out row)) return false;
            return row.TryGetValue(lang ?? Zh, out text);
        }

        /// <summary>key 是否存在（任意语言）。</summary>
        public static bool Contains(string key) => _table.ContainsKey(key);

        /// <summary>清空整表（测试用）。</summary>
        public static void Clear() => _table.Clear();

        static StringTable()
        {
            // —— 内置默认词条（zh/en）——
            AddEntry("ui.title.login", "DragonNest · 登录", "DragonNest · Login");
            AddEntry("ui.login", "进入游戏", "Enter Game");
            AddEntry("ui.guest_login", "游客登录", "Guest Login");
            AddEntry("ui.player", "玩家", "Player");
            AddEntry("ui.bag", "背包", "Bag");
            AddEntry("ui.shop", "商店", "Shop");
            AddEntry("ui.task", "任务", "Task");
            AddEntry("ui.activity", "活动", "Event");
            AddEntry("ui.dungeon", "副本", "Dungeon");
            AddEntry("ui.logout", "退出登录", "Logout");
            AddEntry("ui.close", "关闭", "Close");
            AddEntry("ui.title.bag", "背包", "Bag");
            AddEntry("ui.bag_empty", "（背包为空）", "(Bag is empty)");
            AddEntry("ui.title.shop", "商店", "Shop");
            AddEntry("ui.buy", "购买", "Buy");
            AddEntry("ui.title.task", "任务", "Task");
            AddEntry("ui.claim", "领取", "Claim");
            AddEntry("ui.title.dungeon", "副本入口", "Dungeon Entrance");
            AddEntry("ui.start_battle", "开始战斗", "Start Battle");
            AddEntry("ui.return_town", "返回主城", "Return to Town");
            AddEntry("ui.loading", "正在加载…", "Loading…");
            AddEntry("ui.new_version", "发现新版本", "New Version Found");
            AddEntry("ui.confirm_download", "确认下载", "Download");
            AddEntry("ui.cancel", "取消", "Cancel");
            AddEntry("ui.update_failed", "更新失败", "Update Failed");
            AddEntry("ui.retry", "重试", "Retry");
        }
    }

    /// <summary>
    /// 本地化管理器：持当前语言，取词统一走 <see cref="GetString"/>；
    /// 缺失当前语言时回退 zh 并 warning，key 完全不存在时告警并原样返回 key。
    /// 切换语言广播 <see cref="LanguageChanged"/>，由 UILocalize 订阅实现
    /// 已打开窗口文本即时刷新。
    /// </summary>
    public sealed class Localization : Singleton<Localization>
    {
        // 启动时读取用户上次选择的语言（无存档则默认 zh），实现跨启动保留
        private string _language = XUserSettings.Language;

        /// <summary>当前语言（默认 zh）。</summary>
        public string Language => _language;

        /// <summary>语言切换后广播（参数为新语言）。</summary>
        public event Action<string> LanguageChanged;

        /// <summary>切换语言并广播事件；语言相同则无操作。</summary>
        public void SetLanguage(string lang)
        {
            if (string.IsNullOrEmpty(lang) || lang == _language) return;

            _language = lang;
            // 持久化用户选择（脏标记，暂停/退出时统一落盘）
            XUserSettings.Language = lang;
            XDebug.singleton.AddLog("[Localization] 切换语言: ", lang,
                " (词条数=", StringTable.Count.ToString(), ")");
            LanguageChanged?.Invoke(lang);
        }

        /// <summary>
        /// 取词：优先当前语言 → 回退 zh → key 不存在时 warning 并返回 key 本身。
        /// </summary>
        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;

            string text;
            if (StringTable.TryGet(_language, key, out text)) return text;
            if (_language != StringTable.Zh && StringTable.TryGet(StringTable.Zh, key, out text))
            {
                XDebug.singleton.AddWarningLog("[Localization] 缺失语言词条，回退 zh: key=", key,
                    " lang=", _language);
                return text;
            }

            XDebug.singleton.AddWarningLog("[Localization] 缺失词条: key=", key,
                " lang=", _language);
            return key;
        }

        /// <summary>静态便捷取词。</summary>
        public static string GetString(string key) => singleton.Get(key);

        /// <summary>访问字符串表（追加业务词条）。</summary>
        public static void AddEntry(string key, string zh, string en) => StringTable.AddEntry(key, zh, en);
    }
}
