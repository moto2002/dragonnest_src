namespace NewFramework.Version
{
    /// <summary>
    /// 压缩包解压请求。对齐原版 XUpdater.AsyncDecompressRequest
    /// （只有 IsDone / HasError / Ratio 三个字段，路径由调用方持有）。
    /// ExtractedCount 为验收断言补充（原版没有）。
    /// </summary>
    public class AsyncDecompressRequest : AsyncRequestBase
    {
        /// <summary>解压完成比例 0~1（原版 Ratio 语义；Progress 为基类同名概念，保留两处以对齐两套调用习惯）。</summary>
        public float Ratio { get; set; }

        /// <summary>成功解出的文件数（验收断言用）。</summary>
        public int ExtractedCount { get; set; }
    }
}
