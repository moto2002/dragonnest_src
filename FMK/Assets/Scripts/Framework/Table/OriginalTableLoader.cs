using System;
using System.IO;
using UnityEngine;

namespace NewFramework.Table
{
    /// <summary>
    /// 真实配置表加载入口：从 StreamingAssets/Tables/&lt;表名&gt;.bytes 读取
    /// 原版 CVSReader 生成的二进制表（由 tools/extract_original_tables.py 导出）。
    /// </summary>
    public static class OriginalTableLoader
    {
        public const string SubDirectory = "Tables";
        public const string Extension = ".bytes";

        /// <summary>真实表根目录。</summary>
        public static string Root => Path.Combine(Application.streamingAssetsPath, SubDirectory);

        public static string GetPath(string tableName)
        {
            return Path.Combine(Root, tableName + Extension);
        }

        public static bool Exists(string tableName)
        {
            return File.Exists(GetPath(tableName));
        }

        /// <summary>
        /// 加载真实表。失败时返回 false，table 保持为空，error 给出原因。
        /// </summary>
        public static bool TryLoad(string tableName, CVSReader table, out int rows, out string error)
        {
            rows = 0;
            if (table == null)
            {
                error = "表实例为空";
                return false;
            }
            if (!table.SupportsOriginalBinary)
            {
                error = table.GetType().Name + " 未实现原版二进制读取";
                return false;
            }

            string path = GetPath(tableName);
            if (!File.Exists(path))
            {
                error = "缺少表文件: " + path;
                return false;
            }

            try
            {
                byte[] data = File.ReadAllBytes(path);
                using (var stream = new MemoryStream(data))
                using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8))
                {
                    table.BinaryDeserializeOriginal(reader);
                    long remain = stream.Length - stream.Position;
                    if (remain != 0)
                    {
                        table.ClearData();
                        error = "格式不匹配: 解析后剩余 " + remain + " 字节";
                        return false;
                    }
                }
                rows = TableRowCount(table);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                table.ClearData();
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        /// <summary>反射读取 CVSReader&lt;TRow&gt;.Table.Count，供日志/测试观测。</summary>
        public static int TableRowCount(CVSReader table)
        {
            if (table == null) return 0;
            var field = table.GetType().GetField("Table");
            var list = field != null ? field.GetValue(table) as System.Collections.ICollection : null;
            return list != null ? list.Count : 0;
        }
    }
}
