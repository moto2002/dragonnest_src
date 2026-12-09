using System;
using System.Collections.Generic;
using System.IO;

namespace NewFramework.Table
{
    /// <summary>
    /// 表数据源抽象（P5-3）：谁提供表文本字节流。生产走 bundle 链（XResourceLoaderMgr.ReadText：
    /// 热更 bundle → Resources → 磁盘），测试/离线走内存源；解码（CVSReader 列定义）与来源解耦。
    /// P6-3c 接口下沉：随表数据层（本目录）迁入 NewFramework.Data 程序集；
    /// 生产实现 BundleTableSource 与门面 TableSources 留在 Runtime 侧（Framework/Table/TableSources.cs）。
    /// </summary>
    public interface ITableSource
    {
        /// <summary>同步读取表文本（成功 true 且内容写入 stream；未命中/失败 false）。</summary>
        bool ReadText(string location, MemoryStream stream);
    }

    /// <summary>
    /// 内存表源（P5-3）：测试/离线/编辑器注入用。key → 文本内容，可覆盖。
    /// </summary>
    public sealed class MemoryTableSource : ITableSource
    {
        private readonly Dictionary<string, string> _content = new Dictionary<string, string>();

        public void Add(string location, string content)
        {
            if (string.IsNullOrEmpty(location) || content == null) return;
            _content[location] = content;
        }

        public bool Remove(string location)
        {
            return location != null && _content.Remove(location);
        }

        public bool Exists(string location)
        {
            return location != null && _content.ContainsKey(location);
        }

        public bool ReadText(string location, MemoryStream stream)
        {
            string content;
            if (location == null || stream == null || !_content.TryGetValue(location, out content)) return false;
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(content);
            stream.Write(bytes, 0, bytes.Length);
            stream.Position = 0;
            return true;
        }
    }
}
