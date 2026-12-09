using System.Collections.Generic;

namespace NewFramework.Pool
{
    /// <summary>
    /// List 的对象池静态包装。Release 时自动 Clear。
    /// </summary>
    public static class ListPool<T>
    {
        private static readonly ObjectPool<List<T>> _pool = new ObjectPool<List<T>>(
            () => new List<T>(),
            null,
            l => l.Clear());

        public static List<T> Get() => _pool.Get();
        public static void Release(List<T> list) => _pool.Release(list);
    }

    /// <summary>
    /// Dictionary 的对象池静态包装。Release 时自动 Clear。
    /// </summary>
    public static class DictionaryPool<TKey, TValue>
    {
        private static readonly ObjectPool<Dictionary<TKey, TValue>> _pool = new ObjectPool<Dictionary<TKey, TValue>>(
            () => new Dictionary<TKey, TValue>(),
            null,
            d => d.Clear());

        public static Dictionary<TKey, TValue> Get() => _pool.Get();
        public static void Release(Dictionary<TKey, TValue> dict) => _pool.Release(dict);
    }

    /// <summary>
    /// Queue 的对象池静态包装。Release 时自动 Clear。
    /// </summary>
    public static class QueuePool<T>
    {
        private static readonly ObjectPool<Queue<T>> _pool = new ObjectPool<Queue<T>>(
            () => new Queue<T>(),
            null,
            q => q.Clear());

        public static Queue<T> Get() => _pool.Get();
        public static void Release(Queue<T> queue) => _pool.Release(queue);
    }

    /// <summary>
    /// HashSet 的对象池静态包装。Release 时自动 Clear。
    /// </summary>
    public static class HashPool<T>
    {
        private static readonly ObjectPool<HashSet<T>> _pool = new ObjectPool<HashSet<T>>(
            () => new HashSet<T>(),
            null,
            h => h.Clear());

        public static HashSet<T> Get() => _pool.Get();
        public static void Release(HashSet<T> set) => _pool.Release(set);
    }
}
