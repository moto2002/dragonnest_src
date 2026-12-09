using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NewFramework.Platform;

namespace NewFramework.Core
{
    /// <summary>
    /// 文件日志落地器。原版 XUtliPoolLib.XFileLog（MonoBehaviour 子类），现代化重写。
    /// 修复原版 bug：RegisterLogCallback 只注册一次（原版在 Update 里每帧重复调用）。
    ///
    /// 使用：Bootstrap 里调用 XFileLogger.Singleton.Start()，之后自动收到
    /// UnityEngine.Application.logMessageReceived 回调写入 persistentDataPath 下的 .log 文件。
    /// 同时暴露 AddCustomLog(string) 接口给框架层主动追加日志。
    /// </summary>
    public sealed class XFileLogger : Singleton<XFileLogger>
    {
        private const int QUEUE_SIZE = 20;
        private const int MAX_AGE_DAYS = 1;

        /// <summary>崩溃/错误前主动追加的诊断日志，原版 AddErrorLog("AddErrorLog: ...") 写入这里。</summary>
        public readonly Queue<string> CustomLogQueue = new Queue<string>();

        public static string RoleName = string.Empty;
        public static string ServerID = string.Empty;
        public static string OpenID = string.Empty;

        private string _outpath = string.Empty;
        private bool _logOpen = true;
        private bool _firstError = true;

        private UnityEngine.Application.LogCallback _callback;

        // —— 外部注入 ——

        /// <summary>返回 persistentDataPath。Bootstrap 注入。</summary>
        public static Func<string> GetPersistentDataPath { get; set; }
            = () => UnityEngine.Application.persistentDataPath;

        /// <summary>时间戳 provider（可注入方便测试）。</summary>
        public static Func<DateTime> NowProvider { get; set; }
            = () => DateTime.Now;

        // ============================================================
        //  生命周期
        // ============================================================

        public override bool Init()
        {
            var now = NowProvider();
            var path = GetPersistentDataPath();

            _outpath = Path.Combine(path,
                $"{now.Year:0000}{now.Month:00}{now.Day:00}_{now.Hour:00}{now.Minute:00}{now.Second:00}.log");

            // iOS 要加 /private 前缀（原版逻辑）
            if (UnityEngine.Application.platform == UnityEngine.RuntimePlatform.IPhonePlayer)
                _outpath = "/private" + _outpath;

            _callback = new UnityEngine.Application.LogCallback(HandleLog);
            UnityEngine.Application.logMessageReceived += _callback;

            CleanOldLogs();

            GameDebug.singleton.Log("[XFileLogger] Start → ", _outpath);
            return true;
        }

        public override void Uninit()
        {
            if (_callback != null)
            {
                UnityEngine.Application.logMessageReceived -= _callback;
                _callback = null;
            }
        }

        // ============================================================
        //  Logging
        // ============================================================

        public void HandleLog(string logString, string stackTrace, UnityEngine.LogType type)
        {
            if (!_logOpen) return;
            WriterLog(logString);

            if (type == UnityEngine.LogType.Error || type == UnityEngine.LogType.Exception)
            {
                if (_firstError)
                {
                    _firstError = false;
                    WriterLog("--- StackTrace ---");
                    WriterLog(stackTrace);
                    // 把 CustomLogQueue 里的诊断日志也落盘
                    while (CustomLogQueue.Count > 0)
                        WriterLog("CUSTOM: " + CustomLogQueue.Dequeue());
                }
            }
        }

        public void WriterLog(string logString)
        {
            try
            {
                var now = NowProvider();
                string line = $"[{now:yyyy/MM/dd HH:mm:ss.fff}]{logString}";
                using (var sw = new StreamWriter(_outpath, true, Encoding.UTF8))
                {
                    sw.WriteLine(line);
                }
                // iOS / Android 设 NoBackup 避免被 iCloud / Google Backup 同步
                var platform = InterfaceRegistry.singleton.Get<IPlatform>();
                platform?.SetNoBackupFlag(_outpath);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[XFileLogger] Write failed: " + ex.Message);
            }
        }

        public static void AddCustomLog(string customLog)
        {
            var inst = singleton;
            if (inst == null) return;
            inst.CustomLogQueue.Enqueue(customLog);
            while (inst.CustomLogQueue.Count > QUEUE_SIZE)
                inst.CustomLogQueue.Dequeue();
        }

        // ============================================================
        //  辅助
        // ============================================================

        /// <summary>清理 persistentDataPath 下超过 1 天的 .log 文件。原版 Start 里做的，挪到这里独立方法。</summary>
        public void CleanOldLogs()
        {
            try
            {
                string dir = Path.GetDirectoryName(_outpath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

                var cutoff = NowProvider().AddDays(-MAX_AGE_DAYS);
                foreach (var file in Directory.GetFiles(dir, "*.log"))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        if (fi.CreationTimeUtc < cutoff.ToUniversalTime())
                            fi.Delete();
                    }
                    catch { /* 单个删不掉不阻断 */ }
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[XFileLogger] CleanOldLogs skipped: " + ex.Message);
            }
        }

        public string OutPath => _outpath;
        public bool IsOpen => _logOpen;
    }
}
