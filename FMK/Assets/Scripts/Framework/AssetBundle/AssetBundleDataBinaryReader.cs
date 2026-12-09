using System;
using System.Collections.Generic;
using System.IO;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// 二进制 ABDT 格式读取器。
    /// 文件布局：[ABDT 4B][version 4B][count 4B][entry count * (hash 4B + depCount 4B + depCount * depHash 4B)]
    /// </summary>
    public class AssetBundleDataBinaryReader : AssetBundleDataReader
    {
        private readonly byte[] _data;

        public AssetBundleDataBinaryReader(byte[] data)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
        }

        public override Dictionary<uint, uint[]> Read()
        {
            _deps.Clear();

            if (_data.Length < 12)
            {
                return null;
            }

            using (var ms = new MemoryStream(_data))
            using (var br = new BinaryReader(ms))
            {
                uint magic = br.ReadUInt32();
                if (magic != MagicABDT)
                {
                    // 魔数不匹配——文件不是合法 ABDT，返回 null。
                    return null;
                }

                int version = br.ReadInt32();
                int count = br.ReadInt32();

                for (int i = 0; i < count; i++)
                {
                    uint bundleHash = br.ReadUInt32();
                    int depCount = br.ReadInt32();
                    uint[] deps = new uint[depCount];
                    for (int j = 0; j < depCount; j++)
                    {
                        deps[j] = br.ReadUInt32();
                    }
                    _deps[bundleHash] = deps;
                }
            }

            return _deps;
        }
    }
}
