using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Platform;

namespace NewFramework.Version
{
    /// <summary>
    /// 更新缓存管理器单例。对应反编译工程 XUpdater.XCaching。
    /// 从 XPlatform.GetHostUrl() / GetVersionServer() 读 CDN 地址，
    /// 用 LaunchMode 算 PatchPrefix（Patch/Live/、Patch/PreProduct/、Patch/Dev/），
    /// 再拼平台后缀（Android/、IOS/）得到最终远端路径。
    /// </summary>
    public sealed class Caching : Singleton<Caching>
    {
        private const string UpdateDirectory = "/update/";

        // —— 可配置字段 ——
        private string _hostUrl = string.Empty;
        private string _versionServer = string.Empty;
        private string _updatePath = string.Empty;

        // —— 外部注入点（Unity 侧在 Init 前赋值）——

        /// <summary>返回 Application.persistentDataPath。纯 C# 测试里给临时目录。</summary>
        public static Func<string> GetPersistentDataPath { get; set; } = () => Path.GetTempPath();

        // —— 公共只读属性 ——

        /// <summary>CDN 根 URL，比如 "https://image.lzgjx.qq.com/Official/"。</summary>
        public string HostUrl      => _hostUrl;

        /// <summary>版本服务器 host:port（给未来的 CheckServer 命令用）。</summary>
        public string VersionServer => _versionServer;

        /// <summary>本地更新缓存目录：persistentDataPath/update/。</summary>
        public string UpdatePath   => _updatePath;

        // —— 生命周期 ——

        public override bool Init()
        {
            // 原版从 IPlatform 读 HostUrl 和 VersionServer
            var platform = InterfaceRegistry.singleton.Get<IPlatform>();
            _hostUrl      = platform?.GetHostUrl()      ?? string.Empty;
            _versionServer = platform?.GetVersionServer() ?? string.Empty;
            _updatePath   = GetPersistentDataPath() + UpdateDirectory;

            // 确保目录存在
            if (!Directory.Exists(_updatePath))
            {
                try { Directory.CreateDirectory(_updatePath); }
                catch (Exception ex)
                {
                    GameDebug.singleton.Error("[Caching] Create update path failed: ", ex.Message);
                }
            }

            GameDebug.singleton.Log("[Caching] Init: UpdatePath=", _updatePath, ", HostUrl=", _hostUrl);
            return true;
        }

        // ============================================================
        //  原版镜像：PatchPrefix + Platform 路径计算
        // ============================================================

        /// <summary>
        /// 根据 LaunchMode 计算 PatchPrefix。对应原版 XUpdater.PatchPrefix()：
        ///   Live → "Patch/Live/"
        ///   Test → "Patch/PreProduct/"
        ///   Dev  → "Patch/Dev/"
        /// </summary>
        public static string PatchPrefix(LaunchMode mode)
        {
            return mode switch
            {
                LaunchMode.Live => "Patch/Live/",
                LaunchMode.Test => "Patch/PreProduct/",
                LaunchMode.Dev  => "Patch/Dev/",
                _               => "Patch/Live/",
            };
        }

        /// <summary>
        /// 根据 RuntimePlatform 算平台后缀。原版 XUpdater.Init() 里硬编码：
        ///   Android → PatchPrefix + "Android/"
        ///   iOS     → PatchPrefix + "IOS/"
        ///   其他    → PatchPrefix + "/"
        /// Unity 侧调用时传入 Application.platform 即可。
        /// </summary>
        public static string GetPlatformSuffix(UnityEngine.RuntimePlatform platform, LaunchMode mode)
        {
            string prefix = PatchPrefix(mode);
            return platform switch
            {
                UnityEngine.RuntimePlatform.Android    => prefix + "Android/",
                UnityEngine.RuntimePlatform.IPhonePlayer => prefix + "IOS/",
                _                                        => prefix,
            };
        }

        // ============================================================
        //  URL & 路径工具
        // ============================================================

        /// <summary>
        /// 远端 bundle 下载 URL（带 token 防缓存）。对应原 XCaching.GetDownloadUrl + MakeToken。
        ///   URL = HostUrl + PlatformSuffix + bundleName + ".assetbundle" + "?token=..."
        /// </summary>
        public string GetDownloadUrl(string bundleName, string platformSuffix)
        {
            string baseUrl = HostUrl + platformSuffix + bundleName + ".assetbundle";
            return MakeToken(baseUrl);
        }

        /// <summary>
        /// 远端 manifest URL。对应原 XVersion.VERSION_FILE 拼接：
        ///   URL = HostUrl + PlatformSuffix + "manifest.{targetVersion}.assetbundle" + "?token=..."
        /// </summary>
        public string GetManifestUrl(string platformSuffix, string targetVersion)
        {
            string manifestFile = $"manifest.{targetVersion}.assetbundle";
            string baseUrl = HostUrl + platformSuffix + manifestFile;
            return MakeToken(baseUrl);
        }

        /// <summary>
        /// 本地 manifest 路径（persistentDataPath/update/manifest.asset）。
        /// 对应原 XVersion.LOCAL_VERSION_FILE。
        /// </summary>
        public string GetLocalManifestPath()
        {
            return UpdatePath + "manifest.asset";
        }

        /// <summary>
        /// 本地 bundle 完整路径。对应原 XCaching.GetLocalPath。
        ///   path = persistentDataPath/update/{bundleName}.assetbundle
        /// </summary>
        public string GetLocalPath(string bundleName)
        {
            return Path.Combine(_updatePath, bundleName + ".assetbundle");
        }

        /// <summary>
        /// 给 URL 拼 ?token=DateTime.Now.Ticks 防 CDN 缓存。对应原 XCaching.MakeToken。
        /// </summary>
        public string MakeToken(string url)
        {
            return url + (url.Contains('?') ? "&" : "?") + "token=" + DateTime.Now.Ticks.ToString();
        }

        // ============================================================
        //  MD5
        // ============================================================

        /// <summary>计算字节数组的 MD5，返回 32 位小写 hex 字符串（与 manifest 里的格式对齐）。</summary>
        public string GetMD5(byte[] data)
        {
            if (data == null || data.Length == 0) return string.Empty;
            using var md5 = MD5.Create();
            byte[] hash = md5.ComputeHash(data);
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }

        // ============================================================
        //  平台能力代理
        // ============================================================

        /// <summary>代理 IPlatform.SetNoBackupFlag（iOS/Android 不备份）。</summary>
        public void SetNoBackupFlag(string fullpath)
        {
            var platform = InterfaceRegistry.singleton.Get<IPlatform>();
            platform?.SetNoBackupFlag(fullpath);
        }

        // ============================================================
        //  B2：bundle 缓存判定 / 下载 / 解压（原版 XCaching 镜像）
        // ============================================================

        /// <summary>下载器（原版 XCaching._down_loader）。</summary>
        private XDownloader _downLoader;

        /// <summary>iOS 解压请求（原版 XCaching._aer）。</summary>
        private AsyncReadRequest _extractReq;

        /// <summary>
        /// 原版 IsBundleCached(XBundleData, uint md5Size) → AsyncCachedRequest。
        /// 本地文件存在 → MaybeCached=true；文件大小 &gt;= md5Size 时后台读盘算 MD5 精确比对。
        /// </summary>
        public AsyncCachedRequest IsBundleCached(XBundleData bundle, uint md5Size)
        {
            if (bundle == null || string.IsNullOrEmpty(bundle.Name))
            {
                return new AsyncCachedRequest { IsDone = true };
            }
            return AsyncRequestQueue.Instance.CheckCached(
                GetLocalPath(bundle.Name), bundle.MD5, md5Size, bundle.Size);
        }

        /// <summary>
        /// 原版 Download(XBundleData, HandleFetchBundle, float)：
        /// XDownloader 下载 → OnBundleDownload 后台落盘 → callback(www/bytes, bundle, true)。
        /// </summary>
        public void Download(XBundleData bundle, Handles.HandleFetchBundle callback, float percent)
        {
            if (_downLoader == null) _downLoader = new XDownloader();
            string url = GetDownloadUrl(bundle.Name,
                Caching.GetPlatformSuffix(Application.platform, VersionChecker.Instance.Mode));
            _downLoader.GetBundle(bundle, url, OnBundleDownload, callback, percent);
        }

        /// <summary>原版 XCaching.OnBundleDownload(WWW, XBundleData, error) → AsyncWriteRequest。</summary>
        public AsyncWriteRequest OnBundleDownload(byte[] bytes, XBundleData bundle, string error)
        {
            if (!string.IsNullOrEmpty(error) || bytes == null)
            {
                var failed = new AsyncWriteRequest
                {
                    Name = bundle != null ? bundle.Name : string.Empty,
                    HasError = true,
                    ErrorMessage = error ?? "download returned no bytes",
                    IsDone = true,
                };
                return failed;
            }
            return AsyncRequestQueue.Instance.WriteFile(GetLocalPath(bundle.Name), bytes);
        }

        /// <summary>
        /// 原版 Extract(XBundleData, HandleFetchBundle, float) → bool。
        /// 非 iOS：直接走 file:// 本地 URL 读盘（异步回调，返回 true 表示已发起）；
        /// iOS：后台读盘，未完成返回 false，驱动方每帧重试。
        /// </summary>
        public bool Extract(XBundleData bundle, Handles.HandleFetchBundle callback, float percent)
        {
            if (bundle == null) return true;

            string localPath = GetLocalPath(bundle.Name);

            if (Application.platform != RuntimePlatform.IPhonePlayer)
            {
                if (_downLoader == null) _downLoader = new XDownloader();
                _downLoader.GetBundle(bundle, GetLocalUrl(bundle.Name), null, callback, percent);
                return true;
            }

            if (_extractReq == null)
            {
                _extractReq = AsyncRequestQueue.Instance.ReadFile(localPath);
            }
            if (!_extractReq.IsDone) return false;

            byte[] data = _extractReq.Content;
            bool failed = _extractReq.HasError;
            _extractReq = null;

            if (failed)
            {
                GameDebug.singleton.Error("[Caching] Extract failed for ", bundle.Name);
                return true;
            }

            callback?.Invoke(null, data, bundle, false);
            return true;
        }

        /// <summary>
        /// 原版 DownloadMeta(string meta, uint size, float) → AsyncWriteRequest。
        /// 下载到 persistentDataPath/update/AssetBundles/&lt;fileName&gt;，后台写盘 + 大小校验。
        /// </summary>
        public AsyncWriteRequest Download(string meta, uint size, float percent)
        {
            if (_downLoader == null) _downLoader = new XDownloader();

            string name = Path.GetFileName(meta);
            var req = new AsyncWriteRequest { Name = name };

            string url = HostUrl + meta;
            _downLoader.GetMeta(url, name, (bytes, error) =>
            {
                if (!string.IsNullOrEmpty(error) || bytes == null)
                {
                    req.HasError = true;
                    req.ErrorMessage = error ?? "meta download returned no bytes";
                    req.IsDone = true;
                    return;
                }

                string dir = Path.Combine(_updatePath, "AssetBundles");
                string target = Path.Combine(dir, name);

                AsyncRequestQueue.Instance.Enqueue(req, r =>
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(target, bytes);
                    if (size > 0 && !CheckFileSize(target, size))
                    {
                        r.HasError = true;
                        r.ErrorMessage = "Meta file size " + size + " not match.";
                        return;
                    }
                    r.LocalPath = target;
                    r.ActualSize = (ulong)bytes.Length;
                    SetNoBackupFlag(target);
                });
            }, percent);

            return req;
        }

        /// <summary>原版本地 bundle URL（file:// 前缀）。</summary>
        public string GetLocalUrl(string bundleName)
        {
            string prefix = Application.platform == RuntimePlatform.WindowsPlayer ||
                            Application.platform == RuntimePlatform.OSXPlayer ||
                            Application.platform == RuntimePlatform.LinuxPlayer
                ? "file:///"
                : "file://";
            return prefix + GetLocalPath(bundleName);
        }

        /// <summary>原版 XCaching.LoadFile。</summary>
        public byte[] LoadFile(string fullpath)
        {
            return File.ReadAllBytes(fullpath);
        }

        /// <summary>原版 XCaching.CheckFileSize。</summary>
        public bool CheckFileSize(string filePath, long fileSize)
        {
            try
            {
                if (!File.Exists(filePath)) return false;
                return new FileInfo(filePath).Length == fileSize;
            }
            catch (Exception ex)
            {
                GameDebug.singleton.Error("[Caching] CheckFileSize: ", ex.Message);
                return false;
            }
        }

        // ============================================================
        //  P9-1.1：Preload 整包解压
        // ============================================================

        /// <summary>Preload zip 在 StreamingAssets 下的固定路径（相对）。</summary>
        public const string PreloadZipName = "Preload/main.zip";

        /// <summary>zip MD5 边车（与 ScriptAssemblySource 的 .md5 约定一致）。</summary>
        public const string PreloadMd5Suffix = ".md5";

        /// <summary>marker 文件名：记录已解压整包的 zip MD5，在 update 目录下。</summary>
        private const string PreloadMarkerFile = ".preload_md5";

        /// <summary>归一化 MD5：去分隔符、统一小写（原版 CalculateMD5 大写带 -，清单/边车是小写）。</summary>
        public static string NormalizeMd5(string md5)
        {
            return (md5 ?? string.Empty).Replace("-", "").ToLowerInvariant();
        }

        private string MarkerPath
        {
            get { return Path.Combine(_updatePath, PreloadMarkerFile); }
        }

        /// <summary>是否需要解压：marker 记录的 zip MD5 与期望值不同（首启 / 整包更新 / marker 损坏）。</summary>
        public bool NeedDecompress(string zipMd5)
        {
            string expected = NormalizeMd5(zipMd5);
            if (string.IsNullOrEmpty(expected)) return false;

            try
            {
                if (!File.Exists(MarkerPath)) return true;
                return NormalizeMd5(File.ReadAllText(MarkerPath)) != expected;
            }
            catch (Exception ex)
            {
                GameDebug.singleton.Error("[Caching] NeedDecompress marker read failed: ", ex.Message);
                return true;
            }
        }

        /// <summary>
        /// 后台解压整包 zip 到 update 目录（原版 IXNGUI.XNGUIDecompressStreamAssets 的落地语义），
        /// 成功后写 marker 记录 zip MD5（zipMd5 为空则不写，用于手动测试）。
        /// </summary>
        public AsyncDecompressRequest Decompress(byte[] zipBytes, string zipMd5)
        {
            AsyncDecompressRequest req = AsyncRequestQueue.Instance.DecompressZip(zipBytes, _updatePath);

            string md5 = NormalizeMd5(zipMd5);
            if (!string.IsNullOrEmpty(md5))
            {
                // 排在同一 worker 队列，保证 marker 只在解压成功后写
                AsyncRequestQueue.Instance.Enqueue(delegate
                {
                    if (req.HasError) return;
                    File.WriteAllText(MarkerPath, md5);
                });
            }
            return req;
        }

        // ============================================================
        //  缓存清理
        // ============================================================

        /// <summary>删除整个 Update 目录。对应原 XCaching.CleanCache（iOS 需要 /private 前缀，Unity 2022 已自动处理）。</summary>
        public bool CleanCache()
        {
            if (string.IsNullOrEmpty(_updatePath)) return true;
            try
            {
                if (Directory.Exists(_updatePath)) Directory.Delete(_updatePath, true);
                Directory.CreateDirectory(_updatePath);
                return Directory.Exists(_updatePath);
            }
            catch (Exception ex)
            {
                GameDebug.singleton.Error("[Caching] CleanCache failed: ", ex.Message);
                return false;
            }
        }
    }
}
