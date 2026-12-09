using System;
using System.Collections.Generic;

namespace NewFramework.Core
{
    /// <summary>
    /// 集中 Tick 调度器（性能基建）。
    ///
    /// 解决的问题：
    ///   大量业务对象各自挂 MonoBehaviour.Update，会产生可观的引擎调用开销（每个 Update 都是一次
    ///   托管↔原生跨界调用），且更新顺序不可控。集中调度后：
    ///     1. 一帧只跨一次界，遍历纯托管列表；
    ///     2. Order 显式控制更新顺序（如 输入 → 逻辑 → 表现）；
    ///     3. Interval 支持降频（AI 10Hz、UI 5Hz），把低频逻辑从每帧里剥离；
    ///     4. 单个回调异常被隔离，不会中断其它系统的 tick。
    ///
    /// 由 GameShell 每帧驱动 Tick(deltaTime)。
    /// </summary>
    public sealed class TickManager : Singleton<TickManager>
    {
        private sealed class Entry
        {
            public uint Id;
            public Action<float> Tick;
            public int Order;
            public float Interval;    // <= 0 表示每帧
            public float Accumulator;
            public bool Removed;
        }

        private readonly Dictionary<uint, Entry> _entries = new Dictionary<uint, Entry>();
        private readonly List<Entry> _sorted = new List<Entry>();
        private readonly List<Entry> _pendingAdd = new List<Entry>();
        private readonly List<uint> _pendingRemove = new List<uint>();

        private uint _nextId = 1;
        private bool _dirtySort;
        private bool _ticking;

        public int Count => _entries.Count;

        /// <summary>累计运行时间（秒）。</summary>
        public float Elapsed { get; private set; }

        /// <summary>
        /// 注册一个 tick。返回 id 用于 Unregister。
        /// </summary>
        /// <param name="tick">回调，参数为本次步进时间（降频时为累计时间）。</param>
        /// <param name="order">越小越先执行。</param>
        /// <param name="interval">降频间隔（秒），&lt;=0 每帧执行。</param>
        public uint Register(Action<float> tick, int order = 0, float interval = 0f)
        {
            if (tick == null) throw new ArgumentNullException(nameof(tick));

            var entry = new Entry
            {
                Id = _nextId++,
                Tick = tick,
                Order = order,
                Interval = interval,
            };

            _entries[entry.Id] = entry;
            if (_ticking) _pendingAdd.Add(entry);
            else { _sorted.Add(entry); _dirtySort = true; }

            return entry.Id;
        }

        public void Unregister(uint id)
        {
            if (id == 0) return;

            if (_ticking)
            {
                _pendingRemove.Add(id);
                if (_entries.TryGetValue(id, out Entry entry)) entry.Removed = true;
                return;
            }

            RemoveNow(id);
        }

        private void RemoveNow(uint id)
        {
            if (!_entries.TryGetValue(id, out Entry entry)) return;
            entry.Removed = true;
            _entries.Remove(id);
            _sorted.Remove(entry);
        }

        /// <summary>每帧驱动。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            Elapsed += deltaTime;

            if (_dirtySort) RebuildSorted();

            _ticking = true;
            for (int i = 0; i < _sorted.Count; i++)
            {
                Entry entry = _sorted[i];
                if (entry.Removed) continue;

                float step;
                if (entry.Interval > 0f)
                {
                    entry.Accumulator += deltaTime;
                    if (entry.Accumulator < entry.Interval) continue;
                    step = entry.Accumulator;
                    entry.Accumulator = 0f;
                }
                else
                {
                    step = deltaTime;
                }

                try { entry.Tick(step); }
                catch (Exception ex)
                {
                    // 带堆栈定位：tick 回调异常不中断其它 tick，但必须能追到根因
                    XDebug.singleton.AddErrorLog("[TickManager] tick 异常 id=", entry.Id.ToString(),
                                                 " ", ex.Message, "\n", ex.StackTrace);
                }
            }
            _ticking = false;

            ApplyPending();
        }

        public void Clear()
        {
            _entries.Clear();
            _sorted.Clear();
            _pendingAdd.Clear();
            _pendingRemove.Clear();
            _dirtySort = false;
            Elapsed = 0f;
        }

        public override void Uninit() => Clear();

        // ============================================================
        //  内部
        // ============================================================

        private void ApplyPending()
        {
            if (_pendingRemove.Count > 0)
            {
                for (int i = 0; i < _pendingRemove.Count; i++) RemoveNow(_pendingRemove[i]);
                _pendingRemove.Clear();
            }

            if (_pendingAdd.Count > 0)
            {
                for (int i = 0; i < _pendingAdd.Count; i++)
                {
                    Entry entry = _pendingAdd[i];
                    if (!entry.Removed) _sorted.Add(entry);
                }
                _pendingAdd.Clear();
                _dirtySort = true;
            }
        }

        private void RebuildSorted()
        {
            _sorted.Sort((a, b) =>
            {
                int cmp = a.Order.CompareTo(b.Order);
                return cmp != 0 ? cmp : a.Id.CompareTo(b.Id);
            });
            _dirtySort = false;
        }
    }
}
