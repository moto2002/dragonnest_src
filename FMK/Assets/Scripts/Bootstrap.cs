using UnityEngine;
using NewFramework.Core;
using NewFramework.Pool;
using NewFramework.Update;
using NewFramework.AssetBundle;
using NewFramework.UnityBridge;
using NewFramework.Platform;
using NewFramework.Version;
using VersionCaching = NewFramework.Version.Caching;

/// <summary>
/// 框架启动入口 + 协程宿主。挂到场景里一个空 GameObject 上即可。
///
/// 分层（B3 启动链收口后）：
///   Bootstrap（Unity 入口，只做注入 + 每帧驱动）
///     └─ GameShell（主循环调度：更新期驱动 XUpdater，游戏期驱动 IEntrance）
///          ├─ XUpdater（10 阶段热更状态机）
///          └─ IEntrance（入口程序集实现，缺省 DummyEntrance）
///
/// Awake 只负责：注入 Unity 信息 → 初始化 Caching/TimerMgr/Dispatcher → 配置 manifest URL
/// → 订阅 XUpdater 日志事件 → 创建 GameShell（内部 Init + Begin）。
/// </summary>
public class Bootstrap : MonoBehaviour
{
    // P9-1.4：manifest 版本 1.0.1 > buildin 1.0.0 → 模拟"服务器有更新"，触发下载确认弹窗
    private const string TARGET_VERSION = "1.0.1";

    // ============================================================
    //  P6-3 业务流钩子：框架侧只定义触发点，业务组合根（GameUICompositionRoot）
    //  在 RuntimeInitializeOnLoad(AfterSceneLoad) 时订阅——框架不再引用 GameUI。
    // ============================================================

    /// <summary>Lua 业务桥注册（参数：LuaScriptService）。</summary>
    public static System.Action<NewFramework.Lua.LuaScriptService> OnRegisterLuaBridge;

    /// <summary>热更 Loading UI 挂接（参数：XUpdater）。</summary>
    public static System.Action<NewFramework.Version.XUpdater> OnAttachUpdaterUI;

    /// <summary>热更 Loading UI 卸载。</summary>
    public static System.Action OnDetachUpdaterUI;

    /// <summary>游戏期开始（业务组合根装配）。</summary>
    public static System.Action OnGameStartRequested;

    private XUpdater _updater;
    private GameShell _shell;

    void Awake()
    {
        // —— 静态注入（让非 Unity 的 NewFramework 代码能拿到 Unity 信息）——
        VersionCaching.GetPersistentDataPath = () => Application.persistentDataPath;

        Debug.Log("[Bootstrap] ========= Framework Init ===========");

        // 1) InterfaceRegistry + IPlatform（XUpdater.Platform 依赖）
        var registry = InterfaceRegistry.singleton;
        registry.Register<IPlatform>(new NewFramework.Platform.EditorPlatform());
        Debug.Log("[Bootstrap] InterfaceRegistry + IPlatform(Editor) OK");

        // 1.5) 平台服务：音频（IXFmodBus）—— 输入走静态门面 XInput，无需注册
        var audio = NewFramework.Audio.AudioService.singleton;
        audio.Init();
        registry.Register<IXFmodBus>(audio, skipLifecycle: true);
        Debug.Log("[Bootstrap] AudioService + IXFmodBus OK");

        // 1.6) 跨系统服务：红点（各系统共享同一实例）
        registry.Register<NewFramework.Redpoint.IRedpointMgr>(
            NewFramework.Redpoint.XRedpointMgr.Instance, skipLifecycle: true);
        Debug.Log("[Bootstrap] RedpointMgr OK");

        // 1.7) 表现服务：特效（池化 + 跟随，走 TickManager）
        NewFramework.Effect.FxService.singleton.Initialize();
        Debug.Log("[Bootstrap] FxService OK");

        // 1.8) UI 框架（[UIRoot] + 分层 Canvas）
        NewFramework.UI.UIMgr.singleton.Initialize();
        Debug.Log("[Bootstrap] UIMgr OK");

        // 1.9) Lua 脚本服务（xLua 运行时，native 库在 Assets/Plugins）
        var lua = NewFramework.Lua.LuaScriptService.singleton;
        try
        {
            lua.Initialize(new NewFramework.Lua.XLuaLuaVM());
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[Bootstrap] xLua 初始化失败，Lua 降级: " + ex.Message);
            lua.Initialize(null);
        }
        registry.Register<NewFramework.Lua.LuaScriptService>(lua, skipLifecycle: true);

        // 1.905) Lua 绑定自动导出（P9-2.1，选型 B：xLua，见 docs/adr/lua-binding.md 修订）
        // 先导出类型（UIMgr/XSceneMgr/TaskService/XDebug），业务脚本才能直接调用服务
        int exported = NewFramework.Lua.LuaBinder.Register(lua);

        // 1.907) 脚本热修缓存恢复（P9-2.2）：version.txt 落盘的补丁优先于内置脚本
        NewFramework.Lua.HotfixManager.singleton.Restore();

        // 1.91) Lua ↔ UI / 游戏数据桥接 + 业务脚本（脚本缺失时自动降级为纯 C# 逻辑）
        NewFramework.Lua.LuaUIBridge.Register(lua);
        NewFramework.Lua.LuaUIManager.Register(lua);   // P9-2.3：Lua_LoadUI / HideUI / DestroyUI / GetUI
        NewFramework.Lua.LuaExtBridge.Register(lua);   // P9-2.4：Lua_Rpc / Confirm / Toast / OpenUI / CloseUI
        // P6-3：业务 Lua 桥经钩子注入（框架不再引用 GameUI；无订阅时跳过并告警）
        if (OnRegisterLuaBridge != null) OnRegisterLuaBridge(lua);
        else Debug.LogWarning("[Bootstrap] OnRegisterLuaBridge 无订阅：业务 Lua 桥未注册");
        bool luaUIFlow = lua.DoFile("Lua/ui_flow.txt");
        Debug.Log("[Bootstrap] LuaScriptService OK (runtime=" + lua.IsAvailable +
                  ") binder=" + exported + " types LuaUIBridge OK ui_flow=" + luaUIFlow);

        // 1.92) SDK + 外设（按平台选择真实原生桥 / 桌面手柄，Editor 用 Mock 兜底）
        var sdkConfig = NewFramework.SDK.SDKFactory.CreateConfig();
        var sdkService = NewFramework.SDK.SDKService.singleton;
        var sdkImpl = NewFramework.SDK.SDKFactory.CreateSDK();
        sdkService.Initialize(
            sdkImpl,
            new NewFramework.SDK.MockDeviceInfo(),
            NewFramework.SDK.SDKFactory.CreatePeripheral(Application.isEditor),
            sdkConfig,
            Application.isEditor);
        registry.Register<NewFramework.SDK.SDKService>(sdkService, skipLifecycle: true);

        // 渠道发现：反射扫描 [JoyYouSDKAttribute] 派生特性（Mock 渠道也走同一条链路）
        int channelCount = new ChannelScan().Scan();
        Debug.Log("[Bootstrap] SDKService OK impl=" + sdkImpl.GetType().Name +
                  " channel=" + sdkService.GetSDKConfig("get_channel_id", "") +
                  " scannedChannels=" + channelCount);

        // 1.95) 业务登录服务（生产从 IPlatform 读登录服地址；Editor 起本地开发服务器）
        GameLogin.PlayerSession.Load();
        var loginService = GameLogin.LoginService.singleton;
        string loginServer = registry.Get<IPlatform>()?.GetLoginServer("QQ");
        if (!string.IsNullOrEmpty(loginServer))
        {
            string[] parts = loginServer.Split(':');
            if (parts.Length >= 2)
            {
                loginService.Host = parts[0];
                if (int.TryParse(parts[1], out int port) && port > 0) loginService.Port = port;
            }
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        GameLogin.DevLoginServer.EnsureStarted(loginService.Port);
#endif
        Debug.Log("[Bootstrap] LoginService → " + loginService.Host + ":" + loginService.Port);

        // 2) Caching.Init() —— 从 IPlatform 读 HostUrl + 建 persistentDataPath/update/ 目录
        VersionCaching.singleton.Init();
        Debug.Log("[Bootstrap] PlatformSuffix=" +
                  VersionCaching.GetPlatformSuffix(Application.platform, LaunchMode.Live));

        // 3) FrameworkDispatcher —— XVersion / XDownloader / XBundle 的协程宿主
        FrameworkDispatcher.Ensure();
        Debug.Log("[Bootstrap] FrameworkDispatcher OK");

        // 4) manifest 联调 URL：原版 CDN 不可用时，用 StreamingAssets 里的本地 manifest
        string saPath = Application.streamingAssetsPath.Replace("\\", "/");
        if (!saPath.EndsWith("/")) saPath += "/";
        string localManifestUrl = saPath + "manifest." + TARGET_VERSION + ".assetbundle";
        // Android 的 streamingAssetsPath 已带 jar:file:// scheme，只在普通路径时补 file://
        if (!localManifestUrl.Contains("://")) localManifestUrl = "file://" + localManifestUrl;
        Debug.Log("[Bootstrap] Manifest URL override: " + localManifestUrl);

        VersionChecker.Instance.TargetVersion = TARGET_VERSION;
        VersionChecker.Instance.ManifestUrlOverride = localManifestUrl;

        // 5) XUpdater：注入 URL + 订阅日志事件（状态机由 GameShell 启动）
        _updater = XUpdater.Instance;
        _updater.ManifestUrl = localManifestUrl;
        _updater.OnPhaseChanged += OnPhaseChanged;
        _updater.OnFinish += OnUpdateFinish;
        _updater.OnError += OnUpdateError;
        // P9-1.4：Editor 无 CDN → Mock 下载器按 3MB/s 匀速推进（10MB 包约 3.4s，可观察进度）
        _updater.MockDownloadSpeed = 3f * 1024f * 1024f;

        // 5.5) 热更 Loading UI（阶段文案 + 下载确认/失败弹窗，P9-1.4）
        // P6-3：经业务钩子挂接（框架不再引用 GameUI；无订阅时跳过）
        if (OnAttachUpdaterUI != null) OnAttachUpdaterUI(_updater);
        else Debug.LogWarning("[Bootstrap] OnAttachUpdaterUI 无订阅：热更 UI 未挂接");
        Debug.Log("[Bootstrap] HotUpdateUIFlow OK");

        // 6) 测试 timer（3s 触发，验证 TimerMgr 由 GameShell 驱动）
        TimerMgr.singleton.SetTimer(3.0f, _ => Debug.Log("[Bootstrap] ⏰ 3s Timer fired!"), null);

        // 7) GameShell：构造即 Awake+Start → XUpdater.Init() + Begin()
        //    P6-1：主循环端口显式装配（Tick/Net/Scene/Resource/Save，默认桥既有单例；
        //    测试/拆分可在此注入假端口）
        _shell = new GameShell(XUpdater.singleton, TimerMgr.singleton, null,
                               NewFramework.Update.GameShellPorts.CreateDefault());
        _shell.OnStartGame += OnStartGame;
        Debug.Log("[Bootstrap] GameShell OK → XUpdater.Phase=" + _updater.Phase);
        Debug.Log("[Bootstrap] ========= Framework Ready ===========");
    }

    private void OnPhaseChanged(eUpdatePhase phase)
    {
        Debug.Log("[Bootstrap] 📌 Phase → " + phase);
    }

    private void OnUpdateFinish()
    {
        Debug.Log("[Bootstrap] 🎉🎉🎉 XUpdater reached Finish — 热更流程全部完成!");
    }

    /// <summary>进入游戏期：业务组合根装配（P6-1 收拢到 GameUI；P6-3 经钩子触发）。</summary>
    private void OnStartGame()
    {
        Debug.Log("[Bootstrap] 游戏期开始 → 业务组合根装配");
        if (OnGameStartRequested != null) OnGameStartRequested();
        else Debug.LogWarning("[Bootstrap] OnGameStartRequested 无订阅：业务未启动");
    }

    private void OnUpdateError()
    {
        Debug.LogError("[Bootstrap] ❌ XUpdater entered Error phase!");
    }

    void Update()
    {
        // 统一驱动入口
        PlatformDebug.CurrentFrame = Time.frameCount;
        PlatformDebug.RealtimeSinceStartup = Time.realtimeSinceStartup;
        PlatformDebug.IsMainThread = true;

        _shell.Update(Time.deltaTime);
        _shell.PostUpdate();

        // P9-2.2：脚本热修协程驱动（无任务时 no-op）
        NewFramework.Lua.HotfixManager.singleton.Update();
    }

    void OnDestroy()
    {
        if (_updater != null)
        {
            _updater.OnPhaseChanged -= OnPhaseChanged;
            _updater.OnFinish -= OnUpdateFinish;
            _updater.OnError -= OnUpdateError;
        }

        _shell?.Dispose();
        if (_shell != null) _shell.OnStartGame -= OnStartGame;

        // P6-3：热更 UI 卸载经业务钩子（框架不再引用 GameUI）
        if (OnDetachUpdaterUI != null) OnDetachUpdaterUI();

        if (_updater != null) _updater.Uninit();

        NewFramework.Net.NetManager.singleton.Shutdown();
        NewFramework.Scene.XSceneMgr.singleton.Shutdown();
        NewFramework.Audio.AudioService.singleton.Shutdown();
        NewFramework.Effect.FxService.singleton.Shutdown();
        NewFramework.UI.UIMgr.singleton.Shutdown();
        NewFramework.Lua.LuaScriptService.singleton.Shutdown();
        NewFramework.SDK.SDKService.singleton.Shutdown();
        NewFramework.Core.TickManager.singleton.Clear();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        GameLogin.DevLoginServer.Stop();
#endif
        AssetBundleManager.singleton.Uninit();
        AsyncRequestQueue.Instance.Shutdown();
        Debug.Log("[Bootstrap] Framework Shutdown");
    }

    /// <summary>移动端切后台：立即冲刷未落盘的用户设置/存档。</summary>
    void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus) FlushUserSave();
    }

    /// <summary>退出应用：兜底冲刷。</summary>
    void OnApplicationQuit()
    {
        FlushUserSave();
    }

    private static void FlushUserSave()
    {
        try { NewFramework.Core.XSaveService.singleton.FlushIfDirty(); }
        catch (System.Exception ex) { Debug.LogError("[Bootstrap] 存档冲刷失败: " + ex.Message); }
    }
}
