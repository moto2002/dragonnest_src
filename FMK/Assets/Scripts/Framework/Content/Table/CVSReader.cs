using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NewFramework.Table
{
    /// <summary>
    /// 表读取器抽象基类。模板方法模式：
    ///   OnHeaderLine(string[])   - 第一行，列头
    ///   OnRow(string[])          - 后续每一行，数据行
    ///   OnClear()                - 清空已有数据
    ///   OnCommentLine(string[])  - 第二行（原工程用于注释）
    ///   BinaryWriteRow / BinaryReadRow - 二进制序列化钩子（子类 override）
    /// </summary>
    public abstract class CVSReader
    {
        // ================== ValueParse 类型 ==================

        public abstract class ValueParse<T>
        {
            public abstract T Parse(string field);
            public abstract void Write(BinaryWriter stream, string data);
            public abstract void Read(BinaryReader stream, ref T value);
        }

        public sealed class UIntParse : ValueParse<uint>
        {
            public override uint Parse(string field)
            {
                if (string.IsNullOrEmpty(field)) return 0u;
                if (uint.TryParse(field, out var v)) return v;
                return 0u;
            }
            public override void Write(BinaryWriter stream, string data)
            {
                uint.TryParse(data, out var v);
                stream.Write(v);
            }
            public override void Read(BinaryReader stream, ref uint value) => value = stream.ReadUInt32();
        }

        public sealed class IntParse : ValueParse<int>
        {
            public override int Parse(string field)
            {
                if (string.IsNullOrEmpty(field)) return 0;
                if (int.TryParse(field, out var v)) return v;
                return 0;
            }
            public override void Write(BinaryWriter stream, string data)
            {
                int.TryParse(data, out var v);
                stream.Write(v);
            }
            public override void Read(BinaryReader stream, ref int value) => value = stream.ReadInt32();
        }

        public sealed class LongParse : ValueParse<long>
        {
            public override long Parse(string field)
            {
                if (string.IsNullOrEmpty(field)) return 0L;
                if (long.TryParse(field, out var v)) return v;
                return 0L;
            }
            public override void Write(BinaryWriter stream, string data)
            {
                long.TryParse(data, out var v);
                stream.Write(v);
            }
            public override void Read(BinaryReader stream, ref long value) => value = stream.ReadInt64();
        }

        public sealed class FloatParse : ValueParse<float>
        {
            public override float Parse(string field)
            {
                if (string.IsNullOrEmpty(field)) return 0f;
                if (float.TryParse(field, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v)) return v;
                return 0f;
            }
            public override void Write(BinaryWriter stream, string data)
            {
                float.TryParse(data, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v);
                stream.Write(v);
            }
            public override void Read(BinaryReader stream, ref float value) => value = stream.ReadSingle();
        }

        public sealed class DoubleParse : ValueParse<double>
        {
            public override double Parse(string field)
            {
                if (string.IsNullOrEmpty(field)) return 0.0;
                if (double.TryParse(field, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v)) return v;
                return 0.0;
            }
            public override void Write(BinaryWriter stream, string data)
            {
                double.TryParse(data, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v);
                stream.Write(v);
            }
            public override void Read(BinaryReader stream, ref double value) => value = stream.ReadDouble();
        }

        public sealed class StringParse : ValueParse<string>
        {
            public override string Parse(string field) => field ?? string.Empty;
            public override void Write(BinaryWriter stream, string data)
            {
                stream.Write(string.IsNullOrEmpty(data) ? "" : data);
            }
            public override void Read(BinaryReader stream, ref string value) => value = stream.ReadString();
        }

        public sealed class BoolParse : ValueParse<bool>
        {
            public override bool Parse(string field)
            {
                if (string.IsNullOrEmpty(field)) return false;
                return field == "true" || field == "TRUE" || field == "True" || field == "1";
            }
            public override void Write(BinaryWriter stream, string data)
            {
                bool v = Parse(data);
                stream.Write(v);
            }
            public override void Read(BinaryReader stream, ref bool value) => value = stream.ReadBoolean();
        }

        // ================== 静态实例 ==================

        protected static readonly UIntParse UIntP = new UIntParse();
        protected static readonly IntParse IntP = new IntParse();
        protected static readonly LongParse LongP = new LongParse();
        protected static readonly FloatParse FloatP = new FloatParse();
        protected static readonly DoubleParse DoubleP = new DoubleParse();
        protected static readonly StringParse StringP = new StringParse();
        protected static readonly BoolParse BoolP = new BoolParse();

        // ================== Seq 引用结构 ==================
        // 简化版：直接存值，不走 buffer pool

        public struct Seq2Ref<T>
        {
            public T V0;
            public T V1;

            /// <summary>按序号取值，与原版 Seq2Ref 的 this[key] 用法保持一致。</summary>
            public T this[int key]
            {
                get
                {
                    if (key == 0) return V0;
                    if (key == 1) return V1;
                    throw new IndexOutOfRangeException("Seq2Ref index: " + key);
                }
            }
        }

        public struct Seq3Ref<T>
        {
            public T V0;
            public T V1;
            public T V2;

            public T this[int key]
            {
                get
                {
                    if (key == 0) return V0;
                    if (key == 1) return V1;
                    if (key == 2) return V2;
                    throw new IndexOutOfRangeException("Seq3Ref index: " + key);
                }
            }
        }

        public struct Seq4Ref<T>
        {
            public T V0;
            public T V1;
            public T V2;
            public T V3;

            public T this[int key]
            {
                get
                {
                    if (key == 0) return V0;
                    if (key == 1) return V1;
                    if (key == 2) return V2;
                    if (key == 3) return V3;
                    throw new IndexOutOfRangeException("Seq4Ref index: " + key);
                }
            }
        }

        /// <summary>
        /// 二维序列列表。Items 为扁平存储，每 2 个元素为一组，
        /// 布局与原版 buffRef 一致：row[i, k] => Items[i * 2 + k]。
        /// </summary>
        public struct Seq2ListRef<T>
        {
            public T[] Items;

            public int Count => Items == null ? 0 : Items.Length / 2;

            public T this[int index, int key] => Items[index * 2 + key];
        }

        /// <summary>三维序列列表，Items 每 3 个元素为一组。</summary>
        public struct Seq3ListRef<T>
        {
            public T[] Items;

            public int Count => Items == null ? 0 : Items.Length / 3;

            public T this[int index, int key] => Items[index * 3 + key];
        }

        /// <summary>四维序列列表，Items 每 4 个元素为一组。</summary>
        public struct Seq4ListRef<T>
        {
            public T[] Items;

            public int Count => Items == null ? 0 : Items.Length / 4;

            public T this[int index, int key] => Items[index * 4 + key];
        }

        // ================== 实例字段 ==================

        public int lineno = -1;
        public int columnno = -1;

        protected List<int> ColMap = new List<int>();

        /// <summary>错误描述（行/列号）。</summary>
        public string error => $"line: {lineno} column: {columnno}";

        // ================== 模板方法 ==================

        protected abstract void OnClear();
        protected abstract bool OnHeaderLine(string[] fields);
        protected abstract bool OnRow(string[] fields);
        protected virtual bool OnCommentLine(string[] fields) => true;

        // ================== CSV 解析 ==================

        /// <summary>
        /// 解析一行文本，考虑引号包裹和 "" 转义。
        /// 分隔符默认是 tab（与原工程一致）。
        /// </summary>
        public static string[] SplitCsvLine(string line, char separator = '\t')
        {
            var result = new List<string>();
            var current = new StringBuilder();
            bool inQuote = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuote)
                {
                    if (c == '"')
                    {
                        // 检查 "" 转义
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            current.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuote = false;
                        }
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
                else
                {
                    if (c == '"')
                    {
                        inQuote = true;
                    }
                    else if (c == separator)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
            }
            result.Add(current.ToString());
            return result.ToArray();
        }

        /// <summary>从 CSV/Tab 文本流读取表。首行为 header，后续为数据行。</summary>
        public bool ReadFile(Stream stream)
        {
            lineno = 1;
            columnno = -1;
            OnClear();

            using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, leaveOpen: true))
            {
                string line;
                bool isFirstDataLine = true;
                while ((line = reader.ReadLine()) != null)
                {
                    // 去掉末尾 \r\n
                    line = line.TrimEnd('\r', '\n');
                    if (string.IsNullOrEmpty(line))
                    {
                        lineno++;
                        continue;
                    }

                    string[] fields = SplitCsvLine(line);

                    if (lineno == 1)
                    {
                        if (!OnHeaderLine(fields)) return false;
                    }
                    else if (isFirstDataLine && fields.Length > 0 && IsCommentLine(fields))
                    {
                        // 第二行如果看起来是注释行，跳过
                        OnCommentLine(fields);
                    }
                    else
                    {
                        isFirstDataLine = false;
                        if (!OnRow(fields)) return false;
                    }
                    lineno++;
                }
            }
            return true;
        }

        private static bool IsCommentLine(string[] fields)
        {
            if (fields.Length == 0) return true;
            // 原工程第二行是 "//comment" 风格
            string first = fields[0];
            return first.StartsWith("//") || first.StartsWith("#") || first.StartsWith(";");
        }

        // ================== 列映射 ==================

        protected bool MapColHeader(string[] colHeaders, string[] fields)
        {
            ColMap.Clear();
            for (int i = 0; i < colHeaders.Length; i++)
                ColMap.Add(-1);

            for (int i = 0; i < fields.Length; i++)
            {
                for (int j = 0; j < colHeaders.Length; j++)
                {
                    if (fields[i] == colHeaders[j])
                        ColMap[j] = i;
                }
            }

            for (int i = 0; i < colHeaders.Length; i++)
            {
                if (ColMap[i] == -1)
                {
                    lineno = 1;
                    columnno = i;
                    return false;
                }
            }
            return true;
        }

        // ================== Parse 辅助方法（基本类型） ==================

        protected bool Parse(string field, ref string t)
        {
            t = field ?? string.Empty;
            return true;
        }

        protected bool Parse(string field, ref bool t)
        {
            if (string.IsNullOrEmpty(field)) { t = false; return true; }
            t = field == "true" || field == "TRUE" || field == "True" || field == "1";
            if (field == "false" || field == "FALSE" || field == "False" || field == "0") t = false;
            return true;
        }

        protected bool Parse(string field, ref int t)
        {
            if (string.IsNullOrEmpty(field)) { t = 0; return true; }
            t = int.Parse(field, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        protected bool Parse(string field, ref uint t)
        {
            if (string.IsNullOrEmpty(field)) { t = 0; return true; }
            t = uint.Parse(field, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        protected bool Parse(string field, ref float t)
        {
            if (string.IsNullOrEmpty(field)) { t = 0f; return true; }
            t = float.Parse(field, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        protected bool Parse(string field, ref double t)
        {
            if (string.IsNullOrEmpty(field)) { t = 0.0; return true; }
            t = double.Parse(field, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        protected bool Parse(string field, ref long t)
        {
            if (string.IsNullOrEmpty(field)) { t = 0L; return true; }
            t = long.Parse(field, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        // ================== Parse 辅助方法（数组类型） ==================

        protected bool Parse(string field, ref string[] arr)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split('|');
            arr = new string[parts.Length];
            for (int i = 0; i < parts.Length; i++) arr[i] = parts[i];
            return true;
        }

        protected bool Parse(string field, ref int[] arr)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split('|');
            arr = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++) Parse(parts[i], ref arr[i]);
            return true;
        }

        protected bool Parse(string field, ref uint[] arr)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split('|');
            arr = new uint[parts.Length];
            for (int i = 0; i < parts.Length; i++) Parse(parts[i], ref arr[i]);
            return true;
        }

        protected bool Parse(string field, ref float[] arr)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split('|');
            arr = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++) Parse(parts[i], ref arr[i]);
            return true;
        }

        protected bool Parse(string field, ref double[] arr)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split('|');
            arr = new double[parts.Length];
            for (int i = 0; i < parts.Length; i++) Parse(parts[i], ref arr[i]);
            return true;
        }

        protected bool Parse(string field, ref bool[] arr)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split('|');
            arr = new bool[parts.Length];
            for (int i = 0; i < parts.Length; i++) Parse(parts[i], ref arr[i]);
            return true;
        }

        protected bool Parse(string field, ref long[] arr)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split('|');
            arr = new long[parts.Length];
            for (int i = 0; i < parts.Length; i++) Parse(parts[i], ref arr[i]);
            return true;
        }

        // ================== Parse 辅助方法（SeqRef） ==================

        private const char SeqSep = '=';
        private const char ListSep = '|';

        protected bool Parse<T>(string field, ref Seq2Ref<T> seq, ValueParse<T> parse)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split(SeqSep);
            seq.V0 = parts.Length > 0 ? parse.Parse(parts[0]) : default;
            seq.V1 = parts.Length > 1 ? parse.Parse(parts[1]) : default;
            return true;
        }

        protected bool Parse<T>(string field, ref Seq3Ref<T> seq, ValueParse<T> parse)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split(SeqSep);
            seq.V0 = parts.Length > 0 ? parse.Parse(parts[0]) : default;
            seq.V1 = parts.Length > 1 ? parse.Parse(parts[1]) : default;
            seq.V2 = parts.Length > 2 ? parse.Parse(parts[2]) : default;
            return true;
        }

        protected bool Parse<T>(string field, ref Seq4Ref<T> seq, ValueParse<T> parse)
        {
            if (string.IsNullOrEmpty(field)) return true;
            string[] parts = field.Split(SeqSep);
            seq.V0 = parts.Length > 0 ? parse.Parse(parts[0]) : default;
            seq.V1 = parts.Length > 1 ? parse.Parse(parts[1]) : default;
            seq.V2 = parts.Length > 2 ? parse.Parse(parts[2]) : default;
            seq.V3 = parts.Length > 3 ? parse.Parse(parts[3]) : default;
            return true;
        }

        protected bool Parse<T>(string field, ref Seq2ListRef<T> seq, ValueParse<T> parse)
        {
            if (string.IsNullOrEmpty(field)) { seq.Items = null; return true; }
            string[] items = field.Split(ListSep);
            var list = new List<T>(items.Length * 2);
            for (int i = 0; i < items.Length; i++)
            {
                string[] parts = items[i].Split(SeqSep);
                for (int k = 0; k < 2; k++)
                    list.Add(k < parts.Length ? parse.Parse(parts[k]) : default);
            }
            seq.Items = list.ToArray();
            return true;
        }

        protected bool Parse<T>(string field, ref Seq3ListRef<T> seq, ValueParse<T> parse)
        {
            if (string.IsNullOrEmpty(field)) { seq.Items = null; return true; }
            string[] items = field.Split(ListSep);
            var list = new List<T>(items.Length * 3);
            for (int i = 0; i < items.Length; i++)
            {
                string[] parts = items[i].Split(SeqSep);
                for (int k = 0; k < 3; k++)
                    list.Add(k < parts.Length ? parse.Parse(parts[k]) : default);
            }
            seq.Items = list.ToArray();
            return true;
        }

        protected bool Parse<T>(string field, ref Seq4ListRef<T> seq, ValueParse<T> parse)
        {
            if (string.IsNullOrEmpty(field)) { seq.Items = null; return true; }
            string[] items = field.Split(ListSep);
            var list = new List<T>(items.Length * 4);
            for (int i = 0; i < items.Length; i++)
            {
                string[] parts = items[i].Split(SeqSep);
                for (int k = 0; k < 4; k++)
                    list.Add(k < parts.Length ? parse.Parse(parts[k]) : default);
            }
            seq.Items = list.ToArray();
            return true;
        }

        // ================== 写辅助（用于 BinarySerialize 的实现参考） ==================

        protected static void Write(BinaryWriter s, bool v, string field)
        {
            if (!string.IsNullOrEmpty(field))
            {
                v = field == "true" || field == "TRUE" || field == "True" || field == "1";
                if (field == "false" || field == "FALSE" || field == "False" || field == "0") v = false;
            }
            s.Write(v);
        }

        protected static void Write<T>(BinaryWriter s, string field, ValueParse<T> parse)
        {
            parse.Write(s, field);
        }

        protected static void WriteArray<T>(BinaryWriter s, string field, ValueParse<T> parse)
        {
            if (string.IsNullOrEmpty(field)) { s.Write((byte)0); return; }
            string[] items = field.Split(ListSep);
            byte count = (byte)items.Length;
            s.Write(count);
            for (byte i = 0; i < count; i++) parse.Write(s, items[i]);
        }

        protected static void WriteSeq<T>(BinaryWriter s, string field, ValueParse<T> parse, int count)
        {
            if (string.IsNullOrEmpty(field)) { s.Write((byte)0); return; }
            string[] parts = field.Split(SeqSep);
            for (int i = 0; i < count; i++)
            {
                string val = i < parts.Length ? parts[i] : "";
                parse.Write(s, val);
            }
        }

        protected static void WriteSeqList<T>(BinaryWriter s, string field, ValueParse<T> parse, int innerCount)
        {
            if (string.IsNullOrEmpty(field)) { s.Write((byte)0); return; }
            string[] items = field.Split(ListSep);
            byte outer = (byte)items.Length;
            s.Write(outer);
            for (byte i = 0; i < outer; i++)
                WriteSeq(s, items[i], parse, innerCount);
        }

        // ================== 读辅助 ==================

        protected static bool Read(BinaryReader s, ref bool v)
        {
            v = s.ReadBoolean();
            return true;
        }

        protected static bool Read<T>(BinaryReader s, ref T v, ValueParse<T> parse)
        {
            parse.Read(s, ref v);
            return true;
        }

        protected static bool ReadArray<T>(BinaryReader s, ref T[] v, ValueParse<T> parse)
        {
            byte count = s.ReadByte();
            if (count > 0)
            {
                v = new T[count];
                for (byte i = 0; i < count; i++) parse.Read(s, ref v[i]);
            }
            else
            {
                v = null;
            }
            return true;
        }

        protected static bool ReadSeq2<T>(BinaryReader s, ref Seq2Ref<T> v, ValueParse<T> parse)
        {
            parse.Read(s, ref v.V0);
            parse.Read(s, ref v.V1);
            return true;
        }

        protected static bool ReadSeq3<T>(BinaryReader s, ref Seq3Ref<T> v, ValueParse<T> parse)
        {
            parse.Read(s, ref v.V0);
            parse.Read(s, ref v.V1);
            parse.Read(s, ref v.V2);
            return true;
        }

        protected static bool ReadSeq4<T>(BinaryReader s, ref Seq4Ref<T> v, ValueParse<T> parse)
        {
            parse.Read(s, ref v.V0);
            parse.Read(s, ref v.V1);
            parse.Read(s, ref v.V2);
            parse.Read(s, ref v.V3);
            return true;
        }

        // ================== 二分查找辅助 ==================

        /// <summary>
        /// 通用二分查找。要求 list 已按 keySelector 升序排列。
        /// </summary>
        protected static TR BinarySearch<TR>(List<TR> list, Func<TR, uint> keySelector, uint key) where TR : class
        {
            if (list == null || list.Count == 0) return null;
            int min = 0, max = list.Count - 1;
            while (min <= max)
            {
                int mid = min + (max - min) / 2;
                uint midKey = keySelector(list[mid]);
                if (midKey == key) return list[mid];
                if (midKey < key) min = mid + 1;
                else max = mid - 1;
            }
            return null;
        }

        /// <summary>
        /// 插入有序表。表按 keySelector 升序排列。
        /// </summary>
        protected static void InsertSorted<TR>(List<TR> list, TR item, Func<TR, uint> keySelector)
        {
            if (list.Count == 0) { list.Add(item); return; }
            uint key = keySelector(item);
            int lo = 0, hi = list.Count - 1;
            while (lo <= hi)
            {
                int mid = lo + (hi - lo) / 2;
                uint midKey = keySelector(list[mid]);
                if (midKey < key) lo = mid + 1;
                else hi = mid - 1;
            }
            list.Insert(lo, item);
        }

        // ================== 二进制序列化（子类 override） ==================

        /// <summary>把当前表序列化成二进制写入 writer。</summary>
        public abstract void BinarySerialize(BinaryWriter writer);

        /// <summary>从二进制 reader 反序列化重建表。</summary>
        public abstract void BinaryDeserialize(BinaryReader reader);

        /// <summary>清空表数据（供外部加载器复用表实例）。</summary>
        public void ClearData()
        {
            OnClear();
        }

        /// <summary>是否支持原版 CVSReader 生成的二进制表格式（含 Seq 引用键）。</summary>
        public virtual bool SupportsOriginalBinary => false;

        /// <summary>
        /// 按原版 XUtliPoolLib.CVSReader.WriteFile 的格式反序列化。
        /// 具体实现见 <see cref="CVSReader{TRow}"/>；手写表可按需 override。
        /// </summary>
        public virtual void BinaryDeserializeOriginal(BinaryReader reader)
        {
            throw new NotSupportedException(GetType().Name + " 不支持原版二进制格式");
        }

        /// <summary>从字节数组按原版格式加载（StreamingAssets/Tables/*.bytes）。</summary>
        public bool LoadOriginalBinary(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            using (var stream = new MemoryStream(data))
            using (var reader = new BinaryReader(stream, Encoding.UTF8))
            {
                BinaryDeserializeOriginal(reader);
            }
            return true;
        }
    }
}
