using System;
using System.Collections.Generic;

namespace NewFramework.Pool
{
    /// <summary>
    /// 最小堆（Min-Heap）。原版 XUtliPoolLib.XHeap<T>（201 行）。
    /// 元素类型 T 必须同时实现 IComparable&lt;T&gt;（比较优先级）和 IHere（堆内索引 O(1) 维护）。
    ///
    /// 接口：
    ///   PushHeap(item)            —— 入堆，自动堆化上升
    ///   PopHeap()                 —— 弹最小，返回 default(T) 时检查 HeapSize==0
    ///   PopHeapAt(idx)            —— 按堆内索引删除（定时器 Kill 时用）
    ///   Adjust(item, downwards)   —— 动态改变优先级后调整堆位置
    ///   Peek()                    —— 看堆顶不弹
    ///   Clear() / HeapSize        —— 清理 / 容量
    ///   static MakeHeap / HeapSort —— 原地堆化 / 堆排序
    /// </summary>
    public sealed class XHeap<T> where T : class, IComparable<T>, IHere
    {
        private readonly List<T> _heap = new List<T>();
        private int _heapSize;

        public int HeapSize => _heapSize;

        public void PushHeap(T item)
        {
            // 用复用槽（PopHeap 后留下的 default 位置），避免每次 Add 扩容
            int count = _heap.Count;
            if (_heapSize < count)
                _heap[_heapSize] = item;
            else
                _heap.Add(item);

            item.Here = _heapSize;
            HeapifyUp(_heap, _heapSize);
            _heapSize++;
        }

        public T PopHeap()
        {
            if (_heapSize == 0) return null;

            _heapSize--;
            Swap(_heap, 0, _heapSize);
            HeapifyDown(_heap, 0, _heapSize);

            T result = _heap[_heapSize];
            result.Here = -1;
            _heap[_heapSize] = null; // 给复用槽留空
            return result;
        }

        /// <summary>按堆内索引删除。对应原版 XTimerMgr.KillTimer 时用 timer.Here 直接定位。</summary>
        public void PopHeapAt(int idx)
        {
            if (_heapSize <= 0 || idx < 0 || idx >= _heapSize) return;

            _heapSize--;
            Swap(_heap, idx, _heapSize);

            // 方向判断：新换上来的那个元素（原堆尾）跟旧堆顶位置比
            T moved = _heap[_heapSize];
            if (moved.CompareTo(_heap[idx]) < 0)
                HeapifyDown(_heap, idx, _heapSize);
            else if (moved.CompareTo(_heap[idx]) > 0)
                HeapifyUp(_heap, idx);

            moved.Here = -1;
            _heap[_heapSize] = null;
        }

        /// <summary>元素优先级变了，向上或向下调整。对应原版 AdjustTimer。</summary>
        public void Adjust(T item, bool downwards)
        {
            if (_heapSize > 1)
            {
                if (downwards) HeapifyDown(_heap, item.Here, _heapSize);
                else            HeapifyUp(_heap, item.Here);
            }
        }

        public T Peek() => _heapSize > 0 ? _heap[0] : null;

        public void Clear()
        {
            for (int i = 0; i < _heap.Count; i++)
            {
                if (_heap[i] != null) _heap[i].Here = -1;
                _heap[i] = null;
            }
            _heap.Clear();
            _heapSize = 0;
        }

        // ============================================================
        //  静态工具
        // ============================================================

        public static void MakeHeap(List<T> list)
        {
            for (int i = list.Count / 2 - 1; i >= 0; i--)
                HeapifyDown(list, i, list.Count);
        }

        public static void HeapSort(List<T> list)
        {
            if (list.Count < 2) return;
            MakeHeap(list);
            for (int i = list.Count - 1; i > 0; i--)
            {
                Swap(list, 0, i);
                HeapifyDown(list, 0, i);
            }
        }

        // ============================================================
        //  内部 heapify / swap
        // ============================================================

        private static void Swap(List<T> heap, int x, int y)
        {
            T tmp = heap[x];
            heap[x] = heap[y];
            heap[y] = tmp;
            if (heap[x] != null) heap[x].Here = x;
            if (heap[y] != null) heap[y].Here = y;
        }

        private static void HeapifyUp(List<T> heap, int curIdx)
        {
            while (curIdx > 0)
            {
                int parent = (curIdx - 1) / 2;
                if (heap[curIdx].CompareTo(heap[parent]) >= 0) break;
                Swap(heap, parent, curIdx);
                curIdx = parent;
            }
        }

        private static void HeapifyDown(List<T> heap, int curIdx, int heapSize)
        {
            while (curIdx < heapSize)
            {
                int left  = 2 * curIdx + 1;
                int right = 2 * curIdx + 2;
                int smallest = curIdx;

                if (left < heapSize  && heap[left].CompareTo(heap[smallest])  < 0) smallest = left;
                if (right < heapSize && heap[right].CompareTo(heap[smallest]) < 0) smallest = right;

                if (smallest == curIdx) break;
                Swap(heap, curIdx, smallest);
                curIdx = smallest;
            }
        }
    }
}
