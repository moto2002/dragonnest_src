using System;

namespace NewFramework.Table
{
    /// <summary>
    /// 列头别名：当配置表列名与 RowData 字段名不一致时标注。
    /// 例：原版 XNpcInfo 的列头是 "NPCID"，字段是 "ID"。
    ///
    /// 用法：
    ///   [Column("NPCID")] public uint ID;
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
    public sealed class ColumnAttribute : Attribute
    {
        public string Name { get; }

        public ColumnAttribute(string name)
        {
            Name = name;
        }
    }
}
