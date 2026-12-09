using UnityEngine;
using Bundle = UnityEngine.AssetBundle;

namespace NewFramework.Version
{
    /// <summary>
    /// XVersion.ServerDownload 回调链。原版 XUpdater.HandleVersionDownload / HandleVersionLoaded /
    /// HandleBundleDownload / HandleFetchBundle / HandleLoadBundle / HandleLoadAsset / HandlePreDecompressing。
    ///
    /// 全是 delegate 签名（原版设计），传给子系统方法当 callback；
    /// 不做基类 + 重写，保持原版函数指针灵活。
    /// </summary>
    public static class Handles
    {
        /// <summary>版本服务器下载完 manifest.assetbundle 后的处理（XVersion → 后台线程 LoadVersion）。</summary>
        public delegate AsyncVersionProcessRequest HandleVersionDownload(TextAsset text);

        /// <summary>后台线程解析完成回调（bool correct → XUpdater 切 CompareVersion）。</summary>
        public delegate void HandleVersionLoaded(bool correct);

        /// <summary>单个 bundle 下载/解压完 → 给 XBundle 做 LoadBundle。</summary>
        public delegate void HandleFetchBundle(WWW www, byte[] bytes, XBundleData data, bool newdownload);

        /// <summary>
        /// 下载完成后的落盘处理（原版 HandleBundleDownload(WWW, XBundleData, string) → AsyncWriteRequest）。
        /// 我们统一走 UnityWebRequest，字节已经在手，因此直接把 byte[] 交给落盘方，
        /// 不再把 WWW 往回调链里传（WWW 在 Unity 2022 已废弃）。
        /// </summary>
        public delegate AsyncWriteRequest HandleBundleDownload(byte[] bytes, XBundleData bundle, string error);

        /// <summary>XBundle.LoadBundle 协程完成回调（AssetBundle bundle 入库）。</summary>
        public delegate void HandleLoadBundle(Bundle bundle);

        /// <summary>XBundle.GetAsset 协程完成回调（UnityEngine.Object asset 入库）。</summary>
        public delegate void HandleLoadAsset(XResPackage package, UnityEngine.Object asset);

        /// <summary>解压前置处理结果（null=通过，非 null=错误字符串）。</summary>
        public delegate void HandlePreDecompressing(string error);
    }
}
