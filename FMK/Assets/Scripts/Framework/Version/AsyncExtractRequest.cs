namespace NewFramework.Version
{
    /// <summary>
    /// 解压输出。原版 XUpdater.AsyncExtractRequest → XCaching.Extract 返回。
    /// 把 persistentDataPath 里的临时解压文件搬/复制到最终位置。
    /// 移动端（iPhonePlayer）需要额外 SetNoBackupFlag。
    /// </summary>
    public class AsyncExtractRequest : AsyncRequestBase
    {
        public string SourcePath { get; set; }
        public string TargetPath { get; set; }
        public bool IsCopy { get; set; }
    }
}
