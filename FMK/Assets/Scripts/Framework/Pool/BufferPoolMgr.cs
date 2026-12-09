using System;
using NewFramework.Core;

namespace NewFramework.Pool
{
    /// <summary>
    /// SmallBuffer 的全局管理器单例。默认预分配 uint/ulong/object 三种规格，
    /// 启动时调用 Init() 即可。
    /// </summary>
    public class BufferPoolMgr : Singleton<BufferPoolMgr>
    {
        public static long TotalBytes;

        private SmallBufferPool<uint> _uintPool = new SmallBufferPool<uint>();
        private SmallBufferPool<ulong> _ulongPool = new SmallBufferPool<ulong>();
        private SmallBufferPool<object> _objPool = new SmallBufferPool<object>();

        // —— 默认预分配表（与原工程一致）——

        public readonly BlockInfo[] UIntBlockInit =
        {
            new BlockInfo(4, 1024),
            new BlockInfo(8, 1024),
            new BlockInfo(16, 512),
            new BlockInfo(32, 512),
            new BlockInfo(64, 512),
            new BlockInfo(256, 128),
            new BlockInfo(512, 128),
        };

        public readonly BlockInfo[] ULongBlockInit =
        {
            new BlockInfo(16, 512),
            new BlockInfo(256, 128),
        };

        public readonly BlockInfo[] ObjBlockInit =
        {
            new BlockInfo(8, 1024),
            new BlockInfo(16, 1024),
            new BlockInfo(32, 1024),
            new BlockInfo(64, 512),
            new BlockInfo(256, 128),
            new BlockInfo(512, 128),
        };

        public override bool Init()
        {
            _uintPool.Init(UIntBlockInit, sizeof(uint));
            _ulongPool.Init(ULongBlockInit, sizeof(ulong));
            // object 本身无固定大小，用引用大小（64 位平台上指针 8 字节）粗估即可
            _objPool.Init(ObjBlockInit, IntPtr.Size);
            return true;
        }

        // —— uint ——

        public void GetSmallBuffer(ref SmallBuffer<uint> sb, int size, int initSize = 0)
            => _uintPool.GetBlock(ref sb, size, initSize);

        public void ReturnSmallBuffer(ref SmallBuffer<uint> sb)
            => _uintPool.ReturnBlock(ref sb);

        // —— ulong ——

        public void GetSmallBuffer(ref SmallBuffer<ulong> sb, int size, int initSize = 0)
            => _ulongPool.GetBlock(ref sb, size, initSize);

        public void ReturnSmallBuffer(ref SmallBuffer<ulong> sb)
            => _ulongPool.ReturnBlock(ref sb);

        // —— object ——

        public void GetSmallBuffer(ref SmallBuffer<object> sb, int size, int initSize = 0)
            => _objPool.GetBlock(ref sb, size, initSize);

        public void ReturnSmallBuffer(ref SmallBuffer<object> sb)
            => _objPool.ReturnBlock(ref sb);
    }
}
