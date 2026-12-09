using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using NewFramework.Core;
using NewFramework.AssetBundle;

namespace NewFramework.UnityBridge
{
    /// <summary>
    /// 真正可用的 AssetBundle 加载器——通过 UnityWebRequestAssetBundle + 协程异步加载。
    /// 所有平台（Editor/Android/iOS/Standalone）通用，AssetBundleManager.CreateLoader 默认用这个。
    ///
    /// 路径策略：
    ///   - BundlePath 以 http:// 或 https:// 开头 → 直接用 UnityWebRequestAssetBundle.GetAssetBundle(url)
    ///   - BundlePath 以 jar: 开头（Android StreamingAssets）→ 直接传给 UnityWebRequestAssetBundle
    ///   - 其他本地路径 → 先尝试 AssetBundle.LoadFromFileAsync（最快），失败再用 UnityWebRequestAssetBundle("file://" + path)
    /// </summary>
    public class UnityAssetBundleLoader : AssetBundleLoader
    {
        /// <summary>单次加载超时秒数（默认 15s，足够大文件）。</summary>
        public float TimeoutSeconds { get; set; } = 15f;

        protected override void LoadBundle()
        {
            FrameworkDispatcher.StartCoroutine(LoadRoutine());
        }

        private IEnumerator LoadRoutine()
        {
            GameDebug.singleton.Log("[UnityAssetBundleLoader] Loading: ", BundleName, " from ", BundlePath,
                                    Encrypted ? " (encrypted)" : "");

            if (Encrypted)
            {
                yield return LoadEncryptedRoutine();
                yield break;
            }

            UnityEngine.AssetBundle bundle = null;
            string error = null;

            // 策略 1：远程 URL → UnityWebRequestAssetBundle
            bool isRemote = BundlePath.StartsWith("http://") || BundlePath.StartsWith("https://");
            bool isJar    = BundlePath.StartsWith("jar:");

            if (isRemote || isJar)
            {
                yield return LoadViaUnityWebRequest(BundlePath, b => bundle = b, err => error = err);
            }
            else
            {
                // 策略 2：本地路径 → 先 AssetBundle.LoadFromFileAsync
                string localPath = ResolveLocalPath(BundlePath);

                var asyncOp = UnityEngine.AssetBundle.LoadFromFileAsync(localPath);
                float start = Time.time;
                while (!asyncOp.isDone)
                {
                    if (Time.time - start > TimeoutSeconds)
                    {
                        error = $"LoadFromFileAsync timeout after {TimeoutSeconds}s";
                        break;
                    }
                    yield return null;
                }

                if (error == null && asyncOp.assetBundle != null)
                {
                    bundle = asyncOp.assetBundle;
                }
                else if (error == null)
                {
                    // LoadFromFileAsync 失败 → 回退 UnityWebRequestAssetBundle
                    string fileUrl = localPath.Replace("\\", "/");
                    if (!fileUrl.StartsWith("file://")) fileUrl = "file://" + fileUrl;
                    GameDebug.singleton.Yellow("[UnityAssetBundleLoader] LoadFromFileAsync failed, fallback to UWR: ", fileUrl);
                    yield return LoadViaUnityWebRequest(fileUrl, b => bundle = b, err => error = err);
                }
            }

            if (bundle != null)
            {
                uint hash = NewFramework.Core.HashUtil.Hash(BundleName);
                var handle = new UnityAssetBundleHandle(BundleName, Version, hash, bundle);
                Complete(handle);
            }
            else
            {
                Fail(error ?? $"Unknown load failure for {BundleName}");
            }
        }

        /// <summary>
        /// 加密 bundle：读取整包 → XBundleCipher 解密校验 → AssetBundle.LoadFromMemoryAsync。
        /// 校验失败直接 Fail（篡改包负例），不会把坏数据交给 Unity。
        /// </summary>
        private IEnumerator LoadEncryptedRoutine()
        {
            byte[] payload = null;
            string error = null;

            bool isRemote = BundlePath.StartsWith("http://") || BundlePath.StartsWith("https://");
            bool isJar = BundlePath.StartsWith("jar:");

            if (isRemote || isJar)
            {
                using (var req = UnityWebRequest.Get(BundlePath))
                {
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                        error = req.error ?? $"HTTP {(int)req.responseCode}";
                    else
                        payload = req.downloadHandler != null ? req.downloadHandler.data : null;
                }
            }
            else
            {
                string localPath = ResolveLocalPath(BundlePath);
                try
                {
                    payload = System.IO.File.ReadAllBytes(localPath);
                }
                catch (System.Exception ex)
                {
                    error = "读取加密包失败: " + ex.Message;
                }
            }

            if (payload == null)
            {
                Fail(error ?? ("加密包读取失败: " + BundleName));
                yield break;
            }

            if (!XBundleCipher.TryDecrypt(payload, out byte[] plain, out string cipherError))
            {
                string message = "bundle 解密/校验失败: " + cipherError;
                GameDebug.singleton.Error("[UnityAssetBundleLoader] 拒绝加载 ", BundleName, " → ", message);
                Fail(message);
                yield break;
            }

            var asyncOp = UnityEngine.AssetBundle.LoadFromMemoryAsync(plain);
            while (!asyncOp.isDone) yield return null;

            if (asyncOp.assetBundle != null)
            {
                uint hash = NewFramework.Core.HashUtil.Hash(BundleName);
                Complete(new UnityAssetBundleHandle(BundleName, Version, hash, asyncOp.assetBundle));
            }
            else
            {
                Fail("LoadFromMemoryAsync failed: " + BundleName);
            }
        }

        private static string ResolveLocalPath(string path)
        {
            if (System.IO.Path.IsPathRooted(path)) return path;
            return System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath, path);
        }

        private IEnumerator LoadViaUnityWebRequest(string url, System.Action<UnityEngine.AssetBundle> onBundle, System.Action<string> onError)
        {
            using (var req = UnityWebRequestAssetBundle.GetAssetBundle(url))
            {
                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    onError?.Invoke(req.error ?? $"HTTP {(int)req.responseCode}");
                    yield break;
                }

                var handler = req.downloadHandler as DownloadHandlerAssetBundle;
                onBundle?.Invoke(handler?.assetBundle);
            }
        }
    }
}
