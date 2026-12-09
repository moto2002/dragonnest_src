using System;
using System.Collections.Generic;
using NewFramework.Version;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// 描述一个已加载 bundle 的运行时元数据。
    /// 与 AssetBundleHandle（实际 Unity AssetBundle 的抽象）配合使用：
    /// AssetBundleManager 里以 AssetBundleInfo 为管理单元，info.Handle 指向实际 bundle。
    /// </summary>
    public class AssetBundleInfo
    {
        /// <summary>Bundle 名称。</summary>
        public string Name;

        /// <summary>Bundle 哈希（由 HashUtil.Hash 计算），作为 _loadedBundles 的 key。</summary>
        public uint Hash;

        /// <summary>实际的 AssetBundle 句柄。Unity 侧会注入 UnityAssetBundle 子类实例。</summary>
        public AssetBundleHandle Handle;

        /// <summary>引用计数：每个 LoadImm/Load 调用 +1，Unload 调用 -1。</summary>
        public int RefCount;

        /// <summary>依赖此 bundle 的上层 bundle 的 hash 列表。A 依赖 B 时，B 的 DependentList 里有 A。</summary>
        public List<uint> DependentList = new List<uint>();

        /// <summary>加载完成时间（TimerMgr.Elapsed 时间轴秒数），供 CheckUnusedBundle 判断闲置时长。</summary>
        public double LoadedAt;

        /// <summary>Destroy 时需要执行的回调列表（由上层资源注册，通常用来做内存清理）。</summary>
        public List<Action> OnDestroy = new List<Action>();

        /// <summary>是否标记为"共享资源"——即使 RefCount 降到 0 也不会被 CheckUnusedBundle 回收。</summary>
        public bool IsSharedResource;

        /// <summary>是否标记为"立即销毁"——Unload 时不等依赖链清理立刻销毁。</summary>
        public bool IsNoReleaseAsset;

        /// <summary>是否标记为"常驻内存"——永不自动卸载。</summary>
        public bool IsDontDestroyAsset;

        /// <summary>
        /// 资源等级（对应原版 XBundleData.Level / AssetLevel）。
        /// Memory：下载后立即加载进内存常驻；Image：字节常驻内存（bundle 按需加载）；Disk：留盘按需加载、RefCount 归零后回收。
        /// </summary>
        public AssetLevel Level = AssetLevel.Disk;

        /// <summary>构造一个空元数据实例。Handle 由 AssetBundleManager 在加载完成后注入。</summary>
        public AssetBundleInfo(string name, uint hash)
        {
            Name = name;
            Hash = hash;
            RefCount = 0;
            LoadedAt = NewFramework.Pool.TimerMgr.singleton.Elapsed;
        }

        /// <summary>增加引用计数，刷新 LoadedAt。</summary>
        public void AddRef()
        {
            RefCount++;
            LoadedAt = NewFramework.Pool.TimerMgr.singleton.Elapsed;
        }

        /// <summary>减少引用计数。返回 true 表示减到了 0。</summary>
        public bool DecRef()
        {
            RefCount--;
            if (RefCount < 0) RefCount = 0;
            return RefCount == 0;
        }
    }
}
