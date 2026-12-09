using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.UI;

namespace GameUI
{
    /// <summary>
    /// 商店窗口（Popup 层业务窗口，P9-6.2 端到端）。
    /// Prefab 结构：Root/Panel/{Title, Item1..3, Buy1..3, Tip, CloseButton}
    /// C# 直接绑定 ShopService 渲染商品并处理购买；Lua 仍可通过 Game_* 接口读写同一份数据。
    /// </summary>
    public sealed class ShopWindow : UIWindow
    {
        /// <summary>窗口固定条目数（与 Prefab 的 Item1..3 / Buy1..3 对齐）。</summary>
        public const int SlotCount = 3;

        private readonly Text[] _itemLabels = new Text[SlotCount];
        private readonly Button[] _buyButtons = new Button[SlotCount];
        private readonly Text[] _buyLabels = new Text[SlotCount];

        private Button _closeButton;
        private Text _tipLabel;

        public event Action OnCloseClicked;

        public override void OnOpen()
        {
            Transform panel = Root != null ? Root.transform.Find("Panel") : null;
            _closeButton = panel != null ? panel.Find("CloseButton")?.GetComponent<Button>() : null;
            if (_closeButton != null)
            {
                _closeButton.onClick.RemoveListener(HandleClose);
                _closeButton.onClick.AddListener(HandleClose);
            }

            BindSlots(panel);
            Refresh();
        }

        public override void OnClose()
        {
            if (_closeButton != null) _closeButton.onClick.RemoveListener(HandleClose);
            for (int i = 0; i < SlotCount; i++)
            {
                if (_buyButtons[i] != null) _buyButtons[i].onClick.RemoveAllListeners();
            }
        }

        private void BindSlots(Transform panel)
        {
            if (panel == null) return;

            for (int i = 0; i < SlotCount; i++)
            {
                int index = i + 1;
                Transform item = panel.Find("Item" + index);
                _itemLabels[i] = item != null ? item.GetComponent<Text>() : null;

                Button button = panel.Find("Buy" + index)?.GetComponent<Button>();
                _buyButtons[i] = button;
                if (button == null) continue;

                button.onClick.RemoveAllListeners();
                int slot = index;
                button.onClick.AddListener(() => HandleBuy(slot));
                _buyLabels[i] = FindText(button.transform, "Text");
            }

            _tipLabel = FindText(panel, "Tip");
        }

        /// <summary>按 ShopService 当前目录刷新商品文案与按钮可用态。</summary>
        public void Refresh()
        {
            IReadOnlyList<ShopItem> items = ShopService.singleton.Items;

            for (int i = 0; i < SlotCount; i++)
            {
                ShopItem item = i < items.Count ? items[i] : null;

                if (_itemLabels[i] != null)
                    _itemLabels[i].text = item == null
                        ? "—"
                        : item.Name + " x" + item.Count + "  " + item.Price + " 钻";

                if (_buyButtons[i] == null) continue;
                _buyButtons[i].interactable = item != null;
                if (_buyLabels[i] != null) _buyLabels[i].text = item == null ? string.Empty : "购买";
            }
        }

        /// <summary>点击第 index 件（1 基）的购买按钮；返回购买提示文案。</summary>
        public string ClickBuy(int index) => HandleBuy(index);

        public string GetItemText(int index) => GetLabelText(_itemLabels, index);

        public string GetTip() => _tipLabel != null ? _tipLabel.text : string.Empty;

        private string HandleBuy(int index)
        {
            string message = ShopService.singleton.Buy(index);
            if (_tipLabel != null) _tipLabel.text = message;
            Refresh();
            return message;
        }

        private static string GetLabelText(Text[] labels, int index)
        {
            int i = index - 1;
            return i >= 0 && i < labels.Length && labels[i] != null ? labels[i].text : string.Empty;
        }

        private static Text FindText(Transform parent, string childName)
        {
            Transform child = parent != null ? parent.Find(childName) : null;
            return child != null ? child.GetComponent<Text>() : null;
        }

        /// <summary>无 UI 环境下模拟点击关闭。</summary>
        public void ClickClose() => HandleClose();

        private void HandleClose() => OnCloseClicked?.Invoke();
    }
}
