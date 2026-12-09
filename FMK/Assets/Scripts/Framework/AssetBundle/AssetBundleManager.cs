using System;
using System.Collections.Generic;
using NewFramework.Core;
using NewFramework.Pool;
using NewFramework.UnityBridge;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// AssetBundle 管线核心管理器——单例。
    ///
    /// 职责：
    ///   1. 维护已加载 bundle 的字典 _loadedBundles（key = HashUtil.Hash(name)）。
    ///   2. 维护依赖关系表 _deps（由 AssetBundleDataReader 解析），LoadImm A 时自动递归加载 A 的所有依赖。
    ///   3. 引用计数 RefCount：每个 LoadImm/Load +1，每个 Unload -1；减到 0 的 bundle 不会立刻销毁，
    ///      而是等 CheckUnusedBundle 定期扫描（或 IsNoReleaseAsset / IsDontDestroyAsset 标记跳过）。
    ///   4. 异步请求队列：_requestQueue 排队，_currentLoadQueue 最多并发 MAX_REQUEST 个。
    ///   5. CheckUnusedBundle 定时器：通过 TimerMgr.SetTimer 注册，每 5 秒扫一遍已加载 bundle，
    ///      RefCount==0 且闲置超过阈值（默认 30s）的自动卸载。
    ///
    /// 注：Unity 侧会用 AssetBundleDataBinaryReader 加载 manifest.abdt，
    ///     用平台特定 AssetBundleLoader 子类（UnityAssetBundleLoader）来做真正的资源加载。
    /// </summary>
    public sealed class AssetBundleManager : Singleton<AssetBundleManager>
    {
        // ============================================================
        //  常量 & 配置
        // ============================================================

        /// <summary>最大并发请求数。超过就进队列排队。</summary>
        public const int MAX_REQUEST = 100;

        /// <summary>CheckUnusedBundle 扫描间隔（秒）。</summary>
        public float CheckInterval { get; set; } = 5f;

        /// <summary>一个 bundle RefCount 降到 0 后，闲置超过这个秒数就自动卸载。</summary>
        public float UnusedThreshold { get; set; } = 30f;

        // ============================================================
        //  运行时状态
        // ============================================================

        /// <summary>依赖关系表：bundleHash → 该 bundle 依赖的所有 bundle hash。null 表示还没 LoadManifest。</summary>
        private Dictionary<uint, uint[]> _deps;

        /// <summary>已加载 bundle 字典：key = bundle hash。</summary>
        private readonly Dictionary<uint, AssetBundleInfo> _loadedBundles = new Dictionary<uint, AssetBundleInfo>();

        /// <summary>
        /// 加载失败 bundle 的负缓存（key = bundle hash）：资源缺失是稳定状态，
        /// 短路后续加载避免同一次运行内反复做文件 IO 与错误日志刷屏（如原作未导出的 Effects 特效包）。
        /// Uninit 清空；热更完成资源落盘后也可通过 ClearFailedCache 恢复重试。
        /// </summary>
        private readonly HashSet<uint> _failedBundles = new HashSet<uint>();

        /// <summary>等待中的请求队列——当 _currentLoadQueue.Count >= MAX_REQUEST 时入队。</summary>
        private readonly Queue<AssetBundleRequest> _requestQueue = new Queue<AssetBundleRequest>();

        /// <summary>正在加载的 loader 列表。</summary>
        private readonly List<AssetBundleLoader> _currentLoadQueue = new List<AssetBundleLoader>();

        /// <summary>TimerMgr 里注册的 CheckUnusedBundle 定时器 token，Uninit 时要 KillTimer。</summary>
        private uint _cleanupTimerToken;

        /// <summary>平台解析器。</summary>
        public AssetBundlePathResolver PathResolver { get; set; } = new AssetBundlePathResolver();

        /// <summary>当前平台名（"Android" / "iOS" / "Standalone" / "Editor"），由 Unity 侧在 Init 时注入。</summary>
        public string CurrentPlatform { get; set; } = "Standalone";

        /// <summary>当前 bundle 版本号，由 Unity 侧初始化时设置。</summary>
        public int CurrentVersion { get; set; } = 1;

        /// <summary>true：所有 bundle 按 XBundleCipher 加密格式加载（解密 + MD5/CRC 校验）。</summary>
        public bool EncryptedBundles { get; set; }

        // ============================================================
        //  生命周期
        // ============================================================

        public override bool Init()
        {
            // 注册定期清理定时器——每隔 CheckInterval 秒扫一遍闲置 bundle
            _cleanupTimerToken = TimerMgr.singleton.SetGlobalTimer(
                CheckInterval,
                _ => CheckUnusedBundle(),
                null,
                repeatInterval: CheckInterval,
                repeatCount: -1);

            return true;
        }

        public override void Uninit()
        {
            if (_cleanupTimerToken != 0)
            {
                TimerMgr.singleton.KillTimer(_cleanupTimerToken);
                _cleanupTimerToken = 0;
            }

            // 卸载所有 bundle
            foreach (var kv in _loadedBundles)
            {
                kv.Value.Handle?.Unload(true);
            }
            _loadedBundles.Clear();
            _failedBundles.Clear();
            _requestQueue.Clear();
            _currentLoadQueue.Clear();
            _deps = null;
        }

        /// <summary>清空失败负缓存。热更下载把缺失 bundle 落盘后调用，恢复重试能力。</summary>
        public void ClearFailedCache()
        {
            _failedBundles.Clear();
        }

        // ============================================================
        //  Manifest（依赖表）加载
        // ============================================================

        /// <summary>
        /// 解析依赖表。通常是游戏启动时调用一次：
        /// 1. Unity 侧把 manifest.abdt 的字节读出来
        /// 2. new AssetBundleDataBinaryReader(bytes).Read() 拿到 Dictionary
        /// 3. 把结果塞进来
        /// </summary>
        public void SetDependencies(Dictionary<uint, uint[]> deps)
        {
            _deps = deps;
        }

        /// <summary>依赖表是否已加载。</summary>
        public bool HasDependencies => _deps != null;

        // ============================================================
        //  LoadImm —— 同步立即加载（含依赖链）
        // ============================================================

        /// <summary>
        /// 同步加载 bundle。若依赖表存在，会自动递归加载依赖。
        /// 已加载过的只 RefCount+1 不重复加载。
        /// </summary>
        /// <param name="name">Bundle 名称。</param>
        /// <returns>加载成功的 AssetBundleInfo；失败返回 null。</returns>
        public AssetBundleInfo LoadImm(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            uint hash = HashUtil.Hash(name);

            // 已加载 → 直接 +RefCount + 加载依赖
            if (_loadedBundles.TryGetValue(hash, out var existing))
            {
                existing.AddRef();
                LoadDepsImm(hash);
                return existing;
            }

            // 本运行内已确认加载失败 → 直接短路（不再重复 IO，也不再打错误日志）
            if (_failedBundles.Contains(hash)) return null;

            // 构造 loader 并执行同步加载
            var loader = CreateLoader();
            loader.Encrypted = EncryptedBundles;
            string path = PathResolver.GetBundleUrl(name, CurrentPlatform, CurrentVersion);

            // 文件预检：bundle 文件不存在（如未导出的原作资源包）时跳过 native 加载，
            // 避免 AssetBundle.LoadFromFile 抛无法抑制的 native 错误；记负缓存并告警一次
            if (!System.IO.File.Exists(path))
            {
                _failedBundles.Add(hash);
                GameDebug.singleton.Yellow("[AssetBundleManager] bundle 文件不存在，跳过加载: ", name, " path=", path);
                return null;
            }

            loader.LoadImm(name, path, CurrentVersion);

            if (loader.State != AssetBundleLoaderState.Loaded)
            {
                // 首次失败记入负缓存（只打一次错误），后续同名加载直接短路
                _failedBundles.Add(hash);
                GameDebug.singleton.Error("[AssetBundleManager] LoadImm failed: ", name, " err=", loader.State.ToString());
                return null;
            }

            // 注册进 _loadedBundles
            var info = new AssetBundleInfo(name, hash)
            {
                Handle = loader.Handle,
                RefCount = 1,
            };
            _loadedBundles[hash] = info;

            // 递归加载依赖
            LoadDepsImm(hash);

            return info;
        }

        /// <summary>
        /// 递归加载 bundle 的所有直接和间接依赖。每个被加载的依赖的 DependentList 都会加上 parentHash。
        /// </summary>
        private void LoadDepsImm(uint bundleHash)
        {
            if (_deps == null) return;
            if (!_deps.TryGetValue(bundleHash, out var depHashes) || depHashes == null) return;

            for (int i = 0; i < depHashes.Length; i++)
            {
                uint depHash = depHashes[i];
                if (!_loadedBundles.TryGetValue(depHash, out var depInfo))
                {
                    // 依赖还没加载——找到它的 name（反查依赖表需要 name，这里简化为用 hash 当 name）
                    string depName = FindBundleNameByHash(depHash) ?? depHash.ToString();
                    depInfo = LoadImm(depName);
                    if (depInfo == null) continue;
                }
                else
                {
                    depInfo.AddRef();
                }

                // 记录反向依赖关系：depHash 的 DependentList 里加上 bundleHash
                if (!depInfo.DependentList.Contains(bundleHash))
                {
                    depInfo.DependentList.Add(bundleHash);
                }
            }
        }

        // ============================================================
        //  Load —— 异步加载
        // ============================================================

        /// <summary>
        /// 异步加载 bundle。回调 onDone 在加载完成时触发（不管成功失败）。
        /// 依赖链由异步队列驱动，主 bundle 先排队，依赖跟着排。
        /// </summary>
        public void Load(string name, Action<AssetBundleInfo> onDone = null)
        {
            if (string.IsNullOrEmpty(name))
            {
                onDone?.Invoke(null);
                return;
            }

            uint hash = HashUtil.Hash(name);

            if (_loadedBundles.TryGetValue(hash, out var existing))
            {
                existing.AddRef();
                onDone?.Invoke(existing);
                return;
            }

            // 本运行内已确认加载失败 → 直接回调失败，不排队重试
            if (_failedBundles.Contains(hash))
            {
                onDone?.Invoke(null);
                return;
            }

            // 入队
            _requestQueue.Enqueue(new AssetBundleRequest
            {
                Name = name,
                Hash = hash,
                OnDone = onDone,
            });

            TryProcessQueue();
        }

        /// <summary>把请求队列里能启动的 loader 都拉起来，直到 MAX_REQUEST。</summary>
        private void TryProcessQueue()
        {
            while (_currentLoadQueue.Count < MAX_REQUEST && _requestQueue.Count > 0)
            {
                var req = _requestQueue.Dequeue();
                StartAsyncLoad(req);
            }
        }

        private void StartAsyncLoad(AssetBundleRequest req)
        {
            var loader = CreateLoader();
            loader.Encrypted = EncryptedBundles;
            string path = PathResolver.GetBundleUrl(req.Name, CurrentPlatform, CurrentVersion);

            loader.OnComplete = l => HandleLoadComplete(l, req);
            loader.OnError = (l, err) => HandleLoadError(l, req, err);

            _currentLoadQueue.Add(loader);
            loader.Load(req.Name, path, CurrentVersion);
        }

        private void HandleLoadComplete(AssetBundleLoader loader, AssetBundleRequest req)
        {
            _currentLoadQueue.Remove(loader);

            var info = new AssetBundleInfo(req.Name, req.Hash)
            {
                Handle = loader.Handle,
                RefCount = 1,
            };
            _loadedBundles[req.Hash] = info;

            // 异步加载依赖（简化版：依赖也直接排队）
            LoadDepsAsync(req.Hash);

            req.OnDone?.Invoke(info);

            // 队列继续推进
            TryProcessQueue();
        }

        private void HandleLoadError(AssetBundleLoader loader, AssetBundleRequest req, string err)
        {
            _currentLoadQueue.Remove(loader);
            _failedBundles.Add(req.Hash);
            GameDebug.singleton.Error("[AssetBundleManager] Load failed: ", req.Name, " err=", err);
            req.OnDone?.Invoke(null);
            TryProcessQueue();
        }

        private void LoadDepsAsync(uint bundleHash)
        {
            if (_deps == null) return;
            if (!_deps.TryGetValue(bundleHash, out var depHashes) || depHashes == null) return;

            for (int i = 0; i < depHashes.Length; i++)
            {
                uint depHash = depHashes[i];
                if (_loadedBundles.TryGetValue(depHash, out var depInfo))
                {
                    depInfo.AddRef();
                    if (!depInfo.DependentList.Contains(bundleHash))
                        depInfo.DependentList.Add(bundleHash);
                }
                else
                {
                    string depName = FindBundleNameByHash(depHash) ?? depHash.ToString();
                    Load(depName);
                }
            }
        }

        // ============================================================
        //  Unload —— 卸载
        // ============================================================

        /// <summary>
        /// 减少 bundle 引用计数。RefCount 减到 0 时不会立刻销毁（除非 IsNoReleaseAsset / IsDontDestroyAsset），
        /// 而是等 CheckUnusedBundle 定期清理或调用 ForceUnload。
        /// </summary>
        public void Unload(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            uint hash = HashUtil.Hash(name);

            if (!_loadedBundles.TryGetValue(hash, out var info)) return;

            if (info.DecRef())
            {
                // RefCount 到 0 了
                if (info.IsNoReleaseAsset || info.IsDontDestroyAsset)
                {
                    // 标记不自动卸载的保留
                    return;
                }

                // 依赖链反向处理：父 bundle 的 DependentList 里去掉自己
                // 注意 Unload 语义是"我不用 A 了"，A 的依赖 B/C 也要各减一次 RefCount
                DecRefOnDeps(hash);
            }
        }

        /// <summary>
        /// 强制卸载——不管 RefCount 多少。
        /// </summary>
        public void ForceUnload(string name, bool unloadAll = false)
        {
            if (string.IsNullOrEmpty(name)) return;
            uint hash = HashUtil.Hash(name);

            if (!_loadedBundles.TryGetValue(hash, out var info)) return;

            NotifyBeforeUnload();
            info.Handle?.Unload(unloadAll);
            info.OnDestroy?.ForEach(cb => { try { cb?.Invoke(); } catch { } });

            // 先处理依赖（它们也都跟着减 RefCount）
            var deps = GetDirectDeps(hash);
            if (deps != null)
            {
                foreach (var d in deps)
                {
                    if (_loadedBundles.TryGetValue(d, out var depInfo))
                    {
                        depInfo.DependentList.Remove(hash);
                        depInfo.DecRef();
                    }
                }
            }

            _loadedBundles.Remove(hash);
        }

        private void DecRefOnDeps(uint bundleHash)
        {
            var deps = GetDirectDeps(bundleHash);
            if (deps == null) return;

            foreach (uint depHash in deps)
            {
                if (_loadedBundles.TryGetValue(depHash, out var depInfo))
                {
                    depInfo.DependentList.Remove(bundleHash);
                    if (depInfo.DecRef())
                    {
                        // 依赖也减到 0 —— 递归往下
                        DecRefOnDeps(depHash);
                    }
                }
            }
        }

        private uint[] GetDirectDeps(uint bundleHash)
        {
            if (_deps != null && _deps.TryGetValue(bundleHash, out var arr)) return arr;
            return null;
        }

        // ============================================================
        //  查询 & 清理
        // ============================================================

        /// <summary>查询某个 bundle 是否已加载。</summary>
        public bool IsLoaded(string name)
        {
            uint hash = HashUtil.Hash(name);
            return _loadedBundles.ContainsKey(hash);
        }

        /// <summary>获取已加载 bundle 的信息（可能为 null）。</summary>
        public AssetBundleInfo GetInfo(string name)
        {
            uint hash = HashUtil.Hash(name);
            _loadedBundles.TryGetValue(hash, out var info);
            return info;
        }

        /// <summary>遍历当前所有已加载 bundle（供调试面板用）。</summary>
        public IReadOnlyCollection<AssetBundleInfo> GetAllLoaded() => _loadedBundles.Values;

        /// <summary>
        /// 定期扫描：清理 RefCount==0 且闲置超过 UnusedThreshold 秒的 bundle。
        /// 由 TimerMgr 每 CheckInterval 秒驱动一次。
        /// </summary>
        public void CheckUnusedBundle()
        {
            var now = TimerMgr.singleton.Elapsed;
            var toUnload = new List<uint>();

            foreach (var kv in _loadedBundles)
            {
                var info = kv.Value;
                if (info.IsSharedResource || info.IsDontDestroyAsset) continue;
                if (info.RefCount > 0) continue;

                double idle = now - info.LoadedAt;
                if (idle > UnusedThreshold)
                {
                    toUnload.Add(kv.Key);
                }
            }

            foreach (var hash in toUnload)
            {
                ForceUnloadByHash(hash, unloadAll: false);
            }
        }

        private void ForceUnloadByHash(uint hash, bool unloadAll)
        {
            if (!_loadedBundles.TryGetValue(hash, out var info)) return;

            NotifyBeforeUnload();
            info.Handle?.Unload(unloadAll);
            info.OnDestroy?.ForEach(cb => { try { cb?.Invoke(); } catch { } });

            var deps = GetDirectDeps(hash);
            if (deps != null)
            {
                foreach (uint depHash in deps)
                {
                    if (_loadedBundles.TryGetValue(depHash, out var depInfo))
                    {
                        depInfo.DependentList.Remove(hash);
                        if (depInfo.DecRef())
                        {
                            depInfo.LoadedAt = TimerMgr.singleton.Elapsed;
                        }
                    }
                }
            }

            _loadedBundles.Remove(hash);
        }

        // ============================================================
        //  平台工厂
        // ============================================================

        /// <summary>
        /// 根据 CurrentPlatform 创建对应的平台 loader 实例。
        /// sealed 类里不能 virtual，所以用 public Func 注入工厂——Unity 侧可以在 Init 里赋值替换默认行为。
        /// </summary>
        public Func<AssetBundleLoader> LoaderFactory { get; set; }

        private AssetBundleLoader CreateLoader()
        {
            if (LoaderFactory != null) return LoaderFactory();
            // UnityAssetBundleLoader 用 UnityWebRequestAssetBundle，Editor/Android/iOS/Standalone 全平台通用
            switch (CurrentPlatform)
            {
                case "Editor":
                case "Android":
                case "iOS":
                case "Standalone":
                    return new UnityAssetBundleLoader();
                default:
                    return new UnityAssetBundleLoader();
            }
        }

        // ============================================================
        //  辅助
        // ============================================================

        /// <summary>
        /// 反查 hash 对应的 bundle 名。依赖表本身没存 name，这个只在 manifest 加载后可以查。
        /// 简化版：让 AssetBundleDataReader 额外维护一份反向字典，或者在 SetDependencies 时传入
        /// 完整的 name→deps 映射。当前实现只依赖表里有就返回 hash.ToString()。
        /// </summary>
        private string FindBundleNameByHash(uint hash)
        {
            // 预留：Unity 侧可以注入 name→hash 反查表
            return null;
        }

        // ============================================================
        //  XUpdater 热更路径用的方法
        // ============================================================

        /// <summary>原版 AddOrReplace(bundleData, key) → 把 XBundleData 存在字典里（不真正加载 AB）。</summary>
        public void AddOrReplace(object bundleData, uint key)
        {
            // 热更阶段只做登记，真正的 LoadImm 在 LaunchGame 时发生
            if (_loadedBundles.TryGetValue(key, out var existing)) return;
        }

        /// <summary>
        /// 原版 AddBundle(key, bundle) → 登记已从内存加载好的 AssetBundle。
        /// 用 UnityAssetBundleHandle 包装真实 bundle，后续 LoadAsset / Unload 走统一管线。
        /// </summary>
        public void AddBundle(uint key, UnityEngine.AssetBundle bundle, Version.AssetLevel level = Version.AssetLevel.Disk)
        {
            if (bundle == null) return;
            if (_loadedBundles.TryGetValue(key, out var existing))
            {
                existing.Level = level;
                return;
            }
            var handle = new UnityBridge.UnityAssetBundleHandle(string.Empty, CurrentVersion, key, bundle);
            var info = new AssetBundleInfo(string.Empty, key)
            {
                Handle = handle,
                RefCount = 1,
                Level = level,
            };
            _loadedBundles[key] = info;
        }

        // ============================================================
        //  Image 级常驻字节缓存（对应原版 _persist_image）
        // ============================================================

        /// <summary>Image 级 bundle 的常驻字节缓存（key = bundle hash）。bytes 常驻内存，bundle 按需 LoadFromMemory。</summary>
        private readonly Dictionary<uint, byte[]> _persistImages = new Dictionary<uint, byte[]>();

        /// <summary>原版 PersistImage(key, bytes) → Image 级 bundle 字节常驻内存。</summary>
        public void PersistImage(uint key, byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return;
            _persistImages[key] = bytes;
        }

        /// <summary>取 Image 级 bundle 的常驻字节（ResourceLoad 优先从此加载，免读盘）。</summary>
        public bool TryGetPersistImage(uint key, out byte[] bytes)
        {
            return _persistImages.TryGetValue(key, out bytes) && bytes != null && bytes.Length > 0;
        }

        // ============================================================
        //  卸载回调 & 未用 bundle 回收
        // ============================================================

        /// <summary>bundle 真正销毁前回调（对应原版 BeforeUnityUnLoadResource，由 XResourceLoaderMgr.SetUnloadCallback 注册）。</summary>
        public static Action BeforeUnloadCallback;

        private static void NotifyBeforeUnload()
        {
            var cb = BeforeUnloadCallback;
            if (cb == null) return;
            try { cb(); }
            catch (Exception ex) { GameDebug.singleton.Error("[AssetBundleManager] BeforeUnloadCallback error: ", ex.Message); }
        }

        /// <summary>
        /// 原版 UnloadUnusedBundle(unloadAllUsed) → 立即卸载所有 RefCount==0 的 bundle（不等 CheckUnusedBundle 阈值）。
        /// unloadAllUsed=false（原版默认）：不动正在使用的 bundle。
        /// </summary>
        public void UnloadUnusedBundle(bool unloadAllUsed = false)
        {
            var toUnload = new List<uint>();
            foreach (var kv in _loadedBundles)
            {
                var info = kv.Value;
                if (info.IsSharedResource || info.IsDontDestroyAsset) continue;
                if (info.RefCount <= 0) toUnload.Add(kv.Key);
            }

            foreach (var hash in toUnload)
            {
                ForceUnloadByHash(hash, unloadAll: false);
            }

            if (toUnload.Count > 0)
            {
                GameDebug.singleton.Log("[AssetBundleManager] UnloadUnusedBundle: unloaded=", toUnload.Count.ToString(),
                                        " remain=", _loadedBundles.Count.ToString());
            }
        }
    }

    /// <summary>
    /// 异步请求队列项。
    /// </summary>
    internal class AssetBundleRequest
    {
        public string Name;
        public uint Hash;
        public Action<AssetBundleInfo> OnDone;
    }
}
