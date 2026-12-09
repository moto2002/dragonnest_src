using System.Collections;
using UnityEngine;
using NewFramework.Core;
using NewFramework.UnityBridge;
using Bundle = UnityEngine.AssetBundle;

namespace NewFramework.Version
{
    /// <summary>
    /// Bundle / Asset 加载器（B2 Handle 链的加载端）。
    /// 对应原版 XUpdater.XBundle（MonoBehaviour + AssetBundle.LoadAsync），
    /// 这里改成普通类 + 协程，通过 FrameworkDispatcher 启动。
    ///   GetBundle(website bytes) → HandleLoadBundle(bundle)
    ///   GetAsset(bundle, package) → HandleLoadAsset(package, asset)
    /// </summary>
    public sealed class XBundle
    {
        /// <summary>
        /// 把下载/解压得到的字节加载成 AssetBundle。
        /// load=false 时只回调 null（对应原版 Disk 级 bundle：只落盘，不常驻内存）。
        /// </summary>
        public void GetBundle(byte[] data, bool load, Handles.HandleLoadBundle callback)
        {
            FrameworkDispatcher.StartCoroutine(LoadBundleRoutine(data, load, callback));
        }

        private IEnumerator LoadBundleRoutine(byte[] data, bool load, Handles.HandleLoadBundle callback)
        {
            Bundle bundle = null;

            if (load)
            {
                if (data != null && data.Length > 0)
                {
                    bundle = Bundle.LoadFromMemory(data);
                }
                // 让 AssetBundle 内部异步加载有机会跑完一帧
                yield return null;
            }

            callback?.Invoke(bundle);
        }

        /// <summary>从已加载的 AssetBundle 里异步取一个 asset。</summary>
        public void GetAsset(Bundle bundle, XResPackage package, Handles.HandleLoadAsset callback)
        {
            FrameworkDispatcher.StartCoroutine(LoadAssetRoutine(bundle, package, callback));
        }

        private IEnumerator LoadAssetRoutine(Bundle bundle, XResPackage package, Handles.HandleLoadAsset callback)
        {
            if (bundle == null || package == null)
            {
                callback?.Invoke(package, null);
                yield break;
            }

            // location 形如 "Assets/Res/UI/xxx.prefab"，bundle 内名字取最后一段
            string location = package.location ?? string.Empty;
            int slash = location.LastIndexOf('/');
            string assetName = slash >= 0 ? location.Substring(slash + 1) : location;

            var loader = bundle.LoadAssetAsync(assetName, package.ResolveUnityType());
            yield return loader;

            callback?.Invoke(package, loader != null ? loader.asset : null);
        }
    }
}
