using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using NewFramework.Core;
using NewFramework.UnityBridge;

namespace NewFramework.Version
{
    /// <summary>
    /// 版本 manifest 下载端（B2 Handle 链的起点）。
    /// 对应原版 XUpdater.XVersion（MonoBehaviour + WWW），这里改成普通类 + UnityWebRequest：
    ///
    ///   ServerDownload(HandleVersionDownload, HandleVersionLoaded)
    ///     1. 拼 URL：HostUrl + PlatformSuffix + manifest.{TargetVersion}.assetbundle + ?token=
    ///     2. 下载 assetbundle → LoadAsset&lt;TextAsset&gt;("manifest")
    ///     3. 失败时降级尝试同名 .json（开发期/自建 CDN）
    ///     4. callback1(text) → AsyncVersionProcessRequest（后台线程解析 + 校验）
    ///     5. 轮询该请求 IsDone → callback2(IsCorrect) → XUpdater 切 CompareVersion
    /// </summary>
    public sealed class XVersion
    {
        /// <summary>原版 XVersion.LOCAL_VERSION_FILE。</summary>
        public const string LOCAL_VERSION_FILE = "manifest.asset";

        private static readonly Lazy<XVersion> _instance = new Lazy<XVersion>(() => new XVersion());
        public static XVersion Instance => _instance.Value;

        /// <summary>当前启动模式（决定 PatchPrefix）。</summary>
        public LaunchMode Mode { get; set; } = LaunchMode.Dev;

        /// <summary>单次下载超时（秒）。</summary>
        public float TimeoutSeconds { get; set; } = 15f;

        /// <summary>原版 XVersion.VERSION_FILE。</summary>
        public static string GetVersionFile(string targetVersion)
            => $"manifest.{targetVersion}.assetbundle";

        /// <summary>原版 XVersion.GetLocalVersion：persistentDataPath/update/manifest.asset。</summary>
        public static string GetLocalVersion()
        {
            string updateDir = System.IO.Path.Combine(Application.persistentDataPath, "update");
            System.IO.Directory.CreateDirectory(updateDir);
            return System.IO.Path.Combine(updateDir, LOCAL_VERSION_FILE);
        }

        // ============================================================
        //  ServerDownload
        // ============================================================

        public void ServerDownload(Handles.HandleVersionDownload callback1,
                                   Handles.HandleVersionLoaded callback2)
        {
            FrameworkDispatcher.StartCoroutine(DownloadVersion(callback1, callback2));
        }

        private IEnumerator DownloadVersion(Handles.HandleVersionDownload callback1,
                                            Handles.HandleVersionLoaded callback2)
        {
            string suffix = Caching.GetPlatformSuffix(Application.platform, Mode);
            string targetVersion = VersionChecker.Instance.TargetVersion;

            string url = VersionChecker.Instance.ManifestUrlOverride;
            if (string.IsNullOrEmpty(url))
            {
                url = Caching.singleton.GetManifestUrl(suffix, targetVersion);
            }

            XDebug.singleton.AddLog("[XVersion] connecting: ", url);

            TextAsset manifest = null;
            string error = null;
            UnityEngine.AssetBundle manifestAb = null;

            // —— 1) 原版方式：manifest.{ver}.assetbundle 里装 TextAsset("manifest") ——
            //     注意：bundle 必须等 callback 读完 TextAsset.bytes 之后再 Unload，否则数据会失效
            var req = UnityWebRequestAssetBundle.GetAssetBundle(url);
            req.timeout = Mathf.CeilToInt(TimeoutSeconds);
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                var handler = req.downloadHandler as DownloadHandlerAssetBundle;
                manifestAb = handler != null ? handler.assetBundle : null;
                if (manifestAb != null)
                {
                    manifest = manifestAb.LoadAsset<TextAsset>("manifest");
                }
                else
                {
                    error = "manifest assetBundle is null";
                }
            }
            else
            {
                error = string.IsNullOrEmpty(req.error) ? "HTTP " + req.responseCode : req.error;
                XDebug.singleton.AddWarningLog("[XVersion] AB manifest failed: ", error);
            }

            // —— 2) 纯 JSON 降级（开发期测试 bundle）——
            if (manifest == null && url.EndsWith(".assetbundle", StringComparison.OrdinalIgnoreCase))
            {
                string jsonUrl = url.Substring(0, url.Length - ".assetbundle".Length) + ".json";
                using (var req2 = UnityWebRequest.Get(jsonUrl))
                {
                    req2.timeout = Mathf.CeilToInt(TimeoutSeconds);
                    yield return req2.SendWebRequest();

                    if (req2.result == UnityWebRequest.Result.Success && req2.downloadHandler != null)
                    {
                        string json = Encoding.UTF8.GetString(req2.downloadHandler.data);
                        manifest = new TextAsset(json);
                        error = null;
                        XDebug.singleton.AddLog("[XVersion] JSON manifest OK: ", json.Length.ToString(), " bytes");
                    }
                }
            }

            if (manifest == null)
            {
                XDebug.singleton.AddErrorLog("[XVersion] fetch manifest failed: ", error ?? "unknown");
                if (manifestAb != null) manifestAb.Unload(false);
                req.Dispose();
                callback2?.Invoke(false);
                yield break;
            }

            // —— 3) HandleVersionDownload：后台线程解析（B4：MD5 头 + XML 优先）——
            AsyncVersionProcessRequest proc = callback1 != null ? callback1(manifest) : null;
            if (proc != null)
            {
                while (!proc.IsDone) yield return null;
            }

            // —— 4) HandleVersionLoaded ——
            callback2?.Invoke(proc != null && proc.IsCorrect);

            // 此时 TextAsset.bytes 已经读完，可以安全卸载
            if (manifestAb != null) manifestAb.Unload(false);
            req.Dispose();
        }
    }
}
