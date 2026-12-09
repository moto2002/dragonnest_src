using System.Collections;
using UnityEngine;

namespace NewFramework.UnityBridge
{
    /// <summary>
    /// 静态协程宿主——让普通 C# 类（如 AssetBundleLoader、VersionChecker）
    /// 不需要继承 MonoBehaviour 也能启动 Unity 协程。
    ///
    /// 用法：FrameworkDispatcher.StartCoroutine(MyRoutine());
    /// 内部自动在场景里创建一个隐藏的 GameObject 挂 Dispatcher。
    /// Bootstrap 在 Awake 时可以调用 Ensure 提前初始化。
    /// </summary>
    public static class FrameworkDispatcher
    {
        private static MonoBehaviour _host;
        private static readonly object _lock = new object();

        /// <summary>确保 Dispatcher 已创建（幂等，可多次调用）。</summary>
        public static void Ensure()
        {
            if (_host != null) return;
            lock (_lock)
            {
                if (_host != null) return;
                var go = new GameObject("[FrameworkDispatcher]");
                go.hideFlags = HideFlags.HideInHierarchy | HideFlags.HideInInspector;
                Object.DontDestroyOnLoad(go);
                _host = go.AddComponent<Dispatcher>();
            }
        }

        /// <summary>启动协程。如果 Dispatcher 还没创建会自动创建。</summary>
        public static Coroutine StartCoroutine(IEnumerator routine)
        {
            Ensure();
            return _host.StartCoroutine(routine);
        }

        /// <summary>停止所有由 Dispatcher 启动的协程。</summary>
        public static void StopAllCoroutines()
        {
            if (_host != null) _host.StopAllCoroutines();
        }

        private sealed class Dispatcher : MonoBehaviour { }
    }
}
