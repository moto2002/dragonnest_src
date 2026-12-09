using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Pool
{
    /// <summary>
    /// GameObject 实例池（框架级，对应原版 XUIPool 的通用能力，去掉 UILib 依赖）。
    ///
    /// 用法：
    ///   var pool = new GameObjectPool(templatePrefab, parentTransform, prewarm: 10);
    ///   var go = pool.Get();          // 取一个（激活）
    ///   pool.Release(go);             // 归还（SetActive(false) 并挂回池根节点）
    ///   pool.ReleaseAll();
    ///   pool.Dispose();               // 销毁全部实例
    ///
    /// 约定：
    ///   - 模板本身不会被实例化进池，也不会被激活/移动；
    ///   - 池内实例统一挂在自动创建的 "Pool_&lt;模板名&gt;" 节点下，避免污染业务层级；
    ///   - 只在主线程使用。
    /// </summary>
    public sealed class GameObjectPool : IObjectPool, IDisposable
    {
        private readonly GameObject _template;
        private readonly Transform _root;
        private readonly bool _autoExpand;
        private readonly Action<GameObject> _onGet;
        private readonly Action<GameObject> _onRelease;

        private readonly Stack<GameObject> _inactive = new Stack<GameObject>();
        private readonly List<GameObject> _instances = new List<GameObject>();
        private readonly HashSet<GameObject> _inPool = new HashSet<GameObject>();

        private bool _disposed;

        public GameObjectPool(GameObject template,
                              Transform parent = null,
                              int prewarm = 0,
                              bool autoExpand = true,
                              Action<GameObject> onGet = null,
                              Action<GameObject> onRelease = null)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));

            _template = template;
            _autoExpand = autoExpand;
            _onGet = onGet;
            _onRelease = onRelease;

            var rootGo = new GameObject("Pool_" + template.name);
            _root = rootGo.transform;
            _root.SetParent(parent, false);

            if (prewarm > 0) Prewarm(prewarm);
        }

        public GameObject Template => _template;
        public Transform Root => _root;

        /// <summary>池中总实例数（活跃 + 闲置）。</summary>
        public int TotalCount => _instances.Count;

        /// <summary>闲置实例数。</summary>
        public int InactiveCount => _inactive.Count;

        /// <summary>已借出（激活）实例数。</summary>
        public int ActiveCount => TotalCount - InactiveCount;

        /// <summary>预热：一次性创建 count 个闲置实例。重复调用会累加。</summary>
        public void Prewarm(int count)
        {
            if (_disposed || count <= 0) return;
            for (int i = 0; i < count; i++)
                PushInactive(CreateInstance());
        }

        /// <summary>取一个实例。池空时按 autoExpand 扩容（false 则返回 null）。</summary>
        public GameObject Get(Transform parent = null)
        {
            if (_disposed) return null;

            GameObject go;
            if (_inactive.Count > 0)
            {
                go = _inactive.Pop();
                _inPool.Remove(go);
            }
            else
            {
                if (!_autoExpand) return null;
                go = CreateInstance();
            }

            if (parent != null) go.transform.SetParent(parent, false);
            go.SetActive(true);
            _onGet?.Invoke(go);
            return go;
        }

        /// <summary>归还实例。重复归还、非本池实例会被忽略。</summary>
        public void Release(GameObject go)
        {
            if (_disposed || go == null) return;
            if (_inPool.Contains(go)) return;
            if (!_instances.Contains(go)) return;

            _onRelease?.Invoke(go);
            PushInactive(go);
        }

        /// <summary>归还所有活跃实例。</summary>
        public void ReleaseAll()
        {
            if (_disposed) return;
            for (int i = _instances.Count - 1; i >= 0; i--)
            {
                GameObject go = _instances[i];
                if (go != null && !_inPool.Contains(go)) Release(go);
            }
        }

        /// <summary>销毁池内所有实例与根节点。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            for (int i = 0; i < _instances.Count; i++)
            {
                GameObject go = _instances[i];
                if (go != null) UnityEngine.Object.Destroy(go);
            }
            _instances.Clear();
            _inactive.Clear();
            _inPool.Clear();

            if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
        }

        // ============================================================
        //  内部
        // ============================================================

        private GameObject CreateInstance()
        {
            GameObject go = UnityEngine.Object.Instantiate(_template, _root, false);
            go.name = _template.name + "_" + _instances.Count;
            go.SetActive(false);
            _instances.Add(go);
            return go;
        }

        private void PushInactive(GameObject go)
        {
            go.transform.SetParent(_root, false);
            go.SetActive(false);
            _inactive.Push(go);
            _inPool.Add(go);
        }
    }
}
