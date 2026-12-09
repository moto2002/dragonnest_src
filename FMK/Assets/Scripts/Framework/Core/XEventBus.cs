using System;
using System.Collections.Generic;

namespace NewFramework.Core
{
    /// <summary>
    /// 轻量类型化事件总线（框架级跨模块解耦）。
    ///
    /// 设计：
    ///   - 以事件类型 T 作为通道，<see cref="Subscribe{T}"/> / <see cref="Publish{T}"/> 强类型、无字符串魔法；
    ///   - 每个处理器独立 try/catch，单个处理器抛异常不影响同事件其他订阅者；
    ///   - <see cref="Subscribe{T}"/> 返回可释放令牌，配合 using 自动退订；
    ///   - 仅面向主线程的"低频业务事件"（打开界面、货币变化、网络状态等），
    ///     不要用于每帧高频数据（那类数据应走 Tick / 直接引用）。
    /// </summary>
    public sealed class XEventBus : Singleton<XEventBus>
    {
        /// <summary>非泛型通道接口，便于按 Type 存放不同类型的处理器列表。</summary>
        private interface IChannel
        {
            int Count { get; }
            void Publish(object payload);
            void Clear();
        }

        /// <summary>某一事件类型 T 的处理器通道。</summary>
        private sealed class Channel<T> : IChannel
        {
            public readonly List<Action<T>> Handlers = new List<Action<T>>();
            private readonly object _gate = new object();

            public int Count
            {
                get { lock (_gate) { return Handlers.Count; } }
            }

            public void Add(Action<T> handler)
            {
                if (handler == null) return;
                lock (_gate) { Handlers.Add(handler); }
            }

            public bool Remove(Action<T> handler)
            {
                if (handler == null) return false;
                lock (_gate)
                {
                    int idx = Handlers.LastIndexOf(handler);
                    if (idx < 0) return false;
                    Handlers.RemoveAt(idx);
                    return true;
                }
            }

            public void Publish(object payload)
            {
                Action<T>[] snapshot;
                lock (_gate)
                {
                    if (Handlers.Count == 0) return;
                    snapshot = Handlers.ToArray();
                }

                T evt = (T)payload;
                for (int i = 0; i < snapshot.Length; i++)
                {
                    try
                    {
                        snapshot[i](evt);
                    }
                    catch (Exception ex)
                    {
                        GameDebug.singleton.Error("[XEventBus] 事件处理器异常 type=", typeof(T).Name,
                                                  " err=", ex.Message);
                    }
                }
            }

            public void Clear()
            {
                lock (_gate) { Handlers.Clear(); }
            }
        }

        private readonly Dictionary<Type, IChannel> _channels = new Dictionary<Type, IChannel>();
        private readonly object _gate = new object();

        /// <summary>事件类型 T 当前的订阅者数量（测试 / 调试用）。</summary>
        public int GetHandlerCount<T>()
        {
            IChannel ch;
            lock (_gate) { _channels.TryGetValue(typeof(T), out ch); }
            return ch != null ? ch.Count : 0;
        }

        /// <summary>订阅事件 T；返回令牌，Dispose 即退订。</summary>
        public IDisposable Subscribe<T>(Action<T> handler)
        {
            if (handler == null) return new Token<T>(this, null);

            IChannel ch;
            lock (_gate)
            {
                if (!_channels.TryGetValue(typeof(T), out ch))
                {
                    ch = new Channel<T>();
                    _channels[typeof(T)] = ch;
                }
            }
            ((Channel<T>)ch).Add(handler);
            return new Token<T>(this, handler);
        }

        /// <summary>退订事件 T（未订阅时静默）。</summary>
        public void Unsubscribe<T>(Action<T> handler)
        {
            IChannel ch;
            lock (_gate) { _channels.TryGetValue(typeof(T), out ch); }
            var typed = ch as Channel<T>;
            if (typed != null) typed.Remove(handler);
        }

        /// <summary>发布事件 T；无订阅者时静默返回。</summary>
        public void Publish<T>(T evt)
        {
            IChannel ch;
            lock (_gate) { _channels.TryGetValue(typeof(T), out ch); }
            if (ch != null) ch.Publish(evt);
        }

        /// <summary>清空事件 T 的订阅者。</summary>
        public void Clear<T>()
        {
            IChannel ch;
            lock (_gate) { _channels.TryGetValue(typeof(T), out ch); }
            if (ch != null) ch.Clear();
        }

        /// <summary>清空全部事件订阅（退出登录 / 切场景时使用）。</summary>
        public void ClearAll()
        {
            IChannel[] all;
            lock (_gate)
            {
                all = new IChannel[_channels.Count];
                _channels.Values.CopyTo(all, 0);
                _channels.Clear();
            }
            for (int i = 0; i < all.Length; i++) all[i].Clear();
        }

        /// <summary>订阅令牌：Dispose 时从总线退订（幂等）。</summary>
        private sealed class Token<T> : IDisposable
        {
            private XEventBus _bus;
            private Action<T> _handler;

            public Token(XEventBus bus, Action<T> handler)
            {
                _bus = bus;
                _handler = handler;
            }

            public void Dispose()
            {
                if (_bus == null) return;
                var bus = _bus;
                var handler = _handler;
                _bus = null;
                _handler = null;
                bus.Unsubscribe(handler);
            }
        }
    }
}
