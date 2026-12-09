using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NewFramework.Core;

namespace NewFramework.Version
{
    /// <summary>
    /// manifest 解析器 + 运行时版本参数容器。
    ///
    /// 历史说明：早期这里用协程自行下载 manifest 并驱动 GameUpdater 状态机；
    /// B3 起下载/状态机统一由 XUpdater + XVersion 承担，本类只保留：
    ///   1. Parse(json) —— 开发期 JSON manifest 降级解析
    ///   2. Mode / TargetVersion / ManifestUrlOverride —— 供 XUpdater/XVersion 读取
    /// </summary>
    public sealed class VersionChecker
    {
        /// <summary>单例实例（给 XUpdater.Instance 访问）。</summary>
        private static readonly Lazy<VersionChecker> _instance = new Lazy<VersionChecker>(() => new VersionChecker());
        public static VersionChecker Instance => _instance.Value;

        private LaunchMode _launchMode = LaunchMode.Live;
        private string _targetVersion = "0.0.1";

        // —— 运行时注入（Unity 侧在 Bootstrap.Awake 里赋值）——

        /// <summary>
        /// 覆盖 manifest 下载 URL（调试/本地测试用）。
        /// 设置后 VersionChecker 不再用 Caching.GetManifestUrl 拼接，直接用这个。
        /// 例如："file://C:/.../StreamingAssets/manifest.1.0.0.assetbundle"
        /// </summary>
        public string ManifestUrlOverride { get; set; }

        /// <summary>静态别名，兼容 XUpdater.VersionChecker.ManifestUrlOverride 静态调用。</summary>
        public static string ManifestUrlOverrideStatic
        {
            get => Instance.ManifestUrlOverride;
            set { Instance.ManifestUrlOverride = value; }
        }

        /// <summary>启动模式。</summary>
        public LaunchMode Mode
        {
            get => _launchMode;
            set => _launchMode = value;
        }

        /// <summary>目标版本号，原版由 XUpdater.TargetVersion 提供。</summary>
        public string TargetVersion
        {
            get => _targetVersion;
            set => _targetVersion = value ?? "0.0.1";
        }

        // ============================================================
        //  纯逻辑 Parse —— 无 Unity 依赖，任何环境复用
        // ============================================================

        /// <summary>把 manifest JSON 解析成 XVersionData。</summary>
        public XVersionData Parse(string json)
        {
            var data = new XVersionData();
            if (string.IsNullOrWhiteSpace(json)) return data;

            try
            {
                var root = JObject.Parse(json);

                if (root["version"] is JToken ver)
                    data.Version = ver.ToString();

                if (root["bundles"] is JArray bundles)
                {
                    foreach (var b in bundles)
                    {
                        var bd = new XBundleData
                        {
                            Name = b["name"]?.ToString() ?? string.Empty,
                            MD5  = b["md5"] ?.ToString() ?? string.Empty,
                            Size = (ulong)(b["size"]?.ToObject<long>() ?? 0),
                        };

                        // Level（原版有）：memory / image / disk → 存 int 值
                        if (b["level"]?.ToString() is string lv && Enum.TryParse<AssetLevel>(lv, true, out var parsedLevel))
                            bd.Level = (int)parsedLevel;

                        // Deps（原版没有，现代 Unity AB 自动管理；兼容写法）
                        if (b["deps"] is JArray deps)
                        {
                            var list = new List<string>();
                            foreach (var dep in deps)
                                list.Add(dep.ToString());
                            bd.deps = list.ToArray();
                        }

                        if (!string.IsNullOrEmpty(bd.Name))
                        {
                            uint hash = HashUtil.Hash(bd.Name);
                            data.Bundles[hash] = bd;
                        }
                    }
                }
            }
            catch (Newtonsoft.Json.JsonException ex)
            {
                GameDebug.singleton.Error("[VersionChecker] Parse failed: ", ex.Message);
            }

            return data;
        }
    }
}
