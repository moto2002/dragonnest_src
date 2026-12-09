using UnityEngine;

namespace NewFramework.Version
{
    public class XResPackage
    {
        public string location;
        public string bundle;
        public string type;
        public int rtype;

        public System.Type ResolveUnityType()
        {
            if (string.IsNullOrEmpty(type)) return typeof(UnityEngine.Object);
            var t = System.Type.GetType(type) ?? System.Type.GetType("UnityEngine." + type + ",UnityEngine");
            return t ?? typeof(UnityEngine.Object);
        }
    }

    public class XBundleData
    {
        public string Name;
        public string MD5;
        public ulong Size;
        public int Level = (int)AssetLevel.Disk;
        public string[] deps;

        /// <summary>大写别名，与原 BundleData 兼容。</summary>
        public string[] Deps { get => deps; set => deps = value; }

        public XBundleData() { }
        public XBundleData(XBundleData other)
        {
            Name = other.Name;
            MD5 = other.MD5;
            Size = other.Size;
            Level = other.Level;
            if (other.deps != null) deps = (string[])other.deps.Clone();
        }
    }

    public class XMetaResPackage
    {
        public string bundle;
        public string download;

        /// <summary>原版字段：内置包在 StreamingAssets 下的路径（可空）。</summary>
        public string buildinpath;

        public ulong Size;
    }

    // AssetLevel 定义在 XVersionData.cs，不要重复定义
}
