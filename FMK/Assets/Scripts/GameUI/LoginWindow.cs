using System;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.UI;

namespace GameUI
{
    /// <summary>
    /// 登录窗口（业务 UI 示例）。
    /// Prefab 结构：Root/Panel/{Title, Account, LoginButton, GuestButton, Tip}
    /// </summary>
    public sealed class LoginWindow : UIWindow
    {
        private InputField _account;
        private Button _loginButton;
        private Button _guestButton;
        private Text _tip;

        /// <summary>账号登录（直接走账号服）。</summary>
        public event Action<string> OnLogin;

        /// <summary>游客登录（走 SDK 登录，成功后拿 token 登录服务器）。</summary>
        public event Action OnGuestLogin;

        public override void OnOpen()
        {
            Transform panel = Root.transform.Find("Panel");
            if (panel == null) return;

            _account = panel.Find("Account")?.GetComponent<InputField>();
            _loginButton = panel.Find("LoginButton")?.GetComponent<Button>();
            _guestButton = panel.Find("GuestButton")?.GetComponent<Button>();
            _tip = panel.Find("Tip")?.GetComponent<Text>();

            if (_loginButton != null) _loginButton.onClick.AddListener(HandleLoginClick);
            if (_guestButton != null) _guestButton.onClick.AddListener(HandleGuestClick);
        }

        public override void OnClose()
        {
            if (_loginButton != null) _loginButton.onClick.RemoveListener(HandleLoginClick);
            if (_guestButton != null) _guestButton.onClick.RemoveListener(HandleGuestClick);
        }

        public void SetAccount(string account)
        {
            if (_account != null) _account.text = account;
        }

        public void SetTip(string tip)
        {
            if (_tip != null) _tip.text = tip;
        }

        /// <summary>无 UI 环境下模拟点击（自动化测试 / 控制台命令）。</summary>
        public void ClickLogin() => HandleLoginClick();

        /// <summary>无 UI 环境下模拟点击游客登录。</summary>
        public void ClickGuest() => HandleGuestClick();

        private void HandleLoginClick()
        {
            string account = _account != null ? _account.text : string.Empty;
            if (string.IsNullOrEmpty(account))
            {
                SetTip("请输入账号");
                return;
            }
            OnLogin?.Invoke(account);
        }

        private void HandleGuestClick()
        {
            OnGuestLogin?.Invoke();
        }
    }
}
