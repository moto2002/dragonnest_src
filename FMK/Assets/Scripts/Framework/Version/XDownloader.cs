using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using NewFramework.Core;
using NewFramework.UnityBridge;

namespace NewFramework.Version
{
    /// <summary>
    /// Bundle / Meta 下载器（B2 Handle 链的下载端）。
    /// 对应原版 XUpdater.XDownloader（MonoBehaviour + WWW），这里改成普通类 + UnityWebRequest：
    ///   GetBundle → 下载字节 → HandleBundleDownload(落盘 AsyncWriteRequest) → HandleFetchBundle(交给 XBundle)
    ///   GetMeta   → 下载 meta 包字节 → HandleBytesDownload
    /// 协程通过 FrameworkDispatcher 启动，不依赖 MonoBehaviour。
    /// </summary>
    public sealed class XDownloader
    {
        /// <summary>原版 XDownloader.HandleBytesDownload 的字节版（不再回传 WWW）。</summary>
        public delegate void HandleBytesDownload(byte[] bytes, string error);

        /// <summary>单次请求超时（秒）。</summary>
        public float TimeoutSeconds = 30f;

        /// <summary>进度回调（0~1，来自调用方传入的整体权重）。</summary>
        public event Action<float> ProgressChanged;

        // ============================================================
        //  Bundle
        // ============================================================

        /// <summary>
        /// 下载一个 bundle。callback1 负责落盘（返回 AsyncWriteRequest），
        /// callback2 在落盘成功后把 bytes 交给 XBundle 加载。
        /// </summary>
        public void GetBundle(XBundleData bundle, string url,
                              Handles.HandleBundleDownload callback1,
                              Handles.HandleFetchBundle callback2,
                              float percent)
        {
            if (bundle == null)
            {
                XDebug.singleton.AddErrorLog("[XDownloader] bundle is null");
                return;
            }
            FrameworkDispatcher.StartCoroutine(GetBundleRoutine(bundle, url, callback1, callback2, percent));
        }

        private IEnumerator GetBundleRoutine(XBundleData bundle, string url,
                                             Handles.HandleBundleDownload callback1,
                                             Handles.HandleFetchBundle callback2,
                                             float percent)
        {
            byte[] bytes = null;
            string error = null;

            yield return FetchBytes(url, percent, (b, e) => { bytes = b; error = e; });

            // 1) 落盘：HandleBundleDownload → AsyncWriteRequest（后台线程写）
            if (callback1 != null)
            {
                AsyncWriteRequest write = callback1(bytes, bundle, error);
                while (write != null && !write.IsDone)
                {
                    if (write.HasError)
                    {
                        error = write.ErrorMessage;
                        break;
                    }
                    yield return null;
                }
                if (string.IsNullOrEmpty(error) && write != null)
                {
                    Caching.singleton.SetNoBackupFlag(write.LocalPath);
                }
            }

            if (!string.IsNullOrEmpty(error))
            {
                XDebug.singleton.AddErrorLog("[XDownloader] ", bundle.Name, " failed: ", error);
                yield break;
            }

            // 2) 交给 XBundle（HandleFetchBundle，www 传 null，字节走 bytes）
            callback2?.Invoke(null, bytes, bundle, true);
        }

        // ============================================================
        //  Meta / 通用字节
        // ============================================================

        /// <summary>下载 meta 压缩包字节。</summary>
        public void GetMeta(string url, string name, HandleBytesDownload callback, float percent)
        {
            FrameworkDispatcher.StartCoroutine(FetchBytes(url, percent, callback));
        }

        /// <summary>通用字节下载（小文件 / 文本）。</summary>
        public void GetBytes(string url, HandleBytesDownload callback)
        {
            FrameworkDispatcher.StartCoroutine(FetchBytes(url, 0f, callback));
        }

        // ============================================================
        //  实际网络请求
        // ============================================================

        private IEnumerator FetchBytes(string url, float percent, HandleBytesDownload callback)
        {
            byte[] data = null;
            string error = null;

            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = Mathf.CeilToInt(TimeoutSeconds);

                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    ProgressChanged?.Invoke(percent);
                    yield return null;
                }

                if (req.result == UnityWebRequest.Result.Success)
                {
                    data = req.downloadHandler != null ? req.downloadHandler.data : null;
                }
                else
                {
                    error = string.IsNullOrEmpty(req.error)
                        ? "HTTP " + req.responseCode
                        : req.error;
                }
            }

            ProgressChanged?.Invoke(percent);
            callback?.Invoke(data, error);
        }
    }
}
