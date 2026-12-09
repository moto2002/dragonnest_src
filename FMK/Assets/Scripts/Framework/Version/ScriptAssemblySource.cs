using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using NewFramework.Core;

namespace NewFramework.Version
{
    /// <summary>
    /// 入口程序集来源：对应原版 LaunchGame 阶段“从脚本包加载 XMainClient.dll”。
    /// 由 XUpdater 在 LaunchGame 协程里驱动，加载完成后交给 GameShell 接管。
    /// </summary>
    public interface IEntranceAssemblySource
    {
        /// <summary>异步加载入口程序集，回调 (assembly, error)。</summary>
        IEnumerator Load(Action<Assembly, string> onDone);
    }

    /// <summary>
    /// 默认实现：按顺序查找脚本包（dll + 可选同名 .md5）。
    ///
    /// 查找顺序：
    ///   1. persistentDataPath/update/Scripts/  —— 热更下载目录（优先）
    ///   2. persistentDataPath/update/Scripts/TestEntrance.dll —— 本地测试
    ///   3. StreamingAssets/TestScripts/ —— 随包内置的测试/兜底脚本
    ///   4. StreamingAssets/Scripts/ —— 随包内置的正式脚本（如未走热更）
    ///
    /// 读取统一走 UnityWebRequest（Android 的 StreamingAssets 必须走 UWR）。
    /// 注意：Assembly.Load(byte[]) 仅 Mono 后端可用；IL2CPP 需 HybridCLR 等方案。
    /// </summary>
    public sealed class StreamingEntranceAssemblySource : IEntranceAssemblySource
    {
        private const string MainDll = "XMainClient.dll";
        private const string TestDll = "TestEntrance.dll";

        private readonly List<string> _candidates = new List<string>();

        /// <summary>实际会尝试的绝对路径（只读，便于日志与测试断言）。</summary>
        public IReadOnlyList<string> Candidates => _candidates;

        public StreamingEntranceAssemblySource()
        {
            AddPersistent("update/Scripts");
            AddStreaming("TestScripts");
            AddStreaming("Scripts");
        }

        private void AddPersistent(string relativeDir)
        {
            string dir = Path.Combine(Application.persistentDataPath, relativeDir);
            _candidates.Add(Path.Combine(dir, MainDll));
            _candidates.Add(Path.Combine(dir, TestDll));
        }

        private void AddStreaming(string relativeDir)
        {
            string dir = Application.streamingAssetsPath.Replace("\\", "/").TrimEnd('/') + "/" + relativeDir;
            _candidates.Add(dir + "/" + MainDll);
            _candidates.Add(dir + "/" + TestDll);
        }

        public IEnumerator Load(Action<Assembly, string> onDone)
        {
            // HybridCLR：先补充 AOT 元数据，再 Assembly.Load 热更 dll（Editor 下为空实现）
            string metaError = null;
            yield return HybridCLRMetaLoader.LoadAll(err => metaError = err);
            if (!string.IsNullOrEmpty(metaError))
            {
                XDebug.singleton.AddWarningLog("[ScriptAssembly] AOT 元数据补充不完整: ", metaError);
            }

            var errors = new List<string>();

            for (int i = 0; i < _candidates.Count; i++)
            {
                string path = _candidates[i];
                byte[] bytes = null;
                string readError = null;

                yield return ReadBytes(path, (data, err) =>
                {
                    bytes = data;
                    readError = err;
                });

                if (bytes == null || bytes.Length == 0)
                {
                    errors.Add(ShortPath(path) + " 读取失败(" + (readError ?? "空文件") + ")");
                    continue;
                }

                string md5Error = null;
                yield return VerifyMd5(path, bytes, (err) => md5Error = err);
                if (md5Error != null)
                {
                    errors.Add(ShortPath(path) + " " + md5Error);
                    continue;
                }

                Assembly assembly = null;
                try
                {
                    assembly = Assembly.Load(bytes);
                }
                catch (Exception ex)
                {
                    errors.Add(ShortPath(path) + " Assembly.Load 失败: " + ex.Message);
                    continue;
                }

                XDebug.singleton.AddLog("[ScriptAssembly] 已加载: ", ShortPath(path),
                                        " size=", bytes.Length.ToString(),
                                        " asm=", assembly.GetName().Name);
                onDone?.Invoke(assembly, null);
                yield break;
            }

            string message = "未找到可加载的入口程序集。候选 " + _candidates.Count + " 个";
            if (errors.Count > 0) message += "；" + string.Join(" | ", errors.ToArray());
            XDebug.singleton.AddWarningLog("[ScriptAssembly] ", message);
            onDone?.Invoke(null, message);
        }

        /// <summary>读取文件字节（file:// / jar: 均交给 UnityWebRequest）。</summary>
        private static IEnumerator ReadBytes(string path, Action<byte[], string> onDone)
        {
            using (var req = UnityWebRequest.Get(ToUrl(path)))
            {
                // 用显式 isDone 轮询，兼容“手动 MoveNext 驱动”的嵌套协程
                //（手动驱动时 yield return AsyncOperation 不会被引擎自动等待）。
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

        /// <summary>有 .md5 边车文件时强校验；没有则跳过（开发期便利）。</summary>
        private static IEnumerator VerifyMd5(string path, byte[] bytes, Action<string> onError)
        {
            byte[] md5Bytes = null;
            yield return ReadBytes(path + ".md5", (data, err) => md5Bytes = data);

            if (md5Bytes == null) yield break;   // 无 md5 文件 → 不校验

            string expected = Encoding.UTF8.GetString(md5Bytes).Trim().ToLowerInvariant();
            string actual = ToHex(Md5(bytes));
            if (expected != actual)
            {
                onError?.Invoke("MD5 不匹配（期望 " + expected + "，实际 " + actual + "）");
            }
        }

        private static byte[] Md5(byte[] data)
        {
            using (var md5 = MD5.Create())
            {
                return md5.ComputeHash(data);
            }
        }

        private static string ToHex(byte[] hash)
        {
            var sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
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

        private static string ShortPath(string path)
        {
            string p = path.Replace("\\", "/");
            int idx = p.LastIndexOf('/');
            return idx >= 0 ? "…/" + p.Substring(idx + 1) : p;
        }
    }
}
