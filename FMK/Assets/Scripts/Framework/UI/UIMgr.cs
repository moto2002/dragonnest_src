using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.AssetBundle;
using NewFramework.Core;

namespace NewFramework.UI
{
    /// <summary>
    /// UI 管理器（原版 UIMgr / XGameUI 的框架化实现）。
    ///
    /// 职责：
    ///   1. 启动时创建 [UIRoot]（Canvas + CanvasScaler + 各 UILayer 子 Canvas）；
    ///   2. 按 prefabKey 实例化/缓存窗口，挂在指定层级；
    ///   3. 窗口栈：Open 入栈、Close 出栈、Back 关栈顶、CloseAll 全关；
    ///   4. 关闭只隐藏不销毁（同 key 再打开复用实例），Shutdown 时统一销毁。
    ///
    /// 不依赖任何具体 UI 控件库；Prefab 内部随便用 UGUI / TMP。
    /// </summary>
    public sealed class UIMgr : Singleton<UIMgr>
    {
        public const int ReferenceWidth = 1920;
        public const int ReferenceHeight = 1080;

        /// <summary>窗口开/关动画时长（秒）。</summary>
        public const float AnimDuration = 0.15f;

        /// <summary>遮罩默认颜色。</summary>
        private static readonly Color MaskColor = new Color(0f, 0f, 0f, 0.55f);

        private GameObject _root;
        private uint _backTickId;
        private bool _backKeyLogged;
        private readonly Dictionary<UILayer, Transform> _layers = new Dictionary<UILayer, Transform>();
        private readonly Dictionary<string, GameObject> _prefabs = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, GameObject> _instances = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, UIWindow> _windows = new Dictionary<string, UIWindow>();
        private readonly Dictionary<string, Func<UIWindow>> _factories = new Dictionary<string, Func<UIWindow>>();
        private readonly List<UIWindow> _stack = new List<UIWindow>();

        public bool IsInitialized => _root != null;
        public int StackDepth => _stack.Count;
        public IReadOnlyList<UIWindow> Stack => _stack;

        /// <summary>是否启用返回键（Esc / Backspace / Android Back）关闭栈顶窗口。</summary>
        public bool EnableBackKey { get; set; } = true;

        /// <summary>是否播放窗口开/关动画（动画期间该窗口防连点）。</summary>
        public bool EnableWindowAnim { get; set; } = true;

        public event Action<UIWindow> OnWindowOpened;
        public event Action<UIWindow> OnWindowClosed;

        // ============================================================
        //  初始化
        // ============================================================

        public void Initialize()
        {
            if (_root != null) return;

            _root = new GameObject("[UIRoot]");
            UnityEngine.Object.DontDestroyOnLoad(_root);

            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 0;

            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.matchWidthOrHeight = 0.5f;

            _root.AddComponent<GraphicRaycaster>();

            // UGUI 点击链路：必须有 EventSystem + 输入模块，否则所有按钮永远无响应
            if (UnityEngine.EventSystems.EventSystem.current == null)
            {
                var es = new GameObject("[EventSystem]",
                    typeof(UnityEngine.EventSystems.EventSystem),
                    typeof(UnityEngine.EventSystems.StandaloneInputModule));
                UnityEngine.Object.DontDestroyOnLoad(es);
            }

            foreach (UILayer layer in Enum.GetValues(typeof(UILayer)))
            {
                var go = new GameObject(layer.ToString());
                var rect = go.AddComponent<RectTransform>();
                rect.SetParent(_root.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;

                var layerCanvas = go.AddComponent<Canvas>();
                layerCanvas.overrideSorting = true;
                layerCanvas.sortingOrder = (int)layer * 100;
                go.AddComponent<GraphicRaycaster>();

                _layers[layer] = go.transform;
            }

            XDebug.singleton.AddLog("[UIMgr] Initialize layers=", _layers.Count.ToString());

            // 返回键轮询（P9-3.5）：Esc / Backspace 关闭栈顶，Android Back 在真机上自动映射为 Esc
            if (_backTickId == 0)
                _backTickId = TickManager.singleton.Register(PollBackKey, order: 50);
        }

        // ============================================================
        //  窗口打开 / 关闭
        // ============================================================

        /// <summary>注册内置窗口 Prefab（优先于资源加载）。</summary>
        public void RegisterPrefab(string key, GameObject prefab)
        {
            if (string.IsNullOrEmpty(key) || prefab == null) return;
            _prefabs[key] = prefab;
        }

        /// <summary>查询已注册的 Prefab（供 Lua_LoadUI 等外部加载链路回退使用）。</summary>
        public GameObject GetRegisteredPrefab(string key)
        {
            GameObject prefab;
            return !string.IsNullOrEmpty(key) && _prefabs.TryGetValue(key, out prefab) ? prefab : null;
        }

        /// <summary>
        /// 注册窗口类型工厂。Lua / 通用 Open 会用它创建带业务生命周期的窗口；
        /// 未注册时退化为 <see cref="SimpleUIWindow"/>。
        /// </summary>
        public void RegisterWindow(string prefabKey, Func<UIWindow> factory)
        {
            if (string.IsNullOrEmpty(prefabKey) || factory == null) return;
            _factories[prefabKey] = factory;
        }

        /// <summary>打开窗口。key 相同则复用已有实例（从隐藏恢复）。</summary>
        public T Open<T>(string prefabKey, UILayer layer = UILayer.Window) where T : UIWindow, new()
        {
            return OpenInternal(prefabKey, layer, delegate { return new T(); }) as T;
        }

        /// <summary>通用打开：优先使用注册的工厂，未注册时用 SimpleUIWindow。</summary>
        public UIWindow Open(string prefabKey, UILayer layer = UILayer.Window)
        {
            Func<UIWindow> factory;
            if (prefabKey == null || !_factories.TryGetValue(prefabKey, out factory))
                factory = delegate { return new SimpleUIWindow(); };

            return OpenInternal(prefabKey, layer, factory);
        }

        private UIWindow OpenInternal(string prefabKey, UILayer layer, Func<UIWindow> factory)
        {
            if (string.IsNullOrEmpty(prefabKey)) return null;
            Initialize();

            if (_windows.TryGetValue(prefabKey, out UIWindow existing))
            {
                // 防连点（P9-3.5）：动画期间重复 Open 直接返回，不触发生命周期 / 不重复入栈
                if (existing.IsAnimating) return existing;

                if (!existing.IsOpen)
                {
                    existing.IsOpen = true;
                    existing.IsAnimating = false;
                    existing.SetVisible(true);
                    PushStack(existing);

                    // 每次打开都走 OnOpen，保证 OnClose 中解绑的按钮/事件重新绑定；
                    // OnShow 用于“从隐藏恢复”的额外表现刷新。
                    existing.OnOpen();
                    existing.OnShow();
                    AttachMask(existing);
                    if (EnableWindowAnim) PlayOpenAnim(existing);

                    XDebug.singleton.AddLog("[UIMgr] 打开窗口(复用): ", prefabKey,
                                            "，层=", existing.Layer.ToString(),
                                            "，栈深=", _stack.Count.ToString());
                    OnWindowOpened?.Invoke(existing);
                }
                return existing;
            }

            GameObject prefab = ResolvePrefab(prefabKey);
            if (prefab == null)
            {
                XDebug.singleton.AddWarningLog("[UIMgr] 未找到窗口 Prefab: ", prefabKey);
                return null;
            }

            GameObject instance = UnityEngine.Object.Instantiate(prefab, _layers[layer], false);
            instance.name = prefabKey;

            UIWindow window = factory != null ? factory() : new SimpleUIWindow();
            window.Bind(instance, prefabKey, layer);
            window.IsOpen = true;

            _instances[prefabKey] = instance;
            _windows[prefabKey] = window;
            PushStack(window);

            window.OnOpen();
            AttachMask(window);
            if (EnableWindowAnim) PlayOpenAnim(window);

            XDebug.singleton.AddLog("[UIMgr] 打开窗口(新建): ", prefabKey,
                                    "，层=", layer.ToString(),
                                    "，栈深=", _stack.Count.ToString());
            OnWindowOpened?.Invoke(window);
            return window;
        }

        public void Close(UIWindow window)
        {
            if (window == null || !window.IsOpen) return;

            // 关闭动画进行中 → 防连点，忽略重复请求
            if (window.IsAnimating && window.AnimIsClose) return;

            // 打开动画进行中 → 挂起关闭请求，动画完成后自动执行（不能直接丢，否则业务 Close 被吞）
            if (window.IsAnimating)
            {
                window.PendingClose = true;
                return;
            }

            DetachMask(window);

            if (!EnableWindowAnim)
            {
                DoClose(window);
                return;
            }

            // 关闭动画：期间 IsAnimating=true，重复 Close / Back / Open 该窗口被忽略（防连点）
            window.IsAnimating = true;
            window.AnimIsClose = true;
            PlayCloseAnim(window, delegate { DoClose(window); });
        }

        /// <summary>真正执行关闭（不走关闭动画，CloseAll / Destroy 等强制路径使用）。</summary>
        private void DoClose(UIWindow window)
        {
            window.PendingClose = false;
            window.IsAnimating = false;
            window.IsOpen = false;
            window.OnClose();
            _stack.Remove(window);
            window.SetVisible(false);
            XDebug.singleton.AddLog("[UIMgr] 关闭窗口: ", window.Key,
                                    "，栈深=", _stack.Count.ToString());
            OnWindowClosed?.Invoke(window);
        }

        public void Close(string prefabKey)
        {
            if (_windows.TryGetValue(prefabKey, out UIWindow window)) Close(window);
        }

        /// <summary>关闭栈顶窗口（Android 返回键 / ESC）。栈顶关闭动画期间不响应（防连点），
        /// 打开动画期间挂起关闭请求、动画完成后自动关。</summary>
        public bool Back()
        {
            if (_stack.Count == 0) return false;
            UIWindow top = _stack[_stack.Count - 1];
            if (top.IsAnimating)
            {
                if (top.AnimIsClose) return false; // 关闭动画中，防连点忽略
                top.PendingClose = true;           // 打开动画中，动画完成后自动关闭
                return true;
            }
            Close(top);
            return true;
        }

        public void CloseAll()
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
            {
                UIWindow window = _stack[i];
                DetachMask(window);
                DoClose(window);
            }
            _stack.Clear();
        }

        public bool IsOpen(string prefabKey)
            => _windows.TryGetValue(prefabKey, out UIWindow window) && window.IsOpen;

        public T Get<T>(string prefabKey) where T : UIWindow
            => _windows.TryGetValue(prefabKey, out UIWindow window) ? window as T : null;

        /// <summary>获取已实例化的窗口根节点（供脚本/调试层操作具体控件）。</summary>
        public GameObject GetInstance(string prefabKey)
            => !string.IsNullOrEmpty(prefabKey) && _instances.TryGetValue(prefabKey, out GameObject instance)
                ? instance
                : null;

        /// <summary>取某层级挂点（供模态框 / Toast 等运行时构建的 UI 挂载，对应原版 UI 层约定）。</summary>
        public Transform GetLayer(UILayer layer)
        {
            Initialize();
            Transform t;
            return _layers.TryGetValue(layer, out t) ? t : null;
        }

        /// <summary>
        /// 真销毁窗口实例（Lua Destroy 语义）：关闭 + Destroy 实例 + 反注册，
        /// 同 key 下次 Open 会重新实例化。对应原版 LuaUIManager.IDDestroy。
        /// </summary>
        public bool DestroyWindow(string prefabKey)
        {
            if (string.IsNullOrEmpty(prefabKey)) return false;

            if (_windows.TryGetValue(prefabKey, out UIWindow window))
            {
                DetachMask(window);
                DoClose(window);
            }

            if (!_instances.TryGetValue(prefabKey, out GameObject instance)) return false;

            _instances.Remove(prefabKey);
            _windows.Remove(prefabKey);

            if (instance != null) UnityEngine.Object.Destroy(instance);
            return true;
        }

        // ============================================================
        //  清理
        // ============================================================

        public void Shutdown()
        {
            CloseAll();

            foreach (var kv in _instances)
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);

            _instances.Clear();
            _windows.Clear();
            _prefabs.Clear();
            _factories.Clear();
            _layers.Clear();

            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
        }

        public override void Uninit() => Shutdown();

        // ============================================================
        //  内部
        // ============================================================

        private void PushStack(UIWindow window)
        {
            _stack.Remove(window);
            _stack.Add(window);
        }

        private GameObject ResolvePrefab(string key)
        {
            if (_prefabs.TryGetValue(key, out GameObject prefab) && prefab != null) return prefab;

            prefab = XResourceLoaderMgr.GetData<GameObject>(key);
            if (prefab != null) _prefabs[key] = prefab;
            return prefab;
        }

        // ============================================================
        //  返回键（P9-3.5）
        // ============================================================

        /// <summary>每帧轮询返回键：Esc / Backspace（Editor 调试）关闭栈顶；Android 真机 Back 自动映射 Esc。</summary>
        private void PollBackKey(float deltaTime)
        {
            if (!EnableBackKey) return;

            if (!_backKeyLogged)
            {
                _backKeyLogged = true;
                XDebug.singleton.AddLog("[UIMgr] 返回键监听已启用（Esc / Backspace，Android Back 映射 Esc）");
            }

            if (_stack.Count == 0) return;

            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape) || UnityEngine.Input.GetKeyDown(KeyCode.Backspace))
            {
                XDebug.singleton.AddLog("[UIMgr] 返回键触发，关闭栈顶: ",
                                        _stack[_stack.Count - 1].Key);
                Back();
            }
        }

        // ============================================================
        //  遮罩（P9-3.5）
        // ============================================================

        /// <summary>按窗口 MaskMode 在窗口正下方生成全屏遮罩（打开时调用）。</summary>
        private void AttachMask(UIWindow window)
        {
            DetachMask(window);
            if (window.MaskMode == UIMaskMode.None || window.Root == null) return;

            Transform layer;
            if (!_layers.TryGetValue(window.Layer, out layer)) return;

            GameObject mask = new GameObject(window.Key + "[Mask]", typeof(RectTransform), typeof(Image));
            RectTransform rt = mask.GetComponent<RectTransform>();
            rt.SetParent(layer, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = mask.GetComponent<Image>();
            img.color = MaskColor;

            switch (window.MaskMode)
            {
                case UIMaskMode.PassThrough:
                    img.raycastTarget = false; // 仅视觉，点击穿透
                    break;

                case UIMaskMode.Close:
                    img.raycastTarget = true;
                    mask.AddComponent<MaskClickHandler>().onClicked = delegate { Close(window); };
                    break;

                case UIMaskMode.Block:
                    img.raycastTarget = true; // 拦截但不响应
                    break;
            }

            // 遮罩插到窗口实例正下方，盖住更下层 UI
            mask.transform.SetSiblingIndex(window.Root.transform.GetSiblingIndex());

            window.Mask = mask;
            XDebug.singleton.AddLog("[UIMgr] 生成遮罩: ", window.Key,
                                    "，模式=", window.MaskMode.ToString());
        }

        /// <summary>销毁窗口遮罩（关闭 / 重开时调用）。</summary>
        private void DetachMask(UIWindow window)
        {
            if (window.Mask == null) return;
            UnityEngine.Object.Destroy(window.Mask);
            window.Mask = null;
        }

        /// <summary>遮罩点击处理（Close 模式）：点击遮罩关闭所属窗口。</summary>
        private sealed class MaskClickHandler : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
        {
            public Action onClicked;

            public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (onClicked != null) onClicked();
            }
        }

        // ============================================================
        //  开/关动画（P9-3.5，TweenGroup 驱动）
        // ============================================================

        /// <summary>打开动画：缩放 0.85→1，期间 IsAnimating=true（防连点）。
        /// 不动 Alpha：部分窗口（如 MainWindow）根节点 Image alpha=0 作隐形底板，刷 Alpha 会黑屏。</summary>
        private void PlayOpenAnim(UIWindow window)
        {
            TweenGroup tg = window.Root.GetComponent<TweenGroup>();
            if (tg == null) tg = window.Root.AddComponent<TweenGroup>();

            window.IsAnimating = true;
            window.PendingClose = false;
            window.AnimIsClose = false;
            BindAnim(tg, window, 0.85f, 1f, delegate
            {
                window.IsAnimating = false;
                XDebug.singleton.AddLog("[UIMgr] 打开动画完成: ", window.Key);

                // 打开动画期间收到过关闭请求 → 动画完成后自动关闭
                if (window.PendingClose && window.IsOpen) DoClose(window);
            });
            tg.Play();
        }

        /// <summary>关闭动画：缩放 1→0.9，完成后回调真正关闭。</summary>
        private void PlayCloseAnim(UIWindow window, Action onDone)
        {
            TweenGroup tg = window.Root.GetComponent<TweenGroup>();
            if (tg == null) tg = window.Root.AddComponent<TweenGroup>();

            BindAnim(tg, window, 1f, 0.9f, delegate
            {
                window.IsAnimating = false;
                XDebug.singleton.AddLog("[UIMgr] 关闭动画完成: ", window.Key);
                if (onDone != null) onDone();
            });
            tg.Play();
        }

        private static void BindAnim(TweenGroup tg, UIWindow window,
                                     float scaleFrom, float scaleTo, Action onFinished)
        {
            tg.mode = TweenGroup.Mode.Parallel;
            tg.items = new[]
            {
                new TweenGroup.TweenItem
                {
                    target = window.Root,
                    prop = TweenGroup.Prop.Scale,
                    from = new Vector2(scaleFrom, scaleFrom),
                    to = new Vector2(scaleTo, scaleTo),
                    duration = AnimDuration,
                    ease = TweenGroup.Ease.OutQuad
                },
            };

            // token 版本号：窗口重播动画时旧回调比对失败自动失效（TweenGroup 停播不触发 onFinished，
            // 旧订阅会残留，若不判 token 旧回调会把新动画的 IsAnimating 提前清掉）
            int token = ++window.AnimToken;
            Action done = null;
            done = delegate
            {
                tg.onFinished -= done;
                if (token != window.AnimToken) return;

                if (onFinished != null) onFinished();
            };
            tg.onFinished += done;
        }
    }
}
