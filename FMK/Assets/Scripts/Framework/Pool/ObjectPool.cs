using System;
using System.Collections.Generic;

namespace NewFramework.Pool
{
    /// <summary>
    /// 通用泛型对象池。用 Stack 存闲置对象，支持 CreateObj/OnGet/OnRelease 委托注入，
    /// 并在静态 AllPools 中注册所有实例便于全局监控。
    /// </summary>
    public class ObjectPool<T> : IObjectPool
    {
        public delegate T CreateObj();

        // —— 静态注册表 ——
        private static readonly List<IObjectPool> _allPools = new List<IObjectPool>();

        /// <summary>所有已创建的对象池实例，只读访问。</summary>
        public static IReadOnlyList<IObjectPool> AllPools => _allPools;

        // —— 实例字段 ——
        private readonly Stack<T> _stack = new Stack<T>();
        private readonly CreateObj _creator;
        private readonly Action<T> _onGet;
        private readonly Action<T> _onRelease;

        /// <summary>池中总对象数（活跃 + 闲置）。</summary>
        public int TotalCount { get; private set; }

        /// <summary>当前借出的活跃对象数。</summary>
        public int ActiveCount => TotalCount - InactiveCount;

        /// <summary>池中等待被借用的闲置对象数。</summary>
        public int InactiveCount => _stack.Count;

        /// <summary>
        /// 创建一个对象池。
        /// </summary>
        /// <param name="creator">当池空时用于生产新实例的委托，不可为 null。</param>
        /// <param name="onGet">对象被借出时的回调（可以为 null）。</param>
        /// <param name="onRelease">对象被归还时的回调（可以为 null）。</param>
        public ObjectPool(CreateObj creator, Action<T> onGet = null, Action<T> onRelease = null)
        {
            _creator = creator ?? throw new ArgumentNullException(nameof(creator));
            _onGet = onGet;
            _onRelease = onRelease;
            _allPools.Add(this);
        }

        /// <summary>
        /// 从池中取一个对象。若池空则调用 creator 生产新实例。
        /// </summary>
        public T Get()
        {
            T item;
            if (_stack.Count == 0)
            {
                item = _creator();
                TotalCount++;
            }
            else
            {
                item = _stack.Pop();
            }

            _onGet?.Invoke(item);
            return item;
        }

        /// <summary>
        /// 将对象归还池中。不会自动清空内容——这是 onRelease 回调的职责。
        /// </summary>
        public void Release(T item)
        {
            _onRelease?.Invoke(item);
            _stack.Push(item);
        }

        /// <summary>
        /// 清空静态注册表。注意：不会清空各池自身的 stack——
        /// 那是各池实例独立的生命周期。调用后 AllPools 不再包含任何池。
        /// </summary>
        public static void ClearAll() => _allPools.Clear();

        /// <summary>
        /// 从静态注册表中移除当前池实例（调用后 AllPools 不再追踪它）。
        /// </summary>
        public void Unregister()
        {
            _allPools.Remove(this);
        }
    }
}
