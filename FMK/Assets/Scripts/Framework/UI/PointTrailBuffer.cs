using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// 点迹缓冲（对应原版 src/UIPointTrail.cs 的数据部分，P10-G4b）。
    ///
    /// 语义与原版一致：
    ///   - 多个 FIFO 队列（SetNewQueue 后下一次 AddPoint 换新队列）；
    ///   - AddPoint 时若与上一点距离在 (1, 50) 内，插入一个中点 KeyPoint（非主点）平滑拖尾；
    ///   - Update(now)：移除 now - enqueueTime > pointTime 的旧点；
    ///   - 每个队列内按顺序把 size 归一化为 (index+1)/count（头细尾粗的渐变）。
    /// 渲染交由 <see cref="UIPointTrail"/>（UGUI MaskableGraphic）。
    /// </summary>
    public sealed class PointTrailBuffer
    {
        public sealed class KeyPoint
        {
            public Vector3 Point;
            public float EnqueueTime;
            public float Size = 1f;
            public bool MainPoint = true;
        }

        /// <summary>点的存活时长（原版 mPointTime）。</summary>
        public float PointTime = 1f;

        private readonly List<Queue<KeyPoint>> _queues = new List<Queue<KeyPoint>>();
        private Queue<KeyPoint> _current;
        private bool _newQueue = true;
        private KeyPoint _last;

        /// <summary>全部队列（渲染遍历用）。</summary>
        public IReadOnlyList<Queue<KeyPoint>> Queues => _queues;

        /// <summary>是否还有存活点（渲染可跳过空帧）。</summary>
        public bool HasPoints
        {
            get
            {
                for (int i = 0; i < _queues.Count; i++)
                    if (_queues[i].Count > 0) return true;
                return false;
            }
        }

        /// <summary>加入一个拖尾点（time = 入队时间，与原版参数一致）。</summary>
        public void AddPoint(Vector3 pos, float time)
        {
            var key = new KeyPoint { Point = pos, EnqueueTime = time, Size = 1f, MainPoint = true };

            if (_newQueue)
            {
                _current = GetEmptyQueue();
                _newQueue = false;
                _last = null; // 新队列不跨队列插中点（原版 mLastPoint 保留但队列已换，中点仅在同队列有效）
            }

            if (_current != null)
            {
                if (_current.Count > 0 && _last != null)
                {
                    float dist = Vector3.Distance(_last.Point, key.Point);
                    if (dist > 1f && dist < 50f)
                    {
                        _current.Enqueue(new KeyPoint
                        {
                            Point = (_last.Point + key.Point) / 2f,
                            EnqueueTime = (_last.EnqueueTime + key.EnqueueTime) / 2f,
                            Size = (_last.Size + key.Size) / 2f,
                            MainPoint = false,
                        });
                    }
                }
                _last = key;
                _current.Enqueue(key);
            }
        }

        /// <summary>标记下一次 AddPoint 开启新队列（原版 SetNewQueue，断笔）。</summary>
        public void SetNewQueue()
        {
            _newQueue = true;
        }

        /// <summary>按当前时间裁剪过期点并归一化尺寸（原版 OnUpdate/UpdateQueue）。</summary>
        public void Update(float now)
        {
            for (int i = 0; i < _queues.Count; i++)
            {
                Queue<KeyPoint> queue = _queues[i];
                if (queue.Count == 0) continue;

                KeyPoint head = queue.Peek();
                while (head != null && now - head.EnqueueTime > PointTime)
                {
                    queue.Dequeue();
                    head = queue.Count > 0 ? queue.Peek() : null;
                }

                int index = 0;
                int count = queue.Count;
                foreach (KeyPoint kp in queue)
                {
                    kp.Size = count > 0 ? (float)(index + 1) / count : 0f;
                    index++;
                }
            }
        }

        /// <summary>清空全部队列（原版无对应接口；切界面时用，不影响等价性）。</summary>
        public void Clear()
        {
            for (int i = 0; i < _queues.Count; i++) _queues[i].Clear();
            _last = null;
            _current = null;
            _newQueue = true;
        }

        private Queue<KeyPoint> GetEmptyQueue()
        {
            for (int i = 0; i < _queues.Count; i++)
            {
                if (_queues[i].Count == 0) return _queues[i];
            }
            var queue = new Queue<KeyPoint>();
            _queues.Add(queue);
            return queue;
        }
    }
}
