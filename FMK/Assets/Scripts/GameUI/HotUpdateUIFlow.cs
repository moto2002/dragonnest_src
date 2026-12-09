using System;
using NewFramework.Core;
using NewFramework.Update;
using NewFramework.UI;
using NewFramework.Version;

namespace GameUI
{
    /// <summary>
    /// 热更期 UI 流程（P9-1.4）。对应原版 XLoadingUI 的驱动职责：
    ///   - Prepare→Finish 各阶段状态文案（原版 XLoadingUI.SetStatus）
    ///   - 服务器版本号展示（原版 SetVersion）
    ///   - 下载确认弹窗（原版 SetDialog：版本号 + 包体大小 + 确认/取消）
    ///   - 失败弹窗（原因 + 重试，重试从失败阶段继续）
    ///   - 下载进度 0→1 实时刷新（订阅 XUpdater.OnDownloadProgress）
    ///
    /// 与 <see cref="GameUIFlow"/> 互不重叠：本类只活在热更期（XUpdater.IsDone 之前），
    /// Finish 时关掉 Loading 面板，游戏期 UI 由 GameUIFlow 接管。
    /// 由 Bootstrap 在 Awake 里 Attach（UIMgr 初始化之后、GameShell 创建之前）。
    /// </summary>
    public sealed class HotUpdateUIFlow : Singleton<HotUpdateUIFlow>
    {
        private XUpdater _updater;
        private LoadingWindow _loading;
        private bool _attached;

        public LoadingWindow Loading => _loading;

        public void Attach(XUpdater updater)
        {
            if (_attached || updater == null) return;
            _attached = true;
            _updater = updater;

            var ui = UIMgr.singleton;
            UnityEngine.GameObject prefab = UnityEngine.Resources.Load<UnityEngine.GameObject>(GameUIFlow.LoadingPrefab);
            if (prefab != null) ui.RegisterPrefab(GameUIFlow.LoadingPrefab, prefab);
            ui.RegisterWindow(GameUIFlow.LoadingPrefab, () => new LoadingWindow());

            OpenLoading();

            updater.OnPhaseChanged += ApplyPhase;
            updater.OnDownloadProgress += HandleProgress;
            updater.OnFinish += HandleFinish;

            ApplyPhase(updater.Phase);
        }

        /// <summary>Bootstrap OnDestroy 时解除订阅。</summary>
        public void Detach()
        {
            if (!_attached) return;
            _attached = false;

            if (_updater != null)
            {
                _updater.OnPhaseChanged -= ApplyPhase;
                _updater.OnDownloadProgress -= HandleProgress;
                _updater.OnFinish -= HandleFinish;
            }
            _updater = null;
            CloseLoading();
        }

        private void OpenLoading()
        {
            _loading = UIMgr.singleton.Open<LoadingWindow>(GameUIFlow.LoadingPrefab, UILayer.Loading);
            if (_loading != null)
            {
                _loading.SetTitle("资源更新");
                _loading.SetProgress(0f);
            }
            else
            {
                XDebug.singleton.AddWarningLog("[HotUpdateUI] LoadingWindow 打开失败（先执行 Tools/Build Demo UI Prefabs）");
            }
        }

        private void CloseLoading()
        {
            if (_loading == null) return;
            UIMgr.singleton.Close(_loading);
            _loading = null;
        }

        // ============================================================
        //  阶段驱动（原版各 Phase 分支里散落的 XLoadingUI.SetStatus 集中于此）
        // ============================================================

        private void ApplyPhase(eUpdatePhase phase)
        {
            if (_updater == null) return;

            if (phase == eUpdatePhase.Finish)
            {
                CloseLoading();
                return;
            }

            if (_loading == null) return;

            switch (phase)
            {
                case eUpdatePhase.DownLoadConfirm:
                    _loading.HideError();
                    ShowConfirmDialog();
                    return;
                case eUpdatePhase.Error:
                    _loading.HideConfirm();
                    ShowErrorDialog();
                    return;
            }

            _loading.HideConfirm();
            _loading.HideError();
            _loading.SetStatusText(StatusFor(phase));

            // 原版 SetVersion：拿到服务器版本后在标题展示
            if (_updater.Server != null && !string.IsNullOrEmpty(_updater.Server.Version))
                _loading.SetTitle("资源更新 v" + _updater.Server.Version);
        }

        /// <summary>阶段 → 状态文案（原版 XStringTable 的 XUPDATE_INFO_* 等价语义）。</summary>
        public static string StatusFor(eUpdatePhase phase)
        {
            switch (phase)
            {
                case eUpdatePhase.Prepare: return "正在准备…";
                case eUpdatePhase.FetchVersion: return "正在获取版本信息…";
                case eUpdatePhase.LoadVersion: return "正在下载版本清单…";
                case eUpdatePhase.CompareVersion: return "正在比对版本…";
                case eUpdatePhase.DownLoadConfirm: return "等待确认下载";
                case eUpdatePhase.DownLoadBundle: return "正在下载资源…";
                case eUpdatePhase.ShowVersion: return "版本就绪";
                case eUpdatePhase.LaunchGame: return "正在启动游戏…";
                case eUpdatePhase.Ending: return "即将完成…";
                case eUpdatePhase.Error: return "更新失败";
                default: return string.Empty;
            }
        }

        private void ShowConfirmDialog()
        {
            if (_loading == null) return;
            _loading.SetStatusText(StatusFor(eUpdatePhase.DownLoadConfirm));
            _loading.ShowConfirm(
                _updater.Server != null ? _updater.Server.Version : "0.0.0",
                XUpdater.FormatSize(_updater.UpdatePackageSize),
                onOk: () => _updater.ConfirmDownload(),
                onCancel: () => _updater.CancelDownload());
        }

        private void ShowErrorDialog()
        {
            if (_loading == null) return;
            _loading.SetStatusText(StatusFor(eUpdatePhase.Error));
            _loading.ShowError(_updater.ErrorReason, onRetry: () => _updater.OnRetry());
        }

        private void HandleProgress(float progress)
        {
            if (_loading != null) _loading.SetProgress(progress);
        }

        private void HandleFinish()
        {
            XDebug.singleton.AddLog("[HotUpdateUI] 热更完成，关闭 Loading");
            CloseLoading();
        }
    }
}
