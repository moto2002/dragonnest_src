using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.UI;

namespace GameUI
{
    /// <summary>
    /// 任务窗口（Popup 层业务窗口，P9-6.2 端到端）。
    /// Prefab 结构：Root/Panel/{Title, Item1..3, Claim1..3, Tip, CloseButton}
    /// C# 直接绑定 TaskService 渲染条目并处理领取；Lua 仍可通过 Game_* 接口读写同一份数据。
    /// </summary>
    public sealed class TaskWindow : UIWindow
    {
        /// <summary>窗口固定条目数（与 Prefab 的 Item1..3 / Claim1..3 对齐）。</summary>
        public const int SlotCount = 3;

        private readonly Text[] _itemLabels = new Text[SlotCount];
        private readonly Button[] _claimButtons = new Button[SlotCount];
        private readonly Text[] _claimLabels = new Text[SlotCount];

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
                if (_claimButtons[i] != null) _claimButtons[i].onClick.RemoveAllListeners();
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

                Button button = panel.Find("Claim" + index)?.GetComponent<Button>();
                _claimButtons[i] = button;
                if (button == null) continue;

                button.onClick.RemoveAllListeners();
                int slot = index;
                button.onClick.AddListener(() => HandleClaim(slot));
                _claimLabels[i] = FindText(button.transform, "Text");
            }

            _tipLabel = FindText(panel, "Tip");
        }

        /// <summary>按 TaskService 当前数据刷新条目、按钮可用态与文案。</summary>
        public void Refresh()
        {
            IReadOnlyList<TaskItem> tasks = TaskService.singleton.Tasks;

            for (int i = 0; i < SlotCount; i++)
            {
                TaskItem task = i < tasks.Count ? tasks[i] : null;

                if (_itemLabels[i] != null)
                    _itemLabels[i].text = task == null
                        ? "—"
                        : task.Title + "  " + task.Progress + "/" + task.Target + "  奖励 " + task.RewardDiamond + " 钻";

                if (_claimButtons[i] == null) continue;
                _claimButtons[i].interactable = task != null && task.Completed && !task.Claimed;
                if (_claimLabels[i] != null)
                    _claimLabels[i].text = task == null ? string.Empty
                        : task.Claimed ? "已领取"
                        : task.Completed ? "领取"
                        : "未完成";
            }
        }

        /// <summary>点击第 index 条（1 基）的领取按钮；返回 TaskService 的提示文案。</summary>
        public string ClickClaim(int index) => HandleClaim(index);

        /// <summary>读取条目文案（1 基，越界返回空）。</summary>
        public string GetItemText(int index) => GetLabelText(_itemLabels, index);

        /// <summary>读取领取按钮文案（1 基，越界返回空）。</summary>
        public string GetClaimText(int index) => GetLabelText(_claimLabels, index);

        public string GetTip() => _tipLabel != null ? _tipLabel.text : string.Empty;

        private string HandleClaim(int index)
        {
            string message = TaskService.singleton.Claim(index);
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
