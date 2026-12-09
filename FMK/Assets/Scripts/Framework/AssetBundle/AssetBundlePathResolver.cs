using System;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// 把 bundle 名称 + 平台 + 版本解析成可加载的 URL / 本地路径。
    /// 反编译工程原逻辑：按平台拼接 streamingAssetsPath / persistentDataPath / CDN 前缀。
    /// 这里只做最简单的字符串拼接，具体路径策略 Unity 侧可以覆盖实现。
    /// </summary>
    public class AssetBundlePathResolver
    {
        /// <summary>默认 CDN 根目录。Unity 侧在初始化时可替换。</summary>
        public string CdnRoot { get; set; } = "https://cdn.example.com/bundles";

        /// <summary>本地 persistentDataPath 前缀（热更下载目录）。</summary>
        public string LocalRoot { get; set; } = "./bundles";

        /// <summary>StreamingAssets 下的 bundle 子目录。</summary>
        public string StreamingSubDir { get; set; } = "AssetBundle";

        /// <summary>
        /// 构建 bundle 的完整 URL / 路径。
        /// </summary>
        /// <param name="name">Bundle 名（不带后缀）。</param>
        /// <param name="platform">平台标识："Android" / "iOS" / "Standalone" / "Editor"。</param>
        /// <param name="version">版本号；<=0 时忽略版本目录。</param>
        /// <returns>拼接好的路径字符串。</returns>
        public virtual string GetBundleUrl(string name, string platform, int version)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentNullException(nameof(name));
            if (string.IsNullOrEmpty(platform)) platform = "Standalone";

            string ver = version > 0 ? version.ToString() : "latest";
            return $"{LocalRoot}/{platform}/{ver}/{name}";
        }

        /// <summary>
        /// 构建 manifest（依赖表 ABDT）的路径。
        /// </summary>
        public virtual string GetManifestUrl(int version)
        {
            string ver = version > 0 ? version.ToString() : "latest";
            return $"{LocalRoot}/manifest_{ver}.abdt";
        }
    }
}
