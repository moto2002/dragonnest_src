namespace NewFramework.Version
{
    /// <summary>
    /// 本地/服务器 manifest 写回磁盘。原版 XUpdater.AsyncLogRequest → LogNewVersion()。
    /// 把 XVersionData 序列化 + XCryptography(^153) 异或加密后 WriteAllBytes。
    /// </summary>
    public class AsyncLogRequest : AsyncRequestBase
    {
        public string TargetPath { get; set; }
    }
}
