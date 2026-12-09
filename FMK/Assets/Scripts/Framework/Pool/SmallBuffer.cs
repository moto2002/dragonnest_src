using System;
using System.Collections.Generic;

namespace NewFramework.Pool
{
    /// <summary>
    /// SmallBufferPool 管理的一块连续缓冲区的视图。
    /// 通过 offset + capacity 映射到池共享的大数组上，避免频繁的小对象分配。
    /// </summary>
    public struct SmallBuffer<T>
    {
        internal BufferBlock Block;
        internal SmallBufferPool<T> PoolRef;
        internal T[] BufferRef;

        /// <summary>按逻辑索引访问（自动加上内部 offset）。</summary>
        public T this[int index]
        {
            get => BufferRef != null ? BufferRef[Block.Offset + index] : default;
            set { if (BufferRef != null) BufferRef[Block.Offset + index] = value; }
        }

        /// <summary>当前已使用元素数。</summary>
        public int Count => BufferRef != null ? Block.Size : 0;

        /// <summary>总共可容纳元素数。</summary>
        public int Capacity => BufferRef != null ? Block.Capacity : 0;

        /// <summary>是否已通过 Init 绑定到池（有有效的 backing array）。</summary>
        public bool IsInit => BufferRef != null;

        /// <summary>原始 backing array（调试或需要直接指针时用）。</summary>
        public T[] OriginalBuffer => BufferRef;

        /// <summary>在 backing array 中的起始偏移。</summary>
        public int StartOffset => BufferRef != null ? Block.Offset : 0;

        internal void Init(BufferBlock block, SmallBufferPool<T> pool, T[] buffer)
        {
            // 归还之前持有的块（如果有的话）
            if (PoolRef != null)
                PoolRef.ReturnBlock(ref this);

            Block = block;
            PoolRef = pool;
            BufferRef = buffer;
        }

        internal void UnInit()
        {
            PoolRef = null;
            BufferRef = null;
        }

        /// <summary>向末尾追加一个元素，容量不足时向池申请更大的块。</summary>
        public void Add(T value)
        {
            if (BufferRef == null) return;
            if (Block.Size == Block.Capacity)
            {
                Expand(Block.Capacity * 2);
            }
            Block.Size++;
            this[Block.Size - 1] = value;
        }

        /// <summary>从指定位置移除一个元素，后续元素前移。</summary>
        public void RemoveAt(int index)
        {
            if (BufferRef == null || index < 0 || index >= Block.Size) return;
            Block.Size--;
            this[index] = default;
            for (int i = index; i < Block.Size; i++)
                this[i] = this[i + 1];
        }

        /// <summary>查找并移除第一个匹配项。</summary>
        public bool Remove(T item)
        {
            if (BufferRef == null) return false;
            for (int i = 0; i < Block.Size; i++)
            {
                if (EqualityComparer<T>.Default.Equals(this[i], item))
                {
                    RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public bool Contains(T item)
        {
            if (BufferRef == null) return false;
            for (int i = 0; i < Block.Size; i++)
            {
                if (EqualityComparer<T>.Default.Equals(this[i], item))
                    return true;
            }
            return false;
        }

        /// <summary>只把逻辑计数归零，不清空 backing array。</summary>
        public void Clear()
        {
            Block.Size = 0;
        }

        /// <summary>把 backing array 内整个 capacity 范围都用 default(T) 填充。</summary>
        public void DeepClear()
        {
            if (BufferRef != null)
                Array.Clear(BufferRef, Block.Offset, Block.Capacity);
        }

        public void CopyFrom(T[] src, int srcIndex, int dstIndex, int count)
        {
            if (BufferRef == null) return;
            if (count > Block.Capacity) count = Block.Capacity;
            Array.Copy(src, srcIndex, BufferRef, Block.Offset + dstIndex, count);
            Block.Size = count;
        }

        /// <summary>
        /// 扩容：申请一个更大的块、把旧数据搬过去。
        /// 注意：原块会被归还回池（若它是池内的块）。
        /// </summary>
        private void Expand(int newSize)
        {
            // 先记住旧块信息
            var oldBlock = Block;
            var oldData = BufferRef;
            var oldOffset = oldBlock.Offset;
            var oldSize = oldBlock.Size;
            var oldCapacity = oldBlock.Capacity;

            // 让池给我们一个新块（可能是内部预分配块，也可能是临时块）
            PoolRef.ExpandBlock(ref this, newSize);

            // 把旧数据 copy 过去
            Array.Copy(oldData, oldOffset, BufferRef, Block.Offset, oldCapacity);
            Block.Size = oldSize;
        }
    }
}
