using System;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.UI;

namespace GameUI
{
    /// <summary>
    /// 背包窗口（Popup 层示例）。
    /// Prefab 结构：Root/Panel/{Title, Empty, Item1..3, CloseButton}
    /// 物品行由 Lua 填充；C# 只负责窗口骨架与关闭。
    /// </summary>
    public sealed class BagWindow : UIWindow
    {
        private Button _closeButton;

        public event Action OnCloseClicked;

        public override void OnOpen()
        {
            Transform panel = Root.transform.Find("Panel");
            _closeButton = panel != null ? panel.Find("CloseButton")?.GetComponent<Button>() : null;
            if (_closeButton != null) _closeButton.onClick.AddListener(HandleClose);

            ResetItemLines(panel);
        }

        public override void OnClose()
        {
            if (_closeButton != null) _closeButton.onClick.RemoveListener(HandleClose);
        }

        /// <summary>每次打开先回到空背包，避免上一次 Lua 填充的内容残留。</summary>
        private static void ResetItemLines(Transform panel)
        {
            if (panel == null) return;

            Transform empty = panel.Find("Empty");
            if (empty != null) empty.gameObject.SetActive(true);

            for (int i = 1; i <= 3; i++)
            {
                Transform line = panel.Find("Item" + i);
                if (line != null) line.gameObject.SetActive(false);
            }
        }

        /// <summary>无 UI 环境下模拟点击关闭。</summary>
        public void ClickClose() => HandleClose();

        private void HandleClose() => OnCloseClicked?.Invoke();
    }
}
