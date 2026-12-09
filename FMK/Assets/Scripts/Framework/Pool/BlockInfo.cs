namespace NewFramework.Pool
{
    /// <summary>
    /// SmallBufferPool 的初始化配置块。
    /// </summary>
    public readonly struct BlockInfo
    {
        /// <summary>每个块能容纳的元素数。</summary>
        public readonly int Size;

        /// <summary>这一尺寸的块预分配多少个。</summary>
        public readonly int Count;

        public BlockInfo(int size, int count)
        {
            Size = size;
            Count = count;
        }
    }
}
