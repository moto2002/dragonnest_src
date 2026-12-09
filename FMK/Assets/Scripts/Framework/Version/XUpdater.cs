using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Pool;
using NewFramework.Update;
using NewFramework.Platform;
using NewFramework.UnityBridge;
using NewFramework.AssetBundle;

namespace NewFramework.Version
{
    /// <summary>
    /// 热更主控制器。原版 XUpdater（1355 行 MonoBehaviour）—— 协程驱动完整重写。
    ///
    /// 原版架构：
    ///   Update() switch-case 驱动 eUPdatePhase 10 阶段；每个阶段启动一个协程（IEnumerator），
    ///   协程内部 yield return null 轮询 Async*Request.IsDone；完成后切 Phase。
    ///   子系统（XVersion、XCaching、XBundle）用 Handle* delegate 回调。
    ///
    /// 我们的重写：
    ///   1. Singleton &lt;XUpdater&gt;（不是 MonoBehaviour），Bootstrap 每帧调 Update()
    ///   2. 原版 4 个内部 IEnumerator 字段（_comparer / _downloader / _launcher / _finish）完整保留
    ///   3. 原版 switch-case 10 phase 完整保留（eUpdatePhase 1:1）
    ///   4. Async*Request 轮询 → yield return null 每帧推进
    ///   5. Handle* delegate 传入子系统 → 子系统填 IsDone + 结果
    ///   6. XCryptography（异或 0x99）、PatchPrefix（Patch/Dev/Live/PreProduct）完整实现
    ///   7. DownLoadPrepare（IsBundleCached → _cacheload_bundle vs _download_bundle 分流）
    ///   8. DownLoadBundles（逐个 bundle 下载 / cache 解压 / meta 包下载 + 重试）
    ///
    /// 对外事件：
    ///   event Action&lt;eUpdatePhase&gt; OnPhaseChanged  — 给 Bootstrap/UI 订阅显示进度
    ///   event Action OnFinish / OnError / OnRetryCallback
    /// </summary>
    public sealed class XUpdater : Singleton<XUpdater>
    {
        public const uint MajorVersion = 1u;
        public const int Md5Length = 16;

        // —— 字段（原版全部对齐）——
        private int _mainThreadId;
        private bool _bEditorMode;
        private bool _bFetchServer;

        // —— 原版 xUP_FetchVersion：TCP 版本服务器握手 ——
        private XFetchVersionNetwork _fetchVersionNetwork;
        private bool _bFetchVersion;
        private float _fetchVersionTime;
        private volatile bool _serverVersionReceived;
        private string _serverVersionPayload;

        private IEnumerator _comparer;
        private IEnumerator _downloader;
        private IEnumerator _launcher;
        private IEnumerator _finish;
        /// <summary>P9-1.1：Preload 整包解压协程（Prepare 阶段内驱动，原版解压在更新器启动前）。</summary>
        private IEnumerator _preDecompress;

        private bool _onFileDownloadRetry;
        private bool _onFileDownloadNeedRetry;
        private bool _bundleFetching;
        private bool _assetLoading;
        private bool _updateDone;

        private XVersionData _server;
        private XVersionData _client;
        private XVersionData _buildin;

        private readonly List<XBundleData> _downloadBundle = new List<XBundleData>();
        private readonly List<XBundleData> _cacheloadBundle = new List<XBundleData>();
        private readonly List<XMetaResPackage> _metaBundle = new List<XMetaResPackage>();

        // —— B5：资源取用出口（原版 _res_list / _assets / _bundles）——
        private readonly Dictionary<uint, XResPackage> _resList = new Dictionary<uint, XResPackage>();
        private readonly Dictionary<uint, XBundleData> _assetMap = new Dictionary<uint, XBundleData>();
        private readonly Dictionary<uint, UnityEngine.AssetBundle> _bundles = new Dictionary<uint, UnityEngine.AssetBundle>();

        // —— B2 Handle 链的子系统入口（原版 _version_getter / _bundle_getter）——
        private readonly XVersion _versionGetter = new XVersion();
        private readonly XBundle _bundleGetter = new XBundle();
        private AsyncVersionProcessRequest _versionRequest;

        private eUpdatePhase _phase;
        private uint _updatePackageSize;

        // —— 对外事件 ——
        public event Action<eUpdatePhase> OnPhaseChanged;
        public event Action OnFinish;
        public event Action OnError;

        /// <summary>P9-1.4：下载进度 0..1 变化（DownLoadBundle 阶段逐帧刷新，UI 订阅驱动进度条）。</summary>
        public event Action<float> OnDownloadProgress;

        /// <summary>LaunchGame 阶段入口程序集加载完成（原版 XShell.MakeEntrance 的接入点）。</summary>
        public event Action<AsyncAssemblyRequest> OnAssemblyLoaded;

        // —— 只读属性 ——
        public eUpdatePhase Phase => _phase;
        public bool IsDone => _updateDone;
        public XVersionData Server => _server;
        public XVersionData Client => _client;
        public bool EditorMode => _bEditorMode;
        public IPlatform Platform => InterfaceRegistry.singleton.Get<IPlatform>();

        /// <summary>待下载总字节数（原版 _update_pakcage_size，下载确认弹窗展示）。</summary>
        public uint UpdatePackageSize => _updatePackageSize;

        /// <summary>P9-1.4：下载进度 0..1。</summary>
        public float DownloadProgress { get; private set; }

        /// <summary>P9-1.4：进入 Error 阶段的原因文案（UI 失败弹窗展示）。</summary>
        public string ErrorReason { get; private set; }

        /// <summary>P9-1.4：进入 Error 前所处的阶段（重试从该阶段继续）。</summary>
        public eUpdatePhase FailedPhase { get; private set; }

        /// <summary>
        /// P9-1.4：Mock 下载速率（字节/秒）。Editor 无 CDN 时按该速率模拟下载进度
        /// （10MB 包验收用）；0 = 立即完成（旧行为）。由 Bootstrap 注入。
        /// </summary>
        public float MockDownloadSpeed { get; set; }

        // —— 外部注入（Bootstrap 在 Init 后设置）——
        /// <summary>manifest.assetbundle URL；为 null 时走 ManifestUrlOverride / 本地 StreamingAssets 测试路径。</summary>
        public string ManifestUrl { get; set; }

        /// <summary>
        /// 入口程序集加载器（可选，测试/自定义注入）。
        /// 为 null 时使用 <see cref="EntranceAssemblySource"/> 从脚本包异步加载。
        /// </summary>
        public Func<Assembly> EntranceAssemblyLoader { get; set; }

        /// <summary>
        /// 入口程序集来源（默认 StreamingAssets/update 目录的 dll + md5）。
        /// 对应原版 LaunchGame 从下载脚本包加载 XMainClient.dll。
        /// </summary>
        public IEntranceAssemblySource EntranceAssemblySource { get; set; }
            = new StreamingEntranceAssemblySource();

        public override bool Init()
        {
            _mainThreadId = Thread.CurrentThread.ManagedThreadId;
            _bEditorMode =
                Application.platform == RuntimePlatform.WindowsEditor ||
                Application.platform == RuntimePlatform.OSXEditor ||
                Application.platform == RuntimePlatform.WindowsPlayer;
            return true;
        }

        public override void Uninit()
        {
            _comparer = _downloader = _launcher = _finish = null;
            _updateDone = false;
            _phase = eUpdatePhase.None;

            // 关闭版本服务器连接（原版 Uninit 同步处理）
            _fetchVersionNetwork?.Close();
            _fetchVersionNetwork = null;
            _bFetchVersion = false;
            _serverVersionReceived = false;

            // B5：释放按需加载的 bundle
            foreach (var b in _bundles.Values)
            {
                if (b != null) b.Unload(false);
            }
            _bundles.Clear();
            _resList.Clear();
            _assetMap.Clear();
        }

        // ============================================================
        //  Begin — 原版 Begin() 入口
        // ============================================================

        public void Begin()
        {
            _updateDone = false;
            _bFetchServer = false;
            _bFetchVersion = false;
            _serverVersionReceived = false;
            _preDecompress = null;
            DownloadProgress = 0f;
            ErrorReason = null;

            // 原版 Begin：只做本地版本准备，Dev 模式不提前跳过
            // （Dev 只在拉取失败时由 OnVersionLoaded 降级到 buildin）
            PrepareLocalVersion();
            _phase = eUpdatePhase.Prepare;
        }

        // ============================================================
        //  Update — 原版 Update() switch-case 驱动
        // ============================================================

        public void Update(float deltaT)
        {
            var prevPhase = _phase;

            switch (_phase)
            {
                case eUpdatePhase.None:
                    break;

                case eUpdatePhase.Prepare:
                    // P9-1.1：先做 Preload 整包解压（原版解压在更新器启动前，无独立阶段，不扩枚举）
                    if (_preDecompress == null)
                        _preDecompress = PreDecompress();
                    else if (!_preDecompress.MoveNext())
                    {
                        _preDecompress = null;
                        // 原版 Preparing()：读 StreamingAssets 里的 buildin-version
                        PrepareLocalVersion();
                        _phase = eUpdatePhase.FetchVersion;
                    }
                    break;

                case eUpdatePhase.FetchVersion:
                    // 原版 XFetchVersionNetwork 握手 → 走我们的 VersionChecker
                    if (!_bFetchServer)
                    {
                        _bFetchServer = true;
                        FetchServerVersion(); // 非阻塞：启动协程 + 后台线程
                    }
                    else if (_bFetchVersion)
                    {
                        if (_serverVersionReceived)
                        {
                            // 接收线程已拿到整包，主线程解析后继续下载 manifest
                            _bFetchVersion = false;
                            _serverVersionReceived = false;
                            _fetchVersionNetwork?.Close();
                            ApplyServerVersion(_serverVersionPayload);
                            FetchManifestVersion();
                        }
                        else if (Time.time - _fetchVersionTime > 5f)
                        {
                            // 原版超时 5s：报错；这里降级 manifest，避免联调环境卡死
                            _bFetchVersion = false;
                            _fetchVersionNetwork?.Close();
                            XDebug.singleton.AddWarningLog("[XUpdater] 版本服务器 5s 超时，降级 manifest 链路");
                            FetchManifestVersion();
                        }
                    }
                    break;

                case eUpdatePhase.LoadVersion:
                    // 原版 XVersion.ServerDownload 回调 LoadVersion（MD5 + XML）
                    // 等 OnVersionDownloaded 把 _server 填好后切 CompareVersion
                    if (_server != null) _phase = eUpdatePhase.CompareVersion;
                    break;

                case eUpdatePhase.CompareVersion:
                    if (_comparer == null)
                        _comparer = VersionComparer();
                    else if (!_comparer.MoveNext())
                        _comparer = null;
                    break;

                case eUpdatePhase.DownLoadBundle:
                    if (_downloader == null)
                        _downloader = DownLoadBundles();
                    else if (!_downloader.MoveNext())
                    {
                        _downloader = null;
                        _phase = eUpdatePhase.ShowVersion;
                    }
                    break;

                case eUpdatePhase.DownLoadConfirm:
                    // UI 弹窗阶段，等 DownLoadConfirmedCallback / DownLoadCancelledCallback 调
                    break;

                case eUpdatePhase.ShowVersion:
                    _phase = eUpdatePhase.LaunchGame; // 自动推进（原版有 ShowVersionInfo）
                    break;

                case eUpdatePhase.LaunchGame:
                    if (_launcher == null)
                        _launcher = LaunchGame();
                    else if (!_launcher.MoveNext())
                    {
                        _launcher = null;
                        _phase = eUpdatePhase.Ending;
                    }
                    break;

                case eUpdatePhase.Ending:
                    // 收尾：清列表
                    _downloadBundle.Clear();
                    _cacheloadBundle.Clear();
                    _metaBundle.Clear();
                    _phase = eUpdatePhase.Finish;
                    break;

                case eUpdatePhase.Finish:
                    if (_updateDone) break;   // 已经完成，避免重复触发 OnFinish
                    if (_finish == null)
                        _finish = Finish();
                    else if (!_finish.MoveNext())
                    {
                        _finish = null;
                        _updateDone = true;
                        OnFinish?.Invoke();
                    }
                    break;

                case eUpdatePhase.Error:
                    // 只在"刚进入 Error"时通知一次（见下方 phase 变化块）
                    break;
            }

            if (_phase != prevPhase)
            {
                OnPhaseChanged?.Invoke(_phase);
                XDebug.singleton.AddLog($"[XUpdater] Phase: {prevPhase} → {_phase}");

                if (_phase == eUpdatePhase.Error) OnError?.Invoke();
            }
        }

        // ============================================================
        //  Prepare — 本地版本（buildin + client）
        // ============================================================

        private void PrepareLocalVersion()
        {
            var platform = Platform;
            if (platform == null) return;

            // buildin = StreamingAssets / 内置
            // 原版 Preparing：iOS 读 ios-version、Android 读 android-version；这里保留该后缀规则，
            // 平台专用文件缺失时回退 buildin-version（Editor/Standalone 走 buildin-version）。
            string buildinText = XPath.ReadVersionText(platform.GetRuntimePlatform());
            if (!string.IsNullOrEmpty(buildinText))
                _buildin = XVersionData.Convert2Version(buildinText);
            if (_buildin == null)
                _buildin = new XVersionData
                {
                    Version = "0.0.0",
                    Target_Platform = XVersionData.ToBuildTarget(platform.GetRuntimePlatform()),
                };

            // client = persistentDataPath 里的 version.xml
            string localPath = XVersion.GetLocalVersion();
            _client = XVersionData.LoadLocal(localPath);

            // 原版：如果 client 低于 buildin → 清缓存
            if (_client != null && _client.CompareTo(_buildin) < 0)
            {
                _client = null;
                XDebug.singleton.AddLog("[XUpdater] client < buildin → 清缓存");
            }
            if (_client == null)
                _client = new XVersionData(_buildin);

            XDebug.singleton.AddLog("[XUpdater] buildin=", _buildin?.Version ?? "null",
                                    "[XUpdater] client=", _client?.Version ?? "null");
        }

        // ============================================================
        //  FetchVersion → LoadVersion
        // ============================================================

        private void FetchServerVersion()
        {
            // 原版 xUP_FetchVersion：先连版本服务器拉目标版本号（TCP），再做 manifest 下载。
            // 仅当配置了 VersionServer 且没有本地 manifest override 时才走该链路；
            // Editor / 联调环境没有版本服务器，直接走 manifest，保持既有验证流程不变。
            string versionServer = Caching.singleton.VersionServer;
            bool hasOverride = !string.IsNullOrEmpty(ManifestUrl) ||
                               !string.IsNullOrEmpty(VersionChecker.ManifestUrlOverrideStatic);

            if (!string.IsNullOrEmpty(versionServer) && !hasOverride)
            {
                FetchServerVersionBySocket(versionServer);
                return;
            }

            FetchManifestVersion();
        }

        /// <summary>原版 XFetchVersionNetwork 握手：连版本服务器 → 收 "ios|android|check" → 再下载 manifest。</summary>
        private void FetchServerVersionBySocket(string versionServer)
        {
            string[] parts = versionServer.Split(':');
            if (parts.Length < 2 || !int.TryParse(parts[1], out int port))
            {
                XDebug.singleton.AddWarningLog("[XUpdater] VersionServer 格式错误（应为 host:port）: ", versionServer);
                FetchManifestVersion();
                return;
            }

            if (_fetchVersionNetwork == null) _fetchVersionNetwork = new XFetchVersionNetwork();
            _fetchVersionNetwork.OnServerVersion = OnServerVersionPayload;

            if (!_fetchVersionNetwork.Init(parts[0]) || !_fetchVersionNetwork.Connect(parts[0], port))
            {
                XDebug.singleton.AddWarningLog("[XUpdater] 版本服务器连接失败，降级 manifest 链路: ", versionServer);
                _fetchVersionNetwork.Close();
                FetchManifestVersion();
                return;
            }

            _bFetchVersion = true;
            _fetchVersionTime = Time.time;
            XDebug.singleton.AddLog("[XUpdater] 连接版本服务器: ", versionServer);
        }

        /// <summary>Socket 接收线程回调，只做数据交接，解析在主线程 Update 里做。</summary>
        private void OnServerVersionPayload(string payload)
        {
            _serverVersionPayload = payload;
            _serverVersionReceived = true;
        }

        /// <summary>原版 SetServerVersion：解析 "iosVersion|androidVersion|needCheck"。iOS 取 [0]，其他取 [1]。</summary>
        private void ApplyServerVersion(string data)
        {
            if (string.IsNullOrEmpty(data)) return;

            string[] array = data.Split('|');
            var runtimePlatform = Platform != null ? Platform.GetRuntimePlatform() : Application.platform;

            string target = null;
            if (runtimePlatform == RuntimePlatform.IPhonePlayer)
                target = array.Length > 0 ? array[0] : null;
            else
                target = array.Length > 1 ? array[1] : (array.Length > 0 ? array[0] : null);

            if (!string.IsNullOrEmpty(target))
                VersionChecker.Instance.TargetVersion = target;

            bool needCheckFile = array.Length > 2 && array[2] == "1";
            XDebug.singleton.AddGreenLog("[XUpdater] 服务器版本: ", data, " → target=", target ?? "null",
                                        " needCheckFile=", needCheckFile.ToString());
        }

        /// <summary>原版 xUP_LoadVersion 前置：XVersion.ServerDownload(manifest)。</summary>
        private void FetchManifestVersion()
        {
            string url = ManifestUrl ?? VersionChecker.ManifestUrlOverrideStatic;
            if (string.IsNullOrEmpty(url))
            {
                // 没有 CDN URL → 跳过网络，直接用 Buildin 当 server（联调模式）
                _server = new XVersionData(_buildin);
                _phase = eUpdatePhase.LoadVersion;
                return;
            }

            // 原版：_version_getter.ServerDownload(OnVersionDownloaded, OnVersionLoaded)
            VersionChecker.Instance.TargetVersion = _buildin != null ? _buildin.Version : "0.0.1";
            _versionGetter.Mode = LaunchMode.Live;
            _versionGetter.ServerDownload(OnVersionDownloaded, OnVersionLoaded);
        }

        // ============================================================
        //  BindCraft：B2 Handle 处理器链（XVersion → XUpdater）
        // ============================================================

        /// <summary>HandleVersionDownload：manifest TextAsset → 后台线程解析 → AsyncVersionProcessRequest。</summary>
        private AsyncVersionProcessRequest OnVersionDownloaded(TextAsset text)
        {
            var req = new AsyncVersionProcessRequest { IsCorrect = false };
            _versionRequest = req;

            if (text == null)
            {
                req.IsDone = true;
                return req;
            }

            byte[] bytes = text.bytes;
            AsyncRequestQueue.Instance.Enqueue(req, r =>
            {
                string error;
                // B4：原版真格式 —— 前 16 字节 MD5 头 + <XVersionData> XML
                var data = XVersionData.LoadManifest(bytes, Md5Length, out error);

                // 开发期降级：StreamingAssets 测试 bundle 里装的是 JSON manifest
                if (data == null)
                {
                    string json = Encoding.UTF8.GetString(bytes).Trim();
                    if (json.Length > 0 && json[0] == '{')
                    {
                        data = VersionChecker.Instance.Parse(json);
                        error = data != null ? null : "JSON manifest 解析失败";
                    }
                }

                r.ParsedServer = data;
                r.IsCorrect = data != null &&
                              (data.Count > 0 || !string.IsNullOrEmpty(data.Version));
                if (!r.IsCorrect) r.ErrorMessage = error ?? "manifest parse failed";
            });
            return req;
        }

        /// <summary>HandleVersionLoaded：解析结果 → CompareVersion / Error。</summary>
        private void OnVersionLoaded(bool correct)
        {
            if (correct && _versionRequest != null && _versionRequest.ParsedServer != null)
            {
                _server = _versionRequest.ParsedServer;

                // 原版 LoadVersion：manifest 里的 Target_Platform 必须与当前运行平台一致
                var expected = Platform != null
                    ? XVersionData.ToBuildTarget(Platform.GetRuntimePlatform())
                    : BuildTarget.Unknown;
                if (expected != BuildTarget.Unknown &&
                    _server.Target_Platform != BuildTarget.Unknown &&
                    _server.Target_Platform != expected)
                {
                    XDebug.singleton.AddErrorLog("[XUpdater] manifest 平台不匹配: server=",
                        _server.Target_Platform.ToString(), " local=", expected.ToString());
                    OnErrorPhase("manifest 平台不匹配，请检查包体");
                    return;
                }

                if (_buildin != null && !_server.CanUpdated(_buildin))
                {
                    XDebug.singleton.AddErrorLog("[XUpdater] 主版本不兼容 → AppStore");
                    OnErrorPhase("主版本不兼容，请先更新客户端");
                    return;
                }

                _phase = eUpdatePhase.CompareVersion;
                return;
            }

            // 拉取/解析失败：Dev 模式降级用 buildin，其余走 Error
            if (Platform != null && Platform.GetLaunchMode() == LaunchMode.Dev)
            {
                XDebug.singleton.AddWarningLog("[XUpdater] Version fetch failed → Dev fallback to buildin");
                _server = new XVersionData(_buildin);
                _phase = eUpdatePhase.CompareVersion;
                return;
            }

            XDebug.singleton.AddErrorLog("[XUpdater] Version fetch failed: ",
                                         _versionRequest != null ? _versionRequest.ErrorMessage : "unknown");
            OnErrorPhase("版本清单拉取失败: " +
                         (_versionRequest != null ? _versionRequest.ErrorMessage : "unknown"));
        }

        // ============================================================
        //  VersionComparer — 原版协程
        // ============================================================

        private IEnumerator VersionComparer()
        {
            int num = _client.CompareTo(_server);
            _updatePackageSize = 0;

            if (num > 0)
            {
                _server = _client;
                DownLoadConfirmed(false);
            }
            else if (num == 0 || (num < 0 && _client.CanUpdated(_server)))
            {
                yield return null; // 等下一帧再进 DownLoadPrepare

                // DownLoadPrepare：计算 _downloadBundle / _cacheloadBundle / _metaBundle
                // （原版是协程：IsBundleCached 走后台线程，逐帧轮询 AsyncCachedRequest）
                var prepare = DownLoadPrepare();
                while (prepare.MoveNext()) yield return null;

                DownLoadConfirmed(num != 0);
            }
            else
            {
                // 主版本不兼容 → AppStore 引导
                OnErrorPhase("主版本不兼容，请先更新客户端");
            }
            yield break;
        }

        // ============================================================
        //  DownLoadPrepare — 原版协程的 bundle 分流
        // ============================================================

        private IEnumerator DownLoadPrepare()
        {
            _downloadBundle.Clear();
            _cacheloadBundle.Clear();
            _metaBundle.Clear();
            _updatePackageSize = 0;

            if (_server == null) yield break;

            // 原版只热更"buildin 里也有"的 bundle；buildin 为空（联调模式）时不做过滤
            bool filterByBuildin = _buildin != null && _buildin.Count > 0;

            var candidates = new List<XBundleData>();
            if (_server.Res != null && _server.Res.Count > 0)
            {
                for (int i = 0; i < _server.Res.Count; i++)
                {
                    var res = _server.Res[i];
                    if (res == null) continue;
                    var bd = _server.GetSpecificBundle(res.bundle);
                    if (bd == null)
                    {
                        XDebug.singleton.AddLog("Bundle ", res.bundle, " is missing in server bundle set.");
                        continue;
                    }
                    candidates.Add(bd);
                }
            }
            else
            {
                // 我们的 JSON manifest 只有 bundles[]，没有 Res[]
                candidates.AddRange(_server.Bundles.Values);
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                var bundleData = candidates[i];
                if (bundleData == null || string.IsNullOrEmpty(bundleData.Name)) continue;
                if (filterByBuildin && !_buildin.NeedDownload(bundleData.Name)) continue;
                if (_cacheloadBundle.Contains(bundleData) || _downloadBundle.Contains(bundleData)) continue;

                // 原版：IsBundleCached 走后台线程，逐帧轮询 AsyncCachedRequest
                var req = Caching.singleton.IsBundleCached(bundleData, (uint)_server.MD5_Size);
                while (!req.IsDone) yield return null;

                // MaybeCached 时用 client manifest 记录的 MD5 做二次判断
                if (!req.Cached && req.MaybeCached)
                {
                    var local = _client != null ? _client.FindBundle(bundleData.Name) : null;
                    req.Cached = local != null &&
                                 string.Equals(local.MD5, bundleData.MD5, StringComparison.OrdinalIgnoreCase);
                }

                XDebug.singleton.AddLog("Bundle ", bundleData.Name, " cached is ", req.Cached.ToString());

                if (req.Cached)
                {
                    _cacheloadBundle.Add(bundleData);
                }
                else
                {
                    _downloadBundle.Add(bundleData);
                    _updatePackageSize += (uint)bundleData.Size;
                }
            }

            MetaPrepare(_server.AB);
            MetaPrepare(_server.Scene);
            MetaPrepare(_server.FMOD);

            XDebug.singleton.AddLog("[XUpdater] Prepare: download=", _downloadBundle.Count.ToString(),
                                    " cacheload=", _cacheloadBundle.Count.ToString(),
                                    " meta=", _metaBundle.Count.ToString(),
                                    " totalBytes=", _updatePackageSize.ToString());
        }

        /// <summary>原版 MetaPrepare：筛选需要下载的 meta 压缩包（AB/Scene/FMOD）。</summary>
        private void MetaPrepare(List<XMetaResPackage> meta)
        {
            if (meta == null || meta.Count == 0) return;
            bool filterByBuildin = _buildin != null && _buildin.Count > 0;

            for (int i = 0; i < meta.Count; i++)
            {
                var m = meta[i];
                if (m == null || string.IsNullOrEmpty(m.download)) continue;
                if (filterByBuildin && !_buildin.NeedDownload(m.bundle)) continue;
                if (_metaBundle.Contains(m)) continue;

                _metaBundle.Add(m);
                _updatePackageSize += (uint)m.Size;
            }
        }

        // ============================================================
        //  DownLoadConfirmed — 原版 UI 弹窗逻辑
        // ============================================================

        private void DownLoadConfirmed(bool updated)
        {
            if (!updated)
            {
                _phase = eUpdatePhase.DownLoadBundle;
                return;
            }
            if (_updatePackageSize < 1_048_576u) // < 1MB 自动下载
            {
                _phase = eUpdatePhase.DownLoadBundle;
            }
            else
            {
                // 原版 XLoadingUI.SetDialog(size, sure, cancel) → xUP_DownLoadConfirm
                // P9-1.4：停在 DownLoadConfirm 等用户确认；HotUpdateUIFlow 在
                // OnPhaseChanged(DownLoadConfirm) 时弹出确认框（版本号 + 包体大小）
                _phase = eUpdatePhase.DownLoadConfirm;
            }
        }

        /// <summary>原版 DownLoadConfirmedCallBack：用户确认下载。</summary>
        public void ConfirmDownload()
        {
            XDebug.singleton.AddLog("[XUpdater] 用户确认下载，包体 ", FormatSize(_updatePackageSize));
            // 按钮回调在帧间触发，Update 尾部的变化检测覆盖不到 → 显式通知
            var prev = _phase;
            _phase = eUpdatePhase.DownLoadBundle;
            NotifyPhaseChanged(prev);
        }

        /// <summary>原版 DownLoadCancelledCallBack：用户取消 → Error（不下载、不进游戏）。</summary>
        public void CancelDownload()
        {
            XDebug.singleton.AddWarningLog("[XUpdater] 用户取消下载");
            var prev = _phase;
            OnErrorPhase("已取消下载，可点击重试重新开始");
            NotifyPhaseChanged(prev);
        }

        // ============================================================
        //  DownLoadBundles — 原版完整下载协程
        // ============================================================

        private IEnumerator DownLoadBundles()
        {
            int total = _downloadBundle.Count + _cacheloadBundle.Count + _metaBundle.Count;
            int current = 0;
            float progress = 0;

            // 1) 下载 _downloadBundle（逐个，等 _bundleFetching=false 再下一个）
            for (int i = 0; i < _downloadBundle.Count; i++)
            {
                while (_bundleFetching) yield return null;
                _bundleFetching = true;
                current++;
                SetDownloadProgress((float)(current - 1) / total);

                string hostUrl = Platform?.GetHostUrl() ?? string.Empty;
                if (string.IsNullOrEmpty(hostUrl))
                {
                    // 无 CDN → P9-1.4 Mock 下载器：按速率逐帧推进（10MB 包验收用）。
                    // 注意：阶段机手动 MoveNext 不展开嵌套协程（P9-1.2 教训），逻辑必须内联
                    var data = _downloadBundle[i];
                    if (MockDownloadSpeed > 0f && data.Size > 0)
                    {
                        XDebug.singleton.AddLog($"[XUpdater] Mock 下载 {data.Name} ({FormatSize(data.Size)})，速率 {MockDownloadSpeed / 1024f:F0}KB/s");
                        float size = data.Size;
                        float remain = size;
                        while (remain > 0f)
                        {
                            remain -= MockDownloadSpeed * Time.deltaTime;
                            SetDownloadProgress(((current - 1) + Mathf.Clamp01(1f - Mathf.Max(remain, 0f) / size)) / total);
                            yield return null;
                        }
                        SetDownloadProgress((float)current / total);
                    }
                    OnBundleFetched(null, null, data, newdownload: true);
                }
                else
                {
                    // 原版：XCaching.Download(bundle, OnBundleFetched, percent)
                    Caching.singleton.Download(_downloadBundle[i], new Handles.HandleFetchBundle(OnBundleFetched), (float)current / total);
                }
            }

            // 2) cacheload — 本地有 MD5 匹配 → 解压/搬运
            for (int j = 0; j < _cacheloadBundle.Count; j++)
            {
                while (_bundleFetching) yield return null;
                _bundleFetching = true;
                current++;
                progress = (float)current / total;
                SetDownloadProgress(progress);

                // 原版：非 iOS 直接返回 true；iOS 返回 false 表示后台读盘未完成
                while (!Caching.singleton.Extract(_cacheloadBundle[j], new Handles.HandleFetchBundle(OnBundleFetched), progress))
                {
                    yield return null;
                }
            }
            while (_bundleFetching) yield return null;

            // 3) meta 包（如果有 meta 包的话）
            for (int k = 0; k < _metaBundle.Count; k++)
            {
                // 原版：XCaching.Download(meta, size, percent) → AsyncWriteRequest
                var req = Caching.singleton.Download(_metaBundle[k].download, (uint)_metaBundle[k].Size,
                                                     (float)(current + 1) / total);
                while (!req.IsDone)
                {
                    if (req.HasError)
                    {
                        if (_onFileDownloadRetry)
                        {
                            _onFileDownloadRetry = false;
                            _onFileDownloadNeedRetry = false;
                            k--;
                            current--;
                            break;
                        }
                        _onFileDownloadNeedRetry = true;
                    }
                    yield return null;
                }
                current++;
                SetDownloadProgress((float)current / total);
            }

            // 4) 写本地版本（AsyncLogRequest → XCryptography）
            yield return null;
            SetDownloadProgress(1f);
            LogNewVersion();

            _bundleFetching = false;
            yield break;
        }

        /// <summary>P9-1.4：进度统一出口（去抖 + 事件广播）。</summary>
        private void SetDownloadProgress(float value)
        {
            float v = Mathf.Clamp01(value);
            if (Mathf.Approximately(v, DownloadProgress)) return;
            DownloadProgress = v;
            OnDownloadProgress?.Invoke(v);
        }

        /// <summary>原版 XLoadingUI.GetCapacityValue：&lt;1MB 显示 K，否则 M。</summary>
        public static string FormatSize(ulong bytes)
        {
            if (bytes < 1_048_576ul) return (bytes / 1024f).ToString("F2") + "K";
            return (bytes / 1024f / 1024f).ToString("F2") + "M";
        }

        // ============================================================
        //  OnBundleFetched / OnBundleLoaded — 原版 HandleFetchBundle / HandleLoadBundle
        // ============================================================

        private void OnBundleFetched(WWW www, byte[] bytes, XBundleData data, bool newdownload)
        {
            if (data == null)
            {
                _bundleFetching = false;
                return;
            }

            XDebug.singleton.AddLog(newdownload
                ? $"[XUpdater] Download OK: {data.Name}"
                : $"[XUpdater] Extract OK: {data.Name}");

            uint key = HashUtil.Hash(data.Name);
            var bundleManager = AssetBundleManager.Instance;
            bundleManager.AddOrReplace(data, key);
            _bundleData = data;

            // 按 Level 决定是否真正加载进内存
            bool load = false;
            switch ((AssetLevel)data.Level)
            {
                case AssetLevel.Memory:
                    load = true;
                    break;
                case AssetLevel.Image:
                    if (bytes != null) bundleManager.PersistImage(key, bytes);
                    break;
            }

            // 原版：_bundle_getter.GetBundle(www, bytes, new HandleLoadBundle(OnBundleLoaded), load)
            _bundleGetter.GetBundle(bytes, load, OnBundleLoaded);
        }

        private XBundleData _bundleData;

        /// <summary>HandleLoadBundle：AssetBundle 加载完成 → 入库（带 Level）+ 放开下一个 bundle 的下载。</summary>
        private void OnBundleLoaded(UnityEngine.AssetBundle bundle)
        {
            if (bundle != null && _bundleData != null)
            {
                AssetBundleManager.Instance.AddBundle(HashUtil.Hash(_bundleData.Name), bundle, (AssetLevel)_bundleData.Level);
            }
            _bundleFetching = false;
        }

        // ============================================================
        //  LogNewVersion — 原版 AsyncLogRequest
        // ============================================================

        private void LogNewVersion()
        {
            if (_server == null || _client == null) return;
            if (_server.Version == _client.Version) return;

            string localPath = XVersion.GetLocalVersion();
            try
            {
                // B1：AsyncLogRequest —— 后台线程做 XCryptography(^153) + 落盘
                // B4：落盘内容改为原版 XML（XOR 后无 MD5 头），下次 LoadLocal 可直接反序列化
                byte[] plain = _server.ToXmlBytes();
                AsyncRequestQueue.Instance.WriteEncrypted(localPath, plain);
                XDebug.singleton.AddLog("[XUpdater] Local version queued: ", localPath);
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddErrorLog("[XUpdater] LogNewVersion fail: ", ex.Message);
            }
        }

        // ============================================================
        //  PreDecompress — P9-1.1：Preload 整包解压
        // ============================================================

        /// <summary>
        /// 首启解压 StreamingAssets/Preload/main.zip → persistentDataPath/update/。
        /// 对应原版 IXNGUI.XNGUIDecompressStreamAssets / XNGUIDecompressZipBytes 的启动期语义。
        /// 统一走 UnityWebRequest 读包内资源（Android 必需，桌面/iOS 同样可用）；
        /// 无包 / marker 匹配（已解压过同一整包）直接跳过。
        ///
        /// 注意：本协程由阶段机手动 MoveNext 驱动，嵌套 yield return 子协程不会被展开
        /// （P9-1.2 教训），因此 UWR 读取直接内联，不调用 ReadUrlBytes。
        /// </summary>
        private IEnumerator PreDecompress()
        {
            string zipUrl = Application.streamingAssetsPath.TrimEnd('/') + "/" + Caching.PreloadZipName;
            if (!zipUrl.Contains("://")) zipUrl = "file://" + zipUrl;

            byte[] zipBytes;
            string zipError;

            using (var zipReq = UnityEngine.Networking.UnityWebRequest.Get(zipUrl))
            {
                yield return zipReq.SendWebRequest();
                while (!zipReq.isDone) yield return null;

#if UNITY_2020_1_OR_NEWER
                bool zipFailed = zipReq.result != UnityEngine.Networking.UnityWebRequest.Result.Success;
#else
                bool zipFailed = zipReq.isHttpError || zipReq.isNetworkError;
#endif
                if (zipFailed)
                {
                    XDebug.singleton.AddLog("[XUpdater] 无 Preload 整包（", zipReq.error, "），跳过解压");
                    yield break;
                }
                zipBytes = zipReq.downloadHandler.data;
                zipError = null;
            }

            if (zipBytes == null || zipBytes.Length == 0)
            {
                // 无条件记日志：读取失败或空包都不能静默（zipError 为空表示请求成功但内容为空）
                XDebug.singleton.AddLog("[XUpdater] 无 Preload 整包或读取为空（",
                    string.IsNullOrEmpty(zipError) ? "ok" : zipError, "），跳过解压");
                yield break;
            }

            string zipMd5 = Caching.singleton.GetMD5(zipBytes);

            // md5 边车存在则强校验（与 ScriptAssemblySource 的 .md5 约定一致）；同样内联 UWR
            using (var md5Req = UnityEngine.Networking.UnityWebRequest.Get(zipUrl + Caching.PreloadMd5Suffix))
            {
                yield return md5Req.SendWebRequest();
                while (!md5Req.isDone) yield return null;

                if (md5Req.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                {
                    byte[] sidecar = md5Req.downloadHandler.data;
                    if (sidecar != null && sidecar.Length > 0)
                    {
                        string expected = Caching.NormalizeMd5(System.Text.Encoding.UTF8.GetString(sidecar).Trim());
                        if (!string.Equals(expected, zipMd5, StringComparison.OrdinalIgnoreCase))
                        {
                            XDebug.singleton.AddErrorLog(
                                "[XUpdater] Preload 整包 MD5 校验失败 expected=", expected, " actual=", zipMd5);
                            OnErrorPhase("Preload 整包校验失败，请重试");
                            yield break;
                        }
                    }
                }
            }

            if (!Caching.singleton.NeedDecompress(zipMd5))
            {
                XDebug.singleton.AddLog("[XUpdater] Preload 整包已解压（marker 匹配），跳过");
                yield break;
            }

            XDebug.singleton.AddLog(
                "[XUpdater] Preload 整包 ", (zipBytes.Length / 1024f).ToString("F1"),
                "KB，开始解压 → ", Caching.singleton.UpdatePath);

            AsyncDecompressRequest req = Caching.singleton.Decompress(zipBytes, zipMd5);
            while (!req.IsDone) yield return null;

            if (req.HasError)
            {
                XDebug.singleton.AddErrorLog("[XUpdater] Preload 解压失败: ", req.ErrorMessage);
                OnErrorPhase("Preload 解压失败: " + req.ErrorMessage);
                yield break;
            }

            XDebug.singleton.AddLog(
                "[XUpdater] Preload 解压完成: ", req.ExtractedCount.ToString(),
                " 个文件, ratio=", req.Ratio.ToString("F2"));
        }

        // ============================================================
        //  LaunchGame — 原版协程
        // ============================================================

        /// <summary>
        /// 递归驱动嵌套协程：手写 MoveNext 时引擎不会自动展开 yield return IEnumerator。
        /// 内层协程用 yield return null 等待一帧；UnityWebRequest 由内层自行轮询 isDone。
        /// </summary>
        private static IEnumerator DriveNested(IEnumerator root)
        {
            if (root == null) yield break;

            var stack = new Stack<IEnumerator>();
            stack.Push(root);

            while (stack.Count > 0)
            {
                IEnumerator top = stack.Peek();
                if (!top.MoveNext())
                {
                    stack.Pop();
                    continue;
                }

                if (top.Current is IEnumerator nested)
                {
                    stack.Push(nested);
                    continue;
                }

                yield return null;
            }
        }

        private IEnumerator LaunchGame()
        {
            XDebug.singleton.AddLog("[XUpdater] LaunchGame...");
            yield return null;

            // 原版：ABManager.Init → FMod reload → Assembly.Load(XMainClient) → Shell.MakeEntrance
            var abm = AssetBundleManager.Instance;
            abm.CurrentPlatform =
                Application.platform == RuntimePlatform.Android ? "Android" :
                Application.platform == RuntimePlatform.IPhonePlayer ? "iOS" : "Editor";
            abm.Init();
            yield return null;

            // B5：建立 hash → 资源描述 映射（原版 CreateResList，必须在 Finish 清空 _server 之前）
            BuildResourceMap();
            yield return null;

            // B3：入口程序集 → OnAssemblyLoaded（GameShell 反射找 IEntrance 实现）
            Assembly entranceAssembly = null;
            string assemblyError = null;

            if (EntranceAssemblyLoader != null)
            {
                // 自定义同步加载器（测试/特殊渠道）
                try { entranceAssembly = EntranceAssemblyLoader(); }
                catch (Exception ex) { assemblyError = ex.Message; }
            }
            else if (EntranceAssemblySource != null)
            {
                // 原版路径：从脚本包（下载目录 / StreamingAssets）异步加载 dll。
                // XUpdater 协程由 GameShell 手动 MoveNext 驱动，不会自动展开嵌套 IEnumerator，
                // 这里用 DriveNested 把内层协程逐帧跑完。
                IEnumerator assemblyLoader = DriveNested(EntranceAssemblySource.Load((asm, error) =>
                {
                    entranceAssembly = asm;
                    assemblyError = error;
                }));

                while (assemblyLoader.MoveNext())
                {
                    yield return null;
                }
            }
            else
            {
                assemblyError = "未配置入口程序集来源";
            }

            if (!string.IsNullOrEmpty(assemblyError))
            {
                XDebug.singleton.AddWarningLog("[XUpdater] 入口程序集未加载，回退 DummyEntrance: ", assemblyError);
            }

            var asmReq = new AsyncAssemblyRequest
            {
                Main = entranceAssembly,
                IsDone = true,
            };
            OnAssemblyLoaded?.Invoke(asmReq);
            yield return null;

            XDebug.singleton.AddLog("[XUpdater] LaunchGame OK");
            yield break;
        }

        // ============================================================
        //  B5：资源取用出口（原版 CreateResList / ResourceLoad）
        // ============================================================

        /// <summary>
        /// 建立 hash → XResPackage / hash → XBundleData 映射。
        /// 原版在 LaunchGame 里遍历 _server.Res 建 _res_list，并在 _assets 里登记 bundle。
        /// </summary>
        private void BuildResourceMap()
        {
            _resList.Clear();
            _assetMap.Clear();

            if (_server == null) return;

            for (int i = 0; i < _server.Res.Count; i++)
            {
                var res = _server.Res[i];
                if (res == null || string.IsNullOrEmpty(res.location)) continue;
                _resList[HashUtil.Hash(res.location)] = res;
            }

            foreach (var b in _server.Bundles.Values)
            {
                if (b == null || string.IsNullOrEmpty(b.Name)) continue;
                _assetMap[HashUtil.Hash(b.Name)] = b;
            }

            XDebug.singleton.AddLog("[XUpdater] ResourceMap: res=", _resList.Count.ToString(),
                                    " bundle=", _assetMap.Count.ToString());
        }

        /// <summary>
        /// 原版 XUpdater.ResourceLoad(uint hash)：按资源 hash 取返还资源对象。
        /// 流程：hash → XResPackage → res.bundle → 本地 bundle 文件 → LoadFromMemory（缓存）→ LoadAsset。
        /// 资源名取 location 最后一段，类型由 res.type 决定。
        /// </summary>
        public UnityEngine.Object ResourceLoad(uint hash)
        {
            if (!_resList.TryGetValue(hash, out var res) || res == null) return null;

            uint bundleKey = HashUtil.Hash(res.bundle);
            if (!_bundles.TryGetValue(bundleKey, out var bundle) || bundle == null)
            {
                if (!_assetMap.TryGetValue(bundleKey, out var data) || data == null)
                {
                    XDebug.singleton.AddWarningLog("[XUpdater] ResourceLoad: bundle 未登记 ", res.bundle);
                    return null;
                }

                byte[] binary = null;
                // Image 级 bundle：下载时字节已常驻内存（PersistImage），优先取用免读盘
                if (AssetBundleManager.Instance.TryGetPersistImage(bundleKey, out var persisted))
                {
                    binary = persisted;
                }
                if (binary == null)
                {
                    try
                    {
                        binary = Caching.singleton.LoadFile(Caching.singleton.GetLocalPath(data.Name));
                    }
                    catch (Exception ex)
                    {
                        XDebug.singleton.AddWarningLog("[XUpdater] ResourceLoad 读盘失败: ", ex.Message);
                    }
                }

                if (binary == null || binary.Length == 0)
                {
                    XDebug.singleton.AddWarningLog("[XUpdater] ResourceLoad: 本地 bundle 不存在 ", data.Name);
                    return null;
                }

                bundle = UnityEngine.AssetBundle.LoadFromMemory(binary);
                if (bundle == null)
                {
                    XDebug.singleton.AddWarningLog("[XUpdater] ResourceLoad: LoadFromMemory 失败 ", data.Name);
                    return null;
                }
                _bundles[bundleKey] = bundle;
            }

            string assetName = res.location;
            int slash = assetName.LastIndexOf('/');
            if (slash >= 0) assetName = assetName.Substring(slash + 1);

            var asset = bundle.LoadAsset(assetName, res.ResolveUnityType());
            if (asset == null)
                XDebug.singleton.AddWarningLog("[XUpdater] ResourceLoad: 资源不存在 ", res.location);
            return asset;
        }

        // ============================================================
        //  Finish — 原版协程
        // ============================================================

        private IEnumerator Finish()
        {
            if (_server != null)
            {
                _server.Bundles.Clear();
            }
            _server = null;
            _client = null;
            _buildin = null;
            yield break;
        }

        // ============================================================
        //  原版工具方法
        // ============================================================

        public static byte[] XCryptography(byte[] bs)
        {
            for (int i = 0; i < bs.Length; i++) bs[i] ^= 153;
            return bs;
        }

        public static string PatchPrefix(LaunchMode mode)
        {
            switch (mode)
            {
                case LaunchMode.Live: return "Patch/Live/";
                case LaunchMode.PreProduct: return "Patch/PreProduct/";
                default: return mode == LaunchMode.Dev ? "Patch/Dev/" : "Patch/Live/";
            }
        }

        // ============================================================
        //  原版 OnError / DevStart / OnRetry 公开 API
        // ============================================================

        public void OnErrorPhase() => OnErrorPhase(null);

        /// <summary>P9-1.4：带原因进入 Error；记录失败阶段供重试续跑。</summary>
        public void OnErrorPhase(string reason)
        {
            if (_phase != eUpdatePhase.Error) FailedPhase = _phase;
            ErrorReason = reason;
            _phase = eUpdatePhase.Error;
        }

        /// <summary>
        /// P9-1.4：外部 API（确认/取消/重试按钮回调）在帧间改 phase，
        /// Update 尾部的变化检测覆盖不到，这里补发 OnPhaseChanged / OnError。
        /// </summary>
        private void NotifyPhaseChanged(eUpdatePhase prev)
        {
            if (_phase == prev) return;
            OnPhaseChanged?.Invoke(_phase);
            XDebug.singleton.AddLog($"[XUpdater] Phase: {prev} → {_phase}");
            if (_phase == eUpdatePhase.Error) OnError?.Invoke();
        }

        public void DevStart() { _phase = eUpdatePhase.ShowVersion; }

        public void OnRetry()
        {
            switch (_phase)
            {
                case eUpdatePhase.Error:
                {
                    ErrorReason = null;
                    // P9-1.4：从失败阶段继续 —— 下载/启动期失败回到 CompareVersion
                    // 重新分流（已缓存 bundle 直接命中，只重下未完成部分）；
                    // 更早期失败（解压/取版本）整体重启（解压有 marker，代价低）
                    var prev = _phase;
                    if (FailedPhase >= eUpdatePhase.DownLoadBundle)
                        _phase = eUpdatePhase.CompareVersion;
                    else
                        Begin();
                    NotifyPhaseChanged(prev);
                    break;
                }
                case eUpdatePhase.DownLoadBundle:
                    if (_onFileDownloadNeedRetry) _onFileDownloadRetry = true;
                    break;
            }
        }
    }
}
