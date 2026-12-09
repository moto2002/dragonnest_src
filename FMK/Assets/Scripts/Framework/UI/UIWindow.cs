using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// 遮罩点击模式（P9-3.5）：窗口打开时由 UIMgr 在窗口正下方生成全屏遮罩，
    /// 按 <see cref="UIMaskMode"/> 决定遮罩对点击的响应。
    /// </summary>
    public enum UIMaskMode
    {
        /// <summary>无遮罩（默认）。</summary>
        None,

        /// <summary>遮罩拦截点击，点击时关闭该窗口（常见弹窗行为）。</summary>
        Close,

        /// <summary>遮罩仅半透明视觉层，点击穿透到下层 UI。</summary>
        PassThrough,

        /// <summary>遮罩拦截点击但不响应（模态阻塞）。</summary>
        Block
    }

    /// <summary>
    /// 窗口基类。框架只负责实例、层级、显隐、栈；具体 UI 控件由 Prefab 自身决定
    /// （不绑定任何第三方 UI 库，便于换皮/换 UGUI 实现）。
    ///
    /// 业务窗口：
    ///   public sealed class ShopWindow : UIWindow
    ///   {
    ///       public override void OnOpen() { /* 找子节点、绑按钮 */ }
    ///       public override void OnClose() { }
    ///   }
    /// </summary>
    public abstract class UIWindow
    {
        /// <summary>Prefab key / 资源 location（也是窗口唯一标识）。</summary>
        public string Key { get; private set; }

        public UILayer Layer { get; private set; }

        public GameObject Root { get; private set; }

        /// <summary>窗口根节点的 CanvasGroup（框架自动补齐）。</summary>
        public CanvasGroup Group { get; private set; }

        public bool IsOpen { get; internal set; }

        /// <summary>遮罩点击模式（打开时由 UIMgr 读取并生成遮罩，可在 OnOpen 里设置）。</summary>
        public UIMaskMode MaskMode { get; set; }

        /// <summary>当前窗口的遮罩实例（UIMgr 维护，打开时创建、关闭时销毁）。</summary>
        public GameObject Mask { get; internal set; }

        /// <summary>开/关动画播放中标记：动画期间 Open/Close/Back 对该窗口防连点（UIMgr 维护）。</summary>
        public bool IsAnimating { get; internal set; }

        /// <summary>打开动画期间收到关闭请求：动画完成后自动执行关闭（UIMgr 维护）。</summary>
        internal bool PendingClose { get; set; }

        /// <summary>动画回调版本号：重播动画时自增，旧回调比对 token 后自动失效（UIMgr 维护）。</summary>
        internal int AnimToken { get; set; }

        /// <summary>当前动画方向：true=关闭动画（期间关闭请求一律防连点丢弃），false=打开动画（关闭请求挂起）。</summary>
        internal bool AnimIsClose { get; set; }

        /// <summary>由 UIMgr 调用，绑定实例。</summary>
        internal void Bind(GameObject root, string key, UILayer layer)
        {
            Root = root;
            Key = key;
            Layer = layer;
            Group = root.GetComponent<CanvasGroup>();
            if (Group == null) Group = root.AddComponent<CanvasGroup>();
        }

        public void SetVisible(bool visible)
        {
            if (Root != null) Root.SetActive(visible);
        }

        public void SetInteractable(bool value)
        {
            if (Group == null) return;
            Group.interactable = value;
            Group.blocksRaycasts = value;
        }

        public void SetAlpha(float alpha)
        {
            if (Group != null) Group.alpha = Mathf.Clamp01(alpha);
        }

        // —— 生命周期（业务按需 override）——

        public virtual void OnOpen() { }
        public virtual void OnClose() { }
        public virtual void OnShow() { }
        public virtual void OnHide() { }
    }
}
