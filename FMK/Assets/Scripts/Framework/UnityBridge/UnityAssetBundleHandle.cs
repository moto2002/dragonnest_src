using System;
using UnityEngine;
using NewFramework.AssetBundle;

namespace NewFramework.UnityBridge
{
    /// <summary>
    /// AssetBundleHandle 的真实 Unity 实现——持有一个 UnityEngine.AssetBundle。
    /// 由 UnityAssetBundleLoader 在加载成功时创建。
    /// </summary>
    public sealed class UnityAssetBundleHandle : AssetBundleHandle
    {
        private UnityEngine.AssetBundle _bundle;

        public UnityAssetBundleHandle(string name, int version, uint hash, UnityEngine.AssetBundle bundle)
            : base(name, version, hash)
        {
            _bundle = bundle;
            IsLoaded = bundle != null;
        }

        public override T LoadAsset<T>(string assetName)
        {
            if (_bundle == null || IsUnloaded) return null;
            return _bundle.LoadAsset<T>(assetName);
        }

        public override UnityEngine.AssetBundle RawBundle => IsUnloaded ? null : _bundle;

        public override UnityEngine.Object LoadAsset(string assetName, Type type)
        {
            if (_bundle == null || IsUnloaded) return null;
            return _bundle.LoadAsset(assetName, type);
        }

        public override void Unload(bool unloadAll)
        {
            if (_bundle == null || IsUnloaded) return;
            try
            {
                _bundle.Unload(unloadAll);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[UnityAssetBundleHandle] Unload exception: {ex.Message}");
            }
            _bundle = null;
            IsUnloaded = true;
            IsLoaded = false;
        }
    }
}
