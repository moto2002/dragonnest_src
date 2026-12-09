using UnityEngine;

namespace GameLogin
{
    /// <summary>
    /// 登录态持久化（PlayerPrefs）。
    ///
    /// 保存内容：账号 + 玩家信息 + 上次登录服务器。
    /// 用途：
    ///   1. 下次启动自动登录（GameUIFlow 读取）；
    ///   2. 断线重连后静默恢复会话（SessionKeeper 读取）。
    ///
    /// 清理：主动退出登录 / 账号失效时调用 Clear()。
    /// </summary>
    public static class PlayerSession
    {
        private const string KeyAccount = "dn.session.account";
        private const string KeyPlayerId = "dn.session.playerId";
        private const string KeyLevel = "dn.session.level";
        private const string KeyDiamond = "dn.session.diamond";
        private const string KeyName = "dn.session.name";
        private const string KeyHost = "dn.session.host";
        private const string KeyPort = "dn.session.port";
        private const string KeyTime = "dn.session.time";
        /// <summary>成长进度独立键：避免被登录时的会话等级覆盖（S3）。</summary>
        private const string KeyProgressLevel = "dn.session.progressLevel";
        private const string KeyExp = "dn.session.exp";

        private static bool _loaded;
        private static string _account;
        private static PlayerInfo _player;
        private static string _host;
        private static int _port;
        private static int _savedLevel;
        private static long _savedExp;

        /// <summary>是否存在有效登录态。</summary>
        public static bool HasSession
        {
            get { EnsureLoaded(); return !string.IsNullOrEmpty(_account); }
        }

        public static string Account
        {
            get { EnsureLoaded(); return _account; }
        }

        public static PlayerInfo Player
        {
            get { EnsureLoaded(); return _player; }
        }

        public static string Host
        {
            get { EnsureLoaded(); return _host; }
        }

        public static int Port
        {
            get { EnsureLoaded(); return _port; }
        }

        /// <summary>成长进度等级（0 表示无存档，S3 使用独立键，不受登录等级覆盖）。</summary>
        public static int SavedLevel
        {
            get { EnsureLoaded(); return _savedLevel; }
        }

        /// <summary>成长进度经验。</summary>
        public static long SavedExp
        {
            get { EnsureLoaded(); return _savedExp; }
        }

        /// <summary>写入成长进度（升级/通关/返回主城时调用）。</summary>
        public static void SetProgress(int level, long exp)
        {
            EnsureLoaded();
            _savedLevel = level < 0 ? 0 : level;
            _savedExp = exp < 0L ? 0L : exp;
            PlayerPrefs.SetInt(KeyProgressLevel, _savedLevel);
            PlayerPrefs.SetString(KeyExp, _savedExp.ToString());
            PlayerPrefs.Save();
        }

        /// <summary>启动时调用一次（也可由任意访问器懒加载）。</summary>
        public static void Load()
        {
            _account = PlayerPrefs.GetString(KeyAccount, string.Empty);
            _player = new PlayerInfo
            {
                PlayerId = PlayerPrefs.GetInt(KeyPlayerId, 0),
                Level = PlayerPrefs.GetInt(KeyLevel, 0),
                Diamond = PlayerPrefs.GetInt(KeyDiamond, 0),
                Name = PlayerPrefs.GetString(KeyName, string.Empty),
            };
            _host = PlayerPrefs.GetString(KeyHost, string.Empty);
            _port = PlayerPrefs.GetInt(KeyPort, 0);
            _savedLevel = PlayerPrefs.GetInt(KeyProgressLevel, 0);
            long exp = 0L;
            long.TryParse(PlayerPrefs.GetString(KeyExp, "0"), out exp);
            _savedExp = exp < 0L ? 0L : exp;
            _loaded = true;
        }

        public static void Save(string account, PlayerInfo player, string host, int port)
        {
            if (string.IsNullOrEmpty(account)) return;

            _account = account;
            _player = player;
            _host = host ?? string.Empty;
            _port = port;
            _loaded = true;

            PlayerPrefs.SetString(KeyAccount, account);
            PlayerPrefs.SetInt(KeyPlayerId, player.PlayerId);
            PlayerPrefs.SetInt(KeyLevel, player.Level);
            PlayerPrefs.SetInt(KeyDiamond, player.Diamond);
            PlayerPrefs.SetString(KeyName, player.Name ?? string.Empty);
            PlayerPrefs.SetString(KeyHost, _host);
            PlayerPrefs.SetInt(KeyPort, port);
            PlayerPrefs.SetString(KeyTime, System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            PlayerPrefs.Save();
        }

        public static void Clear()
        {
            _account = null;
            _player = default;
            _host = null;
            _port = 0;
            _savedLevel = 0;
            _savedExp = 0L;
            _loaded = true;

            PlayerPrefs.DeleteKey(KeyAccount);
            PlayerPrefs.DeleteKey(KeyPlayerId);
            PlayerPrefs.DeleteKey(KeyLevel);
            PlayerPrefs.DeleteKey(KeyDiamond);
            PlayerPrefs.DeleteKey(KeyName);
            PlayerPrefs.DeleteKey(KeyHost);
            PlayerPrefs.DeleteKey(KeyPort);
            PlayerPrefs.DeleteKey(KeyProgressLevel);
            PlayerPrefs.DeleteKey(KeyExp);
            PlayerPrefs.DeleteKey(KeyTime);
            PlayerPrefs.Save();
        }

        private static void EnsureLoaded()
        {
            if (!_loaded) Load();
        }
    }
}
