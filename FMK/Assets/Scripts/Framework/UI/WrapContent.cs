using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.Core;

namespace NewFramework.UI
{
    /// <summary>
    /// 循环列表（原版 NGUI UIWrapContent / UIDragPanelContents 语义的 UGUI 等价实现，P9-3.1）。
    ///
    /// 挂在 ScrollRect 的 content 上（垂直滚动）：
    ///   - SetCount(N)：content 总高 = N × itemHeight，但只实例化「可见数 + 缓冲 2」个节点；
    ///   - 滚动时把滚出可见范围的节点移到另一端复用，并回调 onFillItem 重填内容；
    ///   - 数据增删改只需再调 SetCount / RefreshAll，不重建全部节点（Transform 引用保持稳定）。
    ///
    /// 使用：
    ///   var wrap = content.gameObject.AddComponent&lt;WrapContent&gt;();
    ///   wrap.itemFactory = () => 自建一行（可省略，默认行 = 底图 + Text）;
    ///   wrap.onFillItem = (rt, index) => rt.GetComponentInChildren&lt;Text&gt;().text = data[index];
    ///   wrap.SetCount(1000);
    ///
    /// 布局约定：content 与行节点均按「顶部锚定」处理（anchor (0,1)，pivot (0,1)），
    /// 组件会自动归一化 content 的锚点与轴心。
    /// </summary>
    public class WrapContent : MonoBehaviour
    {
        [Header("一行的高度（含间距）")]
        public float itemHeight = 100f;

        /// <summary>C# 填充回调：把第 index 条数据填进节点（节点复用，内容重填）。</summary>
        public Action<RectTransform, int> onFillItem;

        /// <summary>行节点工厂；未设置时用默认行（底图 + Text，支持 Lua 直接填文本）。</summary>
        public Func<RectTransform> itemFactory;

        private ScrollRect _scroll;
        private RectTransform _rt;
        private readonly List<RectTransform> _pool = new List<RectTransform>();
        private readonly List<int> _slots = new List<int>();   // _pool[i] 当前承载的数据索引（-1 = 空闲隐藏）
        private readonly List<int> _freeNodes = new List<int>();
        private readonly List<bool> _slotTaken = new List<bool>();
        private int _count;
        private float _lastViewportH = float.MinValue;
        private bool _refillAll;

        /// <summary>数据条数。</summary>
        public int Count => _count;

        /// <summary>当前池内节点数（验收指标：≤ 可见数 + 2）。</summary>
        public int NodeCount => _pool.Count;

        private void Awake()
        {
            _rt = transform as RectTransform;
            _scroll = GetComponentInParent<ScrollRect>();
            if (_scroll == null)
            {
                XDebug.singleton.AddWarningLog("[WrapContent] 父链上找不到 ScrollRect: ", name);
                return;
            }

            // 归一化：顶部锚定 + 顶部轴心，滚动偏移 = anchoredPosition.y（向下滚为正）
            _rt.anchorMin = new Vector2(0f, 1f);
            _rt.anchorMax = new Vector2(0f, 1f);
            _rt.pivot = new Vector2(0.5f, 1f);
        }

        private void OnEnable()
        {
            if (_scroll != null) _scroll.onValueChanged.AddListener(OnScrollMoved);
        }

        private void OnDisable()
        {
            if (_scroll != null) _scroll.onValueChanged.RemoveListener(OnScrollMoved);
        }

        // ============================================================
        //  对外 API
        // ============================================================

        /// <summary>设置数据条数（数据增删后再调一次即可，已有节点按需复用/裁剪）。</summary>
        public void SetCount(int count)
        {
            _count = Mathf.Max(0, count);

            if (_rt != null)
            {
                // content 总高 = 条数 × 行高
                Vector2 size = _rt.sizeDelta;
                _rt.sizeDelta = new Vector2(size.x, _count * itemHeight);
            }

            // 条数变化后回到顶部，避免残留滚动位置出现空档
            if (_scroll != null && _count > 0) _scroll.verticalNormalizedPosition = 1f;

            RebuildPool();
            Refresh();
        }

        /// <summary>强制重填所有可见节点（数据内容变化、条数不变时用）。</summary>
        public void RefreshAll()
        {
            _refillAll = true;
            Refresh();
        }

        /// <summary>取某数据索引当前所在的池节点；该行不在可见范围时返回 null。</summary>
        public RectTransform GetNode(int index)
        {
            for (int i = 0; i < _pool.Count; i++)
                if (_slots[i] == index && _pool[i] != null) return _pool[i];
            return null;
        }

        // ============================================================
        //  复用核心
        // ============================================================

        private void OnScrollMoved(Vector2 _) => Refresh();

        private void Update()
        {
            // 视口高度变化（首次布局 / 分辨率变化）需要重算可见数
            if (_scroll != null && _scroll.viewport != null &&
                Mathf.Abs(_scroll.viewport.rect.height - _lastViewportH) > 0.01f)
                Refresh();
        }

        private void RebuildPool()
        {
            if (_rt == null) return;

            int target = Mathf.Min(_count, VisibleCount() + 2);   // 可见数 + 缓冲 2

            while (_pool.Count < target)
            {
                RectTransform item = itemFactory != null ? itemFactory() : BuildDefaultItem();
                item.SetParent(_rt, false);
                item.anchorMin = new Vector2(0f, 1f);
                item.anchorMax = new Vector2(1f, 1f);   // 水平撑满 content
                item.pivot = new Vector2(0.5f, 0.5f);
                item.sizeDelta = new Vector2(0f, itemHeight);
                _pool.Add(item);
                _slots.Add(-1);
            }

            while (_pool.Count > target)
            {
                int last = _pool.Count - 1;
                if (_pool[last] != null) Destroy(_pool[last].gameObject);
                _pool.RemoveAt(last);
                _slots.RemoveAt(last);
            }
        }

        private int VisibleCount()
        {
            float viewH = (_scroll != null && _scroll.viewport != null)
                ? _scroll.viewport.rect.height
                : 600f;
            _lastViewportH = viewH;
            return Mathf.Max(1, Mathf.CeilToInt(viewH / itemHeight));
        }

        private void Refresh()
        {
            if (_rt == null) return;

            if (_count == 0 || _pool.Count == 0)
            {
                for (int i = 0; i < _pool.Count; i++) HideNode(i);
                return;
            }

            int visible = VisibleCount();

            // 滚动偏移（距顶部）：pivot(0,1) 顶部锚定时 anchoredPosition.y ∈ [0, 总高-视口高]
            float contentH = _count * itemHeight;
            float viewH = _scroll != null && _scroll.viewport != null
                ? Mathf.Max(1f, _scroll.viewport.rect.height)
                : visible * itemHeight;
            float offset = Mathf.Clamp(_rt.anchoredPosition.y, 0f, Mathf.Max(0f, contentH - viewH));

            int first = Mathf.Clamp(Mathf.FloorToInt(offset / itemHeight), 0, Mathf.Max(0, _count - 1));
            int lo = Mathf.Max(0, first - 1);                              // 缓冲 1 行
            int hi = Mathf.Min(_count - 1, first + visible + 1);           // 缓冲 1 行

            // 1) 标记已占用槽位；收集空闲节点
            _freeNodes.Clear();
            _slotTaken.Clear();
            for (int i = 0; i < hi - lo + 1; i++) _slotTaken.Add(false);

            for (int i = 0; i < _pool.Count; i++)
            {
                int slot = _slots[i];
                if (slot >= lo && slot <= hi) _slotTaken[slot - lo] = true;
                else
                {
                    _slots[i] = -1;
                    _freeNodes.Add(i);
                }
            }

            // 2) 空闲节点依次分配给未占用的槽位：移动到另一端复用 + 重填内容
            int fi = 0;
            for (int slot = lo; slot <= hi; slot++)
            {
                if (_slotTaken[slot - lo]) continue;
                if (fi >= _freeNodes.Count) break;   // 理论不可达（池大小 = 可见+2 ≥ 槽位数）

                int pi = _freeNodes[fi++];
                _slots[pi] = slot;
                RectTransform node = _pool[pi];
                if (node == null) continue;

                node.gameObject.SetActive(true);
                node.anchoredPosition = new Vector2(0f, -(slot + 0.5f) * itemHeight);
                Fill(node, slot);
            }

            // 3) 数据内容变化（条数不变）：可见节点全部重填
            if (_refillAll)
            {
                _refillAll = false;
                for (int i = 0; i < _pool.Count; i++)
                    if (_slots[i] >= 0 && _pool[i] != null) Fill(_pool[i], _slots[i]);
            }
        }

        private void Fill(RectTransform node, int index)
        {
            if (onFillItem != null)
            {
                onFillItem(node, index);
                return;
            }

            // 默认填充：直接写行内 Text（Lua 桥接走这条通道）
            Text label = node.GetComponentInChildren<Text>();
            if (label != null) label.text = "Item " + index;
        }

        private void HideNode(int i)
        {
            if (_slots[i] == -1 || _pool[i] == null) return;
            _slots[i] = -1;
            _pool[i].gameObject.SetActive(false);
        }

        // ============================================================
        //  默认行（底图 + Text）
        // ============================================================

        private RectTransform BuildDefaultItem()
        {
            GameObject go = new GameObject("Item", typeof(RectTransform), typeof(Image));
            Image bg = go.GetComponent<Image>();
            bg.color = new Color(0.16f, 0.19f, 0.27f, 1f);   // raycastTarget=true，保证 ScrollRect 拖拽链路

            GameObject textGo = new GameObject("Text", typeof(RectTransform));
            RectTransform trt = textGo.GetComponent<RectTransform>();
            trt.SetParent(go.transform, false);
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(24f, 8f);
            trt.offsetMax = new Vector2(-24f, -8f);

            Text label = textGo.AddComponent<Text>();
            label.font = GetFont();
            label.fontSize = 30;
            label.color = new Color(0.88f, 0.92f, 1f);
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;

            return go.GetComponent<RectTransform>();
        }

        private static Font GetFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return font;
        }
    }
}
