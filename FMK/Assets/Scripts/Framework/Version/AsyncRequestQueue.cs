using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NewFramework.Core;

namespace NewFramework.Version
{
    /// <summary>
    /// 后台异步请求队列（B1）。
    ///
    /// 原版 XUpdater / XCaching / XVersion 对每个耗时操作都是直接
    /// <c>new Thread(delegate { ... }).Start()</c>（共 6 处：IsBundleCached、LoadFileAsync、
    /// Extract、OnBundleDownload、OnMetaDownload、OnVersionDownloaded）。
    /// 这里收敛成"单 worker 线程 + FIFO 队列"：
    ///   - 顺序执行，避免同时开大量线程读盘（移动端尤其重要）
    ///   - 每个任务返回对应 Async*Request，主线程每帧轮询 IsDone / HasError / Progress
    ///   - 首次 Enqueue 惰性创建 worker，IsBackground=true，退出编辑器不卡进程
    ///
    /// 用法：
    /// <code>
    /// var req = AsyncRequestQueue.Instance.ReadFile(path);
    /// while (!req.IsDone) yield return null;
    /// byte[] bytes = req.Content;
    /// </code>
    /// </summary>
    public sealed class AsyncRequestQueue
    {
        private static readonly Lazy<AsyncRequestQueue> _instance =
            new Lazy<AsyncRequestQueue>(() => new AsyncRequestQueue());

        public static AsyncRequestQueue Instance => _instance.Value;

        private readonly object _lock = new object();
        private readonly Queue<Action> _jobs = new Queue<Action>();

        private Thread _worker;
        private bool _shutdown;

        private AsyncRequestQueue() { }

        /// <summary>当前排队等待执行的任务数。</summary>
        public int PendingCount
        {
            get { lock (_lock) return _jobs.Count; }
        }

        /// <summary>worker 线程是否活着。</summary>
        public bool IsRunning => _worker != null && _worker.IsAlive;

        // ============================================================
        //  入队
        // ============================================================

        /// <summary>提交一个后台任务（无请求对象，纯 fire-and-forget）。</summary>
        public void Enqueue(Action job)
        {
            if (job == null) return;

            // 队列已关闭（编辑器退出/热更结束）时同步执行，保证语义不丢
            if (_shutdown)
            {
                SafeInvoke(job);
                return;
            }

            EnsureWorker();

            lock (_lock)
            {
                _jobs.Enqueue(job);
                Monitor.Pulse(_lock);
            }
        }

        /// <summary>
        /// 提交一个任务并立刻返回请求对象；任务体在 worker 线程执行，
        /// 执行完毕统一置 IsDone，异常统一置 HasError + ErrorMessage。
        /// </summary>
        public T Enqueue<T>(T request, Action<T> work) where T : AsyncRequestBase
        {
            if (request == null) return null;

            Enqueue(() =>
            {
                try
                {
                    work?.Invoke(request);
                }
                catch (Exception ex)
                {
                    request.HasError = true;
                    request.ErrorMessage = ex.Message;
                    XDebug.singleton.AddErrorLog("[AsyncRequestQueue] job error: ", ex.Message);
                }
                finally
                {
                    request.IsDone = true;
                }
            });

            return request;
        }

        // ============================================================
        //  常用任务封装
        // ============================================================

        /// <summary>异步读文件 → AsyncReadRequest.Content。</summary>
        public AsyncReadRequest ReadFile(string path)
        {
            var req = new AsyncReadRequest { SourcePath = path };
            return Enqueue(req, r => { r.Content = File.ReadAllBytes(path); });
        }

        /// <summary>异步写文件 → AsyncWriteRequest.LocalPath / ActualSize。</summary>
        public AsyncWriteRequest WriteFile(string path, byte[] bytes)
        {
            string name = Path.GetFileName(path);
            var req = new AsyncWriteRequest { LocalPath = path, Name = name };
            return Enqueue(req, r =>
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(path, bytes ?? Array.Empty<byte>());
                r.ActualSize = bytes == null ? 0UL : (ulong)bytes.Length;
            });
        }

        /// <summary>
        /// 异步计算本地文件 MD5 并与期望值比较 → AsyncCachedRequest。
        /// 对齐原版 XCaching.IsBundleCached：bundle.Size &lt; MD5_Size 时才读全文件精确比对
        /// （小包才值得算 MD5，大包只看存在性，由调用方用 client manifest 二次判定）。
        /// MaybeCached=true 表示本地文件存在。
        /// </summary>
        public AsyncCachedRequest CheckCached(string path, string expectedMd5, uint md5Size, ulong declaredSize)
        {
            var req = new AsyncCachedRequest();
            return Enqueue(req, r =>
            {
                if (!File.Exists(path))
                {
                    r.MaybeCached = false;
                    r.Cached = false;
                    return;
                }
                r.MaybeCached = true;
                // 原版语义：Size >= MD5_Size 时不读盘，Cached 交给调用方用 client manifest MD5 判定
                if (declaredSize >= md5Size) return;
                byte[] bytes = File.ReadAllBytes(path);
                string actual = Caching.singleton.GetMD5(bytes);
                r.Cached = string.Equals(actual, expectedMd5, StringComparison.OrdinalIgnoreCase);
            });
        }

        /// <summary>
        /// 后台解压 zip 整包到 outDir → AsyncDecompressRequest（Ratio 逐条目更新）。
        /// P9-1.1，对应原版 IXNGUI.XNGUIDecompressZipBytes 的内存 zip 入口。
        /// </summary>
        public AsyncDecompressRequest DecompressZip(byte[] zip, string outDir)
        {
            var req = new AsyncDecompressRequest();
            return Enqueue(req, r =>
            {
                ZipExtractor.Result result = ZipExtractor.ExtractAll(zip, outDir, ratio => r.Ratio = ratio);
                r.ExtractedCount = result.ExtractedCount;
            });
        }

        /// <summary>异步把源文件搬运/复制到目标路径 → AsyncExtractRequest。</summary>
        public AsyncExtractRequest Extract(string sourcePath, string targetPath, bool copy)
        {
            var req = new AsyncExtractRequest { SourcePath = sourcePath, TargetPath = targetPath, IsCopy = copy };
            return Enqueue(req, r =>
            {
                if (File.Exists(r.TargetPath)) File.Delete(r.TargetPath);
                if (r.IsCopy) File.Copy(r.SourcePath, r.TargetPath, true);
                else File.Move(r.SourcePath, r.TargetPath);
            });
        }

        /// <summary>异步写本地版本文件（异或加密）→ AsyncLogRequest。</summary>
        public AsyncLogRequest WriteEncrypted(string path, byte[] plain, byte key = 153)
        {
            var req = new AsyncLogRequest { TargetPath = path };
            return Enqueue(req, r =>
            {
                var encrypted = new byte[plain.Length];
                for (int i = 0; i < plain.Length; i++) encrypted[i] = (byte)(plain[i] ^ key);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(path, encrypted);
            });
        }

        // ============================================================
        //  worker
        // ============================================================

        private void EnsureWorker()
        {
            lock (_lock)
            {
                if (_worker != null && _worker.IsAlive) return;

                _worker = new Thread(Loop)
                {
                    IsBackground = true,
                    Name = "AsyncRequestQueue",
                };
                _worker.Start();
            }
        }

        private void Loop()
        {
            while (true)
            {
                Action job;

                lock (_lock)
                {
                    while (_jobs.Count == 0 && !_shutdown)
                    {
                        Monitor.Wait(_lock);
                    }

                    if (_jobs.Count == 0 && _shutdown) return;

                    job = _jobs.Dequeue();
                }

                SafeInvoke(job);
            }
        }

        private static void SafeInvoke(Action job)
        {
            try { job(); }
            catch (Exception ex)
            {
                XDebug.singleton.AddErrorLog("[AsyncRequestQueue] unhandled: ", ex.Message);
            }
        }

        /// <summary>停止 worker（进程退出前可选调用）。已入队任务仍然执行完。</summary>
        public void Shutdown()
        {
            lock (_lock)
            {
                _shutdown = true;
                Monitor.PulseAll(_lock);
            }
        }
    }
}
