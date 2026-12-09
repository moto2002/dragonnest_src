using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using NewFramework.AssetBundle;
using NewFramework.Core;

namespace NewFramework.Scene
{
    /// <summary>
    /// 场景加载收口（原版场景切换 + LoadingUI 进度的框架化实现）。
    ///
    /// 一次加载分两段：
    ///   1. 若指定 bundleName：先 AssetBundleManager.Load 预加载场景所在 bundle（含依赖链）；
    ///   2. SceneManager.LoadSceneAsync 异步加载场景，进度按权重映射到 0..1。
    ///
    /// 进度映射：
    ///   无 bundle：场景异步 0 → 0.9，激活完成 → 1.0
    ///   有 bundle：bundle 完成直接到 BundleWeight（默认 0.5），场景异步 0.5 → 0.9，激活 → 1.0
    ///
    /// WaitForActivation=true 时停在 0.9（Activating），由业务调用 AllowActivation() 后再激活，
    /// 用于过场动画 / Loading 遮罩收尾。
    ///
    /// 驱动：GameShell 每帧调用 Update(deltaTime)。
    /// </summary>
    public sealed class XSceneMgr : Singleton<XSceneMgr>
    {
        // —— 可配置 ——

        /// <summary>有 bundle 预加载时，bundle 阶段在总进度里的权重。</summary>
        public float BundleWeight = 0.5f;

        /// <summary>场景异步阶段Progress上限（Unity 在未激活时最多 0.9）。</summary>
        public float SceneCeiling = 0.9f;

        /// <summary>true：停在 0.9 等 AllowActivation()；false：加载完自动激活。</summary>
        public bool WaitForActivation = false;

        /// <summary>场景异步操作工厂（可注入假实现做测试）。</summary>
        public Func<string, LoadSceneMode, ISceneLoadOperation> SceneOpFactory { get; set; }
            = UnitySceneLoadOperation.Start;

        // —— 运行时状态 ——

        private SceneLoadProgress _progress;
        private ISceneLoadOperation _sceneOp;
        private AsyncOperation _unloadOp;
        private Action<bool, string> _unloadCallback;
        private string _unloadSceneName;

        private string _pendingScene;
        private string _pendingBundle;
        private LoadSceneMode _pendingMode;

        private string _displayScene;
        private string _displayBundle;

        private Action<bool, string> _callback;
        private bool _allowActivation;

        public SceneLoadProgress Progress => _progress;

        public bool IsLoading =>
            _unloadOp != null ||
            _progress.State == SceneLoadState.LoadingBundle ||
            _progress.State == SceneLoadState.LoadingScene ||
            _progress.State == SceneLoadState.Activating;

        /// <summary>是否正在卸载场景。</summary>
        public bool IsUnloading => _unloadOp != null;

        /// <summary>当前已激活场景名。</summary>
        public string CurrentScene { get; private set; }

        /// <summary>当前场景所属 bundle 名（用于切换时释放旧 bundle，可为空）。</summary>
        public string CurrentBundle { get; private set; }

        /// <summary>每次进度变化（主线程），供 LoadingUI 刷新。</summary>
        public event Action<SceneLoadProgress> OnProgress;

        /// <summary>加载结束（成功/失败）。</summary>
        public event Action<bool, string> OnCompleted;

        // ============================================================
        //  对外 API
        // ============================================================

        /// <summary>
        /// 异步加载场景。bundleName 为空时按 Build Settings 直接加载（Editor 开发期）。
        /// 返回 false 表示已有加载在进行或参数非法。
        /// </summary>
        public bool LoadScene(string sceneName,
                              string bundleName = null,
                              LoadSceneMode mode = LoadSceneMode.Single,
                              Action<bool, string> onComplete = null)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                XDebug.singleton.AddWarningLog("[XSceneMgr] LoadScene: sceneName 为空");
                return false;
            }
            if (IsLoading)
            {
                XDebug.singleton.AddWarningLog("[XSceneMgr] 已有场景加载进行中，忽略: ", sceneName);
                return false;
            }

            _pendingScene = sceneName;
            _pendingBundle = bundleName;
            _pendingMode = mode;
            _displayScene = sceneName;
            _displayBundle = bundleName;
            _callback = onComplete;
            _allowActivation = false;
            _sceneOp = null;

            SetProgress(SceneLoadState.LoadingBundle, 0f, null);
            XDebug.singleton.AddLog("[XSceneMgr] LoadScene: ", sceneName,
                                    string.IsNullOrEmpty(bundleName) ? "" : " bundle=" + bundleName);

            if (!string.IsNullOrEmpty(bundleName))
                AssetBundleManager.singleton.Load(bundleName, OnBundleLoaded);
            else
                StartSceneOperation();

            return true;
        }

        /// <summary>WaitForActivation=true 时，调用此方法放行场景激活。</summary>
        public void AllowActivation()
        {
            _allowActivation = true;
            if (_sceneOp != null) _sceneOp.AllowSceneActivation = true;
        }

        /// <summary>
        /// 卸载已加载的场景（Additive 副本返回主城用）。
        /// 返回 false 表示参数非法、已有加载进行中或场景未加载。
        /// </summary>
        public bool UnloadScene(string sceneName, Action<bool, string> onComplete = null)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                XDebug.singleton.AddWarningLog("[XSceneMgr] UnloadScene: sceneName 为空");
                onComplete?.Invoke(false, "sceneName 为空");
                return false;
            }
            if (IsLoading)
            {
                XDebug.singleton.AddWarningLog("[XSceneMgr] 有加载/卸载进行中，忽略 UnloadScene: ", sceneName);
                onComplete?.Invoke(false, "有加载/卸载进行中");
                return false;
            }

            UnityEngine.SceneManagement.Scene scene = SceneManager.GetSceneByName(sceneName);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                onComplete?.Invoke(false, "场景未加载: " + sceneName);
                return false;
            }

            AsyncOperation op = SceneManager.UnloadSceneAsync(scene);
            if (op == null)
            {
                onComplete?.Invoke(false, "UnloadSceneAsync 返回 null: " + sceneName);
                return false;
            }

            _unloadOp = op;
            _unloadCallback = onComplete;
            _unloadSceneName = sceneName;
            XDebug.singleton.AddLog("[XSceneMgr] UnloadScene: ", sceneName);
            return true;
        }

        /// <summary>每帧驱动（GameShell 调用）。</summary>
        public void Update(float deltaTime)
        {
            if (_unloadOp != null)
            {
                if (!_unloadOp.isDone) return;

                _unloadOp = null;
                Action<bool, string> unloadCb = _unloadCallback;
                _unloadCallback = null;

                string unloadedScene = _unloadSceneName;
                _unloadSceneName = null;

                if (!string.IsNullOrEmpty(unloadedScene) && CurrentScene == unloadedScene)
                {
                    CurrentScene = null;
                    CurrentBundle = null;
                }

                XDebug.singleton.AddLog("[XSceneMgr] 场景卸载完成: ", unloadedScene);
                unloadCb?.Invoke(true, null);
                return;
            }

            if (_sceneOp == null) return;

            float sceneProgress = Mathf.Clamp01(_sceneOp.Progress);
            float start = BundleStart();
            float mapped = Mathf.Lerp(start, SceneCeiling, sceneProgress);

            if (WaitForActivation && !_allowActivation)
            {
                if (sceneProgress >= 0.9f)
                    SetProgress(SceneLoadState.Activating, SceneCeiling, null);
                else
                    SetProgress(SceneLoadState.LoadingScene, mapped, null);
                return;
            }

            if (!_sceneOp.IsDone)
            {
                SetProgress(SceneLoadState.LoadingScene, mapped, null);
                return;
            }

            Complete();
        }

        /// <summary>退场清理：中止状态推进（Unity 异步本身无法取消）。</summary>
        public void Shutdown()
        {
            _sceneOp = null;
            _unloadOp = null;
            _unloadCallback = null;
            _unloadSceneName = null;
            _pendingScene = null;
            _pendingBundle = null;
            _callback = null;
            _allowActivation = false;
            SetProgress(SceneLoadState.Idle, 0f, null);
        }

        // ============================================================
        //  内部流程
        // ============================================================

        private void OnBundleLoaded(AssetBundleInfo info)
        {
            if (_progress.State != SceneLoadState.LoadingBundle) return;   // 已 Shutdown

            if (info == null || info.Handle == null || info.Handle.RawBundle == null)
            {
                Fail("场景 bundle 预加载失败: " + _pendingBundle);
                return;
            }

            StartSceneOperation();
        }

        private void StartSceneOperation()
        {
            ISceneLoadOperation op = SceneOpFactory(_pendingScene, _pendingMode);
            if (op == null)
            {
                Fail("SceneManager.LoadSceneAsync 返回 null: " + _pendingScene);
                return;
            }

            _sceneOp = op;
            if (WaitForActivation) op.AllowSceneActivation = false;

            SetProgress(SceneLoadState.LoadingScene, BundleStart(), null);
        }

        private float BundleStart() => string.IsNullOrEmpty(_pendingBundle) ? 0f : Mathf.Clamp01(BundleWeight);

        private void Complete()
        {
            _sceneOp = null;

            string oldBundle = CurrentBundle;
            CurrentScene = _pendingScene;
            CurrentBundle = _pendingBundle;
            _pendingScene = null;
            _pendingBundle = null;

            // 旧场景 bundle 解除本次引用（AssetBundleManager 内部按 RefCount + 闲置时间回收）
            if (!string.IsNullOrEmpty(oldBundle) && oldBundle != CurrentBundle)
            {
                AssetBundleManager.singleton.Unload(oldBundle);
                XDebug.singleton.AddLog("[XSceneMgr] 释放旧场景 bundle: ", oldBundle);
            }

            SetProgress(SceneLoadState.Success, 1f, null);
            XDebug.singleton.AddLog("[XSceneMgr] 场景加载完成: ", CurrentScene);

            // P9-5.5：切场景后按映射切换光照贴图（无映射静默跳过）
            XLightMapService.Instance.ApplyForScene(CurrentScene);

            Action<bool, string> cb = _callback;
            _callback = null;
            cb?.Invoke(true, null);
            OnCompleted?.Invoke(true, null);
        }

        private void Fail(string error)
        {
            _sceneOp = null;
            _pendingScene = null;
            _pendingBundle = null;

            XDebug.singleton.AddErrorLog("[XSceneMgr] ", error);
            SetProgress(SceneLoadState.Failed, _progress.Progress, error);

            Action<bool, string> cb = _callback;
            _callback = null;
            cb?.Invoke(false, error);
            OnCompleted?.Invoke(false, error);
        }

        private void SetProgress(SceneLoadState state, float progress, string error)
        {
            _progress = new SceneLoadProgress
            {
                State = state,
                Progress = Mathf.Clamp01(progress),
                SceneName = _displayScene,
                BundleName = _displayBundle,
                Error = error,
            };
            OnProgress?.Invoke(_progress);
        }
    }
}
