using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Pool
{
    /// <summary>
    /// 定时器管理器。原版 XUtliPoolLib.XTimerMgr（363 行）—— 完整重写 + 重复触发扩展。
    ///
    /// 原版关键设计：
    ///   1. 内嵌 class XTimer : IComparable + IHere → 让 XHeap 用 O(1) Adjust
    ///   2. XHeap&lt;XTimer&gt; 做触发时间最小堆（堆顶永远是最近要触发的 timer）
    ///   3. Queue&lt;XTimer&gt; 对象池复用（避免每帧 new）
    ///   4. Dictionary&lt;uint token, XTimer&gt; 映射（外部 KillTimer / TimeLeft）
    ///   5. 3 种 handler 签名（原版）：ElapsedEventHandler / ElapsedIDEventHandler / AccurateElapsedEventHandler
    ///   6. GlobalTimer 不受 KillTimerAll 影响（退出场景保留全局计时器）
    ///   7. AdjustTimer 动态改间隔（用 XHeap.Adjust 方向判断）
    ///
    /// 我们加的扩展（原版没有）：
    ///   repeatCount   —— 触发次数（0=一次性，-1=无限，正整数=次数）
    ///   repeatInterval —— 重复间隔（秒）
    ///   这两个参数默认 0/0，完全向后兼容原版调用。
    /// </summary>
    public sealed class TimerMgr : Singleton<TimerMgr>
    {
        // —— Handler 签名（原版三种）——
        public delegate void ElapsedEventHandler(object param);
        public delegate void AccurateElapsedEventHandler(object param, float delay);
        public delegate void ElapsedIDEventHandler(object param, int id);

        // —— XTimer 内嵌类 ——
        private sealed class XTimer : IComparable<XTimer>, IHere
        {
            public double TriggerTime;
            public object Param;
            public object Handler;
            public bool Global;
            public uint Token;
            public int Here { get; set; } = -1;
            public bool IsInPool { get; set; }
            public int Id { get; set; } = -1;

            /// <summary>剩余触发次数（0=一次性，-1=无限）。原版没有，我们加的扩展。</summary>
            public int RepeatCount;
            /// <summary>重复间隔（秒）。0 表示默认用首次 delay。</summary>
            public float RepeatInterval;

            public XTimer() { }

            public static XTimer Create(double trigger, object handler, object param,
                uint token, bool global, int id,
                int repeatCount, float repeatInterval)
            {
                var t = new XTimer();
                t.Refine(trigger, handler, param, token, global, id, repeatCount, repeatInterval);
                return t;
            }

            public void Refine(double trigger, object handler, object param,
                uint token, bool global, int id,
                int repeatCount, float repeatInterval)
            {
                TriggerTime = trigger;
                Handler = handler;
                Param = param;
                Global = global;
                Token = token;
                Here = -1;
                IsInPool = false;
                Id = id;
                RepeatCount = repeatCount;
                RepeatInterval = repeatInterval;
            }

            public void Refine(double trigger) => TriggerTime = trigger;

            public void Fire(float delta)
            {
                if (Handler is AccurateElapsedEventHandler acc)
                    acc(Param, delta);
                else if (Handler is ElapsedIDEventHandler idH)
                    idH(Param, Id);
                else if (Handler is ElapsedEventHandler h)
                    h(Param);
            }

            public int CompareTo(XTimer other)
            {
                if (Math.Abs(TriggerTime - other.TriggerTime) < double.Epsilon)
                    return (int)(Token - other.Token);
                return TriggerTime >= other.TriggerTime ? 1 : -1;
            }

            public double TimeLeft(TimerMgr mgr) => TriggerTime - mgr._elapsed;
        }

        // —— 字段 ——
        private uint _token;
        private double _elapsed;
        private readonly Queue<XTimer> _pool = new Queue<XTimer>();
        private readonly XHeap<XTimer> _timers = new XHeap<XTimer>();
        private readonly Dictionary<uint, XTimer> _dict = new Dictionary<uint, XTimer>(40);
        private float _intervalTime;

        public bool NeedFixedUpdate { get; private set; }
        public bool update = true;

        /// <summary>游戏运行时间（秒，double 精度）。原版 XTimerMgr.Elapsed。</summary>
        public double Elapsed => _elapsed;

        public override bool Init() => true;

        public override void Uninit()
        {
            _timers.Clear();
            _dict.Clear();
            _pool.Clear();
            _token = 0;
            _elapsed = 0;
        }

        // ============================================================
        //  SetTimer 家族（原版 4 种 + 可选重复扩展）
        // ============================================================

        public uint SetTimer(float delay, ElapsedEventHandler handler, object param,
            int repeatCount = 0, float repeatInterval = 0f)
        {
            _token++;
            if (delay <= 0f)
            {
                handler(param);
                return _token;
            }
            double trigger = _elapsed + Math.Round(delay, 3);
            var timer = GetTimer(trigger, handler, param, _token, false, -1, repeatCount,
                repeatInterval > 0f ? repeatInterval : delay);
            _timers.PushHeap(timer);
            _dict[_token] = timer;
            return _token;
        }

        public uint SetTimer<TEnum>(float delay, ElapsedIDEventHandler handler, object param, TEnum e,
            int repeatCount = 0, float repeatInterval = 0f) where TEnum : struct
        {
            _token++;
            int id = Convert.ToInt32(e);
            if (delay <= 0f)
            {
                handler(param, id);
                return _token;
            }
            double trigger = _elapsed + Math.Round(delay, 3);
            var timer = GetTimer(trigger, handler, param, _token, false, id, repeatCount,
                repeatInterval > 0f ? repeatInterval : delay);
            _timers.PushHeap(timer);
            _dict[_token] = timer;
            return _token;
        }

        public uint SetGlobalTimer(float delay, ElapsedEventHandler handler, object param,
            int repeatCount = 0, float repeatInterval = 0f)
        {
            _token++;
            if (delay <= 0f)
            {
                handler(param);
                return _token;
            }
            double trigger = _elapsed + Math.Round(delay, 3);
            var timer = GetTimer(trigger, handler, param, _token, true, -1, repeatCount,
                repeatInterval > 0f ? repeatInterval : delay);
            _timers.PushHeap(timer);
            _dict[_token] = timer;
            return _token;
        }

        public uint SetTimerAccurate(float delay, AccurateElapsedEventHandler handler, object param,
            int repeatCount = 0, float repeatInterval = 0f)
        {
            _token++;
            if (delay <= 0f)
            {
                handler(param, 0f);
                return _token;
            }
            double trigger = _elapsed + Math.Round(delay, 3);
            var timer = GetTimer(trigger, handler, param, _token, false, -1, repeatCount,
                repeatInterval > 0f ? repeatInterval : delay);
            _timers.PushHeap(timer);
            _dict[_token] = timer;
            return _token;
        }

        // ============================================================
        //  Kill / Adjust / Query
        // ============================================================

        public void KillTimer(uint token)
        {
            if (token == 0 || !_dict.TryGetValue(token, out var timer)) return;
            _timers.PopHeapAt(timer.Here);
            Discard(timer);
        }

        public void KillTimerAll()
        {
            var toKill = new List<XTimer>();
            foreach (var t in _dict.Values)
            {
                if (!t.Global && !t.IsInPool) toKill.Add(t);
            }
            for (int i = 0; i < toKill.Count; i++)
                KillTimer(toKill[i].Token);
        }

        public void AdjustTimer(float delay, uint token, bool closed = false)
        {
            if (!_dict.TryGetValue(token, out var timer) || timer.IsInPool) return;

            double trigger = closed
                ? _elapsed - (UnityEngine.Time.deltaTime * 0.5) + Math.Round(delay, 3)
                : _elapsed + Math.Round(delay, 3);

            double oldTrigger = timer.TriggerTime;
            timer.Refine(trigger);
            _timers.Adjust(timer, trigger < oldTrigger);
        }

        public double TimeLeft(uint token)
        {
            if (_dict.TryGetValue(token, out var timer))
                return timer.TimeLeft(this);
            return 0;
        }

        // ============================================================
        //  驱动入口
        // ============================================================

        public void Update(float deltaT)
        {
            if (!update) return;
            _elapsed += deltaT;
            _intervalTime += deltaT;
            if (_intervalTime > 0.1f) { _intervalTime = 0f; NeedFixedUpdate = true; }
            TriggerTimers();
        }

        public void PostUpdate() { NeedFixedUpdate = false; }

        // ============================================================
        //  内部
        // ============================================================

        private void TriggerTimers()
        {
            while (_timers.HeapSize > 0)
            {
                var top = _timers.Peek();
                float delta = (float)(_elapsed - top.TriggerTime);
                if (delta < 0f) break;

                var timer = _timers.PopHeap();
                // —— 重复触发：决定要不要 Discard 还是重新入堆 ——
                if (timer.RepeatCount == 0)
                {
                    // 一次性 → Fire 后 Discard
                    Discard(timer);
                    timer.Fire(delta);
                }
                else
                {
                    // 有重复 → Fire 后重新安排
                    timer.Fire(delta);
                    if (timer.RepeatCount > 0) timer.RepeatCount--;
                    // 无限 (-1) 或 正数 未耗尽 → 重新入堆
                    if (timer.RepeatCount != 0)
                    {
                        timer.Refine(_elapsed + Math.Round(timer.RepeatInterval, 3));
                        _timers.PushHeap(timer);
                        // 不 Discard（还在 _dict 里）
                    }
                    else
                    {
                        Discard(timer);
                    }
                }
            }
        }

        private void Discard(XTimer timer)
        {
            if (timer.IsInPool) return;
            if (_dict.Remove(timer.Token))
            {
                timer.IsInPool = true;
                _pool.Enqueue(timer);
            }
        }

        private XTimer GetTimer(double trigger, object handler, object param,
            uint token, bool global, int id,
            int repeatCount, float repeatInterval)
        {
            if (_pool.Count > 0)
            {
                var t = _pool.Dequeue();
                t.Refine(trigger, handler, param, token, global, id, repeatCount, repeatInterval);
                return t;
            }
            return XTimer.Create(trigger, handler, param, token, global, id, repeatCount, repeatInterval);
        }
    }
}
