using System.Collections.Generic;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// Bundle 依赖关系表的抽象读取器。
    /// 反编译工程里有一个固定的二进制格式 ABDT（AssetBundle Dependency Table）：
    ///   4 字节魔数 "ABDT"
    ///   4 字节版本
    ///   4 字节 bundle 数量 N
    ///   对每个 bundle：4 字节 hash + 4 字节 dep 数量 M + M * 4 字节 dep hash
    /// AssetBundleDataBinaryReader 实现这个格式；未来如果有 JSON/XML 版本可以再派生子类。
    /// </summary>
    public abstract class AssetBundleDataReader
    {
        /// <summary>ABDT 魔数 ASCII 码 'A' 'B' 'D' 'T' → 0x54444241（小端读取）。</summary>
        public const uint MagicABDT = 0x54444241;

        /// <summary>依赖关系表：key = bundle hash，value = 该 bundle 依赖的所有 bundle hash 数组。</summary>
        protected Dictionary<uint, uint[]> _deps = new Dictionary<uint, uint[]>();

        /// <summary>解析完成后，返回依赖表。未解析或解析失败返回 null。</summary>
        public abstract Dictionary<uint, uint[]> Read();

        /// <summary>查询某个 bundle 的直接依赖。无依赖返回空数组；不存在返回 null。</summary>
        public uint[] GetDeps(uint bundleHash)
        {
            if (_deps != null && _deps.TryGetValue(bundleHash, out var arr)) return arr;
            return null;
        }
    }
}
