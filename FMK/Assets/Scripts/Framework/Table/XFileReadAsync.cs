using System.IO;

namespace NewFramework.Table
{
    /// <summary>
    /// 表异步加载管线中的单个任务。
    /// 主线程构造后塞进 TableAsyncLoader 队列，由 TableAsyncLoader 驱动：
    ///   1. 主线程通过 AssetBundle 管线把文件读进 Data(MemoryStream)
    ///   2. 线程池用 Reader 解析 Data
    ///   3. 解析完成后 IsDone = true，主线程的 IsDone 属性检测到并推进下一任务
    ///
    /// 注意：必须是 class 而非 struct——worker 线程和主线程要共享同一份实例状态。
    /// </summary>
    public class XFileReadAsync
    {
        /// <summary>资源定位路径（如 "Table/entity.txt"）。</summary>
        public string? Location;

        /// <summary>负责解析该表的 CVSReader 实例。</summary>
        public CVSReader? Reader;

        /// <summary>文件原始字节流。解析完成后由 TableAsyncLoader 释放。</summary>
        public MemoryStream Data;

        /// <summary>是否已完成（无论成功或失败）。主线程 / worker 线程共享。</summary>
        public bool IsDone;

        /// <summary>错误信息；空字符串表示无错。</summary>
        public string? Error;

        /// <summary>主线程回调，任务结束时触发（若有）。</summary>
        public OnLoadedCallback Callback;
    }

    /// <summary>表加载完成回调签名。</summary>
    public delegate void OnLoadedCallback();
}
