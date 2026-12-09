using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using NewFramework.Core;
using NewFramework.OriginalRes;
using NewFramework.Pool;
using NewFramework.UnityBridge;
using NewFramework.Version;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// 高层资源加载门面——对接 AssetBundleManager 和业务层。
    ///
    /// 加载优先级：AssetBundle → Resources.Load → null（仅日志提示）
    /// 三种标记：IsSharedResource / IsNoReleaseAsset / IsDontDestroyAsset 控制 RefCount==0 后的行为。
    ///
    /// P5-2 过渡：本类保留为静态门面 Adapter（<see cref="NewFramework.Resource.XResourceLoaderMgrAdapter"/>
    /// 已将其包成模块 Adapter 接入 IResourceModule）；调用方逐步改为注入
    /// <see cref="NewFramework.Resource.IResourceModule"/>（样板：AudioService），迁移完成后本类退役。
    /// </summary>
    public static class XResourceLoaderMgr
    {
        private class ResourceEntry
        {
            public string BundleName;
            public string ResourcePath;
            public int RefCount;
            public bool IsSharedResource;
            public bool IsNoReleaseAsset;
            public bool IsDontDestroyAsset;
        }

        private static readonly Dictionary<string, ResourceEntry> _entries = new Dictionary<string, ResourceEntry>();

        // ============================================================
        //  C5：异步加载 & 预加载队列
        // ============================================================

        private static readonly List<string> _preloadQueue = new List<string>();
        private static readonly HashSet<string> _preloadPending = new HashSet<string>();
        private static int _preloadTotal;
        private static int _preloadDone;
        private static int _preloadFailed;
        private static Action<float> _onPreloadProgress;
        private static Action _onPreloadComplete;

        /// <summary>每帧最多启动的预加载任务数（防止一帧卡顿）。</summary>
        public static int MaxPreloadPerFrame = 2;

        /// <summary>是否还有排队中的预加载任务。</summary>
        public static bool IsPreloading => _preloadQueue.Count > 0;

        /// <summary>本批预加载进度 0..1（无任务时为 1）。</summary>
        public static float PreloadProgress => _preloadTotal <= 0 ? 1f : (float)_preloadDone / _preloadTotal;

        /// <summary>累计预加载失败数（诊断用）。</summary>
        public static int PreloadFailedCount => _preloadFailed;

        // ============================================================
        //  文本读取：优先 bundle，失败回退 Resources.Load<TextAsset>，再失败 File.ReadAllBytes
        // ============================================================

        public static bool ReadText(string location, MemoryStream ms)
        {
            if (string.IsNullOrEmpty(location) || ms == null) return false;

            // 0) 原版出口：热更下载的 bundle（XUpdater.ResourceLoad(hash)）
            var shipped = XUpdater.singleton.ResourceLoad(HashUtil.Hash(location)) as TextAsset;
            if (shipped != null)
            {
                byte[] shippedBytes = shipped.bytes;
                if (shippedBytes != null && shippedBytes.Length > 0)
                {
                    ms.Write(shippedBytes, 0, shippedBytes.Length);
                    ms.Position = 0;   // 原版 ReadText 会 Seek(0)，调用方直接开始解析
                    return true;
                }
            }

            // 1) 已加载 bundle 中查找
            string bundleName = ExtractBundleName(location);
            if (!string.IsNullOrEmpty(bundleName))
            {
                var info = AssetBundleManager.singleton.GetInfo(bundleName);
                if (info?.Handle != null && info.Handle.IsLoaded)
                {
                    var textAsset = info.Handle.LoadAsset<TextAsset>(location);
                    if (textAsset != null)
                    {
                        byte[] bytes = textAsset.bytes ?? System.Text.Encoding.UTF8.GetBytes(textAsset.text);
                        ms.Write(bytes, 0, bytes.Length);
                        ms.Position = 0;
                        return true;
                    }
                }
            }

            // 2) Resources.Load<TextAsset> 回退（location 不带后缀）
            string resourcesPath = StripExtension(location);
            var ta = Resources.Load<TextAsset>(resourcesPath);
            if (ta != null)
            {
                byte[] bytes = ta.bytes ?? System.Text.Encoding.UTF8.GetBytes(ta.text);
                ms.Write(bytes, 0, bytes.Length);
                ms.Position = 0;
                return true;
            }

            // 3) 磁盘回退（Editor 开发期方便）
            try
            {
                if (File.Exists(location))
                {
                    byte[] bytes = File.ReadAllBytes(location);
                    ms.Write(bytes, 0, bytes.Length);
                    ms.Position = 0;
                    return true;
                }
            }
            catch (Exception ex)
            {
                GameDebug.singleton.Error("[XResourceLoaderMgr] ReadText disk fallback error: ", ex.Message);
            }

            GameDebug.singleton.Yellow("[XResourceLoaderMgr] ReadText not found: ", location);
            return false;
        }

        public static bool ReadFile(string location, Action<Stream> parseAction)
        {
            if (parseAction == null) return false;
            using (var ms = new MemoryStream())
            {
                if (!ReadText(location, ms)) return false;
                ms.Position = 0;
                try { parseAction(ms); return true; }
                catch (Exception ex)
                {
                    GameDebug.singleton.Error("[XResourceLoaderMgr] ReadFile parse error: ", ex.Message);
                    return false;
                }
            }
        }

        /// <summary>
        /// 读取 Lua 脚本字节（对应原版 ReadLuaBytes）：与 ReadText 同一优先级
        /// （热更 bundle → 已加载 bundle → Resources → 磁盘），供 xLua 自定义 Loader 使用。
        /// </summary>
        public static byte[] ReadLuaBytes(string location)
        {
            if (string.IsNullOrEmpty(location)) return null;
            using (var ms = new MemoryStream())
            {
                if (!ReadText(location, ms)) return null;
                return ms.ToArray();
            }
        }

        /// <summary>
        /// 获取原版技能曲线（对应原版 GetCurve）：委托 OriginalRes 的离线导出曲线缓存。
        /// 失败返回 null（调用方按缺失降级）。
        /// </summary>
        public static OCurve GetCurve(string name)
        {
            return OriginalResLoader.LoadCurve(name);
        }

        // ============================================================
        //  主接口：GetData / Release
        // ============================================================

        public static T GetData<T>(string location,
                                   bool isSharedResource = false,
                                   bool isNoReleaseAsset = false,
                                   bool isDontDestroyAsset = false) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(location)) return null;

            // 注册 / 复用 entry
            if (!_entries.TryGetValue(location, out var entry))
            {
                entry = new ResourceEntry
                {
                    ResourcePath = location,
                    BundleName = ExtractBundleName(location),
                };
                _entries[location] = entry;
            }

            entry.IsSharedResource = entry.IsSharedResource || isSharedResource;
            entry.IsNoReleaseAsset = entry.IsNoReleaseAsset || isNoReleaseAsset;
            entry.IsDontDestroyAsset = entry.IsDontDestroyAsset || isDontDestroyAsset;

            // 0) 原版出口：热更下载的 bundle（XUpdater.ResourceLoad(hash)）
            //    命中时资源由 XUpdater 的 _bundles 持有，Release 只减 RefCount
            var shipped = XUpdater.singleton.ResourceLoad(HashUtil.Hash(location));
            if (shipped != null)
            {
                entry.RefCount++;
                return shipped as T;
            }

            // 1) 从 bundle 里取
            if (!string.IsNullOrEmpty(entry.BundleName))
            {
                var info = AssetBundleManager.singleton.LoadImm(entry.BundleName);
                if (info != null)
                {
                    info.IsSharedResource   = info.IsSharedResource   || entry.IsSharedResource;
                    info.IsNoReleaseAsset   = info.IsNoReleaseAsset   || entry.IsNoReleaseAsset;
                    info.IsDontDestroyAsset = info.IsDontDestroyAsset || entry.IsDontDestroyAsset;

                    if (info.Handle != null && info.Handle.IsLoaded)
                    {
                        var asset = info.Handle.LoadAsset<T>(location);
                        if (asset != null)
                        {
                            entry.RefCount++;
                            return asset;
                        }
                    }
                }
            }

            // 2) Resources.Load 回退（location 不带 bundle 前缀 + 不带后缀）
            string resourcesPath = StripBundleName(location);
            resourcesPath = StripExtension(resourcesPath);
            var loaded = Resources.Load<T>(resourcesPath);
            if (loaded != null)
            {
                entry.RefCount++;
                return loaded;
            }

            // 3) 都没找到
            GameDebug.singleton.Yellow("[XResourceLoaderMgr] GetData not found: ", location, " ResourcesPath=", resourcesPath);
            entry.RefCount++; // 即使返回 null 也 ref++，调用方需要 Release
            return null;
        }

        public static T GetAnimation<T>(string location,
                                        bool isSharedResource = false,
                                        bool isNoReleaseAsset = false,
                                        bool isDontDestroyAsset = false) where T : UnityEngine.Object
            => GetData<T>(location, isSharedResource, isNoReleaseAsset, isDontDestroyAsset);

        public static void CreateInAdvance(string bundleName,
                                           bool isSharedResource = false,
                                           bool isNoReleaseAsset = false,
                                           bool isDontDestroyAsset = false)
        {
            if (string.IsNullOrEmpty(bundleName)) return;
            var info = AssetBundleManager.singleton.LoadImm(bundleName);
            if (info != null)
            {
                info.IsSharedResource   = info.IsSharedResource   || isSharedResource;
                info.IsNoReleaseAsset   = info.IsNoReleaseAsset   || isNoReleaseAsset;
                info.IsDontDestroyAsset = info.IsDontDestroyAsset || isDontDestroyAsset;
            }
        }

        public static void Release(string location)
        {
            if (string.IsNullOrEmpty(location)) return;
            if (!_entries.TryGetValue(location, out var entry)) return;

            entry.RefCount--;
            if (entry.RefCount > 0) return;

            if (!string.IsNullOrEmpty(entry.BundleName))
            {
                AssetBundleManager.singleton.Unload(entry.BundleName);
            }

            if (!entry.IsSharedResource && !entry.IsNoReleaseAsset && !entry.IsDontDestroyAsset)
            {
                _entries.Remove(location);
            }
        }

        // ============================================================
        //  P9-1.3：Prefab 创建 / 对象池 / Return / Retain-Release
        // ============================================================

        /// <summary>Prefab 实例管理条目——对应原版 UniteObjectInfo（对象池 + RefCount + bundle 关联）。</summary>
        private class PrefabEntry
        {
            public string Location;
            public uint Hash;
            public string BundleName;
            public UnityEngine.Object SourceAsset;      // 源 prefab（共享，不销毁）
            public AssetBundleInfo BundleInfo;          // 源 bundle（RefCount 由 LoadImm/Unload 管）
            public int RefCount;                        // 活跃实例计数
            public GameObjectPool Pool;                 // 惰性创建的实例池
            public bool IsDontDestroyAsset;             // 常驻实例：不进池不销毁
            public bool IsNoReleaseAsset;               // RefCount 归零不释放 bundle
        }

        /// <summary>Prefab 条目表（key = location）。</summary>
        private static readonly Dictionary<string, PrefabEntry> _prefabEntries = new Dictionary<string, PrefabEntry>();

        /// <summary>实例 instanceID → PrefabEntry 反查表——对应原版 m_instanceIDAssetMap，Return 用。</summary>
        private static readonly Dictionary<int, PrefabEntry> _instanceIDMap = new Dictionary<int, PrefabEntry>();

        /// <summary>真 Instantiate 计数（诊断用：池命中时该值不增）。</summary>
        public static int InstantiateCount;

        /// <summary>池命中计数（诊断用）。</summary>
        public static int PoolHitCount;

        /// <summary>
        /// 创建 Prefab 实例（对应原版 CreateFromPrefab）。同 location 的实例走 GameObjectPool：
        /// 创建→Return→再创建 命中池，Instantiate 次数不增。
        /// </summary>
        public static GameObject CreateFromPrefab(string location, bool usePool = true, bool dontDestroy = false)
        {
            if (string.IsNullOrEmpty(location)) return null;

            PrefabEntry pe = EnsurePrefabEntry(location);

            if (pe.SourceAsset == null)
            {
                GameDebug.singleton.Yellow("[XResourceLoaderMgr] CreateFromPrefab 源加载失败: ", location);
                return null;
            }

            if (dontDestroy) pe.IsDontDestroyAsset = true;

            GameObject obj;
            if (usePool && !dontDestroy)
            {
                if (pe.Pool == null)
                {
                    pe.Pool = new GameObjectPool((GameObject)pe.SourceAsset);
                }
                int totalBefore = pe.Pool.TotalCount;
                obj = pe.Pool.Get();
                if (obj == null) return null;

                // TotalCount 不变 → 从闲置队列取出（池命中）；扩容 → 内部发生了真 Instantiate
                if (pe.Pool.TotalCount == totalBefore) PoolHitCount++;
                else InstantiateCount++;
            }
            else
            {
                obj = UnityEngine.Object.Instantiate((GameObject)pe.SourceAsset);
                InstantiateCount++;
            }

            if (obj != null)
            {
                pe.RefCount++;
                _instanceIDMap[obj.GetInstanceID()] = pe;
            }
            return obj;
        }

        /// <summary>创建 Prefab 实例并摆位（对应原版 CreateFromPrefab(location, position, quaternion)）。</summary>
        public static GameObject CreateFromPrefab(string location, Vector3 position, Quaternion rotation)
        {
            GameObject go = CreateFromPrefab(location, true, false);
            if (go != null)
            {
                go.transform.position = position;
                go.transform.rotation = rotation;
            }
            return go;
        }

        /// <summary>
        /// 异步创建 Prefab 实例（对应原版 CreateFromPrefabAsync）。
        /// 源已就绪（含池中有闲）→ 同步回调；否则异步加载 bundle 后回调。
        /// </summary>
        public static void CreateFromPrefabAsync(string location, Action<GameObject> onDone, bool usePool = true)
        {
            if (string.IsNullOrEmpty(location))
            {
                onDone?.Invoke(null);
                return;
            }

            // 源已就绪 → 直接同步路径（含池命中）
            if (_prefabEntries.TryGetValue(location, out var pe) && pe.SourceAsset != null)
            {
                onDone?.Invoke(CreateFromPrefab(location, usePool, false));
                return;
            }

            // 无 bundle 前缀 → Resources 同步回退
            string bundleName = ExtractBundleName(location);
            if (string.IsNullOrEmpty(bundleName))
            {
                onDone?.Invoke(CreateFromPrefab(location, usePool, false));
                return;
            }

            // 异步加载 bundle → 取源 prefab → 创建实例
            AssetBundleManager.singleton.Load(bundleName, info =>
            {
                if (info == null || info.Handle == null || !info.Handle.IsLoaded)
                {
                    GameDebug.singleton.Yellow("[XResourceLoaderMgr] CreateFromPrefabAsync bundle 失败: ", bundleName);
                    onDone?.Invoke(null);
                    return;
                }

                EnsurePrefabEntry(location);
                pe = _prefabEntries[location];
                if (pe.SourceAsset == null)
                {
                    pe.SourceAsset = info.Handle.LoadAsset<GameObject>(location);
                    pe.BundleInfo = info;
                }
                onDone?.Invoke(CreateFromPrefab(location, usePool, false));
            });
        }

        /// <summary>
        /// 异步取资源对象（对应原版 GetObjectAsync）：源已就绪同步回调，
        /// 否则异步加载 bundle 后再走 <see cref="GetData{T}"/> 取对象（保留引用计数）。
        /// </summary>
        public static void GetObjectAsync<T>(string location, Action<T> onDone,
                                             bool isSharedResource = false,
                                             bool isNoReleaseAsset = false,
                                             bool isDontDestroyAsset = false) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(location))
            {
                onDone?.Invoke(null);
                return;
            }

            // 0) 热更 shipped 资源：GetData 内部直接命中
            if (XUpdater.singleton.ResourceLoad(HashUtil.Hash(location)) != null)
            {
                onDone?.Invoke(GetData<T>(location, isSharedResource, isNoReleaseAsset, isDontDestroyAsset));
                return;
            }

            // 1) 无 bundle 前缀：Resources / 磁盘同步回退
            string bundleName = ExtractBundleName(location);
            if (string.IsNullOrEmpty(bundleName))
            {
                onDone?.Invoke(GetData<T>(location, isSharedResource, isNoReleaseAsset, isDontDestroyAsset));
                return;
            }

            // 2) bundle 已加载：直接取
            var info = AssetBundleManager.singleton.GetInfo(bundleName);
            if (info != null && info.Handle != null && info.Handle.IsLoaded)
            {
                onDone?.Invoke(GetData<T>(location, isSharedResource, isNoReleaseAsset, isDontDestroyAsset));
                return;
            }

            // 3) 异步加载 bundle → 取对象
            AssetBundleManager.singleton.Load(bundleName, loaded =>
            {
                if (loaded == null || loaded.Handle == null || !loaded.Handle.IsLoaded)
                {
                    GameDebug.singleton.Yellow("[XResourceLoaderMgr] GetObjectAsync bundle 失败: ", bundleName);
                    onDone?.Invoke(null);
                    return;
                }
                onDone?.Invoke(GetData<T>(location, isSharedResource, isNoReleaseAsset, isDontDestroyAsset));
            });
        }

        /// <summary>
        /// 归还实例（对应原版 Destroy(o, returnPool)）。
        /// usePool=true：GameObject 归还对象池（摆到池根、失活）；RefCount 归零时释放 bundle。
        /// </summary>
        public static void Return(UnityEngine.Object obj, bool useObjPool = true)
        {
            if (obj == null) return;

            int instanceID = obj.GetInstanceID();
            if (!_instanceIDMap.TryGetValue(instanceID, out var pe))
            {
                // 非托管实例：按原版语义直接销毁
                if (obj is GameObject || obj is ScriptableObject || obj is Material)
                    UnityEngine.Object.Destroy(obj);
                else
                    Resources.UnloadAsset(obj);
                return;
            }
            _instanceIDMap.Remove(instanceID);

            pe.RefCount--;
            if (pe.RefCount < 0) pe.RefCount = 0;

            // 常驻实例：不进池不销毁
            if (pe.IsDontDestroyAsset) return;

            // 池化优先：RefCount 归零时实例也归还池（保留池与 bundle 引用），
            // 保证 创建→释放→再创建 命中池、Instantiate 次数不增。
            // bundle 回收由 ReleasePool / AssetsRefRelease → CheckUnusedBundle 闲置回收负责。
            if (useObjPool && obj is GameObject go && pe.Pool != null)
            {
                pe.Pool.Release(go);
            }
            else if (obj is GameObject || obj is ScriptableObject || obj is Material)
            {
                UnityEngine.Object.Destroy(obj);
            }
        }

        /// <summary>原版 ReleasePool → 清全部对象池、重置计数、回收 RefCount==0 的 bundle（切场景用）。</summary>
        public static void ReleasePool()
        {
            foreach (var kv in _prefabEntries)
            {
                var pe = kv.Value;
                pe.Pool?.Dispose();
                pe.Pool = null;
                pe.RefCount = 0;
                ReleaseBundle(pe);
            }
            _prefabEntries.Clear();
            _instanceIDMap.Clear();

            // GetData 侧的共享源资源条目池也一并清（原版 ClearPool 语义）
            foreach (var kv in _entries)
            {
                kv.Value.RefCount = 0;
            }
            _entries.Clear();

            AssetBundleManager.singleton.UnloadUnusedBundle(false);
            GameDebug.singleton.Log("[XResourceLoaderMgr] ReleasePool done. instantiate=", InstantiateCount.ToString(),
                                    " poolHit=", PoolHitCount.ToString());
        }

        /// <summary>原版 SetUnloadCallback(BeforeUnityUnLoadResource) → bundle 销毁前回调。</summary>
        public static void SetUnloadCallback(Action cb)
        {
            AssetBundleManager.BeforeUnloadCallback = cb;
        }

        /// <summary>原版 LoadABScene → 加载场景 bundle（Assets/XScene/Scenelib/{path}.unity）。</summary>
        public static void LoadABScene(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            string bundleName = string.Format("Assets/XScene/Scenelib/{0}.unity", path).Replace('/', '.');
            var info = AssetBundleManager.singleton.LoadImm(bundleName);
            GameDebug.singleton.Log(info != null
                ? "[XResourceLoaderMgr] Load AB Scene Finish! " + bundleName
                : "[XResourceLoaderMgr] Load AB Scene failed: " + bundleName);
        }

        /// <summary>
        /// P9-5.5：异步加载 bundle 内场景。
        /// sceneName 优先按构建时的资源路径（如 Assets/Scenes/X.unity）加载，失败再尝试短名。
        /// </summary>
        public static bool LoadABSceneAsync(string bundleName, string sceneName,
                                            LoadSceneMode mode,
                                            Action<bool, string> onComplete)
        {
            if (string.IsNullOrEmpty(bundleName) || string.IsNullOrEmpty(sceneName))
            {
                onComplete?.Invoke(false, "bundleName/sceneName 为空");
                return false;
            }

            AssetBundleManager.singleton.Load(bundleName, info =>
            {
                if (info == null || info.Handle == null || info.Handle.RawBundle == null)
                {
                    onComplete?.Invoke(false, "场景 bundle 加载失败: " + bundleName);
                    return;
                }
                FrameworkDispatcher.StartCoroutine(LoadSceneRoutine(bundleName, sceneName, mode, onComplete));
            });
            return true;
        }

        private static IEnumerator LoadSceneRoutine(string bundleName, string sceneName,
                                                    LoadSceneMode mode,
                                                    Action<bool, string> onComplete)
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, mode);
            if (op == null)
            {
                string shortName = Path.GetFileNameWithoutExtension(sceneName);
                if (!string.Equals(shortName, sceneName, StringComparison.Ordinal))
                    op = SceneManager.LoadSceneAsync(shortName, mode);
            }

            if (op == null)
            {
                GameDebug.singleton.Error("[XResourceLoaderMgr] LoadSceneAsync 失败: ", sceneName, " bundle=", bundleName);
                onComplete?.Invoke(false, "LoadSceneAsync 返回 null: " + sceneName);
                yield break;
            }

            while (!op.isDone) yield return null;

            GameDebug.singleton.Log("[XResourceLoaderMgr] Load AB Scene Finish! ", sceneName, " bundle=", bundleName);
            onComplete?.Invoke(true, null);
        }

        /// <summary>P9-5.5：卸载 bundle 内场景（Additive 加载的副本）。</summary>
        public static bool UnloadABScene(string sceneName, Action<bool, string> onComplete)
        {
            UnityEngine.SceneManagement.Scene scene = SceneManager.GetSceneByName(sceneName);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                onComplete?.Invoke(false, "场景未加载: " + sceneName);
                return false;
            }

            FrameworkDispatcher.StartCoroutine(UnloadSceneRoutine(scene, onComplete));
            return true;
        }

        private static IEnumerator UnloadSceneRoutine(UnityEngine.SceneManagement.Scene scene, Action<bool, string> onComplete)
        {
            AsyncOperation op = SceneManager.UnloadSceneAsync(scene);
            if (op == null)
            {
                onComplete?.Invoke(false, "UnloadSceneAsync 返回 null: " + scene.name);
                yield break;
            }

            while (!op.isDone) yield return null;

            GameDebug.singleton.Log("[XResourceLoaderMgr] Unload AB Scene Finish! ", scene.name);
            onComplete?.Invoke(true, null);
        }

        /// <summary>原版 AssetsRefRetain(hash) → 资源级引用 +1；首次引用（0→1）时 bundle 引用同步 +1，Retain 期间 bundle 不被回收。</summary>
        public static void AssetsRefRetain(string location)
        {
            if (string.IsNullOrEmpty(location)) return;
            _assetRefCount.TryGetValue(location, out int n);
            if (n == 0)
            {
                string bundleName = ExtractBundleName(location);
                if (!string.IsNullOrEmpty(bundleName) && AssetBundleManager.singleton.IsLoaded(bundleName))
                {
                    AssetBundleManager.singleton.GetInfo(bundleName)?.AddRef();
                }
            }
            _assetRefCount[location] = n + 1;
        }

        /// <summary>
        /// 原版 AssetsRefRelease(hash) → 资源级引用 -1；归零时移出缓存并 Unload bundle（RefCount 减到 0），
        /// bundle 随后进入闲置回收：CheckUnusedBundle 扫到 RefCount==0 且闲置超阈值即卸载（Disk 级不常驻内存）。
        /// </summary>
        public static void AssetsRefRelease(string location)
        {
            if (string.IsNullOrEmpty(location)) return;
            if (!_assetRefCount.TryGetValue(location, out int n)) return;

            n--;
            if (n > 0)
            {
                _assetRefCount[location] = n;
                return;
            }

            _assetRefCount.Remove(location);

            string bundleName = ExtractBundleName(location);
            if (!string.IsNullOrEmpty(bundleName) && AssetBundleManager.singleton.IsLoaded(bundleName))
            {
                AssetBundleManager.singleton.Unload(bundleName);
            }
        }

        private static readonly Dictionary<string, int> _assetRefCount = new Dictionary<string, int>();

        /// <summary>确保 Prefab 条目存在并加载源 prefab：热更 bundle → AssetBundle → Resources。</summary>
        private static PrefabEntry EnsurePrefabEntry(string location)
        {
            if (_prefabEntries.TryGetValue(location, out var pe)) return pe;

            pe = new PrefabEntry
            {
                Location = location,
                Hash = HashUtil.Hash(location),
                BundleName = ExtractBundleName(location),
            };
            _prefabEntries[location] = pe;

            // 0) 热更 bundle 出口
            pe.SourceAsset = XUpdater.singleton.ResourceLoad(HashUtil.Hash(location)) as GameObject;

            // 1) AssetBundle
            if (pe.SourceAsset == null && !string.IsNullOrEmpty(pe.BundleName))
            {
                var info = AssetBundleManager.singleton.LoadImm(pe.BundleName);
                if (info?.Handle != null && info.Handle.IsLoaded)
                {
                    pe.SourceAsset = info.Handle.LoadAsset<GameObject>(location);
                    pe.BundleInfo = info;
                }
            }

            // 2) Resources 回退
            if (pe.SourceAsset == null)
            {
                pe.SourceAsset = Resources.Load<GameObject>(location);
            }

            return pe;
        }

        /// <summary>释放 Prefab 条目持有的 bundle 引用（对应原版 assetBundleInfo.Release）。</summary>
        private static void ReleaseBundle(PrefabEntry pe)
        {
            if (pe.BundleInfo != null)
            {
                pe.BundleInfo = null;
            }
            if (!string.IsNullOrEmpty(pe.BundleName) && AssetBundleManager.singleton.IsLoaded(pe.BundleName))
            {
                AssetBundleManager.singleton.Unload(pe.BundleName);
            }
        }

        // ============================================================
        //  P9-1.3：延迟加载队列（原版 IDelayLoad / AddDelayProcess / PostUpdate）
        // ============================================================

        /// <summary>同一延迟项两次 DelayUpdate 之间的间隔（秒）——对齐原版 delayTime=0.5。</summary>
        public static double DelayTime = 0.5;

        /// <summary>每帧最多处理的延迟项数（帧耗峰值可控）。</summary>
        public static int MaxDelayPerFrame = 1;

        private static readonly List<IDelayLoad> _delayUpdateList = new List<IDelayLoad>();
        private static double _currentDelayTime = -1.0;

        /// <summary>原版 AddDelayProcess → 注册延迟加载项（同一项只注册一次）。</summary>
        public static void AddDelayProcess(IDelayLoad loader)
        {
            if (loader == null) return;
            if (_delayUpdateList.Contains(loader)) return;
            if (_currentDelayTime < 0) _currentDelayTime = DelayTime;
            _delayUpdateList.Add(loader);
        }

        /// <summary>原版 RemoveDelayProcess → 注销延迟加载项。</summary>
        public static void RemoveDelayProcess(IDelayLoad loader)
        {
            if (loader != null) _delayUpdateList.Remove(loader);
        }

        /// <summary>
        /// 原版 PostUpdate(deltaTime)：每帧推进延迟加载队列。
        /// 同一项每 DelayTime 秒 tick 一次直至 EFinish，再推进下一项；每帧最多 MaxDelayPerFrame 个启动。
        /// 每帧输出启动数 / 待处理数日志（帧耗峰值观测）。
        /// </summary>
        public static void PostUpdate(float deltaTime)
        {
            if (_delayUpdateList.Count == 0)
            {
                _currentDelayTime = -1.0;
                return;
            }

            int started = 0;
            int budget = MaxDelayPerFrame > 0 ? MaxDelayPerFrame : int.MaxValue;

            while (budget-- > 0 && _delayUpdateList.Count > 0)
            {
                if (_currentDelayTime < 0) _currentDelayTime = DelayTime;
                _currentDelayTime -= DelayTime;
                if (_currentDelayTime > 0) break;   // 还没到下一个 tick 时间

                IDelayLoad loader = _delayUpdateList[0];
                var result = loader.DelayUpdate();
                started++;

                if (result == EDelayProcessType.EFinish)
                {
                    _delayUpdateList.RemoveAt(0);
                    _currentDelayTime = _delayUpdateList.Count > 0 ? DelayTime : -1.0;
                }
            }

            if (started > 0)
            {
                GameDebug.singleton.Log("[XResourceLoaderMgr] DelayProcess: started=", started.ToString(),
                                        " pending=", _delayUpdateList.Count.ToString(),
                                        " instantiate=", InstantiateCount.ToString(),
                                        " poolHit=", PoolHitCount.ToString());
            }
        }

        public static void Dump()
        {
            foreach (var kv in _entries)
            {
                GameDebug.singleton.Log(
                    "[XResourceLoaderMgr] ", kv.Key,
                    " bundle=", kv.Value.BundleName,
                    " ref=", kv.Value.RefCount.ToString());
            }
        }

        // ============================================================
        //  异步加载（C5）
        // ============================================================

        /// <summary>
        /// 异步取资源：热更出口命中则同步回调；否则走 AssetBundleManager 的异步 bundle 加载。
        /// 回调在主线程触发（AssetBundleManager 的完成回调本身就在主线程）。
        /// </summary>
        public static void LoadAsync<T>(string location, Action<T> onDone, bool isSharedResource = false)
            where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(location))
            {
                onDone?.Invoke(null);
                return;
            }

            // 0) 热更下载的 bundle（与 GetData 同一优先级）
            var shipped = XUpdater.singleton.ResourceLoad(HashUtil.Hash(location));
            if (shipped is T syncAsset)
            {
                TouchEntry(location, isSharedResource);
                onDone?.Invoke(syncAsset);
                return;
            }

            // 1) 无 bundle 前缀 → 走同步 Resources 回退
            string bundleName = ExtractBundleName(location);
            if (string.IsNullOrEmpty(bundleName))
            {
                onDone?.Invoke(GetData<T>(location, isSharedResource));
                return;
            }

            // 2) 异步加载 bundle（含依赖）后再取 asset
            AssetBundleManager.singleton.Load(bundleName, info =>
            {
                if (info == null || info.Handle == null || !info.Handle.IsLoaded)
                {
                    GameDebug.singleton.Yellow("[XResourceLoaderMgr] LoadAsync bundle 失败: ", bundleName);
                    onDone?.Invoke(null);
                    return;
                }

                T asset = info.Handle.LoadAsset<T>(location);
                if (asset != null) TouchEntry(location, isSharedResource);
                onDone?.Invoke(asset);
            });
        }

        private static void TouchEntry(string location, bool isSharedResource)
        {
            if (!_entries.TryGetValue(location, out var entry))
            {
                entry = new ResourceEntry
                {
                    ResourcePath = location,
                    BundleName = ExtractBundleName(location),
                };
                _entries[location] = entry;
            }
            entry.IsSharedResource = entry.IsSharedResource || isSharedResource;
            entry.RefCount++;
        }

        // ============================================================
        //  预加载队列（C5）：先加载 bundle，不解析具体 asset
        // ============================================================

        /// <summary>加入预加载队列（同一 location 只入队一次）。</summary>
        public static void Preload(string location, Action<float> onProgress = null, Action onComplete = null)
        {
            if (string.IsNullOrEmpty(location)) return;
            if (!_preloadPending.Add(location)) return;

            _preloadQueue.Add(location);
            _preloadTotal++;

            if (onProgress != null) _onPreloadProgress = onProgress;
            if (onComplete != null) _onPreloadComplete = onComplete;
        }

        /// <summary>批量预加载。</summary>
        public static void Preload(IEnumerable<string> locations, Action<float> onProgress = null, Action onComplete = null)
        {
            if (locations == null) return;
            foreach (string location in locations) Preload(location);
            if (onProgress != null) _onPreloadProgress = onProgress;
            if (onComplete != null) _onPreloadComplete = onComplete;
        }

        /// <summary>
        /// 每帧推进预加载队列（GameShell 调用）。每帧最多启动 MaxPreloadPerFrame 个。
        /// </summary>
        public static void PreloadUpdate()
        {
            int budget = MaxPreloadPerFrame > 0 ? MaxPreloadPerFrame : int.MaxValue;
            while (budget-- > 0 && _preloadQueue.Count > 0)
            {
                string location = _preloadQueue[0];
                _preloadQueue.RemoveAt(0);
                StartPreloadOne(location);
            }

            if (_preloadQueue.Count == 0 && _preloadTotal > 0 && _preloadDone >= _preloadTotal)
                FinishPreload();
        }

        private static void StartPreloadOne(string location)
        {
            // 已在热更 bundle 里 → 视为预加载完成
            if (XUpdater.singleton.ResourceLoad(HashUtil.Hash(location)) != null)
            {
                CompletePreloadOne(true);
                return;
            }

            string bundleName = ExtractBundleName(location);
            if (string.IsNullOrEmpty(bundleName))
            {
                // 纯 Resources 资源没有 bundle 可预载，直接跳过
                CompletePreloadOne(true);
                return;
            }

            AssetBundleManager.singleton.Load(bundleName,
                info => CompletePreloadOne(info != null && info.Handle != null && info.Handle.IsLoaded));
        }

        private static void CompletePreloadOne(bool ok)
        {
            _preloadDone++;
            if (!ok) _preloadFailed++;

            _onPreloadProgress?.Invoke(PreloadProgress);
            if (_preloadDone >= _preloadTotal) FinishPreload();
        }

        private static void FinishPreload()
        {
            Action cb = _onPreloadComplete;
            _onPreloadComplete = null;
            _onPreloadProgress = null;
            _preloadPending.Clear();
            _preloadTotal = 0;
            _preloadDone = 0;

            cb?.Invoke();
        }

        // ============================================================
        //  辅助
        // ============================================================

        private static string ExtractBundleName(string location)
        {
            if (string.IsNullOrEmpty(location)) return null;
            int idx = location.IndexOf('/');
            return idx < 0 ? null : location.Substring(0, idx);
        }

        private static string StripBundleName(string location)
        {
            if (string.IsNullOrEmpty(location)) return location;
            int idx = location.IndexOf('/');
            return idx < 0 ? location : location.Substring(idx + 1);
        }

        private static string StripExtension(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            int ext = path.LastIndexOf('.');
            int sep = path.LastIndexOf('/');
            if (ext > sep) return path.Substring(0, ext);
            return path;
        }
    }

    /// <summary>延迟处理结果——对齐原版 EDelayProcessType。</summary>
    public enum EDelayProcessType
    {
        /// <summary>本 tick 未完成，下个 DelayTime 周期继续。</summary>
        EProcess,
        /// <summary>已完成，出队并推进下一项。</summary>
        EFinish,
    }

    /// <summary>延迟加载项——对应原版 IDelayLoad，由 XResourceLoaderMgr.AddDelayProcess 注册、PostUpdate 驱动。</summary>
    public interface IDelayLoad
    {
        /// <summary>单次 tick：返回 EFinish 表示处理完成出队。</summary>
        EDelayProcessType DelayUpdate();
    }
}
