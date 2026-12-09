using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewFramework.Scene
{
    /// <summary>场景加载阶段。</summary>
    public enum SceneLoadState
    {
        Idle,
        LoadingBundle,   // 预加载场景所在 bundle（含依赖）
        LoadingScene,    // SceneManager.LoadSceneAsync 进行中
        Activating,      // 已到 0.9，等 AllowActivation()（用于遮罩/过场）
        Success,
        Failed,
    }

    /// <summary>一次性加载进度快照（给 LoadingUI 用）。</summary>
    public struct SceneLoadProgress
    {
        public SceneLoadState State;

        /// <summary>0..1 的总进度。</summary>
        public float Progress;

        public string SceneName;
        public string BundleName;
        public string Error;

        public bool IsDone => State == SceneLoadState.Success || State == SceneLoadState.Failed;

        public override string ToString()
        {
            return $"{State} {Progress:P0} scene={SceneName} bundle={BundleName} err={Error}";
        }
    }

    /// <summary>
    /// 场景异步加载操作适配层。
    /// 把 Unity 的 AsyncOperation 包一层，便于在非 Unity 环境下注入假实现做单元验证。
    /// </summary>
    public interface ISceneLoadOperation
    {
        bool IsDone { get; }
        float Progress { get; }
        bool AllowSceneActivation { get; set; }
    }

    /// <summary>默认实现：包装 UnityEngine.AsyncOperation。</summary>
    public sealed class UnitySceneLoadOperation : ISceneLoadOperation
    {
        private readonly AsyncOperation _op;

        private UnitySceneLoadOperation(AsyncOperation op) { _op = op; }

        /// <summary>工厂：创建并启动一次场景加载；失败返回 null。</summary>
        public static ISceneLoadOperation Start(string sceneName, LoadSceneMode mode)
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, mode);
            return op == null ? null : new UnitySceneLoadOperation(op);
        }

        public bool IsDone => _op.isDone;

        /// <summary>Unity 的 progress 在 allowSceneActivation=false 时上限为 0.9。</summary>
        public float Progress => _op.progress;

        public bool AllowSceneActivation
        {
            get => _op.allowSceneActivation;
            set => _op.allowSceneActivation = value;
        }
    }
}
