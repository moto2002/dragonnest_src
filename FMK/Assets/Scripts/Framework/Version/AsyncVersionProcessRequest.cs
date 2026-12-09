using UnityEngine;

namespace NewFramework.Version
{
    /// <summary>
    /// 版本服务器返回的 manifest.assetbundle 下载完成后给 XUpdater 的回调载体。
    /// 原版 XUpdater.AsyncVersionProcessRequest。
    /// XVersion.ServerDownload 在后台线程 LoadVersion()（XML + MD5 校验），
    /// 完成后填 IsCorrect + IsDone；XUpdater.OnVersionDownloaded 消费。
    /// </summary>
    public class AsyncVersionProcessRequest : AsyncRequestBase
    {
        /// <summary>manifest MD5+XML 校验 + 反序列化成功。</summary>
        public bool IsCorrect { get; set; }

        /// <summary>后台线程解析出来的 XVersionData（原版 _server 字段）。</summary>
        public XVersionData ParsedServer { get; set; }
    }
}
