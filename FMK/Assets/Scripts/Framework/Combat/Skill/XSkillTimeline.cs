using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能时间轴（P9-4.8）：按 At/End 调度事件，支持暂停/恢复/取消/倍速。
    ///
    /// 规则：
    ///   - 同一时间点按注册顺序稳定触发（先 Add 先执行）；
    ///   - 持续事件（End &gt; At）先触发 Begin，到达 End 再触发 End；
    ///   - Cancel 后立即停止，未完成的 End 回调不再触发；
    ///   - 逐帧按排序游标推进，不重复遍历已触发事件。
    /// </summary>
    public sealed class XSkillTimeline
    {
        private const float Epsilon = 0.0001f;

        private sealed class Entry
        {
            public float At;
            public int Seq;
            public XSkillTimelineEvent Event;
            public Action Callback;
            public bool Fired;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Entry> _active = new List<Entry>();
        private readonly List<ISkillEventSink> _sinks = new List<ISkillEventSink>();

        private int _seq;
        private bool _finished;

        /// <summary>当前时间（秒）。</summary>
        public float Time { get; private set; }

        /// <summary>总时长：所有事件/回调的最大时刻。</summary>
        public float Duration { get; private set; }

        /// <summary>播放倍速（&lt;= 0 视为暂停）。</summary>
        public float Speed { get; set; } = 1f;

        public bool IsPaused { get; private set; }

        public bool IsPlaying { get; private set; }

        public bool IsCancelled { get; private set; }

        public bool IsFinished => this._finished;

        public int EventCount => this._entries.Count;

        /// <summary>事件开始回调（含回调标记之外的真实技能事件）。</summary>
        public event Action<XSkillTimelineEvent> OnEventBegin;

        /// <summary>持续事件结束回调。</summary>
        public event Action<XSkillTimelineEvent> OnEventEnd;

        public event Action OnFinished;

        public event Action OnCancelled;

        // ============================================================
        //  构建
        // ============================================================

        public void AddSink(ISkillEventSink sink)
        {
            if (sink == null || this._sinks.Contains(sink)) return;
            this._sinks.Add(sink);
        }

        public void RemoveSink(ISkillEventSink sink)
        {
            if (sink == null) return;
            this._sinks.Remove(sink);
        }

        /// <summary>注册技能事件（同一对象可复用，Sequence 会被重写）。</summary>
        public XSkillTimeline AddEvent(XSkillTimelineEvent evt)
        {
            if (evt == null) return this;

            evt.Sequence = this._seq++;
            var entry = new Entry
            {
                At = evt.At,
                Seq = evt.Sequence,
                Event = evt,
            };
            this.InsertEntry(entry);
            this.Duration = Mathf.Max(this.Duration, evt.HasEnd ? evt.End : evt.At);
            return this;
        }

        public XSkillTimeline AddEvent(XSkillEventType type, float at, string key = null, object payload = null)
        {
            return this.AddEvent(new XSkillTimelineEvent(type, at, key, payload));
        }

        public XSkillTimeline AddEvent(XSkillEventType type, float at, float end, string key = null, object payload = null)
        {
            return this.AddEvent(new XSkillTimelineEvent(type, at, key, payload).WithEnd(end));
        }

        /// <summary>注册内部时序回调（阶段切换/时间轴自测用，不投递给 Sink）。</summary>
        public XSkillTimeline AddCallback(float at, Action callback)
        {
            if (callback == null) return this;

            var entry = new Entry
            {
                At = at,
                Seq = this._seq++,
                Callback = callback,
            };
            this.InsertEntry(entry);
            this.Duration = Mathf.Max(this.Duration, at);
            return this;
        }

        // ============================================================
        //  播放控制
        // ============================================================

        /// <summary>回到 0 点并开始播放。</summary>
        public void Play()
        {
            this.Time = 0f;
            this._finished = false;
            this.IsCancelled = false;
            this.IsPaused = false;
            this.IsPlaying = true;
            this._active.Clear();
            for (int i = 0; i < this._entries.Count; i++)
            {
                this._entries[i].Fired = false;
            }
        }

        public void Pause()
        {
            if (!this.IsPlaying || this._finished || this.IsCancelled) return;
            this.IsPaused = true;
        }

        public void Resume()
        {
            this.IsPaused = false;
        }

        /// <summary>取消：停止推进，未完成的 End 回调不再触发。</summary>
        public void Cancel()
        {
            if (this.IsCancelled) return;
            this.IsCancelled = true;
            this.IsPlaying = false;
            this._active.Clear();
            this.OnCancelled?.Invoke();
        }

        // ============================================================
        //  推进
        // ============================================================

        public void Tick(float deltaTime)
        {
            if (!this.IsPlaying || this.IsPaused || this.IsCancelled || this._finished) return;
            if (deltaTime < 0f) deltaTime = 0f;

            this.Time += deltaTime * Mathf.Max(0f, this.Speed);
            this.Pump();

            if (this.IsCancelled || this._finished) return;
            if (this.Time >= this.Duration - Epsilon)
            {
                this.Finish();
            }
        }

        // ============================================================
        //  内部
        // ============================================================

        private void Pump()
        {
            for (int i = 0; i < this._entries.Count; i++)
            {
                Entry entry = this._entries[i];
                if (entry.Fired) continue;
                if (entry.At > this.Time + Epsilon) break;

                entry.Fired = true;
                this.Fire(entry);
                if (this.IsCancelled) return;
            }

            while (this._active.Count > 0 && this.Time >= this._active[0].Event.End - Epsilon)
            {
                Entry entry = this._active[0];
                this._active.RemoveAt(0);
                this.FireEnd(entry);
                if (this.IsCancelled) return;
            }
        }

        private void Fire(Entry entry)
        {
            if (entry.Callback != null)
            {
                entry.Callback();
                return;
            }

            XSkillTimelineEvent evt = entry.Event;
            for (int i = 0; i < this._sinks.Count; i++)
            {
                XSkillEventDispatcher.Dispatch(this._sinks[i], evt, false);
            }
            this.OnEventBegin?.Invoke(evt);

            if (evt.HasEnd && !this.IsCancelled)
            {
                this.Activate(entry);
            }
        }

        private void FireEnd(Entry entry)
        {
            XSkillTimelineEvent evt = entry.Event;
            for (int i = 0; i < this._sinks.Count; i++)
            {
                XSkillEventDispatcher.Dispatch(this._sinks[i], evt, true);
            }
            this.OnEventEnd?.Invoke(evt);
        }

        private void Finish()
        {
            if (this._finished) return;
            this._finished = true;
            this.IsPlaying = false;
            this.OnFinished?.Invoke();
        }

        private void InsertEntry(Entry entry)
        {
            int index = this._entries.Count;
            while (index > 0 && Compare(this._entries[index - 1], entry) > 0)
            {
                index--;
            }
            this._entries.Insert(index, entry);
        }

        private void Activate(Entry entry)
        {
            int index = this._active.Count;
            while (index > 0 && CompareEnd(this._active[index - 1], entry) > 0)
            {
                index--;
            }
            this._active.Insert(index, entry);
        }

        /// <summary>开始时刻优先，其次注册顺序。</summary>
        private static int Compare(Entry a, Entry b)
        {
            if (a.At < b.At) return -1;
            if (a.At > b.At) return 1;
            return a.Seq.CompareTo(b.Seq);
        }

        /// <summary>结束时刻优先，其次注册顺序。</summary>
        private static int CompareEnd(Entry a, Entry b)
        {
            if (a.Event.End < b.Event.End) return -1;
            if (a.Event.End > b.Event.End) return 1;
            return a.Seq.CompareTo(b.Seq);
        }
    }
}
