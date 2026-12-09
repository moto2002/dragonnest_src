namespace NewFramework.Version
{
    /// <summary>
    /// bundle 下载请求结果（UnityWebRequest / WWW 拉完一个 bundle）。
    /// 原版 XUpdater.AsyncWriteRequest → XCaching.Download 返回。
    /// 也用于 meta 压缩包下载 → 解压前置。
    /// </summary>
    public class AsyncWriteRequest : AsyncRequestBase
    {
        /// <summary>下载完成的文件名（不含路径）。</summary>
        public string Name { get; set; }

        /// <summary>写入磁盘的本地完整路径。</summary>
        public string LocalPath { get; set; }

        /// <summary>实际下载字节数（可能小于请求 Size，原版用于校验）。</summary>
        public ulong ActualSize { get; set; }
    }
}
