using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// UI 安全区适配组件：把挂载节点的 RectTransform 收进 <see cref="Screen.safeArea"/>，
    /// 处理刘海屏 / 挖孔屏 / 圆角屏的遮挡。
    ///
    /// 用法（框架提供能力，默认不强绑到某个层，避免全屏背景也被内缩）：
    ///   var go = new GameObject("SafeContent", typeof(RectTransform));
    ///   go.transform.SetParent(UIMgr.singleton.GetLayer(UILayer.Hud), false);
    ///   go.AddComponent&lt;UISafeArea&gt;();
    ///   // 再把需要避让的内容挂到 SafeContent 下
    ///
    /// 若整层都需要避让，也可直接给该层节点挂本组件。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UISafeArea : MonoBehaviour
    {
        private RectTransform _rect;
        private int _lastWidth;
        private int _lastHeight;
        private Rect _lastSafeArea;

        private void Awake()
        {
            _rect = transform as RectTransform;
            Apply();
        }

        private void OnEnable()
        {
            Apply();
        }

        private void Update()
        {
            // 分辨率 / 安全区变化时才重算（旋转、分屏、异形屏切换）
            if (Screen.width != _lastWidth || Screen.height != _lastHeight || Screen.safeArea != _lastSafeArea)
                Apply();
        }

        /// <summary>按当前屏幕安全区刷新锚点（锚点最小/最大 + 偏移清零）。</summary>
        public void Apply()
        {
            if (_rect == null) _rect = transform as RectTransform;
            if (_rect == null) return;

            Vector2 anchorMin;
            Vector2 anchorMax;
            ComputeAnchors(Screen.safeArea, Screen.width, Screen.height, out anchorMin, out anchorMax);

            _rect.anchorMin = anchorMin;
            _rect.anchorMax = anchorMax;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;

            _lastWidth = Screen.width;
            _lastHeight = Screen.height;
            _lastSafeArea = Screen.safeArea;
        }

        /// <summary>
        /// 纯计算：安全区像素矩形 → 归一化锚点（便于单测）。
        /// 屏幕尺寸非法时退化为全屏（0,0)-(1,1)。
        /// </summary>
        public static void ComputeAnchors(Rect safeArea, float screenWidth, float screenHeight,
                                          out Vector2 anchorMin, out Vector2 anchorMax)
        {
            if (screenWidth <= 0f || screenHeight <= 0f)
            {
                anchorMin = Vector2.zero;
                anchorMax = Vector2.one;
                return;
            }

            anchorMin = new Vector2(
                Mathf.Clamp01(safeArea.xMin / screenWidth),
                Mathf.Clamp01(safeArea.yMin / screenHeight));
            anchorMax = new Vector2(
                Mathf.Clamp01(safeArea.xMax / screenWidth),
                Mathf.Clamp01(safeArea.yMax / screenHeight));
        }
    }
}
