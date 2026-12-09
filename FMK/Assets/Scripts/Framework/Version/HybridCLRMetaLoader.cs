using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using NewFramework.Core;
#if !UNITY_EDITOR
using HybridCLR;
#endif

namespace NewFramework.Version
{
    /// <summary>
    /// HybridCLR AOT 元数据补充加载器。
    ///
    /// 背景：HybridCLR 在 IL2CPP 下以解释方式执行热更 dll；AOT 裁剪后缺失的泛型实例化
    /// 需要在 Assembly.Load 之前通过 RuntimeApi.LoadMetadataForAOTAssembly 补回。
    ///
    /// 目录约定（StreamingAssets）：
    ///   HybridCLR/AOTDlls/&lt;平台&gt;/index.txt   —— 每行一个 AOT 程序集名（不含扩展名）
    ///   HybridCLR/AOTDlls/&lt;平台&gt;/&lt;name&gt;.bytes —— 对应裁剪后的 AOT dll
    /// 平台名取 Application.platform（Android / WindowsPlayer ...）；找不到时回退到
    /// HybridCLR/AOTDlls/ 根目录（兼容旧布局）。
    ///
    /// Editor/Mono 下直接跳过（无需补充元数据）。
    /// </summary>
    public static class HybridCLRMetaLoader
    {
        public const string MetaDirInStreamingAssets = "HybridCLR/AOTDlls";
        public const string IndexFileName = "index.txt";

        public static IEnumerator LoadAll(Action<string> onDone)
        {
#if UNITY_EDITOR
            onDone?.Invoke(null);
            yield break;
#else
            string rootUrl = Application.streamingAssetsPath.Replace("\\", "/").TrimEnd('/')
                             + "/" + MetaDirInStreamingAssets;

            byte[] indexBytes = null;
            string indexError = null;

            // 优先按平台子目录，其次兼容旧布局（根目录）
            yield return ReadBytes(rootUrl + "/" + Application.platform + "/" + IndexFileName,
                                   (data, err) => { indexBytes = data; indexError = err; });

            string baseUrl = rootUrl + "/" + Application.platform;
            if (indexBytes == null || indexBytes.Length == 0)
            {
                yield return ReadBytes(rootUrl + "/" + IndexFileName,
                                       (data, err) => { indexBytes = data; indexError = err; });
                baseUrl = rootUrl;
            }

            if (indexBytes == null || indexBytes.Length == 0)
            {
                // 热更 dll 没有泛型依赖时可以不提供；继续走 Assembly.Load
                XDebug.singleton.AddWarningLog("[HybridCLR] 未找到 AOT 元数据清单，跳过补充: " +
                                               (indexError ?? "empty"));
                onDone?.Invoke(null);
                yield break;
            }

            string[] names = Encoding.UTF8.GetString(indexBytes)
                                     .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            int ok = 0;
            int fail = 0;

            for (int i = 0; i < names.Length; i++)
            {
                // 兼容带 BOM 的清单：BOM 不能算作程序集名
                string name = names[i].Trim().TrimStart('\uFEFF').Trim();
                if (string.IsNullOrEmpty(name)) continue;

                byte[] dllBytes = null;
                string readError = null;
                yield return ReadBytes(baseUrl + "/" + name + ".bytes",
                                       (data, err) => { dllBytes = data; readError = err; });

                if (dllBytes == null || dllBytes.Length == 0)
                {
                    fail++;
                    XDebug.singleton.AddWarningLog("[HybridCLR] 元数据读取失败: " + name +
                                                   " err=" + (readError ?? "empty"));
                    continue;
                }

                try
                {
                    LoadImageErrorCode code = RuntimeApi.LoadMetadataForAOTAssembly(
                        dllBytes, HomologousImageMode.SuperSet);

                    if (code == LoadImageErrorCode.OK)
                    {
                        ok++;
                        XDebug.singleton.AddLog("[HybridCLR] AOT 元数据已加载: " + name +
                                                " size=" + dllBytes.Length);
                    }
                    else
                    {
                        fail++;
                        XDebug.singleton.AddWarningLog("[HybridCLR] 元数据加载失败: " + name +
                                                       " code=" + code);
                    }
                }
                catch (Exception ex)
                {
                    fail++;
                    XDebug.singleton.AddWarningLog("[HybridCLR] 元数据加载异常: " + name +
                                                   " err=" + ex.Message);
                }
            }

            XDebug.singleton.AddLog("[HybridCLR] AOT 元数据加载完成 ok=" + ok + " fail=" + fail);
            onDone?.Invoke(fail > 0 ? "部分 AOT 元数据加载失败" : null);
#endif
        }

        /// <summary>读取文件字节（file:// / jar: 均走 UnityWebRequest，显式轮询 isDone）。</summary>
        private static IEnumerator ReadBytes(string path, Action<byte[], string> onDone)
        {
            using (var req = UnityWebRequest.Get(ToUrl(path)))
            {
                req.SendWebRequest();
                while (!req.isDone)
                {
                    yield return null;
                }

                if (req.result != UnityWebRequest.Result.Success)
                {
                    onDone?.Invoke(null, req.error);
                    yield break;
                }

                onDone?.Invoke(req.downloadHandler.data, null);
            }
        }

        private static string ToUrl(string path)
        {
            if (path.StartsWith("jar:") || path.StartsWith("file://") ||
                path.StartsWith("http://") || path.StartsWith("https://"))
            {
                return path;
            }
            return "file:///" + path.Replace("\\", "/");
        }
    }
}
