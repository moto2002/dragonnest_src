using System;

namespace NewFramework.Pool
{
    /// <summary>
    /// TimerMgr 管理的单次 / 重复定时器条目。
    /// 用 SortedSet 做调度，所以必须实现 IComparable 按 triggerTime 升序、
    /// 再按 token 作为同触发时间的稳定 tie-breaker。
    /// </summary>
    public sealed class Timer : IComparable<Timer>, IEquatable<Timer>
    {
        public delegate void Handler(object param);
        public delegate void AccurateHandler(object param, float delay);
        public delegate void IdHandler(object param, int id);

        /// <summary>触发时刻（TimerMgr.Elapsed 时间轴上的绝对时间，单位秒）。</summary>
        public double TriggerTime;

        /// <summary>回调参数。</summary>
        public object Param;

        /// <summary>三种 handler 三选一，其他两个为 null。</summary>
        public Handler OnFire;
        public AccurateHandler OnFireAccurate;
        public IdHandler OnFireWithId;

        /// <summary>是否挂 global pause（true 表示不受暂停影响，原版叫 IsGlobaled）。</summary>
        public bool IsGlobal;

        /// <summary>唯一 token，TimerMgr 外部用它来 KillTimer / TimeLeft / AdjustTimer。</summary>
        public uint Token;

        /// <summary>OnFireWithId 专用 id。</summary>
        public int Id;

        /// <summary>重复间隔（秒），0 或负数表示不重复。</summary>
        public double RepeatInterval;

        /// <summary>剩余重复次数；-1 表示无限。</summary>
        public int RepeatCount;

        /// <summary>是否已经从 SortedSet 中移除、处于对象池里等待复用。</summary>
        public bool IsInPool;

        public int CompareTo(Timer other)
        {
            if (TriggerTime < other.TriggerTime) return -1;
            if (TriggerTime > other.TriggerTime) return 1;
            // 同触发时间，用 token 保持稳定顺序
            return Token.CompareTo(other.Token);
        }

        public bool Equals(Timer other)
        {
            // Token 在 TimerMgr 内唯一，直接比 Token 就够了
            return other != null && Token == other.Token;
        }

        public override bool Equals(object obj) => Equals(obj as Timer);
        public override int GetHashCode() => Token.GetHashCode();
    }
}
