using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace NewFramework.Table
{
    /// <summary>
    /// 泛型表读取器。子类只需声明嵌套 RowData 类型，无需手写 OnHeaderLine / OnRow：
    ///   public sealed class BuffTable : CVSReader&lt;BuffTable.RowData&gt;
    ///   {
    ///       public class RowData { public int BuffID; ... }
    ///   }
    ///
    /// 行为对齐原版 XUtliPoolLib.CVSReader：
    ///   1. 表头名必须与 RowData 公共字段名一一对应（缺列视为失败）；
    ///   2. 每行按字段类型解析，支持 bool/int/uint/long/float/double/string、
    ///      基础类型数组、Seq2Ref/Seq3Ref/Seq4Ref、Seq2ListRef/Seq3ListRef/Seq4ListRef；
    ///   3. 解析出的行按 CSV 顺序放入 Table。
    ///
    /// 反射只在表头行建立一次访问器，后续每行直接复用，避免逐格查找。
    /// </summary>
    public abstract class CVSReader<TRow> : CVSReader where TRow : new()
    {
        /// <summary>解析出的数据行（保持 CSV 原始顺序）。</summary>
        public readonly List<TRow> Table = new List<TRow>();

        /// <summary>最近一次解析失败的原因；供 TableAsyncLoader 汇总。</summary>
        public string LastError { get; private set; }

        private FieldInfo[] _fields;
        private int[] _cols;
        private FieldAccessor[] _accessors;

        protected override void OnClear()
        {
            Table.Clear();
            LastError = null;
        }

        protected override bool OnHeaderLine(string[] fields)
        {
            LastError = null;
            EnsureFields();
            _cols = new int[_fields.Length];

            for (int i = 0; i < _fields.Length; i++)
            {
                FieldInfo field = _fields[i];
                string columnName = GetColumnName(field);
                int col = Array.IndexOf(fields, columnName);
                if (col < 0)
                {
                    LastError = "表头缺少列: " + columnName + " (字段 " + field.Name + ")";
                    lineno = 1;
                    columnno = i;
                    return false;
                }

                if (_accessors[i] == null)
                {
                    LastError = "不支持的字段类型: " + field.FieldType + " (" + field.Name + ")";
                    lineno = 1;
                    columnno = i;
                    return false;
                }

                _cols[i] = col;
            }
            return true;
        }

        /// <summary>建立字段访问器（只做一次）；CSV 与二进制路径共用。</summary>
        private void EnsureFields()
        {
            if (_fields != null) return;

            _fields = typeof(TRow).GetFields(BindingFlags.Public | BindingFlags.Instance);
            _accessors = new FieldAccessor[_fields.Length];
            for (int i = 0; i < _fields.Length; i++)
                _accessors[i] = CreateAccessor(_fields[i].FieldType);
        }

        /// <summary>列名：优先 [Column("...")] 别名，否则字段名。</summary>
        private static string GetColumnName(FieldInfo field)
        {
            var attr = (ColumnAttribute)Attribute.GetCustomAttribute(field, typeof(ColumnAttribute));
            return attr != null && !string.IsNullOrEmpty(attr.Name) ? attr.Name : field.Name;
        }

        protected override bool OnRow(string[] fields)
        {
            var row = new TRow();
            for (int i = 0; i < _fields.Length; i++)
            {
                string text = _cols[i] < fields.Length ? fields[_cols[i]] : string.Empty;
                object value = _fields[i].GetValue(row);
                if (!_accessors[i].Parse(text, ref value))
                {
                    LastError = "解析失败: " + _fields[i].Name + " = " + text;
                    return false;
                }
                _fields[i].SetValue(row, value);
            }
            Table.Add(row);
            return true;
        }

        // ================== 二进制序列化 ==================

        public override void BinarySerialize(BinaryWriter writer)
        {
            EnsureFields();
            writer.Write(Table.Count);
            for (int r = 0; r < Table.Count; r++)
            {
                for (int i = 0; i < _fields.Length; i++)
                    _accessors[i].Write(writer, _fields[i].GetValue(Table[r]));
            }
        }

        public override void BinaryDeserialize(BinaryReader reader)
        {
            EnsureFields();
            OnClear();
            int count = reader.ReadInt32();
            for (int r = 0; r < count; r++)
            {
                var row = new TRow();
                for (int i = 0; i < _fields.Length; i++)
                {
                    object value = _fields[i].GetValue(row);
                    _accessors[i].Read(reader, ref value);
                    _fields[i].SetValue(row, value);
                }
                Table.Add(row);
            }
        }

        public override bool SupportsOriginalBinary => true;

        /// <summary>
        /// 原版 CVSReader 二进制格式：标量/数组与简化格式一致，
        /// SeqXRef 额外带 UInt32 引用键（0 表示默认值且无后续值），
        /// SeqXListRef 每组同样带键；重复键的值仍会写入流中（原版 SkipBuffer 会读掉）。
        /// </summary>
        public override void BinaryDeserializeOriginal(BinaryReader reader)
        {
            EnsureFields();
            OnClear();
            int count = reader.ReadInt32();
            for (int r = 0; r < count; r++)
            {
                var row = new TRow();
                for (int i = 0; i < _fields.Length; i++)
                {
                    object value = _fields[i].GetValue(row);
                    _accessors[i].OriginalRead(reader, ref value);
                    _fields[i].SetValue(row, value);
                }
                Table.Add(row);
            }
        }

        // ================== 访问器 ==================

        private abstract class FieldAccessor
        {
            public abstract bool Parse(string text, ref object boxed);
            public abstract void Write(BinaryWriter writer, object boxed);
            public abstract void Read(BinaryReader reader, ref object boxed);

            /// <summary>原版格式读取；标量/数组与 Read 相同，Seq 类型另行覆盖。</summary>
            public virtual void OriginalRead(BinaryReader reader, ref object boxed)
            {
                Read(reader, ref boxed);
            }
        }

        private sealed class ScalarAccessor : FieldAccessor
        {
            private readonly CVSReader<TRow> _owner;
            private readonly TypeCode _code;

            public ScalarAccessor(CVSReader<TRow> owner, TypeCode code)
            {
                _owner = owner;
                _code = code;
            }

            public override bool Parse(string text, ref object boxed)
            {
                switch (_code)
                {
                    case TypeCode.Boolean:
                    {
                        bool v = (bool)boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.Int32:
                    {
                        int v = (int)boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.UInt32:
                    {
                        uint v = (uint)boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.Int64:
                    {
                        long v = (long)boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.Single:
                    {
                        float v = (float)boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.Double:
                    {
                        double v = (double)boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.String:
                    {
                        string v = (string)boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    default:
                        return false;
                }
            }

            public override void Write(BinaryWriter writer, object boxed)
            {
                WriteScalar(writer, _code, boxed);
            }

            public override void Read(BinaryReader reader, ref object boxed)
            {
                boxed = ReadScalar(reader, _code);
            }
        }

        private sealed class ArrayAccessor : FieldAccessor
        {
            private readonly CVSReader<TRow> _owner;
            private readonly TypeCode _elem;
            private readonly Type _elemType;

            public ArrayAccessor(CVSReader<TRow> owner, TypeCode elem, Type elemType)
            {
                _owner = owner;
                _elem = elem;
                _elemType = elemType;
            }

            public override bool Parse(string text, ref object boxed)
            {
                switch (_elem)
                {
                    case TypeCode.Boolean:
                    {
                        bool[] v = (bool[])boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.Int32:
                    {
                        int[] v = (int[])boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.UInt32:
                    {
                        uint[] v = (uint[])boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.Int64:
                    {
                        long[] v = (long[])boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.Single:
                    {
                        float[] v = (float[])boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.Double:
                    {
                        double[] v = (double[])boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    case TypeCode.String:
                    {
                        string[] v = (string[])boxed;
                        bool ok = _owner.Parse(text, ref v);
                        boxed = v;
                        return ok;
                    }
                    default:
                        return false;
                }
            }

            public override void Write(BinaryWriter writer, object boxed)
            {
                var arr = (Array)boxed;
                byte count = arr == null ? (byte)0 : (byte)arr.Length;
                writer.Write(count);
                for (int i = 0; i < count; i++)
                    WriteScalar(writer, _elem, arr.GetValue(i));
            }

            public override void Read(BinaryReader reader, ref object boxed)
            {
                byte count = reader.ReadByte();
                if (count == 0)
                {
                    boxed = null;
                    return;
                }
                Array arr = Array.CreateInstance(_elemType, count);
                for (int i = 0; i < count; i++)
                    arr.SetValue(ReadScalar(reader, _elem), i);
                boxed = arr;
            }
        }

        private sealed class SeqRefAccessor : FieldAccessor
        {
            private readonly CVSReader<TRow> _owner;
            private readonly MethodInfo _parse;
            private readonly object _valueParse;
            private readonly TypeCode _innerCode;
            private readonly FieldInfo[] _values;

            public SeqRefAccessor(CVSReader<TRow> owner, Type seqType, Type inner, int arity, string valueParseField, MethodInfo parse)
            {
                _owner = owner;
                _innerCode = Type.GetTypeCode(inner);
                _values = new FieldInfo[arity];
                for (int i = 0; i < arity; i++)
                    _values[i] = seqType.GetField("V" + i);

                _parse = parse;
                _valueParse = typeof(CVSReader)
                    .GetField(valueParseField, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    .GetValue(null);
            }

            public bool IsValid => _parse != null && _valueParse != null;

            public override bool Parse(string text, ref object boxed)
            {
                object[] args = { text, boxed, _valueParse };
                bool ok = (bool)_parse.Invoke(_owner, args);
                boxed = args[1];
                return ok;
            }

            public override void Write(BinaryWriter writer, object boxed)
            {
                for (int i = 0; i < _values.Length; i++)
                    WriteScalar(writer, _innerCode, _values[i].GetValue(boxed));
            }

            public override void Read(BinaryReader reader, ref object boxed)
            {
                for (int i = 0; i < _values.Length; i++)
                    _values[i].SetValue(boxed, ReadScalar(reader, _innerCode));
            }

            public override void OriginalRead(BinaryReader reader, ref object boxed)
            {
                uint key = reader.ReadUInt32();
                if (key == 0)
                {
                    object def = DefaultScalar(_innerCode);
                    for (int i = 0; i < _values.Length; i++)
                        _values[i].SetValue(boxed, def);
                    return;
                }
                for (int i = 0; i < _values.Length; i++)
                    _values[i].SetValue(boxed, ReadScalar(reader, _innerCode));
            }
        }

        private sealed class SeqListAccessor : FieldAccessor
        {
            private readonly CVSReader<TRow> _owner;
            private readonly MethodInfo _parse;
            private readonly object _valueParse;
            private readonly TypeCode _innerCode;
            private readonly Type _innerType;
            private readonly FieldInfo _items;
            private readonly int _arity;

            public SeqListAccessor(CVSReader<TRow> owner, Type seqType, Type inner, int arity, string valueParseField, MethodInfo parse)
            {
                _owner = owner;
                _innerCode = Type.GetTypeCode(inner);
                _innerType = inner;
                _arity = arity;
                _items = seqType.GetField("Items");

                _parse = parse;
                _valueParse = typeof(CVSReader)
                    .GetField(valueParseField, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    .GetValue(null);
            }

            public bool IsValid => _parse != null && _valueParse != null;

            public override bool Parse(string text, ref object boxed)
            {
                object[] args = { text, boxed, _valueParse };
                bool ok = (bool)_parse.Invoke(_owner, args);
                boxed = args[1];
                return ok;
            }

            public override void Write(BinaryWriter writer, object boxed)
            {
                var arr = (Array)_items.GetValue(boxed);
                int groups = arr == null ? 0 : arr.Length / _arity;
                writer.Write((byte)groups);
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                        WriteScalar(writer, _innerCode, arr.GetValue(i));
                }
            }

            public override void Read(BinaryReader reader, ref object boxed)
            {
                byte groups = reader.ReadByte();
                if (groups == 0)
                {
                    _items.SetValue(boxed, null);
                    return;
                }
                Array arr = Array.CreateInstance(_innerType, groups * _arity);
                for (int i = 0; i < arr.Length; i++)
                    arr.SetValue(ReadScalar(reader, _innerCode), i);
                _items.SetValue(boxed, arr);
            }

            public override void OriginalRead(BinaryReader reader, ref object boxed)
            {
                byte groups = reader.ReadByte();
                if (groups == 0)
                {
                    _items.SetValue(boxed, null);
                    return;
                }
                Array arr = Array.CreateInstance(_innerType, groups * _arity);
                for (int g = 0; g < groups; g++)
                {
                    uint key = reader.ReadUInt32();
                    if (key == 0) continue; // 键 0：该组无数据，保持默认值
                    for (int k = 0; k < _arity; k++)
                        arr.SetValue(ReadScalar(reader, _innerCode), g * _arity + k);
                }
                _items.SetValue(boxed, arr);
            }
        }

        // ================== 访问器工厂 ==================

        private FieldAccessor CreateAccessor(Type type)
        {
            TypeCode code = Type.GetTypeCode(type);
            if (IsScalar(code))
                return new ScalarAccessor(this, code);

            if (type.IsArray)
            {
                Type elem = type.GetElementType();
                TypeCode elemCode = Type.GetTypeCode(elem);
                if (IsScalar(elemCode))
                    return new ArrayAccessor(this, elemCode, elem);
                return null;
            }

            if (type.IsGenericType)
            {
                Type def = type.GetGenericTypeDefinition();
                Type inner = type.GetGenericArguments()[0];
                TypeCode innerCode = Type.GetTypeCode(inner);
                if (!IsScalar(innerCode))
                    return null;

                string valueParseField = ValueParseFieldName(innerCode);
                if (valueParseField == null)
                    return null;

                int arity;
                bool isList;
                if (def == typeof(Seq2Ref<>)) { arity = 2; isList = false; }
                else if (def == typeof(Seq3Ref<>)) { arity = 3; isList = false; }
                else if (def == typeof(Seq4Ref<>)) { arity = 4; isList = false; }
                else if (def == typeof(Seq2ListRef<>)) { arity = 2; isList = true; }
                else if (def == typeof(Seq3ListRef<>)) { arity = 3; isList = true; }
                else if (def == typeof(Seq4ListRef<>)) { arity = 4; isList = true; }
                else return null;

                MethodInfo parse = FindSeqParseMethod(def, inner);
                if (parse == null)
                    return null;

                if (isList)
                {
                    var listAccessor = new SeqListAccessor(this, type, inner, arity, valueParseField, parse);
                    return listAccessor.IsValid ? listAccessor : null;
                }

                var refAccessor = new SeqRefAccessor(this, type, inner, arity, valueParseField, parse);
                return refAccessor.IsValid ? refAccessor : null;
            }

            return null;
        }

        /// <summary>
        /// 在基类中查找 Parse&lt;T&gt;(string, ref SeqXxxRef&lt;T&gt;, ValueParse&lt;T&gt;) 的开放泛型定义，
        /// 再闭合成字段所需的具体类型。
        /// </summary>
        private static MethodInfo FindSeqParseMethod(Type seqDefinition, Type inner)
        {
            var methods = typeof(CVSReader).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (m.Name != "Parse" || !m.IsGenericMethodDefinition) continue;

                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length != 3 || ps[0].ParameterType != typeof(string)) continue;
                if (!ps[1].ParameterType.IsByRef) continue;

                Type seqType = ps[1].ParameterType.GetElementType();
                if (!seqType.IsGenericType || seqType.GetGenericTypeDefinition() != seqDefinition) continue;

                Type valueParseType = ps[2].ParameterType;
                if (!valueParseType.IsGenericType || valueParseType.GetGenericTypeDefinition() != typeof(ValueParse<>)) continue;

                return m.MakeGenericMethod(inner);
            }
            return null;
        }

        private static bool IsScalar(TypeCode code)
        {
            switch (code)
            {
                case TypeCode.Boolean:
                case TypeCode.Int32:
                case TypeCode.UInt32:
                case TypeCode.Int64:
                case TypeCode.Single:
                case TypeCode.Double:
                case TypeCode.String:
                    return true;
                default:
                    return false;
            }
        }

        private static string ValueParseFieldName(TypeCode code)
        {
            switch (code)
            {
                case TypeCode.Boolean: return "BoolP";
                case TypeCode.Int32: return "IntP";
                case TypeCode.UInt32: return "UIntP";
                case TypeCode.Int64: return "LongP";
                case TypeCode.Single: return "FloatP";
                case TypeCode.Double: return "DoubleP";
                case TypeCode.String: return "StringP";
                default: return null;
            }
        }

        // ================== 基础类型读写 ==================

        private static void WriteScalar(BinaryWriter writer, TypeCode code, object value)
        {
            switch (code)
            {
                case TypeCode.Boolean: writer.Write((bool)value); break;
                case TypeCode.Int32: writer.Write((int)value); break;
                case TypeCode.UInt32: writer.Write((uint)value); break;
                case TypeCode.Int64: writer.Write((long)value); break;
                case TypeCode.Single: writer.Write((float)value); break;
                case TypeCode.Double: writer.Write((double)value); break;
                case TypeCode.String: writer.Write((string)value ?? string.Empty); break;
                default: throw new NotSupportedException("WriteScalar TypeCode: " + code);
            }
        }

        private static object ReadScalar(BinaryReader reader, TypeCode code)
        {
            switch (code)
            {
                case TypeCode.Boolean: return reader.ReadBoolean();
                case TypeCode.Int32: return reader.ReadInt32();
                case TypeCode.UInt32: return reader.ReadUInt32();
                case TypeCode.Int64: return reader.ReadInt64();
                case TypeCode.Single: return reader.ReadSingle();
                case TypeCode.Double: return reader.ReadDouble();
                case TypeCode.String: return reader.ReadString();
                default: throw new NotSupportedException("ReadScalar TypeCode: " + code);
            }
        }

        private static object DefaultScalar(TypeCode code)
        {
            switch (code)
            {
                case TypeCode.Boolean: return false;
                case TypeCode.Int32: return 0;
                case TypeCode.UInt32: return 0u;
                case TypeCode.Int64: return 0L;
                case TypeCode.Single: return 0f;
                case TypeCode.Double: return 0.0;
                case TypeCode.String: return null;
                default: throw new NotSupportedException("DefaultScalar TypeCode: " + code);
            }
        }
    }
}
