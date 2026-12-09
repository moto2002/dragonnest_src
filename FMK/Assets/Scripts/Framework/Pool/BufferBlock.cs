namespace NewFramework.Pool
{
    /// <summary>
    /// SmallBufferPool 中单个缓冲区块的元数据。
    /// </summary>
    public struct BufferBlock
    {
        /// <summary>在大数组中的起始偏移量。</summary>
        public int Offset;

        /// <summary>当前已使用的元素个数。</summary>
        public int Size;

        /// <summary>最多可容纳的元素个数。</summary>
        public int Capacity;

        /// <summary>在 blocks 数组中的索引；-1 表示这是一个临时分配的扩展块。</summary>
        public int BlockIndex;

        /// <summary>是否正被 SmallBuffer 持有使用中。</summary>
        public bool InUse;
    }
}
