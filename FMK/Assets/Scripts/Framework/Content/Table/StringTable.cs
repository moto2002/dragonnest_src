using System;
using System.Collections.Generic;
using System.IO;

namespace NewFramework.Table
{
    /// <summary>
    /// 字符串本地化表（原 XStringTable 中的 StringTable Reader）。
    /// 按 Enum 字符串 key 查找 Text，使用 Dictionary 加速。
    /// </summary>
    public class StringTable : CVSReader
    {
        public class RowData
        {
            public string Enum;
            public string Text;
            public string Lang;
        }

        public List<RowData> Table = new List<RowData>();
        private readonly Dictionary<string, RowData> _index = new Dictionary<string, RowData>();

        /// <summary>按 Enum key 查找，找不到返回 null。</summary>
        public RowData GetByEnum(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            _index.TryGetValue(key, out var v);
            return v;
        }

        /// <summary>按 Enum key 取 Text。找不到返回 fallback。</summary>
        public string GetString(string key)
        {
            var row = GetByEnum(key);
            if (row != null) return row.Text;
            if (key != "UNKNOWN_TARGET")
            {
                string fallback = GetString("UNKNOWN_TARGET");
                if (fallback != null) return fallback + " " + key;
            }
            return $"UNKNOWN_TARGET not found in StringTable (key={key})";
        }

        protected override void OnClear()
        {
            Table.Clear();
            _index.Clear();
        }

        protected override bool OnHeaderLine(string[] Fields)
        {
            string[] colHeaders = { "Enum", "Text", "Lang" };
            return MapColHeader(colHeaders, Fields);
        }

        protected override bool OnRow(string[] Fields)
        {
            var row = new RowData();
            if (!Parse(Fields[ColMap[0]], ref row.Enum)) return false;
            if (!Parse(Fields[ColMap[1]], ref row.Text)) return false;
            if (!Parse(Fields[ColMap[2]], ref row.Lang)) return false;

            Table.Add(row);
            if (!string.IsNullOrEmpty(row.Enum))
                _index[row.Enum] = row;

            return true;
        }

        protected override bool OnCommentLine(string[] Fields) => true;

        public override void BinarySerialize(BinaryWriter writer)
        {
            writer.Write(Table.Count);
            foreach (var r in Table)
            {
                StringP.Write(writer, r.Enum);
                StringP.Write(writer, r.Text);
                StringP.Write(writer, r.Lang);
            }
        }

        public override void BinaryDeserialize(BinaryReader reader)
        {
            OnClear();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                var row = new RowData();
                StringP.Read(reader, ref row.Enum);
                StringP.Read(reader, ref row.Text);
                StringP.Read(reader, ref row.Lang);
                Table.Add(row);
                if (!string.IsNullOrEmpty(row.Enum))
                    _index[row.Enum] = row;
            }
        }
    }
}
