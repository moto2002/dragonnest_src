using System;
using System.Reflection;
using NewFramework.AssetBundle;
using NewFramework.Core;
using NewFramework.Net;
using NewFramework.Pool;
using NewFramework.Scene;
using NewFramework.Version;

namespace NewFramework.Update
{
    /// <summary>
    /// 主循环调度器（B3 启动链收口）。对应原版 XShell 的驱动职责。
    ///
    /// 两条路径，由 XUpdater.IsDone 切换：
    ///   1. 更新期（未完成）：TimerMgr + XUpdater.Update(deltaT)
    ///   2. 游戏期（已完成）：TimerMgr + IEntrance.Update + Pause 检查
    ///
    /// 入口程序集链路（对齐原版 LaunchGame → Assembly.Load(XMainClient) → XShell.MakeEntrance）：
    ///   XUpdater.LaunchGame 加载程序集 → OnAssemblyLoaded
    ///   → GameShell 反射找 IEntrance 实现类替换 DummyEntrance
    ///   → 热更 Finish 后 Entrance.Awake / Start → OnStartGame
    ///
    /// 生命周期：构造 = Awake+Start；外部每帧调 Update/PostUpdate；Dispose 退订并 Quit。
    /// </summary>
    public sealed class GameShell : IDisposable
    {
        // —— 依赖 ——
        private readonly XUpdater _updater;
        private TimerMgr _timerMgr;
        private IEntrance _entrance;

        /// <summary>主循环端口组（P6-1）：Tick/Net/Scene/Resource/Save 经接口注入，默认桥既有单例。</summary>
        private readonly GameShellPorts _ports;

        // —— 状态 ——
        private bool _pause;
        private bool _pauseTrigger;
        private bool _entered;
        private float _timeScale = 1f;
        private bool _rebootRequested;

        /// <summary>P10-G2：重启请求（对应原版 XUpdater.Reboot 标志）；PostUpdate 检查触发 OnReboot。</summary>
        public bool RebootRequested => _rebootRequested;

        /// <summary>P10-G2：重启执行钩子（对应原版 Quit→Application.LoadLevel(0)）。
        /// 由组合根订阅执行场景重载；无订阅时仅日志（编辑态/未接线安全降级）。</summary>
        public event Action OnReboot;

        // —— 公共属性 ——

        /// <summary>全局暂停开关（只在游戏期生效）。</summary>
        public bool Pause
        {
            get => _pause;
            set
            {
                if (_updater != null && _updater.IsDone) _pauseTrigger = value;
            }
        }

        /// <summary>进入游戏期时触发（原版 XShell.StartGame）。</summary>
        public event Action OnStartGame;

        /// <summary>当前 IEntrance；未加载入口程序集时是 DummyEntrance。</summary>
        public IEntrance Entrance
        {
            get => _entrance;
            set => _entrance = value;
        }

        public TimerMgr TimerMgr
        {
            get => _timerMgr;
            set => _timerMgr = value;
        }

        public XUpdater Updater => _updater;

        // ============================================================
        //  构造 / 生命周期
        // ============================================================

        public GameShell()
            : this(XUpdater.singleton, TimerMgr.singleton, new DummyEntrance(), null) { }

        /// <summary>端口注入构造（P6-1）：ports 为 null 时默认桥既有单例（行为等价）。</summary>
        public GameShell(XUpdater updater, TimerMgr timerMgr, IEntrance entrance = null, GameShellPorts ports = null)
        {
            _updater = updater;
            _timerMgr = timerMgr;
            _entrance = entrance ?? new DummyEntrance();
            _ports = ports ?? GameShellPorts.CreateDefault();
            _ports.FillMissing();

            Awake();
            Start();
        }

        /// <summary>对应原 XShell.Awake：更新未完成则启动 XUpdater。</summary>
        private void Awake()
        {
            if (_updater == null)
            {
                throw new InvalidOperationException("GameShell 依赖 XUpdater，尚未初始化。");
            }

            _updater.OnAssemblyLoaded += OnAssemblyLoaded;

            if (!_updater.IsDone)
            {
                _updater.Init();
                _updater.Begin();
            }

            GameDebug.singleton.Log("[GameShell] Awake");
        }

        /// <summary>对应原 XShell.Start：应用帧率/息屏策略（读取用户设置，缺省走平台默认）。</summary>
        private void Start()
        {
            // 限帧省电 + 游戏期常亮：桌面默认 60、移动端默认 30，可在用户设置里覆盖
            XUserSettings.ApplyFrameRate();
            GameDebug.singleton.Log("[GameShell] Start");
        }

        // ============================================================
        //  主循环
        // ============================================================

        /// <summary>Update 存下的帧间隔，PostUpdate 用（延迟加载队列节奏）。</summary>
        private float _lastDeltaTime;

        /// <summary>每帧外部调用，deltaTime 单位秒。</summary>
        public void Update(float deltaTime)
        {
            _lastDeltaTime = deltaTime;
            // 性能观测：始终采样（含热更期），HUD / 日志按需读取
            FpsCounter.singleton.Update(deltaTime);

            _timerMgr?.Update(deltaTime);

            if (!_updater.IsDone)
            {
                _updater.Update(deltaTime);

                // 热更完成的那一帧 → 进入游戏期
                if (_updater.IsDone) EnterGame();
                return;
            }

            PauseChecker();
            if (_pause) return;

            // 集中 Tick（P6-1：经端口注入，默认 TickManager；order / interval 降频）
            _ports.Tick.Tick(deltaTime);

            // 原版 XShell.NetUpdate：推进网络（心跳/超时/收包分发）
            _ports.Net.Update(deltaTime);

            // 场景加载进度推进（LoadingUI 读 XSceneMgr.Progress）
            _ports.Scene.Update(deltaTime);

            // 预加载队列推进（每帧最多启动 MaxPreloadPerFrame 个 bundle）
            _ports.Resource.PreloadUpdate();

            _entrance?.Update();
        }

        /// <summary>游戏期前置更新（原版 XShell.NetUpdate + PreUpdate）。</summary>
        public void PreUpdate()
        {
            if (!_updater.IsDone || _pause) return;

            _entrance?.NetUpdate();
            if (_pause) return;
            _entrance?.PreUpdate();
        }

        /// <summary>游戏期后置更新（原版 XShell.PostUpdate）。</summary>
        public void PostUpdate()
        {
            if (!_updater.IsDone || _pause) return;

            _entrance?.FadeUpdate();
            _entrance?.PostUpdate();
            _timerMgr?.PostUpdate();

            // 原版 XResourceLoaderMgr.PostUpdate：异步任务推进 + 延迟加载队列（每帧限量；P6-1 经端口）
            _ports.Resource.PostUpdate(_lastDeltaTime);

            // P10-G2 对齐原版 XShell.PostUpdate 尾部：Reboot 标志 → 通知重启（LoadLevel 由订阅方执行）
            if (_rebootRequested)
            {
                _rebootRequested = false; // 触发一次即清（原版 LoadLevel 后状态随场景重载重置）
                GameDebug.singleton.Log("[GameShell] Reboot 请求触发");
                OnReboot?.Invoke();
            }
        }

        private void EnterGame()
        {
            if (_entered) return;
            _entered = true;

            GameDebug.singleton.Log("[GameShell] 热更完成 → 进入游戏期, entrance=",
                                    _entrance != null ? _entrance.GetType().Name : "null");
            _entrance?.Awake();
            _entrance?.Start();
            OnStartGame?.Invoke();
        }

        private void PauseChecker()
        {
            if (_pause == _pauseTrigger) return;
            _pause = _pauseTrigger;
            // P10-G2 对齐原版 XShell.PauseChecker：暂停写 timeScale=0，恢复回 TimeMagic 慢放值（默认 1）
            UnityEngine.Time.timeScale = _pause ? 0f : _timeScale;
        }

        // ============================================================
        //  P10-G2 运行特性（对应原版 XShell.TimeMagic / Reboot）
        // ============================================================

        /// <summary>
        /// 慢放（对应原版 XShell.TimeMagic）：仅当 timeScale==1 且未暂停时生效；
        /// 已处于慢放或暂停中调用被拒。返回当前 timeScale。
        /// </summary>
        public float TimeMagic(float value)
        {
            if (UnityEngine.Time.timeScale == 1f && !_pause)
            {
                UnityEngine.Time.timeScale = value;
                _timeScale = value;
            }
            return UnityEngine.Time.timeScale;
        }

        /// <summary>恢复原速（对应原版 XShell.TimeMagicBack）。</summary>
        public void TimeMagicBack()
        {
            UnityEngine.Time.timeScale = 1f;
            _timeScale = 1f;
        }

        /// <summary>请求重启（原版 XUpdater.Reboot 置位；PostUpdate 检查）。</summary>
        public void RequestReboot()
        {
            _rebootRequested = true;
        }

        /// <summary>取消重启请求（原版 XUpdater.Reboot 由外部清位语义）。</summary>
        public void ClearReboot()
        {
            _rebootRequested = false;
        }

        // ============================================================
        //  入口程序集 → IEntrance
        // ============================================================

        private void OnAssemblyLoaded(AsyncAssemblyRequest req)
        {
            if (req == null || req.Main == null)
            {
                GameDebug.singleton.Log("[GameShell] 未加载到入口程序集 XMainClient → 使用 DummyEntrance");
                return;
            }

            // 原版 XShell.MakeEntrance：先执行 XMainClient.XGameEntrance.Fire()，再取 IEntrance
            InvokeEntranceFire(req.Main);

            var entrance = CreateEntrance(req.Main);
            if (entrance == null)
            {
                GameDebug.singleton.Log("[GameShell] 程序集内无 IEntrance 实现 → 使用 DummyEntrance");
                return;
            }

            _entrance = entrance;
            GameDebug.singleton.Log("[GameShell] 入口已接管: ", entrance.GetType().FullName);
        }

        /// <summary>反射执行 XMainClient.XGameEntrance.Fire()（原版入口程序集的启动钩子）。</summary>
        private static void InvokeEntranceFire(Assembly asm)
        {
            try
            {
                Type type = asm.GetType("XMainClient.XGameEntrance");
                if (type == null)
                {
                    GameDebug.singleton.Log("[GameShell] 未找到 XMainClient.XGameEntrance，跳过 Fire");
                    return;
                }

                MethodInfo fire = type.GetMethod("Fire", BindingFlags.Public | BindingFlags.Static);
                if (fire == null)
                {
                    GameDebug.singleton.Log("[GameShell] XGameEntrance 无静态 Fire()，跳过");
                    return;
                }

                fire.Invoke(null, null);
                GameDebug.singleton.Log("[GameShell] XGameEntrance.Fire 已执行");
            }
            catch (Exception ex)
            {
                GameDebug.singleton.Error("[GameShell] XGameEntrance.Fire 执行失败: ", ex.Message);
            }
        }

        private static IEntrance CreateEntrance(Assembly asm)
        {
            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types;
                if (types == null) return null;
            }

            for (int i = 0; i < types.Length; i++)
            {
                var t = types[i];
                if (t == null || t.IsAbstract || t.IsInterface) continue;
                if (!typeof(IEntrance).IsAssignableFrom(t)) continue;
                if (t.GetConstructor(Type.EmptyTypes) == null) continue;

                try
                {
                    return (IEntrance)Activator.CreateInstance(t);
                }
                catch (Exception ex)
                {
                    GameDebug.singleton.Error("[GameShell] 实例化 Entrance 失败: ",
                                              t.FullName, " err=", ex.Message);
                }
            }
            return null;
        }

        // ============================================================
        //  Dispose
        // ============================================================

        public void Dispose()
        {
            if (_updater != null) _updater.OnAssemblyLoaded -= OnAssemblyLoaded;

            try { _entrance?.Quit(); }
            catch (Exception ex) { GameDebug.singleton.Error("[GameShell] Entrance.Quit 异常: ", ex.Message); }

            // 退出前冲刷未落盘的本地设置/存档（P6-1：Save 经端口；XSaveService 冲刷保持不变）
            try { XSaveService.singleton.FlushIfDirty(); }
            catch (Exception ex) { GameDebug.singleton.Error("[GameShell] 存档冲刷异常: ", ex.Message); }
            try { _ports.Save.Save(); }
            catch (Exception ex) { GameDebug.singleton.Error("[GameShell] 端口存档异常: ", ex.Message); }

            GameDebug.singleton.Log("[GameShell] Dispose");
        }
    }
}
