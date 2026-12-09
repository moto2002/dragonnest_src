using UnityEngine;

namespace NewFramework.Version
{
    /// <summary>
    /// bundle 文件是否已缓存（本地 persistentDataPath 里有完整 MD5 匹配）。
    /// 原版 XUpdater.AsyncCachedRequest → XCaching.IsBundleCached 返回。
    /// CacheHit=真实命中、MaybeCached=需要进一步比对 client manifest MD5。
    /// </summary>
    public class AsyncCachedRequest : AsyncRequestBase
    {
        public bool Cached { get; set; }
        public bool MaybeCached { get; set; }
    }
}
