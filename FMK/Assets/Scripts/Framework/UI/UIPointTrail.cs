using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NewFramework.UI
{
    /// <summary>
    /// 点迹控件（原版 src/UIPointTrail.cs 的 UGUI 等价实现，P10-G4b）。
    ///
    /// 原版是 NGUI UIWidget 子类：OnFill 把每个 KeyPoint 展开成一个四边形（UV 0..1，颜色取控件色），
    /// 数据老化/尺寸归一化在 UIPointTrail 自身。
    /// 本工程改为 UGUI MaskableGraphic：点缓冲抽到 <see cref="PointTrailBuffer"/>（纯逻辑、可单测），
    /// 本类只负责顶点生成与每帧重建。
    ///
    /// 用法：
    ///   trail.AddPoint(localPos);      // 拖尾点（本地坐标，UI 层单位）
    ///   trail.SetNewQueue();           // 断笔（下一次 AddPoint 起新队列）
    /// </summary>
    public sealed class UIPointTrail : MaskableGraphic
    {
        [Tooltip("单点四边形基准尺寸（原版 mMaxSize，默认 64）")]
        public float maxSize = 64f;

        [Tooltip("点的存活时长（原版 mPointTime）")]
        public float pointTime = 1f;

        private readonly PointTrailBuffer _buffer = new PointTrailBuffer();

        /// <summary>底层的纯逻辑缓冲（单测/外部驱动用）。</summary>
        public PointTrailBuffer Buffer => _buffer;

        /// <summary>加入一个拖尾点（本地坐标；时间取 unscaledTime，与原版 RealTime 语义一致）。</summary>
        public void AddPoint(Vector3 localPos)
        {
            AddPoint(localPos, Time.unscaledTime);
        }

        /// <summary>加入一个拖尾点并指定入队时间（与原版 AddPoint(pos, time) 一致）。</summary>
        public void AddPoint(Vector3 localPos, float time)
        {
            _buffer.AddPoint(localPos, time);
            SetVerticesDirty();
        }

        /// <summary>断笔：下一次 AddPoint 起新队列（原版 SetNewQueue）。</summary>
        public void SetNewQueue()
        {
            _buffer.SetNewQueue();
        }

        /// <summary>清空全部点（原版无对应接口；切界面时用）。</summary>
        public void Clear()
        {
            _buffer.Clear();
            SetVerticesDirty();
        }

        private void Update()
        {
            _buffer.PointTime = pointTime;
            if (!_buffer.HasPoints) return;
            _buffer.Update(Time.unscaledTime);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            IReadOnlyList<Queue<PointTrailBuffer.KeyPoint>> queues = _buffer.Queues;
            for (int q = 0; q < queues.Count; q++)
            {
                Queue<PointTrailBuffer.KeyPoint> queue = queues[q];
                if (queue.Count == 0) continue;

                foreach (PointTrailBuffer.KeyPoint kp in queue)
                {
                    float half = kp.Size * maxSize * 0.5f;
                    Vector3 c = kp.Point;
                    int start = vh.currentVertCount;

                    vh.AddVert(new Vector3(c.x - half, c.y - half), color, new Vector2(0f, 0f));
                    vh.AddVert(new Vector3(c.x - half, c.y + half), color, new Vector2(0f, 1f));
                    vh.AddVert(new Vector3(c.x + half, c.y + half), color, new Vector2(1f, 1f));
                    vh.AddVert(new Vector3(c.x + half, c.y - half), color, new Vector2(1f, 0f));

                    vh.AddTriangle(start, start + 1, start + 2);
                    vh.AddTriangle(start, start + 2, start + 3);
                }
            }
        }
    }
}
