using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 战斗属性容器（原版 XAttributes 的框架化实现）。
    ///
    /// 分层计算（与原版/常见 ARPG 一致）：
    ///   最终值 = (基础值 + 加成) × (1 + 百分比)
    ///
    /// 为什么分三层：
    ///   基础值来自等级/职业成长；加成来自装备/宝石（加法叠加）；百分比来自 Buff/天赋（乘法叠加）。
    ///   结算时一次性算出最终值并缓存，避免战斗中反复访问配置表。
    ///
    /// 性能：内部用 float[AttributeType.Count] 定长数组（非 Dictionary），GetFinal 走脏标记缓存。
    /// </summary>
    public sealed class XAttributes
    {
        private static readonly int Size = (int)AttributeType.Count;

        private readonly float[] _base;
        private readonly float[] _add;
        private readonly float[] _percent;
        private readonly float[] _final;
        private readonly bool[] _dirty;

        /// <summary>整体版本号：任一属性变化 +1，供外部做缓存失效。</summary>
        public int Version { get; private set; }

        /// <summary>某个属性最终值变化时触发。</summary>
        public event Action<AttributeType> OnChanged;

        public XAttributes()
        {
            _base = new float[Size];
            _add = new float[Size];
            _percent = new float[Size];
            _final = new float[Size];
            _dirty = new bool[Size];
        }

        // ============================================================
        //  基础值
        // ============================================================

        public void SetBase(AttributeType type, float value)
        {
            int i = Index(type);
            if (Mathf.Approximately(_base[i], value)) return;
            _base[i] = value;
            MarkDirty(type);
        }

        public void AddBase(AttributeType type, float delta)
        {
            if (delta == 0f) return;
            int i = Index(type);
            _base[i] += delta;
            MarkDirty(type);
        }

        public float GetBase(AttributeType type) => _base[Index(type)];

        // ============================================================
        //  加成（装备/宝石：加法）
        // ============================================================

        public void Add(AttributeType type, float value)
        {
            if (value == 0f) return;
            int i = Index(type);
            _add[i] += value;
            MarkDirty(type);
        }

        public void SetAdd(AttributeType type, float value)
        {
            int i = Index(type);
            if (Mathf.Approximately(_add[i], value)) return;
            _add[i] = value;
            MarkDirty(type);
        }

        public float GetAdd(AttributeType type) => _add[Index(type)];

        // ============================================================
        //  百分比（Buff/天赋：乘法）
        // ============================================================

        /// <summary>percent 用小数表示：0.15 = +15%。下限 -1（不允许减到负数）。</summary>
        public void AddPercent(AttributeType type, float percent)
        {
            if (percent == 0f) return;
            int i = Index(type);
            _percent[i] = Mathf.Max(-1f, _percent[i] + percent);
            MarkDirty(type);
        }

        public void SetPercent(AttributeType type, float percent)
        {
            int i = Index(type);
            percent = Mathf.Max(-1f, percent);
            if (Mathf.Approximately(_percent[i], percent)) return;
            _percent[i] = percent;
            MarkDirty(type);
        }

        public float GetPercent(AttributeType type) => _percent[Index(type)];

        // ============================================================
        //  最终值（缓存）
        // ============================================================

        public float GetFinal(AttributeType type)
        {
            int i = Index(type);
            if (_dirty[i])
            {
                _final[i] = (_base[i] + _add[i]) * (1f + _percent[i]);
                _dirty[i] = false;
            }
            return _final[i];
        }

        // ============================================================
        //  批量操作
        // ============================================================

        /// <summary>清空所有加成与百分比（切装备/清 Buff 时用），保留基础值。</summary>
        public void ResetModifiers()
        {
            for (int i = 0; i < Size; i++)
            {
                _add[i] = 0f;
                _percent[i] = 0f;
                MarkDirty((AttributeType)i);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < Size; i++)
            {
                _base[i] = 0f;
                _add[i] = 0f;
                _percent[i] = 0f;
                _final[i] = 0f;
                _dirty[i] = false;
            }
            Version++;
        }

        /// <summary>从另一份属性复制（战斗快照、镜像实体）。</summary>
        public void CopyFrom(XAttributes other)
        {
            if (other == null) return;
            Array.Copy(other._base, _base, Size);
            Array.Copy(other._add, _add, Size);
            Array.Copy(other._percent, _percent, Size);
            for (int i = 0; i < Size; i++) MarkDirty((AttributeType)i);
        }

        public XAttributes Clone()
        {
            var copy = new XAttributes();
            copy.CopyFrom(this);
            return copy;
        }

        // ============================================================
        //  内部
        // ============================================================

        private void MarkDirty(AttributeType type)
        {
            int i = Index(type);
            _dirty[i] = true;
            Version++;
            OnChanged?.Invoke(type);
        }

        private static int Index(AttributeType type)
        {
            int i = (int)type;
            if (i < 0 || i >= Size)
                throw new ArgumentOutOfRangeException(nameof(type), type, "非法战斗属性");
            return i;
        }
    }
}
