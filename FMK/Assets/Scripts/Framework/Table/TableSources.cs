using System;
using System.IO;
using NewFramework.AssetBundle;

namespace NewFramework.Table
{
    /// <summary>
    /// bundle 链表源（生产）：桥 XResourceLoaderMgr.ReadText。P5-2 同款过渡 Adapter——
    /// 调用方迁移完成后可换 IResourceModule 文本读取。
    /// P6-3c：从 ITableSource.cs 拆出留 Runtime 侧（桥依赖 NewFramework.AssetBundle，
    /// 不随接口下沉进 NewFramework.Data），类名/成员不变，调用方零改动。
    /// </summary>
    public sealed class BundleTableSource : ITableSource
    {
        /// <summary>测试/假后端注入点（null = 真门面）。</summary>
        internal Func<string, MemoryStream, bool> ReadOverride;

        public bool ReadText(string location, MemoryStream stream)
        {
            if (ReadOverride != null) return ReadOverride(location, stream);
            return XResourceLoaderMgr.ReadText(location, stream);
        }
    }

    /// <summary>
    /// 表源静态门面（P5-3 过渡）：TableAsyncLoader 等既有调用方的默认来源；
    /// 内容层表管线迁移（P6 组合根）完成后退役。
    /// P6-3c：随 BundleTableSource 留 Runtime 侧（懒创建引用 Runtime 实现）。
    /// </summary>
    public static class TableSources
    {
        private static ITableSource _bundle;

        /// <summary>bundle 链表源（默认生产来源）。</summary>
        public static ITableSource Bundle
        {
            get { return _bundle ?? (_bundle = new BundleTableSource()); }
        }

        /// <summary>替换 bundle 表源（测试/组合根注入用）。</summary>
        public static void SetBundle(ITableSource source)
        {
            _bundle = source;
        }
    }
}
