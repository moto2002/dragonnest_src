using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using NewFramework.Core;
using Caching = NewFramework.Version.Caching;

namespace NewFramework.Lua
{
    /// <summary>
    /// Lua 脚本热修管理器（对应原版 Hotfix.cs + HotfixManager 的远程 Lua 热修链路）。
    ///
    /// 与 XUpdater（bundle 级热更）互补：只管纯脚本层，不动 C# 编译产物。
    ///
    /// 补丁清单（JSON，与 P9-1.x manifest 风格一致）：
    ///   { "version": "2.0.0", "scripts": [ { "name": "Lua/ui_flow.txt", "md5": "..." } ] }
    /// 下载 URL：BaseUrl + "manifest.{version}.json"、BaseUrl + {name}。
    ///
    /// 本地缓存（persistentDataPath/update/hotfix/）：
    ///   version.txt              —— 当前生效补丁版本（落盘，重启恢复）
    ///   {version}/manifest.json  —— 清单缓存
    ///   {version}/{name}         —— 脚本文件（保留目录结构）
    ///
    /// 应用流程（协程，Bootstrap 每帧驱动 Update()）：
    ///   下载清单 → 逐脚本下载 + MD5 校验 → 全部通过才提交：
    ///   落盘 → 注入内存 overrides → 重执行脚本（LuaScriptService.DoFile）。
    ///   任一步失败即整体放弃：内存 overrides 与落盘的上一版原样保留（回滚）。
    /// </summary>
    public sealed class HotfixManager : Singleton<HotfixManager>
    {
        // —— 补丁清单模型（JsonUtility，IL2CPP 安全）——
        [Serializable]
        public class HotfixScriptEntry
        {
            public string name;     // 脚本位置，与 LuaScriptService.DoFile 的 location 一致，如 "Lua/ui_flow.txt"
            public string md5;      // 脚本内容 MD5（32 位小写 hex）
        }

        [Serializable]
        public class HotfixManifest
        {
            public string version;
            public HotfixScriptEntry[] scripts;
        }

        // —— 状态机 ——
        public enum EStatus { Idle, Downloading, Applying, Done, Error }

        private EStatus _status = EStatus.Idle;
        private IEnumerator _coroutine;
        private string _appliedVersion;
        private string _lastError;
        private readonly Dictionary<string, string> _overrides = new Dictionary<string, string>();

        /// <summary>补丁服务器根 URL（清单与脚本都相对它）。为空时 Apply 直接失败。支持 file:// 本地目录。</summary>
        public string BaseUrl { get; set; }

        public EStatus Status => _status;
        public string AppliedVersion => _appliedVersion;
        public string LastError => _lastError;
        public int OverrideCount => _overrides.Count;
        public bool IsRunning => _coroutine != null;

        /// <summary>给 Lua Hotfix_Status() 用的一行状态。</summary>
        public string StatusText =>
            "state=" + _status +
            " version=" + (string.IsNullOrEmpty(_appliedVersion) ? "-" : _appliedVersion) +
            " scripts=" + _overrides.Count.ToString() +
            (string.IsNullOrEmpty(_lastError) ? "" : " error=" + _lastError);

        /// <summary>P8-8：补丁落盘根路径（状态查看器展示用，只读）。</summary>
        public string PatchRootPath => PatchRoot;

        // —— 路径 ——
        // 不依赖 Caching.Init 时序（Bootstrap 里热修恢复在 Caching.Init 之前），
        // 直接用 GetPersistentDataPath 静态委托拼：persistentDataPath/update/hotfix/
        private string PatchRoot => Caching.GetPersistentDataPath() + "/update/hotfix/";
        private string VersionFilePath => PatchRoot + "version.txt";
        private string ManifestUrl(string version) => BaseUrl.TrimEnd('/') + "/manifest." + version + ".json";
        private string ScriptUrl(string name) => BaseUrl.TrimEnd('/') + "/" + name;
        private string VersionDir(string version) => PatchRoot + version + "/";

        // ============================================================
        //  对外 API
        // ============================================================

        /// <summary>
        /// 应用指定版本补丁（异步启动，Bootstrap.Update 逐帧推进）。
        /// 返回 false = 未启动（版本为空 / 已在执行 / 未配置 BaseUrl）。
        /// </summary>
        public bool Apply(string version)
        {
            if (string.IsNullOrEmpty(version))
            {
                XDebug.singleton.AddWarningLog("[Hotfix] Apply 版本号为空，忽略");
                return false;
            }
            if (_coroutine != null)
            {
                XDebug.singleton.AddWarningLog("[Hotfix] Apply 忽略：上一轮补丁仍在执行（", _status.ToString(), "）");
                return false;
            }
            if (string.IsNullOrEmpty(BaseUrl))
            {
                Fail("未配置补丁地址 BaseUrl");
                return false;
            }

            _lastError = null;
            _status = EStatus.Downloading;
            _coroutine = ApplyCoroutine(version);
            XDebug.singleton.AddLog("[Hotfix] 开始应用补丁 ", version, " ← ", ManifestUrl(version));
            return true;
        }

        /// <summary>Bootstrap 每帧调用，推进补丁协程。</summary>
        public void Update()
        {
            if (_coroutine == null) return;

            try
            {
                if (!_coroutine.MoveNext()) _coroutine = null;
            }
            catch (Exception ex)
            {
                Fail("补丁协程异常: " + ex.Message);
                _coroutine = null;
            }
        }

        /// <summary>
        /// 启动时恢复落盘补丁：读 version.txt → 清单缓存 → 脚本文件注入 overrides。
        /// 任一文件缺失则放弃恢复（视为无补丁）。
        /// </summary>
        public void Restore()
        {
            try
            {
                if (!File.Exists(VersionFilePath))
                {
                    XDebug.singleton.AddLog("[Hotfix] 无本地补丁缓存");
                    return;
                }

                string version = File.ReadAllText(VersionFilePath).Trim();
                if (string.IsNullOrEmpty(version))
                {
                    XDebug.singleton.AddWarningLog("[Hotfix] version.txt 为空，放弃恢复");
                    return;
                }

                string manifestPath = VersionDir(version) + "manifest.json";
                if (!File.Exists(manifestPath))
                {
                    XDebug.singleton.AddWarningLog("[Hotfix] 清单缓存缺失，放弃恢复: ", manifestPath);
                    return;
                }

                var manifest = JsonUtility.FromJson<HotfixManifest>(File.ReadAllText(manifestPath));
                if (manifest?.scripts == null || manifest.scripts.Length == 0)
                {
                    XDebug.singleton.AddWarningLog("[Hotfix] 清单缓存解析失败，放弃恢复: ", manifestPath);
                    return;
                }

                var restored = new Dictionary<string, string>();
                for (int i = 0; i < manifest.scripts.Length; i++)
                {
                    var entry = manifest.scripts[i];
                    string path = VersionDir(version) + entry.name;
                    if (!File.Exists(path))
                    {
                        XDebug.singleton.AddWarningLog("[Hotfix] 脚本缓存缺失，放弃恢复: ", path);
                        return;
                    }
                    restored[entry.name] = File.ReadAllText(path);
                }

                foreach (var kv in restored) _overrides[kv.Key] = kv.Value;
                _appliedVersion = version;
                _status = EStatus.Done;
                XDebug.singleton.AddGreenLog("[Hotfix] 恢复本地补丁 v", version, "，脚本 ", restored.Count.ToString(), " 个");
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddErrorLog("[Hotfix] Restore 失败: ", ex.Message);
            }
        }

        /// <summary>查询脚本是否被热修覆盖。</summary>
        public bool TryGetOverride(string location, out string content) => _overrides.TryGetValue(location, out content);

        /// <summary>清空内存 overrides 与落盘版本（测试/回滚到无补丁状态用）。</summary>
        public void ResetToClean()
        {
            _overrides.Clear();
            _appliedVersion = null;
            _lastError = null;
            _status = EStatus.Idle;
            try
            {
                if (File.Exists(VersionFilePath)) File.Delete(VersionFilePath);
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[Hotfix] ResetToClean 删 version.txt 失败: ", ex.Message);
            }
            XDebug.singleton.AddLog("[Hotfix] ResetToClean OK");
        }

        // ============================================================
        //  应用协程：下载 → 校验 → 提交 → 加载
        // ============================================================

        private IEnumerator ApplyCoroutine(string version)
        {
            // 1) 下载清单
            // 注意：外层协程由 Bootstrap.Update 手动 MoveNext，不会自动展开嵌套 IEnumerator
            // （P9-1.2 教训）——必须用 while(nested.MoveNext()) 显式驱动。
            byte[] manifestBytes = null;
            string manifestError = null;
            IEnumerator manifestDownload = DownloadBytes(ManifestUrl(version),
                b => manifestBytes = b, e => manifestError = e);
            while (manifestDownload.MoveNext()) yield return null;
            if (manifestBytes == null)
            {
                Fail("清单下载失败: " + (manifestError ?? "(manifestError=null)"));
                yield break;
            }

            HotfixManifest manifest;
            try { manifest = JsonUtility.FromJson<HotfixManifest>(Encoding.UTF8.GetString(manifestBytes)); }
            catch (Exception ex)
            {
                Fail("清单解析失败: " + ex.Message);
                yield break;
            }
            if (manifest?.scripts == null || manifest.scripts.Length == 0)
            {
                Fail("清单无脚本条目");
                yield break;
            }

            // 2) 逐脚本下载 + MD5 校验（任一失败 → 整体放弃，旧补丁原样保留）
            var downloaded = new List<KeyValuePair<string, string>>(manifest.scripts.Length);   // name → 文本
            for (int i = 0; i < manifest.scripts.Length; i++)
            {
                var entry = manifest.scripts[i];
                if (entry == null || string.IsNullOrEmpty(entry.name))
                {
                    Fail("清单第 " + (i + 1).ToString() + " 条脚本 name 为空");
                    yield break;
                }

                byte[] data = null;
                string error = null;
                IEnumerator scriptDownload = DownloadBytes(ScriptUrl(entry.name),
                    b => data = b, e => error = e);
                while (scriptDownload.MoveNext()) yield return null;
                if (data == null)
                {
                    Fail("脚本下载失败: " + entry.name + " (" + error + ")");
                    yield break;
                }

                string actual = Caching.singleton.GetMD5(data);
                string expected = Caching.NormalizeMd5(entry.md5);
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                {
                    Fail("MD5 校验失败: " + entry.name + " expected=" + expected + " actual=" + actual);
                    yield break;
                }

                downloaded.Add(new KeyValuePair<string, string>(entry.name, Encoding.UTF8.GetString(data)));
            }

            // 3) 全部通过 → 提交：落盘（按版本目录隔离，回滚只需还原 version.txt + overrides）
            _status = EStatus.Applying;
            string prevVersion = _appliedVersion;
            try
            {
                string dir = VersionDir(version);
                for (int i = 0; i < downloaded.Count; i++)
                {
                    string path = dir + downloaded[i].Key;
                    string folder = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
                    File.WriteAllText(path, downloaded[i].Value);
                }
                File.WriteAllText(dir + "manifest.json", Encoding.UTF8.GetString(manifestBytes));
                File.WriteAllText(VersionFilePath, version);
            }
            catch (Exception ex)
            {
                // 落盘失败：若之前有生效版本则还原 version.txt，overrides 不动
                try
                {
                    if (!string.IsNullOrEmpty(prevVersion))
                        File.WriteAllText(VersionFilePath, prevVersion);
                }
                catch { /* 回滚尽力而为 */ }
                Fail("补丁落盘失败: " + ex.Message);
                yield break;
            }

            // 4) 注入内存 overrides 并重执行脚本（加载失败 → 回滚到上一版）
            var snapshot = new Dictionary<string, string>(_overrides);
            var lua = LuaScriptService.singleton;
            for (int i = 0; i < downloaded.Count; i++)
            {
                _overrides[downloaded[i].Key] = downloaded[i].Value;
            }

            if (lua.IsAvailable)
            {
                for (int i = 0; i < downloaded.Count; i++)
                {
                    if (!lua.DoFile(downloaded[i].Key))
                    {
                        // 回滚：还原 overrides 与 version.txt
                        _overrides.Clear();
                        foreach (var kv in snapshot) _overrides[kv.Key] = kv.Value;
                        try { File.WriteAllText(VersionFilePath, prevVersion ?? string.Empty); } catch { }
                        Fail("脚本加载失败，已回滚: " + downloaded[i].Key);
                        yield break;
                    }
                }
            }
            else
            {
                XDebug.singleton.AddWarningLog("[Hotfix] Lua 未接入，补丁仅缓存不执行");
            }

            _appliedVersion = version;
            _status = EStatus.Done;
            XDebug.singleton.AddGreenLog("[Hotfix] 补丁 v", version, " 应用成功，脚本 ",
                                         downloaded.Count.ToString(), " 个已生效");
            yield break;
        }

        /// <summary>进入 Error 状态（内存 overrides 与已落盘旧版不动 → 回滚）。</summary>
        private void Fail(string reason)
        {
            _status = EStatus.Error;
            _lastError = reason;
            XDebug.singleton.AddErrorLog("[Hotfix] ", reason, "（保留上一版补丁，回滚完成）");
        }

        // ============================================================
        //  下载（UnityWebRequest；手动 MoveNext 下协程只认 yield return null，轮询 isDone）
        // ============================================================

        private static IEnumerator DownloadBytes(string url, Action<byte[]> onOk, Action<string> onFail)
        {
            XDebug.singleton.AddLog("[Hotfix][diag] DownloadBytes start: ", url);
            using (var req = UnityWebRequest.Get(url))
            {
                UnityWebRequestAsyncOperation op;
                try { op = req.SendWebRequest(); }
                catch (Exception ex)
                {
                    XDebug.singleton.AddErrorLog("[Hotfix][diag] SendWebRequest threw: ", ex.GetType().Name, " ", ex.Message);
                    onFail?.Invoke("SendWebRequest threw: " + ex.Message);
                    yield break;
                }

                int waited = 0;
                while (!op.isDone)
                {
                    waited++;
                    yield return null;
                }

                XDebug.singleton.AddLog("[Hotfix][diag] DownloadBytes done: waited=", waited.ToString(),
                                        " result=", req.result.ToString(),
                                        " err=", req.error ?? "(null)",
                                        " code=", req.responseCode.ToString(),
                                        " bytes=", (req.downloadHandler != null && req.downloadHandler.data != null
                                            ? req.downloadHandler.data.Length.ToString() : "-1"));

#if UNITY_2020_1_OR_NEWER
                bool failed = req.result != UnityWebRequest.Result.Success;
#else
                bool failed = req.isHttpError || req.isNetworkError;
#endif
                if (failed)
                {
                    onFail?.Invoke("result=" + req.result + " err=" + req.error +
                                   " code=" + req.responseCode + " bytes=" +
                                   (req.downloadHandler != null && req.downloadHandler.data != null
                                       ? req.downloadHandler.data.Length.ToString()
                                       : "-1"));
                    yield break;
                }
                onOk?.Invoke(req.downloadHandler.data);
            }
        }
    }
}
