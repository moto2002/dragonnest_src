using System;
using System.Collections.Generic;
using NewFramework.AssetBundle;
using NewFramework.OriginalRes;
using UnityEngine;

namespace NewFramework.Resource
{
    /// <summary>
    /// 资源模块实例实现（P5-1）：Adapter 链路由 + 模块层引用计数合并。
    /// 无 static 全局、无 Unity 生命周期依赖，组合根（P6）负责创建与注入；
    /// 生产装配 <see cref="CreateProduction"/> 桥接既有 static 门面（XResourceLoaderMgr /
    /// OriginalResLoader），调用方迁移（P5-2）完成前两套并存。
    /// </summary>
    public sealed class XResourceModule : IResourceModule
    {
        private sealed class Entry
        {
            public int RefCount;
            public IResourceAdapter Adapter;
            public object Asset;
        }

        private readonly List<IResourceAdapter> _adapters;
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();

        /// <summary>
        /// 进程级默认实例（P5-2 过渡）：调用方逐步改注入期间，未接组合根的消费方
        /// 经此取模块（懒创建，装配 = bundle 门面 Adapter + OriginalRes Adapter）。
        /// P6 组合根接管后退役。
        /// </summary>
        private static XResourceModule _default;

        public static XResourceModule Default
        {
            get { return _default ?? (_default = CreateProduction()); }
        }

        public XResourceModule(params IResourceAdapter[] adapters)
        {
            _adapters = new List<IResourceAdapter>();
            if (adapters != null)
            {
                for (int i = 0; i < adapters.Length; i++)
                {
                    if (adapters[i] != null) _adapters.Add(adapters[i]);
                }
            }
        }

        /// <summary>已缓存 key 列表（调试/测试用）。</summary>
        public IReadOnlyCollection<string> CachedKeys
        {
            get { return _entries.Keys; }
        }

        /// <summary>
        /// 生产装配（P5-1/5-2）：bundle 链 Adapter（桥 XResourceLoaderMgr：热更出口 → AssetBundle
        /// → Resources 回退，1:1 引用映射）+ OriginalRes 链 Adapter（原版资源专用加载器）。
        /// native 后端待组合根注入后追加。
        /// </summary>
        public static XResourceModule CreateProduction()
        {
            return new XResourceModule(new XResourceLoaderMgrAdapter(), new OriginalResAdapter());
        }

        /// <summary>获取资源（计数 +1）；未命中返回 null。</summary>
        public object Acquire(string key, Type type)
        {
            if (string.IsNullOrEmpty(key) || type == null) return null;

            Entry entry;
            if (_entries.TryGetValue(key, out entry))
            {
                // 模块层命中：不再向底层加载（引用计数合并语义）
                entry.RefCount++;
                return entry.Asset;
            }

            for (int i = 0; i < _adapters.Count; i++)
            {
                IResourceAdapter adapter = _adapters[i];
                if (!adapter.Handles(key, type)) continue;
                object asset = adapter.Load(key, type);
                if (asset == null) continue; // Adapter 未命中 → 交给下一个
                _entries[key] = new Entry { RefCount = 1, Adapter = adapter, Asset = asset };
                return asset;
            }
            return null;
        }

        /// <summary>释放一次持有（归零才真正卸载；未持有/超额安全 no-op）。</summary>
        public void Release(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            Entry entry;
            if (!_entries.TryGetValue(key, out entry)) return;

            entry.RefCount--;
            if (entry.RefCount > 0) return;

            // 归零：向 Adapter 卸载并移除缓存（底层一次 Load 对应一次 Unload）
            _entries.Remove(key);
            try
            {
                entry.Adapter.Unload(key, entry.Asset);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[XResourceModule] Adapter unload error: " + key + " -> " + e.Message);
            }
        }

        /// <summary>当前持有计数（未持有 = 0）。</summary>
        public int RefCountOf(string key)
        {
            Entry entry;
            return key != null && _entries.TryGetValue(key, out entry) ? entry.RefCount : 0;
        }

        /// <summary>是否已有缓存。</summary>
        public bool IsCached(string key)
        {
            return key != null && _entries.ContainsKey(key);
        }

        /// <summary>释放全部缓存（逆序卸载；测试/场景清理用）。</summary>
        public void Clear()
        {
            foreach (var kv in _entries)
            {
                try
                {
                    kv.Value.Adapter.Unload(kv.Key, kv.Value.Asset);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[XResourceModule] Adapter unload error: " + kv.Key + " -> " + e.Message);
                }
            }
            _entries.Clear();
        }

        // ============================================================
        //  生产 Adapter：桥既有 static 门面（P5-2 过渡；调用方迁移完成后退役）
        // ============================================================
    }

    /// <summary>
    /// XResourceLoaderMgr 门面 Adapter（P5-2 过渡）：把 static 门面的 GetData/Release 包成
    /// 模块 Adapter（热更出口 → AssetBundle → Resources 回退链）。
    /// 引用映射 1:1：模块首次 Acquire → GetData（底层 ref=1），模块归零 → Release（底层 ref=0）；
    /// 未迁移调用方的底层计数独立叠加，互不破坏。
    /// </summary>
    public sealed class XResourceLoaderMgrAdapter : IResourceAdapter
    {
        /// <summary>测试/假后端注入点（null = 真门面）。</summary>
        internal Func<string, Type, object> LoadOverride;
        internal Action<string, object> UnloadOverride;

        public string Name { get { return "LoaderMgr"; } }

        public bool Handles(string key, Type type)
        {
            return !string.IsNullOrEmpty(key) && !key.StartsWith("Original/")
                   && type != null && typeof(UnityEngine.Object).IsAssignableFrom(type);
        }

        public object Load(string key, Type type)
        {
            if (LoadOverride != null) return LoadOverride(key, type);
            if (type == typeof(Texture2D)) return XResourceLoaderMgr.GetData<Texture2D>(key);
            if (type == typeof(AudioClip)) return XResourceLoaderMgr.GetData<AudioClip>(key);
            if (type == typeof(TextAsset)) return XResourceLoaderMgr.GetData<TextAsset>(key);
            if (type == typeof(AnimationClip)) return XResourceLoaderMgr.GetData<AnimationClip>(key);
            if (type == typeof(Material)) return XResourceLoaderMgr.GetData<Material>(key);
            if (type == typeof(Sprite)) return XResourceLoaderMgr.GetData<Sprite>(key);
            if (type == typeof(GameObject)) return XResourceLoaderMgr.GetData<GameObject>(key);
            return XResourceLoaderMgr.GetData<UnityEngine.Object>(key);
        }

        public void Unload(string key, object asset)
        {
            if (UnloadOverride != null)
            {
                UnloadOverride(key, asset);
                return;
            }
            XResourceLoaderMgr.Release(key);
        }
    }

    /// <summary>
    /// OriginalRes 链 Adapter（原版资源：FX/动画/模型/曲线，key 以 "Original/" 前缀或
    /// O* 类型路由）。O* 资源生命周期由 OriginalResLoader 自管（内部缓存），Unload 为 no-op。
    /// </summary>
    public sealed class OriginalResAdapter : IResourceAdapter
    {
        public string Name { get { return "OriginalRes"; } }

        public bool Handles(string key, Type type)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (key.StartsWith("Original/")) return true;
            return type == typeof(OriginalResLoader.OFx) || type == typeof(OriginalResLoader.OAnim)
                   || type == typeof(OriginalResLoader.OModel) || type == typeof(OCurve)
                   || type == typeof(OriginalResLoader.OModelIndex);
        }

        public object Load(string key, Type type)
        {
            string name = key.StartsWith("Original/") ? key.Substring("Original/".Length) : key;
            if (type == typeof(OriginalResLoader.OFx)) return OriginalResLoader.LoadFx(name);
            if (type == typeof(OriginalResLoader.OAnim)) return OriginalResLoader.LoadAnim(name);
            if (type == typeof(OriginalResLoader.OModel)) return OriginalResLoader.LoadModel(name);
            if (type == typeof(OCurve)) return OriginalResLoader.LoadCurve(name);
            if (type == typeof(OriginalResLoader.OModelIndex)) return OriginalResLoader.LoadModelIndex();
            return null;
        }

        public void Unload(string key, object asset)
        {
            // O* 资源生命周期由 OriginalResLoader 内部缓存自管
        }
    }
}
