# P9 任务详情 · 热更闭环

> 返回索引：[p9-tasks.md](p9-tasks.md)

---

## P9-1 热更闭环

### P9-1.1 bundle 压缩包解压 + 校验

**背景**：原始 `Ionic.Zlib` + `Unity.IO.Compression` 承担 zip→bundle 解压；当前 `Caching.Extract` 只下载/复制。

**涉及**：`Framework/Version/Caching.cs`、`AsyncDecompressRequest.cs`、`AsyncExtractRequest.cs`、`Framework/UnityBridge/*`。

**验收标准**
1. 新增 `Decompress(zipPath, outDir)`：解压后每个 bundle 的 MD5 与 manifest 记录一致。
2. 提供 `Tools/Build Compressed Bundle Fixture` 生成 2 个 bundle 的测试 zip。
3. Play：启动时命中 `LoadingBundle → Decompress → LoadingScene`，日志出现 `[Caching] Decompress done: N files`。
4. 损坏 zip / MD5 不匹配：返回失败、清理半成品文件、保留旧 bundle，日志 error 可定位。
5. 目标平台至少覆盖 Editor + Android（Android 走 UnityWebRequest 读 zip）。

**验证**：Unity MCP `execute_code` 调用解压 API 断言文件 Hash；Play 读取日志；APK 内含测试 zip 可复验。

### P9-1.1 bundle 压缩包解压 + 校验

**背景**：原版 IXNGUI 有 XNGUIDecompressStreamAssets / XNGUIDecompressZipBytes / XNGUIGetDecompressProgress，
解压发生在更新器启动之前（eUPdatePhase 无解压阶段）；容器解析实现在缺失的 NGUI 层无法逆向恢复。
逆向核实结论：断点续传原版不存在（XDownloader 全部裸 WWW，无 Range）；远端整包下载无代码证据，保留内存
bytes 入口形状；zip 用公开容器规范 + deflate（与原版 Unity.IO.Compression.DeflateStream 数据段一致）。

**涉及**：`Version/ZipExtractor.cs`（新增）、`Version/AsyncDecompressRequest.cs`、`Version/AsyncRequestQueue.cs`、
`Version/Caching.cs`、`Version/XUpdater.cs`、`Editor/ManifestBuilder.cs`。

**验收标准**
1. ZIP 容器 + deflate 解压，路径穿越/绝对路径条目拒绝。
2. AsyncDecompressRequest 对齐原版字段（IsDone/HasError/Ratio），Ratio 逐条目更新。
3. 首启解压 + marker（记录 zip MD5）防重复；整包更新（MD5 变化）触发重新解压。
4. StreamingAssets 读取统一 UnityWebRequest（Android 必需）；md5 边车存在则强校验。
5. Editor Play：首启 `Preload 解压完成 → core_main cached=True → 跳过下载 → 入口接管`；
   二次启动 `marker 匹配，跳过`。
6. fixture 工具一键生成 zip + 边车，与 manifest MD5 同源。

**Completion Evidence（已完成）**
- `ZipExtractor.ExtractAll`：标准 ZIP（ZipArchive）+ 路径安全校验；`AsyncRequestQueue.DecompressZip` 后台执行并逐条目更新 Ratio。
- `Caching.NeedDecompress / Decompress`：marker `.preload_md5` 记录已解压整包 MD5；`NormalizeMd5` 归一化（去 `-`/小写，兼容原版大写带 `-` 格式）。
- `XUpdater.PreDecompress`：Prepare 阶段驱动（不扩 eUpdatePhase 枚举，对齐原版）；UWR 内联（嵌套子协程在手动 MoveNext 下不展开，P9-1.2 同款坑）；Editor/桌面裸路径自动补 `file://`。
- 校验修复：`CheckCached` 阈值方向对齐原版（`bundle.Size < MD5_Size` 才读全文件算 MD5），并传入声明大小；`IsBundleCached` 传 `bundle.Size`。
- fixture：`Tools/Build Compressed Bundle Fixture` → `StreamingAssets/Preload/main.zip + .md5`（复用已有 core_main 保证与 manifest 同源）。
- Play 实测：首启 `[XUpdater] Preload 整包 1.0KB → Preload 解压完成: 1 个文件, ratio=1.00 → Bundle core_main cached is True → download=4 cacheload=1（此前 5/0）→ 入口已接管 → LaunchGame OK`；二次启动 `Preload 整包已解压（marker 匹配），跳过`；Console error=0。

### P9-1.2 入口程序集热更新（XMainClient）

**背景**：当前 `Assembly.Load("XMainClient")` 在真实包中必然失败，`DummyEntrance` 永远接管。

**涉及**：`XUpdater.LaunchGame`、`AsyncAssemblyRequest`、`EntranceAssemblyLoader`、`GameShell.OnAssemblyLoaded`。

**验收标准**
1. 新增脚本包格式（dll/bytes + 版本 + MD5），支持从本地 bundle / 下载目录读取。
2. 用 `Assembly.Load(byte[])` 加载，反射 `XMainClient.XGameEntrance.Fire()` 后通过 `IEntrance` 接管。
3. 提供测试程序集（`TestEntrance.dll`，实现 `IEntrance` 并打印日志），放入 `StreamingAssets/TestScripts/`。
4. Play 日志出现 `[GameShell] 入口已接管: XMainClient.XGameEntrance`，且 `GameShell.Entrance` 不是 `DummyEntrance`。
5. 加载失败（缺包/损坏/无实现类）时回退 `DummyEntrance`，不崩溃，warning 含原因。

**验证**：Unity MCP Play + `execute_code` 断言 `Entrance.GetType().Name`；日志断言。

**Completion Evidence（已完成）**
- 新增 [ScriptAssemblySource.cs](../FMK/Assets/Scripts/Framework/Version/ScriptAssemblySource.cs)：`IEntranceAssemblySource` + `StreamingEntranceAssemblySource`，查找顺序 `persistentDataPath/update/Scripts/` → `StreamingAssets/TestScripts/` → `StreamingAssets/Scripts/`，读取走 UnityWebRequest，支持 `.md5` 边车强校验。
- [XUpdater.cs](../FMK/Assets/Scripts/Framework/Version/XUpdater.cs) LaunchGame 改为异步加载（`DriveNested` 递归驱动嵌套协程），失败告警并回退。
- [GameShell.cs](../FMK/Assets/Scripts/Framework/Update/GameShell.cs) 新增 `XGameEntrance.Fire()` 反射调用，再按 `IEntrance` 接管。
- 测试程序集：[tools/TestEntrance](../tools/TestEntrance)（`XMainClient.XGameEntrance.Fire` + `TestEntrance : IEntrance`），产物 `FMK/Assets/StreamingAssets/TestScripts/TestEntrance.dll`（net472，5120 字节，md5 `1ac96b3f248e254ae66907f0dc51b0b5`）。**注意**：框架拆 asmdef 后 `IEntrance` 已从 `Assembly-CSharp` 迁到 `NewFramework.Runtime`，测试程序集必须引用 `FMK/Library/ScriptAssemblies/NewFramework.Runtime.dll` 重新编译，否则旧 DLL 会因 typeref 指向不存在的 `[Assembly-CSharp]NewFramework.Update.IEntrance` 而让 `Assembly.GetTypes()` 抛 `ReflectionTypeLoadException`。
- Play 正向：`[ScriptAssembly] 已加载: …/TestEntrance.dll asm=TestEntrance` → `XGameEntrance.Fire 被调用` → `入口已接管: XMainClient.TestEntrance` → `entrance=XMainClient.TestEntrance isDummy=False`，UI 正常启动。
- Play 负向 1（缺包）：6 个候选均 404 → `DummyEntrance`，UI 仍启动，无崩溃。
- Play 负向 2（md5 篡改）：`MD5 不匹配（期望 000…，实际 cee6a0…）` → 拒绝加载并回退 `DummyEntrance`。
- Console error = 0。

### P9-1.5 C# 热更迁移 HybridCLR（IL2CPP）

**背景**：P9-1.2 的 `Assembly.Load(byte[])` 依赖 Mono JIT；切换到 IL2CPP 后必须由 HybridCLR 解释执行。

**涉及**：`Packages/manifest.json`、`ProjectSettings/HybridCLRSettings.asset`、`Framework/Version/HybridCLRMetaLoader.cs`、`ScriptAssemblySource.cs`、`Editor/HybridCLRMetaExporter.cs`、`tools/TestEntrance/TestEntrance.csproj`、`IOSSdk.cs`。

**验收标准**
1. HybridCLR 包已安装且 `HybridCLR/Installer` 完成（`HybridCLRData/LocalIl2CppData-WindowsEditor` 存在）。
2. Android Scripting Backend = IL2CPP，Target Architectures = ARM64。
3. 热更 dll 由 net472 profile 编译（引用 `mscorlib`，不引用 `netstandard`）。
4. `Generate/All` 产出 `Assets/HybridCLRGenerate/{link.xml, AOTGenericReferences.cs}` 与 `MethodBridge.cpp`。
5. `Tools/HybridCLR/Export AOT Metadata` 产出 `StreamingAssets/HybridCLR/AOTDlls/{index.txt, *.bytes}`。
6. 运行时先 `RuntimeApi.LoadMetadataForAOTAssembly` 再 `Assembly.Load`；Editor/Mono 下跳过。
7. IL2CPP APK 构建成功，且包内含 `lib/arm64-v8a/libil2cpp.so`、AOT 元数据、热更 dll。

**Completion Evidence（已完成）**
- HybridCLR 7.10.0（`com.code-philosophy.hybridclr`，gitee tag `v7.10.0`）安装完成；本地 il2cpp 版本 `7.10.0`。
- 设置：`hotUpdateAssemblies=["TestEntrance"]`、`externalHotUpdateAssembliyDirs=tools/TestEntrance/bin/Release/net472`、`patchAOTAssemblies=[mscorlib,System,System.Core,UnityEngine.CoreModule]`。
- `CompileDll(Android)` 产物 `HybridCLRData/HotUpdateDlls/Android/Assembly-CSharp.dll`；测试 dll 以 net472 编译（校验：含 `mscorlib`、不含 `netstandard`）。
- `Generate/All` 完成：`link.xml`（保留 `IEntrance`/`IXInterface`/`UnityEngine.Debug`）、`AOTGenericReferences.cs`、`MethodBridge.cpp`（4.2 MB）、`AssembliesPostIl2CppStrip/Android` 40 个 AOT dll。
- AOT 元数据导出：`mscorlib/System/System.Core/UnityEngine.CoreModule` → `Assets/StreamingAssets/HybridCLR/AOTDlls/`。
- IL2CPP APK：`FMK/_TempBuild/Android/DragonNestPlaceholder_il2cpp.apk`，25.4 MB，`result=Succeeded`；包含 `lib/arm64-v8a/libil2cpp.so`、AOT 元数据、`TestEntrance.dll`。
- Editor Play 回归：仍然 `入口已接管: XMainClient.TestEntrance`，UI 正常，Console 0 error。
- **未验证**：Android 真机接管（本机无 Android 设备），需安装 APK 后抓 `logcat` 确认 `[HybridCLR] AOT 元数据已加载` 与 `入口已接管`；Windows IL2CPP 运行时验证见 P9-1.6。
- 顺带修复：`IOSSdk` 的 `DllImport("__Internal")` 在 Android IL2CPP 下导致 `undefined symbol: _U3D_*`，已用 `#if UNITY_IOS && !UNITY_EDITOR` 隔离。

### P9-1.6 Windows IL2CPP 运行时验证 + AOT 清单修复

**背景**：P9-1.5 只验证到 APK 产物层；本机安装 Windows IL2CPP 模块后，用 StandaloneWindows64 真正跑一次 HybridCLR，确认 AOT 元数据补充与热更 dll 解释执行。

**涉及**：`Framework/Version/HybridCLRMetaLoader.cs`、`Editor/HybridCLRMetaExporter.cs`、`Framework/SDK/MockDeviceInfo.cs`、`README.md`。

**验收标准**
1. Windows IL2CPP 构建链路打通（MSVC + Windows SDK 就绪，`Build Succeeded`）。
2. Player 运行时 AOT 元数据全部加载成功（`ok=4 fail=0`）。
3. 热更 dll 被 HybridCLR 加载并接管入口（`入口已接管: XMainClient.TestEntrance`）。
4. AOT 元数据按平台分目录，Windows/Android 互不覆盖。
5. `index.txt` 无 BOM，首个 dll 不再 404。

**Completion Evidence（已完成）**
- 工具链：Unity Windows IL2CPP 模块 + VS 2022 生成工具（MSVC 14.44.35207 + Windows SDK 10.0.26100）；修复前的报错为 `Could not set up a toolchain for Architecture x64`。
- 编译错误修复：`MockDeviceInfo.Handheld.Vibrate` 仅在移动端程序集存在，已用 `#if UNITY_ANDROID || UNITY_IOS` 隔离。
- 产物：`FMK/_TempBuild/Windows/FMK.exe`（663 MB，`result=Succeeded`，0 error）。
- Player 日志：`[HybridCLR] AOT 元数据加载完成 ok=4 fail=0` → `[ScriptAssembly] 已加载: …/TestEntrance.dll size=5120` → `[GameShell] 入口已接管: XMainClient.TestEntrance` → `[XUpdater] LaunchGame OK`，无异常。
- 缺陷修复：`index.txt` 带 UTF-8 BOM 导致首个 dll 请求 404（`﻿mscorlib`）；导出改为无 BOM 写入，运行时读入再 `TrimStart('\uFEFF')` 兼容旧清单。
- 目录调整：`StreamingAssets/HybridCLR/AOTDlls/<RuntimePlatform>/{index.txt,*.bytes}`，导出器按 BuildTarget 映射平台名且只保留当前平台（避免包体带其它平台 dll），加载器优先平台子目录、回退根目录。
- Android 侧：AOT 清单同步去 BOM，并重新构建 APK 复验（导出时自动删除 Windows 元数据目录）。

### P9-1.3 AssetLevel + XResourceLoaderMgr 能力补齐

**背景**：原始资源层 30+ API，当前 8 个静态 API；缺池化、精确释放、分级加载、延迟加载。

**涉及**：`Framework/AssetBundle/XResourceLoaderMgr.cs`、`AssetBundleManager.cs`、`Framework/Pool/GameObjectPool.cs`。

**验收标准**
1. 新增 `AssetLevel { Memory, Image, Disk }` 与按级别加载策略；`Disk` 不常驻内存。
2. 补齐 API：`Return/ReleasePool/SetUnloadCallback/CreateFromPrefabAsync/GetAnimation/LoadABScene/AssetsRefRetain/Release/AddDelayProcess/PostUpdate`。
3. 池化：同一 location 创建→释放→再创建，`GameObjectPool` 命中，`Instantiate` 次数不增加。
4. 引用释放：Retain/Release 后 bundle `RefCount` 归零并进入闲置回收（`CheckUnusedBundle` 后卸载）。
5. 延迟加载队列：每帧限量启动，帧耗时峰值可控（日志输出每帧启动数）。

**验证**：Play 场景中创建/释放 100 次特效或 UI 元素，断言池命中；bundle 计数日志。

**Completion Evidence（已完成）**
- **AssetLevel 分级**：[AssetBundleInfo.cs](../FMK/Assets/Scripts/Framework/AssetBundle/AssetBundleInfo.cs) 新增 `Level` 字段；[AssetBundleManager.cs](../FMK/Assets/Scripts/Framework/AssetBundle/AssetBundleManager.cs) `AddBundle(key, bundle, level)` 用 `UnityAssetBundleHandle` 包装真实 bundle 登记（此前是丢 bundle 的 stub）；`PersistImage` 真实现（Image 级 bytes 常驻 `_persistImages`），`TryGetPersistImage` 供 `XUpdater.ResourceLoad` 优先取用（免读盘）。分级下载侧（Memory 立即加载 / Image 留 bytes / Disk 留盘）沿用 XUpdater 既有 switch，本次打通到加载层。
- **补齐 API**（[XResourceLoaderMgr.cs](../FMK/Assets/Scripts/Framework/AssetBundle/XResourceLoaderMgr.cs)）：`CreateFromPrefab`（同步+摆位重载）、`CreateFromPrefabAsync`（就绪同步回调 / 未就绪 bundle 异步回调）、`Return`（instanceID 反查表对应原版 m_instanceIDAssetMap）、`ReleasePool`、`SetUnloadCallback`（桥接 `AssetBundleManager.BeforeUnloadCallback`，对应原版 BeforeUnityUnLoadResource）、`LoadABScene`、`AssetsRefRetain/AssetsRefRelease`、`AddDelayProcess/RemoveDelayProcess`、`PostUpdate`、`GetAnimation`（既有）。`IDelayLoad/EDelayProcessType` 对齐原版形状。
- **池化**：`PrefabEntry`（源 prefab + GameObjectPool + RefCount）惰性建池；`Return` 归还池（含 RefCount 归零，保留池与 bundle 引用以保证 创建→释放→再创建 命中——偏差原版：原版归零即清池销毁，单实例循环重建时池失效）；`InstantiateCount/PoolHitCount` 诊断计数。
- **引用释放**：`AssetsRefRetain` 首次引用（0→1）时 bundle `AddRef`，`AssetsRefRelease` 归零时 `Unload`（DecRef）→ `CheckUnusedBundle` 闲置回收卸载；卸载前 `NotifyBeforeUnload` 触发注册回调。
- **延迟队列**：`PostUpdate(deltaTime)` 由 GameShell.PostUpdate 驱动；同一项每 `DelayTime`(0.5s 对齐原版) tick 一次直至 `EFinish`，每帧限量 `MaxDelayPerFrame`(默认 1)，日志输出 `started/pending/instantiate/poolHit`。
- Play 实测（Editor，热更完成 + TestEntrance 接管）：
  - 池化 101 次 create→return：首轮 `instDelta=2 hit=99`（2 个并发实例扩容，其余全命中）；第二轮 100 次 `instDelta=0 hit=100`（全命中、0 Instantiate）。
  - 引用释放：`before=1 → Retain×2=3 → Release=2 → Release=1(归位) → Unload=0 → CheckUnusedBundle → loaded=False、cbFired=True`；另实测定时器闲置回收路径（threshold 到期自动卸载 core_main）。
  - 延迟队列：Reflection.Emit 注入 3 个 `IDelayLoad`（共 4 tick），8 次驱动 Console 出现 4 条 `DelayProcess: started=1 pending=3→2→1→0`，队列清空。
  - `CreateFromPrefabAsync` 就绪路径同步回调 ✓；`LoadABScene` 负向（bundle 不存在 → failed 日志不崩溃）✓；`Return` 非托管实例 Destroy 帧末生效 ✓；`ReleasePool` 后重建池 instDelta=1 ✓。
  - Console error = 0（仅存量 nullable warning）。
- 测试资产：`Assets/Resources/TestPool/P100.prefab`（Editor 工具现场生成，供池化回归）。

### P9-1.4 热更 Loading / 下载确认 UI

**背景**：原始 `XLoadingUI` 有 Loading、下载确认、容量提示、版本号；当前 `DownLoadConfirm` 自动确认。

**涉及**：`Framework/UI/UILoadingBridge.cs`、`GameUI/LoadingWindow.cs`、`XUpdater` 阶段回调。

**验收标准**
1. Loading 面板支持两种来源：热更阶段（Prepare→Finish）与场景加载（现有一致）。
2. 下载确认弹窗：显示版本号、包体大小、确认/取消；取消后不进入游戏且不下载。
3. 进度：0→1 实时刷新，阶段文案覆盖 `FetchVersion/LoadVersion/CompareVersion/Download/Launch`。
4. 失败弹窗：显示原因 + 重试按钮，重试后从失败阶段继续。
5. Play 用 Mock 下载器模拟 10MB 包，完整走完确认→下载→进入游戏。

**验证**：Unity MCP Play + 读取 UI 文本断言；Mock 下载器日志。

**Completion Evidence（已完成）**
- [XUpdater.cs](../FMK/Assets/Scripts/Framework/Version/XUpdater.cs)：
  - `DownLoadConfirmed` 对齐原版：包体 ≥1MB 且有更新 → 停 `DownLoadConfirm` 阶段等 UI（去掉旧"自动确认"）；`ConfirmDownload()/CancelDownload()` 对齐原版 DownLoadConfirmedCallBack / DownLoadCancelledCallBack（取消 → Error，不下载不进游戏）。
  - `OnErrorPhase(reason)`：Error 带原因文案 `ErrorReason` + 记录 `FailedPhase`；全部 6 处 Error 出口（平台不匹配/主版本不兼容/清单拉取失败/Preload MD5/解压失败/用户取消）都带原因。
  - `OnRetry`：`FailedPhase >= DownLoadBundle` → 回 CompareVersion 重新分流续跑；更早期失败 → Begin() 整体重启（解压有 marker 代价低）。
  - 下载进度：`DownloadProgress` + `OnDownloadProgress` 事件（`SetDownloadProgress` 去抖广播），覆盖 bundle 下载/cacheload/meta 全程。
  - Mock 下载器：Editor 无 CDN 时按 `MockDownloadSpeed`（Bootstrap 注入 3MB/s）逐帧推进；逻辑内联在 `DownLoadBundles`（手动 MoveNext 不展开嵌套协程，P9-1.2 同款坑）。
  - `NotifyPhaseChanged`：确认/取消/重试按钮回调在帧间改 phase，补发 OnPhaseChanged/OnError（Update 尾部变化检测覆盖不到）。
  - `FormatSize`：原版 XLoadingUI.GetCapacityValue 语义（<1MB 显示 K）。
- [LoadingWindow.cs](../FMK/Assets/Scripts/GameUI/LoadingWindow.cs)：两种来源共用 —— 场景加载走 UILoadingBridge（未动）；新增 `SetProgress/SetStatusText` 直写 + `ShowConfirm(版本,大小,OK,Cancel)` / `ShowError(原因,Retry)` 弹窗。
- [HotUpdateUIFlow.cs](../FMK/Assets/Scripts/GameUI/HotUpdateUIFlow.cs)（新增）：热更期 UI 驱动（原版 XLoadingUI 职责）——阶段文案 StatusFor（Prepare/FetchVersion/LoadVersion/CompareVersion/DownLoadConfirm/DownLoadBundle/ShowVersion/LaunchGame/Ending/Error）、标题带服务器版本号（原版 SetVersion）、DownLoadConfirm 弹确认框、Error 弹失败框、OnDownloadProgress 刷进度条、Finish 关面板交棒 GameUIFlow。
- Prefab：[DemoUIBuilder.cs](../FMK/Assets/Scripts/Editor/DemoUIBuilder.cs) BuildLoading 新增 `ConfirmDialog/{VersionText,SizeText,OK,Cancel}` 与 `ErrorDialog/{ReasonText,Retry}` 节点。
- Manifest fixture：[ManifestBuilder.cs](../FMK/Assets/Scripts/Editor/ManifestBuilder.cs) ui_atlas_01=4194304 + audio_bgm=6184960（其余不变）→ 待下载总量恰 10485760（10MB）；TestVersion=1.0.1 > buildin 1.0.0（版本一致时原版语义不弹确认，必须模拟"有更新"）。
- Play 实测（Unity MCP）：
  - DownLoadConfirm 停住，弹窗文本断言 `[版本: 1.0.1 | 需下载: 10.00M]`；
  - 取消 → `phase=Error failedPhase=DownLoadConfirm`，失败弹窗 `[已取消下载，可点击重试重新开始]`，确认框关闭；
  - 重试 → 流程重启回确认弹窗（Error 弹窗关闭）；
  - 确认 → `[XUpdater] Mock 下载 ui_atlas_01 (4.00M)，速率 3072KB/s` ×4 个 bundle，`progress=1.000` → `LaunchGame OK` → Loading 关闭 → 登录界面打开；
  - Console error=0。

---


