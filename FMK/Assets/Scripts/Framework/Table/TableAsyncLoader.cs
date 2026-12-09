using System;
using UnityEngine;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NewFramework.AssetBundle;

namespace NewFramework.Table
{
    /// <summary>
    /// 表异步加载管线。
    ///
    /// 使用方式：
    ///   var loader = new TableAsyncLoader();
    ///   loader.AddTask("Table/entity.txt", entityReader);
    ///   loader.AddTask("Table/string.txt",  stringReader);
    ///   loader.Execute(() => { Debug.Log("所有表加载完毕"); });
    ///   // 之后每帧访问 loader.IsDone 即可（若返回 true 表示全部结束）
    /// </summary>
    ///
    /// 并发模型：
    ///   静态计数器 CurrentThreadCount 限制同时跑在 ThreadPool 里的解析任务数 = AsyncPerTime(8)。
    ///   主线程每帧访问 IsDone 时驱动 InnerExecute：从队列弹一个任务，
    ///   通过 XResourceLoaderMgr.ReadText 读文件，再 QueueUserWorkItem 解析。
    ///   解析完的任务在 worker 线程里把 xf.Data 关掉、IsDone 置 true，
    ///   主线程下次 IsDone 检测到就可以回收并发额度并推进下一个。
    ///
    /// 注意：C5 起默认 FileReader 已接到 XResourceLoaderMgr.ReadText（热更 bundle → Resources → 磁盘），
    ///       因此任务可以直接跑通；如需自定义来源，替换 FileReader 即可。
    /// </summary>
    public sealed class TableAsyncLoader
    {
        // —— 静态并发计数器（跨 loader 实例共享，与原版一致）——

        /// <summary>当前 ThreadPool 中正在执行的解析任务数。</summary>
        public static int CurrentThreadCount;

        /// <summary>单帧最多并发多少个解析任务。</summary>
        public const int AsyncPerTime = 8;

        // —— 实例状态 ——

        private bool _executing;
        private readonly List<XFileReadAsync> _taskList = new List<XFileReadAsync>();
        private OnLoadedCallback _callback;
        private XFileReadAsync _currentXfra;

        // —— 公共 API ——

        /// <summary>
        /// 文件读取委托。默认走 <see cref="TableSources.Bundle"/>（P5-3 表源抽象：
        /// 生产桥 XResourceLoaderMgr.ReadText，测试可注入 ITableSource / 自定义委托）。
        /// 签名：(location, stream) => 是否成功把文件内容写入 stream。
        /// </summary>
        public Func<string, MemoryStream, bool> FileReader { get; set; } = DefaultFileReader;

        private static bool DefaultFileReader(string location, MemoryStream stream)
        {
            return TableSources.Bundle.ReadText(location, stream);
        }

        /// <summary>
        /// 向加载管线追加一个表任务。
        /// </summary>
        public void AddTask(string location, CVSReader reader)
        {
            var task = new XFileReadAsync
            {
                Location = location,
                Reader = reader,
                Data = null,
                IsDone = false,
                Error = string.Empty,
                Callback = null
            };
            _taskList.Add(task);
        }

        /// <summary>
        /// 开始执行所有已排队的任务。
        /// </summary>
        /// <param name="callback">全部任务完成后的主线程回调。</param>
        /// <returns>是否成功启动（已在执行中则返回 false）。</returns>
        public bool Execute(OnLoadedCallback callback = null)
        {
            if (_executing) return false;
            _callback = callback;
            _executing = true;
            // 立即尝试推进一帧，不等外部 IsDone
            InnerExecute();
            return true;
        }

        /// <summary>
        /// 每帧访问。返回 true 表示所有任务都已经结束（全部完成或全部失败）。
        /// 访问属性即驱动下一帧的调度。
        /// </summary>
        public bool IsDone
        {
            get
            {
                bool finished = false;

                if (_currentXfra != null && _currentXfra.IsDone)
                {
                    // 当前任务已结束，回收并发额度并推进下一个
                    CurrentThreadCount++;
                    _currentXfra = null;
                    finished = InnerExecute();
                }
                else if (_currentXfra == null)
                {
                    // 没有正在跑的任务，看看有没有并发额度可以派发新的
                    if (CurrentThreadCount < AsyncPerTime)
                    {
                        CurrentThreadCount++;
                    }
                    finished = InnerExecute();
                }

                if (finished)
                {
                    _callback?.Invoke();
                    _callback = null;
                    _executing = false;
                }
                return finished;
            }
        }

        // —— 内部调度 ——

        /// <summary>
        /// 从队列弹一个任务，读文件，然后扔给 ThreadPool 解析。
        /// </summary>
        /// <returns>队列是否已经空了（所有任务都派发过了）。</returns>
        private bool InnerExecute()
        {
            if (_taskList.Count <= 0) return true;
            if (CurrentThreadCount <= 0) return false;

            CurrentThreadCount--;
            // 尾部弹出，和原版行为一致（其实 List 顺序也能当队列用，无所谓）
            _currentXfra = _taskList[_taskList.Count - 1];
            _taskList.RemoveAt(_taskList.Count - 1);

            ReadFileAsync(_currentXfra);
            return false;
        }

        /// <summary>
        /// 读取文件 + 排队 ThreadPool 解析。
        /// 任何一步失败都会把 IsDone 置 true 并释放资源。
        /// </summary>
        private void ReadFileAsync(XFileReadAsync xfra)
        {
            xfra.Data = new MemoryStream();
            try
            {
                var reader = FileReader ?? (FileReader = (loc, ms) => { Debug.Log($"FileReader not injected for {loc}"); return false; });
                if (!reader(xfra.Location, xfra.Data))
                {
                    // 资源读失败——Task7 接入前全走这里
                    xfra.Error = "ReadText failed: " + xfra.Location;
                    ReleaseData(xfra);
                    xfra.IsDone = true;
                    return;
                }

                // 把解析扔到 ThreadPool，避免占用主线程
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        if (xfra.Reader != null && !xfra.Reader.ReadFile(xfra.Data))
                        {
                            xfra.Error = "Parse failed: " + xfra.Location + " reader=" + xfra.Reader.error;
                        }
                    }
                    catch (Exception ex)
                    {
                        xfra.Error = ex.Message + " in " + xfra.Location;
                    }
                    finally
                    {
                        ReleaseData(xfra);
                        xfra.IsDone = true;
                    }
                });
            }
            catch (Exception ex)
            {
                xfra.Error = ex.Message;
                ReleaseData(xfra);
                xfra.IsDone = true;
            }
        }

        private static void ReleaseData(XFileReadAsync xfra)
        {
            if (xfra.Data != null)
            {
                try { xfra.Data.Dispose(); } catch { /* ignore */ }
                xfra.Data = null;
            }
        }
    }
}
