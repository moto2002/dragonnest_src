namespace NewFramework.Version
{
    /// <summary>
    /// 本地文件读取请求（原版用于读 android-version / ios-version / StringTable 等小文件）。
    /// 原版 XUpdater.AsyncReadRequest → XResourceLoaderMgr.ReadText 内部使用。
    /// </summary>
    public class AsyncReadRequest : AsyncRequestBase
    {
        public string SourcePath { get; set; }
        public byte[] Content { get; set; }
    }
}
