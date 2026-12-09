using System;
using System.Collections.Generic;

namespace NewFramework.Pool
{
    /// <summary>
    /// 池化数据基类（对应原版 src/XDataBase.cs）：Init 在借出时重置状态，Recycle 预留归还真钩子。
    /// </summary>
    public abstract class XDataBase
    {
        public virtual void Recycle()
        {
        }

        public virtual void Init()
        {
        }
    }

    /// <summary>
    /// 数据对象静态池（对应原版 src/XDataPool.cs）：Queue 存闲置实例，
    /// GetData 借出（池内实例先 Init 重置），Recycle 归还。
    /// 语义与原版一致：不设上限、不清内容（重置由 Init 承担）。
    /// </summary>
    public static class XDataPool<T> where T : XDataBase, new()
    {
        private static readonly Queue<T> Pool = new Queue<T>();

        public static T GetData()
        {
            T data = Pool.Count > 0 ? Pool.Dequeue() : new T();
            data.Init();
            return data;
        }

        public static void Recycle(T data)
        {
            Pool.Enqueue(data);
        }

        /// <summary>P10-G1 补充：清空闲置队列（测试/切场景用；原版无此接口，不影响等价性）。</summary>
        public static int ClearIdle()
        {
            int count = Pool.Count;
            Pool.Clear();
            return count;
        }
    }

    /// <summary>
    /// 通用对象池静态门面（对应原版 src/XUtliPoolLib/CommonObjectPool.cs）：
    /// 为每类型 T 提供一个进程级单例 ObjectPool。值类型（default 非空）直接返回默认值不入池。
    /// </summary>
    public static class CommonObjectPool<T> where T : new()
    {
        private static readonly ObjectPool<T> InternalPool =
            new ObjectPool<T>(() => Create(), null, null);

        private static T Create()
        {
            if (default(T) != null)
            {
                return default(T); // 值类型不入池
            }
            return Activator.CreateInstance<T>();
        }

        public static T Get()
        {
            return InternalPool.Get();
        }

        public static void Release(T toRelease)
        {
            InternalPool.Release(toRelease);
        }
    }

    /// <summary>
    /// 分级 T[] 缓冲池（对应原版 src/MemoryPool.cs）：32~8192 指数分级 9 队列，
    /// 构造时按 defalutCount 预热；GetBuff 按长度取整级归还复用，
    /// 超 8192 直接 new（容量翻倍、上限 64999）；Clear 各级只保留默认预热规模。
    /// </summary>
    public sealed class MemoryPool<T>
    {
        public class BufferQueue
        {
            public readonly Queue<T[]> queue = new Queue<T[]>();

            public int defalutCount = 10;

            public int allocCount;

            public int totalCount;
        }

        private readonly BufferQueue[] _pool = new BufferQueue[9];

        private static readonly int[] LevelSizes = { 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192 };

        public MemoryPool()
        {
            BufferQueue queue = new BufferQueue { defalutCount = 1024 };
            _pool[0] = queue;
            InitQueue(queue, LevelSizes[0]);
            int defalut = 256;
            int size = 64;
            for (int i = 1; i < 7; i++)
            {
                queue = new BufferQueue { defalutCount = defalut };
                _pool[i] = queue;
                InitQueue(queue, size);
                size *= 2;
                defalut /= 2;
                if (defalut < 10)
                {
                    defalut = 16;
                }
            }
            for (int j = 7; j < 9; j++)
            {
                _pool[j] = new BufferQueue();
            }
        }

        private static void InitQueue(BufferQueue queue, int size)
        {
            for (int i = 0; i < queue.defalutCount; i++)
            {
                queue.queue.Enqueue(new T[size]);
            }
        }

        private static int GetBuffIndex(int length, out int size)
        {
            size = 0;
            if (length == 0)
            {
                return -1;
            }
            for (int i = 0; i < LevelSizes.Length; i++)
            {
                if (length <= LevelSizes[i])
                {
                    size = LevelSizes[i];
                    return i;
                }
            }
            return -1;
        }

        private static int GetLevelSize(int length)
        {
            for (int i = 0; i < LevelSizes.Length; i++)
            {
                if (length == LevelSizes[i])
                {
                    return i;
                }
            }
            return -1;
        }

        public T[] GetBuff(int length)
        {
            int size;
            int index = GetBuffIndex(length, out size);
            if (index < 0 || index >= _pool.Length)
            {
                int fallback = Math.Max(length << 1, 32);
                if (fallback >= 65000)
                {
                    fallback = 64999;
                }
                return new T[fallback];
            }
            BufferQueue queue = _pool[index];
            queue.allocCount++;
            if (queue.queue.Count > 0)
            {
                return queue.queue.Dequeue();
            }
            queue.totalCount++;
            return new T[size];
        }

        public void ReturnBuff(T[] buffer)
        {
            if (buffer == null)
            {
                return;
            }
            int index = GetLevelSize(buffer.Length);
            if (index >= 0)
            {
                BufferQueue queue = _pool[index];
                queue.allocCount--;
                queue.queue.Enqueue(buffer);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < 7; i++)
            {
                Trim(_pool[i], _pool[i].defalutCount);
            }
            for (int j = 7; j < 9; j++)
            {
                Trim(_pool[j], 5);
            }
        }

        private static void Trim(BufferQueue queue, int keep)
        {
            while (queue.queue.Count > keep)
            {
                queue.allocCount--;
                queue.queue.Dequeue();
            }
        }
    }
}
