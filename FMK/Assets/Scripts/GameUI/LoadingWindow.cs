using System;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.Core;
using NewFramework.Scene;
using NewFramework.UI;

namespace GameUI
{
    /// <summary>
    /// Loading 遮罩（UILayer.Loading）。P9-1.4 两种来源共用：
    ///   1. 场景加载：进度/状态经 <see cref="UILoadingBridge"/> 从 XSceneMgr 自动同步
    ///   2. 热更阶段：HotUpdateUIFlow 直接驱动（阶段文案 + 下载进度 + 确认/失败弹窗）
    ///
    /// Prefab 结构：
    ///   Root/Panel/{Title, BarBg/BarFill, Status}
    ///   Root/ConfirmDialog/{Title, VersionText, SizeText, OK, Cancel}  （默认隐藏）
    ///   Root/ErrorDialog/{Title, ReasonText, Retry}                    （默认隐藏）
    /// </summary>
    public sealed class LoadingWindow : UIWindow
    {
        private Text _title;
        private Text _status;
        private Image _fill;
        private readonly UILoadingBridge _bridge = new UILoadingBridge();

        // —— P9-1.4：下载确认 / 失败重试 弹窗 ——
        private GameObject _confirmDialog;
        private Text _confirmVersion;
        private Text _confirmSize;
        private GameObject _errorDialog;
        private Text _errorReason;
        private Action _onConfirmOk;
        private Action _onConfirmCancel;
        private Action _onErrorRetry;

        public bool IsConfirmVisible => _confirmDialog != null && _confirmDialog.activeSelf;
        public bool IsErrorVisible => _errorDialog != null && _errorDialog.activeSelf;

        public override void OnOpen()
        {
            Transform panel = Root.transform.Find("Panel");
            _title = panel != null ? panel.Find("Title")?.GetComponent<Text>() : null;
            _status = panel != null ? panel.Find("Status")?.GetComponent<Text>() : null;
            _fill = panel != null ? panel.Find("BarBg/BarFill")?.GetComponent<Image>() : null;

            BindDialogs();
            _bridge.Bind(HandleProgress, HandleStatus);
            _bridge.Apply(XSceneMgr.singleton.Progress);
        }

        public override void OnClose()
        {
            _bridge.Unbind();
            _onConfirmOk = null;
            _onConfirmCancel = null;
            _onErrorRetry = null;
        }

        public void SetTitle(string title)
        {
            if (_title != null) _title.text = title ?? string.Empty;
        }

        /// <summary>P9-1.4：热更来源直接写进度（绕过场景桥）。</summary>
        public void SetProgress(float progress)
        {
            if (_fill != null) _fill.fillAmount = Mathf.Clamp01(progress);
        }

        /// <summary>P9-1.4：热更来源直接写状态文案。</summary>
        public void SetStatusText(string status)
        {
            if (_status != null) _status.text = status ?? string.Empty;
        }

        // ============================================================
        //  P9-1.4：下载确认 / 失败重试 弹窗
        // ============================================================

        /// <summary>原版 XLoadingUI.SetDialog：版本号 + 包体大小 + 确认/取消。</summary>
        public void ShowConfirm(string version, string sizeText, Action onOk, Action onCancel)
        {
            _onConfirmOk = onOk;
            _onConfirmCancel = onCancel;
            if (_confirmVersion != null) _confirmVersion.text = "版本: " + version;
            if (_confirmSize != null) _confirmSize.text = "需下载: " + sizeText;
            if (_confirmDialog != null) _confirmDialog.SetActive(true);
        }

        public void HideConfirm()
        {
            if (_confirmDialog != null) _confirmDialog.SetActive(false);
            _onConfirmOk = null;
            _onConfirmCancel = null;
        }

        /// <summary>原版 OnBoxClick → OnRetry 的 UI 形态：原因 + 重试按钮。</summary>
        public void ShowError(string reason, Action onRetry)
        {
            _onErrorRetry = onRetry;
            if (_errorReason != null) _errorReason.text = string.IsNullOrEmpty(reason) ? "更新失败" : reason;
            if (_errorDialog != null) _errorDialog.SetActive(true);
        }

        public void HideError()
        {
            if (_errorDialog != null) _errorDialog.SetActive(false);
            _onErrorRetry = null;
        }

        private void BindDialogs()
        {
            Transform root = Root.transform;

            _confirmDialog = root.Find("ConfirmDialog")?.gameObject;
            if (_confirmDialog != null)
            {
                Transform dlg = _confirmDialog.transform;
                _confirmVersion = dlg.Find("VersionText")?.GetComponent<Text>();
                _confirmSize = dlg.Find("SizeText")?.GetComponent<Text>();
                BindButton(dlg, "OK", () => { var ok = _onConfirmOk; var cancel = _onConfirmCancel; HideConfirm(); ok?.Invoke(); });
                BindButton(dlg, "Cancel", () => { var cancel = _onConfirmCancel; HideConfirm(); cancel?.Invoke(); });
                _confirmDialog.SetActive(false);
            }

            _errorDialog = root.Find("ErrorDialog")?.gameObject;
            if (_errorDialog != null)
            {
                Transform dlg = _errorDialog.transform;
                _errorReason = dlg.Find("ReasonText")?.GetComponent<Text>();
                BindButton(dlg, "Retry", () => { HideError(); _onErrorRetry?.Invoke(); });
                _errorDialog.SetActive(false);
            }
        }

        private static void BindButton(Transform parent, string name, Action onClick)
        {
            var button = parent.Find(name)?.GetComponent<Button>();
            if (button != null) button.onClick.AddListener(() => onClick());
        }

        private void HandleProgress(float progress)
        {
            if (_fill != null) _fill.fillAmount = Mathf.Clamp01(progress);
        }

        private void HandleStatus(string status)
        {
            if (_status != null) _status.text = status ?? string.Empty;
        }
    }
}
