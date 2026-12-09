using System;
using NewFramework.Scene;

namespace NewFramework.UI
{
    /// <summary>
    /// LoadingUI 数据桥：把 <see cref="XSceneMgr"/> 的加载进度转成 UI 可直接消费的
    /// “进度 0..1 + 状态文案”，不依赖任何具体控件（Slider/Image/TMP 都可以接）。
    ///
    /// 用法：
    ///   var bridge = new UILoadingBridge();
    ///   bridge.Bind(p => slider.value = p, text => label.text = text);
    ///   // 关闭 Loading 面板时 bridge.Unbind();
    /// </summary>
    public sealed class UILoadingBridge
    {
        private Action<float> _onProgress;
        private Action<string> _onStatus;
        private bool _bound;

        public bool IsBound => _bound;

        public void Bind(Action<float> onProgress, Action<string> onStatus)
        {
            _onProgress = onProgress;
            _onStatus = onStatus;

            if (_bound) return;
            XSceneMgr.singleton.OnProgress += HandleProgress;
            _bound = true;
        }

        public void Unbind()
        {
            if (!_bound) return;

            XSceneMgr.singleton.OnProgress -= HandleProgress;
            _bound = false;
            _onProgress = null;
            _onStatus = null;
        }

        /// <summary>立即应用一次进度快照（也用于 UI 打开时先刷新一次）。</summary>
        public void Apply(SceneLoadProgress progress)
        {
            _onProgress?.Invoke(progress.Progress);
            _onStatus?.Invoke(StatusFor(progress));
        }

        private void HandleProgress(SceneLoadProgress progress) => Apply(progress);

        /// <summary>阶段 → 状态文案。</summary>
        public static string StatusFor(SceneLoadProgress progress)
        {
            switch (progress.State)
            {
                case SceneLoadState.LoadingBundle: return "正在加载资源…";
                case SceneLoadState.LoadingScene: return "正在加载场景…";
                case SceneLoadState.Activating: return "即将完成…";
                case SceneLoadState.Success: return "加载完成";
                case SceneLoadState.Failed: return string.IsNullOrEmpty(progress.Error) ? "加载失败" : progress.Error;
                default: return string.Empty;
            }
        }
    }
}
