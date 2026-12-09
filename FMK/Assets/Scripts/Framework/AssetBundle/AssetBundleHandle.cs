using System;
using UnityEngine;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// AssetBundle 的抽象句柄。Unity 侧由 UnityAssetBundleHandle 持有真实 UnityEngine.AssetBundle。
    /// 泛型约束 T : UnityEngine.Object 保证只有 Unity 资源类型能通过（GameObject / Sprite / AudioClip / TextAsset 等）。
    /// </summary>
    public abstract class AssetBundleHandle : IDisposable
    {
        /// <summary>Bundle 名称（对应目录/文件名，不带后缀）。</summary>
        public string Name { get; protected set; }

        /// <summary>Bundle 版本号。</summary>
        public int Version { get; protected set; }

        /// <summary>Bundle 哈希，用于快速判重。</summary>
        public uint Hash { get; protected set; }

        /// <summary>是否已完成加载并可用。</summary>
        public bool IsLoaded { get; internal set; }

        /// <summary>是否已卸载。</summary>
        public bool IsUnloaded { get; protected set; }

        /// <summary>
        /// 原生 UnityEngine.AssetBundle（场景加载等需要直接操作 bundle 的场景使用）。
        /// 非 Unity 实现返回 null。
        /// </summary>
        public virtual UnityEngine.AssetBundle RawBundle => null;

        protected AssetBundleHandle(string name, int version, uint hash)
        {
            Name = name;
            Version = version;
            Hash = hash;
            IsLoaded = false;
            IsUnloaded = false;
        }

        /// <summary>
        /// 从 bundle 中加载指定资源。
        /// </summary>
        public abstract T LoadAsset<T>(string assetName) where T : UnityEngine.Object;

        /// <summary>
        /// 从 bundle 中加载指定资源（非泛型版本）。
        /// </summary>
        public abstract UnityEngine.Object LoadAsset(string assetName, Type type);

        /// <summary>
        /// 卸载 bundle。unloadAll=true 时连从 bundle 加载出来的资源实例也一起销毁。
        /// </summary>
        public abstract void Unload(bool unloadAll);

        public void Dispose()
        {
            if (!IsUnloaded)
            {
                Unload(false);
                IsUnloaded = true;
            }
        }
    }
}
