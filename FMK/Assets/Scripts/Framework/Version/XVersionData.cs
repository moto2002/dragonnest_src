using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using UnityEngine;

namespace NewFramework.Version
{
    /// <summary>
    /// AssetBundle 加载级别。
    /// 对应反编译工程 XUpdater.AssetLevel（Memory / Image / Disk）。
    /// </summary>
    public enum AssetLevel
    {
        /// <summary>Bundle 常驻内存不卸载（核心资源）。</summary>
        Memory,

        /// <summary>Bundle 解压到内存图像（iOS 专有优化路径）。</summary>
        Image,

        /// <summary>Bundle 按需从磁盘加载/卸载（默认）。</summary>
        Disk,
    }

    /// <summary>
    /// manifest 里的目标平台标记。对应原版 XUpdater.BuildTarget（数值必须一致，XML 里存的就是这个值）。
    /// </summary>
    public enum BuildTarget
    {
        Unknown = 0,
        IOS = 1,
        Android = 2,
        Standalone = 3,
    }

    /// <summary>
    /// 版本表：manifest 解析后的内存结构（B4：原版真格式）。
    ///
    /// 原版 manifest 的字节布局（server 端 manifest.{ver}.assetbundle 内的 TextAsset）：
    ///   [0, 16)     ：MD5 摘要的 16 个原始字节（BitConverter.ToString 后与后段 MD5 对比）
    ///   [16, end)   ：XmlSerializer 序列化的 &lt;XVersionData&gt; XML
    ///
    /// 本地落盘（persistentDataPath/update/manifest.asset）：XML 字节整体 XOR 153，无 MD5 头。
    ///
    /// 版本号不单独存字段，由 _majorVersion / Build_Version / Minor_Version / rc_* 拼出，
    /// 与原版 XVersionData.ToString() 完全一致。
    /// </summary>
    public sealed class XVersionData
    {
        // 原版正则：^(\\d+).(\\d+).(\\d+)(.(\\d+)p(\\d+))?\\b（点未转义，保持原样）
        private static readonly Regex VersionPattern =
            new Regex(@"^(\d+).(\d+).(\d+)(.(\d+)p(\d+))?\b");

        private uint _majorVersion = XUpdater.MajorVersion;

        // —— 原版 XVersionData 字段（XML 元素名必须一致）——
        public uint Build_Version;
        public uint Minor_Version;
        public uint rc_Build_Version;
        public uint rc_Minor_Version;

        /// <summary>原版 MD5_Size：做初次缓存判断时只校验文件头部这么多字节（默认 1MB）。</summary>
        public int MD5_Size = 1048576;

        public BuildTarget Target_Platform;

        /// <summary>Bundle hash → XBundleData（原版是 List 线性遍历，这里用字典 O(1) 查找）。</summary>
        public Dictionary<uint, XBundleData> Bundles = new Dictionary<uint, XBundleData>();

        /// <summary>原版 Res[]：需要预加载的资源描述。</summary>
        public List<XResPackage> Res = new List<XResPackage>();

        /// <summary>原版 AB[] / Scene[] / FMOD[]：需要下载的 meta 压缩包。</summary>
        public List<XMetaResPackage> AB = new List<XMetaResPackage>();
        public List<XMetaResPackage> Scene = new List<XMetaResPackage>();
        public List<XMetaResPackage> FMOD = new List<XMetaResPackage>();

        /// <summary>是否有 RC 版本段（x.y.z.apb）。</summary>
        public bool HasRCVersion => rc_Build_Version > 0u || rc_Minor_Version > 0u;

        /// <summary>原版 IsNewly：Build/Minor 均为 0。</summary>
        public bool IsNewly => Build_Version == 0u && Minor_Version == 0u;

        /// <summary>
        /// 版本号字符串，读写都经版本分量。读：正则拆成 major/build/minor/rc；写：按原版 ToString 拼回。
        /// </summary>
        public string Version
        {
            get => HasRCVersion
                ? string.Format("{0}.{1}.{2}.{3}p{4}", _majorVersion, Build_Version, Minor_Version, rc_Build_Version, rc_Minor_Version)
                : string.Format("{0}.{1}.{2}", _majorVersion, Build_Version, Minor_Version);
            set => ParseVersionString(value);
        }

        public XVersionData() { }

        /// <summary>原版构造：从另一个 XVersionData 复制。</summary>
        public XVersionData(XVersionData other)
        {
            VersionCopy(other);
        }

        // ============================================================
        //  manifest 解析 / 序列化（B4）
        // ============================================================

        /// <summary>
        /// 解析 server manifest：校验前 md5Length 字节的 MD5 头，再反序列化后段 XML。
        /// 对应原版 XUpdater.LoadVersion(byte[])。
        /// </summary>
        public static XVersionData LoadManifest(byte[] data, int md5Length, out string error)
        {
            error = null;
            if (data == null || data.Length <= md5Length)
            {
                error = "manifest 长度不足（需 > " + md5Length + " 字节）";
                return null;
            }

            string header = BitConverter.ToString(data, 0, md5Length);
            string actual;
            using (var md5 = MD5.Create())
            {
                actual = BitConverter.ToString(md5.ComputeHash(data, md5Length, data.Length - md5Length));
            }

            if (!string.Equals(header, actual, StringComparison.OrdinalIgnoreCase))
            {
                error = "manifest MD5 头校验失败: header=" + header + " actual=" + actual;
                return null;
            }

            return ParseXml(data, md5Length, data.Length - md5Length, out error);
        }

        /// <summary>把一段完整 XML 字节反序列化成 XVersionData（用于 JSON/测试等无 MD5 头的场景）。</summary>
        public static XVersionData ParseXml(byte[] xml, out string error)
        {
            if (xml == null || xml.Length == 0)
            {
                error = "manifest XML 为空";
                return null;
            }
            return ParseXml(xml, 0, xml.Length, out error);
        }

        private static XVersionData ParseXml(byte[] buffer, int offset, int count, out string error)
        {
            error = null;
            try
            {
                using (var ms = new MemoryStream(buffer, offset, count))
                {
                    var serializer = new XmlSerializer(typeof(ManifestXml));
                    var xml = serializer.Deserialize(ms) as ManifestXml;
                    if (xml == null)
                    {
                        error = "manifest XML 反序列化结果为空";
                        return null;
                    }
                    return FromXml(xml);
                }
            }
            catch (Exception ex)
            {
                error = "manifest XML 解析异常: " + ex.Message;
                return null;
            }
        }

        /// <summary>
        /// 序列化为原版 XML 字节（不含 MD5 头）。调用方按需再做 XCryptography(^153) 落盘。
        /// 对应原版 LogNewVersion 里的 XmlSerializer.Serialize。
        /// </summary>
        public byte[] ToXmlBytes()
        {
            var xml = new ManifestXml
            {
                Build_Version = Build_Version,
                Minor_Version = Minor_Version,
                rc_Build_Version = rc_Build_Version,
                rc_Minor_Version = rc_Minor_Version,
                MD5_Size = MD5_Size > 0 ? (uint)MD5_Size : 0u,
                Target_Platform = (int)Target_Platform,
            };

            foreach (var b in Bundles.Values)
            {
                if (b == null) continue;
                xml.Bundles.Add(new BundleXml
                {
                    Name = b.Name,
                    MD5 = b.MD5,
                    Size = (uint)b.Size,
                    Level = b.Level,
                    deps = b.deps,
                });
            }

            for (int i = 0; i < Res.Count; i++)
            {
                var r = Res[i];
                if (r == null) continue;
                xml.Res.Add(new ResPackageXml { location = r.location, type = r.type, bundle = r.bundle, rtype = r.rtype });
            }

            AddMeta(xml.AB, AB);
            AddMeta(xml.Scene, Scene);
            AddMeta(xml.FMOD, FMOD);

            var serializer = new XmlSerializer(typeof(ManifestXml));
            var ns = new XmlSerializerNamespaces();
            ns.Add(string.Empty, string.Empty); // 去掉 xsi/xsd 命名空间，与原版落盘一致
            using (var ms = new MemoryStream())
            {
                serializer.Serialize(ms, xml, ns);
                return ms.ToArray();
            }
        }

        private static void AddMeta(List<MetaPackageXml> target, List<XMetaResPackage> source)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                var m = source[i];
                if (m == null) continue;
                target.Add(new MetaPackageXml
                {
                    download = m.download,
                    buildinpath = m.buildinpath,
                    bundle = m.bundle,
                    Size = (uint)m.Size,
                });
            }
        }

        private static XVersionData FromXml(ManifestXml xml)
        {
            var data = new XVersionData();
            data.Build_Version = xml.Build_Version;
            data.Minor_Version = xml.Minor_Version;
            data.rc_Build_Version = xml.rc_Build_Version;
            data.rc_Minor_Version = xml.rc_Minor_Version;
            if (xml.MD5_Size > 0u) data.MD5_Size = (int)Math.Min(xml.MD5_Size, (uint)int.MaxValue);
            data.Target_Platform = (BuildTarget)xml.Target_Platform;

            if (xml.Bundles != null)
            {
                for (int i = 0; i < xml.Bundles.Count; i++)
                {
                    var b = xml.Bundles[i];
                    if (b == null || string.IsNullOrEmpty(b.Name)) continue;
                    var bd = new XBundleData
                    {
                        Name = b.Name,
                        MD5 = b.MD5 ?? string.Empty,
                        Size = b.Size,
                        Level = b.Level,
                        deps = b.deps,
                    };
                    data.Bundles[NewFramework.Core.HashUtil.Hash(bd.Name)] = bd;
                }
            }

            if (xml.Res != null)
            {
                for (int i = 0; i < xml.Res.Count; i++)
                {
                    var r = xml.Res[i];
                    if (r == null) continue;
                    data.Res.Add(new XResPackage { location = r.location, type = r.type, bundle = r.bundle, rtype = r.rtype });
                }
            }

            CopyMeta(data.AB, xml.AB);
            CopyMeta(data.Scene, xml.Scene);
            CopyMeta(data.FMOD, xml.FMOD);
            return data;
        }

        private static void CopyMeta(List<XMetaResPackage> target, List<MetaPackageXml> source)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                var m = source[i];
                if (m == null) continue;
                target.Add(new XMetaResPackage
                {
                    download = m.download,
                    buildinpath = m.buildinpath,
                    bundle = m.bundle,
                    Size = m.Size,
                });
            }
        }

        // ============================================================
        //  本地 manifest（XOR 153，无 MD5 头）
        // ============================================================

        /// <summary>
        /// 读本地 manifest：XOR 153 解密 → XML 反序列化。对应原版 XUpdater.FetchBuildOut。
        /// 文件不存在 / 解析失败返回 null（调用方回退到 buildin）。
        /// </summary>
        public static XVersionData LoadLocal(string localPath)
        {
            try
            {
                if (!File.Exists(localPath)) return null;

                byte[] bytes = File.ReadAllBytes(localPath);
                for (int i = 0; i < bytes.Length; i++) bytes[i] ^= 153;

                string error;
                var data = ParseXml(bytes, out error);
                if (data == null)
                {
                    // 损坏 / 旧格式（例如早期 JSON 版）缓存：删掉，避免每次启动重复报错
                    try { File.Delete(localPath); } catch { }
                    Debug.LogWarning("[XVersionData] LoadLocal fail（已删除损坏缓存）: " + error);
                }
                return data;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XVersionData] LoadLocal 异常: " + ex.Message);
                return null;
            }
        }

        // ============================================================
        //  原版 XVersionData 方法
        // ============================================================

        /// <summary>原版 VersionCopy(other)。</summary>
        public void VersionCopy(XVersionData other)
        {
            if (other == null)
            {
                Build_Version = 0u;
                Minor_Version = 0u;
                rc_Build_Version = 0u;
                rc_Minor_Version = 0u;
                return;
            }

            _majorVersion = other._majorVersion;
            Build_Version = other.Build_Version;
            Minor_Version = other.Minor_Version;
            rc_Build_Version = other.rc_Build_Version;
            rc_Minor_Version = other.rc_Minor_Version;
            MD5_Size = other.MD5_Size;
            Target_Platform = other.Target_Platform;

            Bundles.Clear();
            foreach (var b in other.Bundles.Values)
            {
                if (b == null) continue;
                Bundles[NewFramework.Core.HashUtil.Hash(b.Name)] = new XBundleData(b);
            }

            Res = new List<XResPackage>(other.Res);
            AB = new List<XMetaResPackage>(other.AB);
            Scene = new List<XMetaResPackage>(other.Scene);
            FMOD = new List<XMetaResPackage>(other.FMOD);
        }

        /// <summary>原版 Convert2Version(versionString)：解析版本号，格式不对返回 null。</summary>
        public static XVersionData Convert2Version(string versionText)
        {
            if (string.IsNullOrEmpty(versionText)) return null;

            var match = VersionPattern.Match(versionText.Trim());
            if (!match.Success) return null;

            var data = new XVersionData(uint.Parse(match.Groups[1].Value))
            {
                Build_Version = uint.Parse(match.Groups[2].Value),
                Minor_Version = uint.Parse(match.Groups[3].Value),
            };
            if (!string.IsNullOrEmpty(match.Groups[4].Value))
            {
                data.rc_Build_Version = uint.Parse(match.Groups[5].Value);
                data.rc_Minor_Version = uint.Parse(match.Groups[6].Value);
            }
            return data;
        }

        private XVersionData(uint major)
        {
            _majorVersion = major;
        }

        public override string ToString() => Version;

        /// <summary>原版 CompareTo：逐级比较 major → build → minor → rcBuild → rcMinor。</summary>
        public int CompareTo(XVersionData other)
        {
            if (other == null) return 1;
            if (_majorVersion != other._majorVersion) return (int)(_majorVersion - other._majorVersion);
            if (Build_Version != other.Build_Version) return (int)(Build_Version - other.Build_Version);
            if (Minor_Version != other.Minor_Version) return (int)(Minor_Version - other.Minor_Version);
            if (rc_Build_Version != other.rc_Build_Version) return (int)(rc_Build_Version - other.rc_Build_Version);
            if (rc_Minor_Version == other.rc_Minor_Version) return 0;
            return (int)(rc_Minor_Version - other.rc_Minor_Version);
        }

        /// <summary>原版 CanUpdated：主版本 + Build 相同，且 Minor 不同（非 RC）或 RC Build 相同。</summary>
        public bool CanUpdated(XVersionData other)
        {
            if (other == null) return false;
            if (_majorVersion != other._majorVersion || Build_Version != other.Build_Version) return false;

            if (Minor_Version != other.Minor_Version)
                return !HasRCVersion && !other.HasRCVersion;

            if (rc_Build_Version == other.rc_Build_Version) return true;
            return false;
        }

        /// <summary>原版 NeedDownload(bundleName)：server 里该 bundle 版本高于当前版本。</summary>
        public bool NeedDownload(string bundleName)
        {
            var bd = GetSpecificBundle(bundleName);
            return bd != null && !string.IsNullOrEmpty(bd.MD5);
        }

        /// <summary>原版 GetSpecificBundle：按名字取 bundle。</summary>
        public XBundleData GetSpecificBundle(string bundleName) => FindBundle(bundleName);

        private void ParseVersionString(string value)
        {
            Build_Version = 0u;
            Minor_Version = 0u;
            rc_Build_Version = 0u;
            rc_Minor_Version = 0u;

            if (string.IsNullOrEmpty(value)) return;
            var match = VersionPattern.Match(value.Trim());
            if (!match.Success) return;

            _majorVersion = uint.Parse(match.Groups[1].Value);
            Build_Version = uint.Parse(match.Groups[2].Value);
            Minor_Version = uint.Parse(match.Groups[3].Value);
            if (!string.IsNullOrEmpty(match.Groups[4].Value))
            {
                rc_Build_Version = uint.Parse(match.Groups[5].Value);
                rc_Minor_Version = uint.Parse(match.Groups[6].Value);
            }
        }

        // ============================================================
        //  查询工具
        // ============================================================

        /// <summary>按 bundle 名字查找，找不到返回 null。</summary>
        public XBundleData FindBundle(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Bundles.TryGetValue(NewFramework.Core.HashUtil.Hash(name), out var bd);
            return bd;
        }

        /// <summary>返回所有 bundle 的快照。</summary>
        public IEnumerable<XBundleData> AllBundles() => Bundles.Values;

        /// <summary>bundle 总数。</summary>
        public int Count => Bundles.Count;

        /// <summary>清空 bundle 表（热更完成释放内存前调用）。</summary>
        public void Clear()
        {
            Bundles.Clear();
            Res.Clear();
            AB.Clear();
            Scene.Clear();
            FMOD.Clear();
        }

        /// <summary>计算相对 client 需要下载的 bundle 列表（新增 / MD5 变化）。</summary>
        public List<XBundleData> ComputeUpdateList(XVersionData client)
        {
            var list = new List<XBundleData>();
            foreach (var b in Bundles.Values)
            {
                var local = client?.FindBundle(b.Name);
                if (local == null || !string.Equals(local.MD5, b.MD5, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(b);
                }
            }
            return list;
        }

        /// <summary>Unity RuntimePlatform → manifest 里的 BuildTarget。编辑器返回 Unknown（不做平台校验）。</summary>
        public static BuildTarget ToBuildTarget(RuntimePlatform platform)
        {
            switch (platform)
            {
                case RuntimePlatform.IPhonePlayer: return BuildTarget.IOS;
                case RuntimePlatform.Android: return BuildTarget.Android;
                case RuntimePlatform.WindowsPlayer:
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.LinuxPlayer: return BuildTarget.Standalone;
                default: return BuildTarget.Unknown;
            }
        }

        // ============================================================
        //  XML 映射模型（元素名与原版 XmlSerializer 产物 1:1）
        // ============================================================

        [XmlRoot("XVersionData")]
        public sealed class ManifestXml
        {
            public uint Build_Version;
            public uint Minor_Version;
            public uint rc_Build_Version;
            public uint rc_Minor_Version;
            public uint MD5_Size;
            public int Target_Platform;

            [XmlArray("Bundles"), XmlArrayItem("XBundleData")]
            public List<BundleXml> Bundles = new List<BundleXml>();

            [XmlArray("Res"), XmlArrayItem("XResPackage")]
            public List<ResPackageXml> Res = new List<ResPackageXml>();

            [XmlArray("AB"), XmlArrayItem("XMetaResPackage")]
            public List<MetaPackageXml> AB = new List<MetaPackageXml>();

            [XmlArray("Scene"), XmlArrayItem("XMetaResPackage")]
            public List<MetaPackageXml> Scene = new List<MetaPackageXml>();

            [XmlArray("FMOD"), XmlArrayItem("XMetaResPackage")]
            public List<MetaPackageXml> FMOD = new List<MetaPackageXml>();
        }

        public sealed class BundleXml
        {
            public string Name;
            public string MD5;
            public uint Size;
            public int Level;
            public string[] deps;
        }

        public sealed class ResPackageXml
        {
            public string location;
            public string type;
            public string bundle;
            public int rtype;
        }

        public sealed class MetaPackageXml
        {
            public string download;
            public string buildinpath;
            public string bundle;
            public uint Size;
        }
    }
}
