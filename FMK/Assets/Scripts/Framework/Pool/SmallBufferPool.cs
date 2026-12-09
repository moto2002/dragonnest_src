using System;

namespace NewFramework.Pool
{
    /// <summary>
    /// SmallBuffer 的内存管理池。
    /// 初始化时按 BlockInfo 数组预分配一个大 T[] 数组，切成若干块供 SmallBuffer 取用。
    /// 当请求尺寸超出所有预分配块时，回退为每次单独 new 一个数组（临时块，不走池）。
    /// </summary>
    public class SmallBufferPool<T>
    {
        /// <summary>预分配的大数组，所有池内块共享它。</summary>
        public T[] Buffer;

        /// <summary>所有块的元数据（预分配块 + 运行期扩展块都在这里）。</summary>
        public BufferBlock[] Blocks;

        private BlockInfo[] _blockInitRef;

        /// <summary>当前有多少块正在被使用（调试用）。</summary>
        public int AllocBlockCount;

        /// <summary>
        /// 按配置初始化池。必须在任何 GetBlock/RearBlock 调用之前执行。
        /// </summary>
        /// <param name="blockInit">从小到大排列的块规格表。</param>
        /// <param name="elementSize">单个 T 的字节大小（仅用于 TotalBytes 统计）。</param>
        public void Init(BlockInfo[] blockInit, int elementSize)
        {
            _blockInitRef = blockInit;

            int totalCount = 0;
            int totalElements = 0;
            for (int i = 0; i < blockInit.Length; i++)
            {
                totalCount += blockInit[i].Count;
                totalElements += blockInit[i].Size * blockInit[i].Count;
            }

            Buffer = new T[totalElements];
            Blocks = new BufferBlock[totalCount];

            BufferPoolMgr.TotalBytes += totalElements * elementSize + totalCount * 17;

            int offset = 0;
            int idx = 0;
            for (int i = 0; i < blockInit.Length; i++)
            {
                for (int j = 0; j < blockInit[i].Count; j++)
                {
                    Blocks[idx] = new BufferBlock
                    {
                        Offset = offset,
                        Size = 0,
                        Capacity = blockInit[i].Size,
                        BlockIndex = idx,
                        InUse = false
                    };
                    offset += blockInit[i].Size;
                    idx++;
                }
            }
        }

        /// <summary>
        /// 内部：按尺寸查合适的空闲块（线性扫描），找到则填入 block 并返回 true；
        /// 否则 block 被标记为临时块（BlockIndex=-1），返回 false。
        /// </summary>
        private bool InnerGetBlock(ref BufferBlock block, int size, int initSize)
        {
            // 按 BlockInfo 表从小到大找第一个 >= size 的规格
            int cursor = 0;
            for (int i = 0; i < _blockInitRef.Length; i++)
            {
                if (_blockInitRef[i].Size >= size)
                {
                    // 在这个规格的块区间里找空闲的
                    int end = cursor + _blockInitRef[i].Count;
                    for (int j = cursor; j < end; j++)
                    {
                        if (!Blocks[j].InUse)
                        {
                            var b = Blocks[j];
                            b.Size = Math.Min(initSize, b.Capacity);
                            b.InUse = true;
                            Blocks[j] = b;
                            block = b;
                            AllocBlockCount++;
                            return true;
                        }
                    }
                }
                else
                {
                    cursor += _blockInitRef[i].Count;
                }
            }

            // 找不到合适的池内块：回退为临时块
            block = new BufferBlock
            {
                BlockIndex = -1,
                Capacity = size,
                Size = Math.Min(initSize, size),
                InUse = true
            };
            return false;
        }

        private void InnerGetBlock(ref SmallBuffer<T> sb, int size, int initSize)
        {
            BufferBlock bb = default;
            if (InnerGetBlock(ref bb, size, initSize))
            {
                sb.Init(bb, this, Buffer);
                sb.DeepClear();
            }
            else
            {
                // 临时块：单独分配一个数组
                sb.Init(bb, this, new T[bb.Capacity]);
            }
        }

        public void GetBlock(ref SmallBuffer<T> sb, int size, int initSize = 0)
        {
            if (sb.IsInit) return;
            InnerGetBlock(ref sb, size, initSize);
        }

        public void ExpandBlock(ref SmallBuffer<T> sb, int size)
        {
            InnerGetBlock(ref sb, size, 0);
        }

        public void ReturnBlock(ref SmallBuffer<T> sb)
        {
            BufferBlock block = sb.Block;
            if (!block.InUse) return;

            block.Size = 0;
            block.InUse = false;

            if (block.BlockIndex >= 0)
            {
                Blocks[block.BlockIndex] = block;
                AllocBlockCount--;
            }
            // BlockIndex < 0 的临时块：GC 负责回收它的数组，什么都不用做

            sb.UnInit();
        }
    }
}
