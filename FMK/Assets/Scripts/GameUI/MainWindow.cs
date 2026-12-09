using System;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.UI;

namespace GameUI
{
    /// <summary>
    /// 主界面（HUD 层）：玩家信息 + 功能入口 + 连接/外设状态。
    /// Prefab 结构：Root/{TopBar/{NameText,LevelText,DiamondText,StatusText,DeviceText}, Functions/{BagButton,ShopButton,TaskButton}}
    /// </summary>
    public sealed class MainWindow : UIWindow
    {
        private Text _nameText;
        private Text _levelText;
        private Text _diamondText;
        private Text _statusText;
        private Text _deviceText;

        private Button _bagButton;
        private Button _shopButton;
        private Button _taskButton;
        private Button _sceneButton;
        private Button _logoutButton;

        /// <summary>点击功能按钮，参数为 "bag" / "shop" / "task" / "scene"。</summary>
        public event Action<string> OnFunction;

        /// <summary>点击退出登录。</summary>
        public event Action OnLogout;

        public override void OnOpen()
        {
            Transform top = Root.transform.Find("TopBar");
            if (top != null)
            {
                _nameText = top.Find("NameText")?.GetComponent<Text>();
                _levelText = top.Find("LevelText")?.GetComponent<Text>();
                _diamondText = top.Find("DiamondText")?.GetComponent<Text>();
                _statusText = top.Find("StatusText")?.GetComponent<Text>();
                _deviceText = top.Find("DeviceText")?.GetComponent<Text>();
            }

            Transform funcs = Root.transform.Find("Functions");
            if (funcs != null)
            {
                _bagButton = funcs.Find("BagButton")?.GetComponent<Button>();
                _shopButton = funcs.Find("ShopButton")?.GetComponent<Button>();
                _taskButton = funcs.Find("TaskButton")?.GetComponent<Button>();
                _sceneButton = funcs.Find("SceneButton")?.GetComponent<Button>();
                _logoutButton = funcs.Find("LogoutButton")?.GetComponent<Button>();
            }

            if (_bagButton != null) _bagButton.onClick.AddListener(HandleBag);
            if (_shopButton != null) _shopButton.onClick.AddListener(HandleShop);
            if (_taskButton != null) _taskButton.onClick.AddListener(HandleTask);
            if (_sceneButton != null) _sceneButton.onClick.AddListener(HandleScene);
            if (_logoutButton != null) _logoutButton.onClick.AddListener(HandleLogout);
        }

        public override void OnClose()
        {
            if (_bagButton != null) _bagButton.onClick.RemoveListener(HandleBag);
            if (_shopButton != null) _shopButton.onClick.RemoveListener(HandleShop);
            if (_taskButton != null) _taskButton.onClick.RemoveListener(HandleTask);
            if (_sceneButton != null) _sceneButton.onClick.RemoveListener(HandleScene);
            if (_logoutButton != null) _logoutButton.onClick.RemoveListener(HandleLogout);
        }

        public void SetPlayerInfo(string name, int level, int diamond)
        {
            if (_nameText != null) _nameText.text = name;
            if (_levelText != null) _levelText.text = "Lv." + level;
            if (_diamondText != null) _diamondText.text = "钻石: " + diamond;
        }

        /// <summary>连接状态（在线 / 重连中 / 重连失败）。</summary>
        public void SetConnectionStatus(string status)
        {
            if (_statusText != null) _statusText.text = status ?? string.Empty;
        }

        /// <summary>外设状态（已连接 / 按键 / 摇杆）。</summary>
        public void SetDeviceStatus(string status)
        {
            if (_deviceText != null) _deviceText.text = status ?? string.Empty;
        }

        /// <summary>无 UI 环境下模拟点击功能按钮。</summary>
        public void ClickFunction(string key)
        {
            switch (key)
            {
                case "bag": HandleBag(); break;
                case "shop": HandleShop(); break;
                case "task": HandleTask(); break;
                case "scene": HandleScene(); break;
                case "logout": HandleLogout(); break;
            }
        }

        private void HandleBag() => OnFunction?.Invoke("bag");
        private void HandleShop() => OnFunction?.Invoke("shop");
        private void HandleTask() => OnFunction?.Invoke("task");
        private void HandleScene() => OnFunction?.Invoke("scene");
        private void HandleLogout() => OnLogout?.Invoke();
    }
}
