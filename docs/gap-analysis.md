# DragonNest 反编译源码 vs FMK 重建框架 — 缺口分析

> 口径：以 `src/`（反编译产物，2265 个 `.cs`）为基准，对比 `FMK/Assets/Scripts`（298 个 `.cs`）与 `NewFramework/`（纯 C# 骨架）。
> 结论基于文件规模、接口/类型清单与关键实现抽查，不包含运行时性能与真实渠道联调结论。

---

## 0. 重要前提：src 不含游戏主逻辑

- `src/` 中 `XMainClient` 相关类 **0 个**，仅 3 处引用（`XUpdater/XShell.cs`、`XUpdater/XUpdater.cs`、`XUtliPoolLib/XSkillScriptGen.cs`）。
- `src/` 内无 `.lua/.luac/.bytes` 脚本文件（0 个）。
- 因此 `src/` 只能还原 **客户端外壳**：更新器、资源管线、NGUI UI、Lua 绑定、渠道 SDK、第三方中间件、配置表与部分业务数据结构。

**含义**：任何“玩法系统 1:1 复刻”的说法都不成立；可对齐的是外壳/底层/中间件，玩法层（战斗、AI、任务、公会等）只能基于残留数据结构自建。

---

## 1. 总量对比

| 维度 | src | FMK | 说明 |
|---|---|---|---|
| C# 文件 | 2265 | 298（约 13%） | 根目录 596；`XUtliPoolLib` 463 |
| 配置表 | 131 个 `*Table.cs` | 130 | 仅 `XStringTable` 改名为 `StringTable` |
| `XUtliPoolLib` 非表类 | 332 | 48 | **284 个未移植（85%）** |
| 更新器 | 31 文件 | 20 文件 | 阶段机/下载已对齐，UI/解压/程序集加载缺 |
| UI | NGUI 94 个 `UI*.cs` + `UILib` 72 个 `IXUI*` | UGUI + `UIMgr/UIWindow` | 降级实现 |
| Lua | `LuaInterface` 40 + `LuaScriptMgr` 2060 行 + `ToLuaExport` 2569 行 + 90 个 `*Wrap.cs` + 71 个 `Lua_*.cs` | xLua + `LuaBinder` 反射自动导出 + 16 个 bridge 函数 | 替代实现（P9-2.1 修订选型 B，见 adr/lua-binding.md） |
| AI | BehaviorDesigner 约 504 文件 | 0 | 完全缺失 |
| 音频 | FMOD 162 + `FMOD.Studio` 52 = 214 | `AudioService`（Unity AudioSource） | 替代实现 |
| 渠道 SDK | `Assets.SDK` 112 + 85 个 `Init*Attribute` + JoyYou 原生 10 | `ISDK` + Mock + 2 个渠道特性 | 占位 |
| 压缩 | `Ionic.Zlib` 27 + `Unity.IO.Compression` 27 + `Ionic.Crc` 2 | 0 | 完全缺失 |
| 第三方 | pandora 77、GSDK 6、HttpDns 1、WeTest 51 | 0 | 完全缺失 |

---

## 2. 完全缺失的子系统

### 2.1 AI 行为树（BehaviorDesigner，约 504 文件）

- 运行时：`BehaviorDesigner.Runtime` 19 + `ObjectDrawers` 2。
- 任务库：`Tasks` 44 + Unity 基础 Task（Transform/Rigidbody/Animator/ParticleSystem/Light/Input/Physics 等）约 438。
- 我们：0。当前 `NpcService` 只有 NPC 数据/交互，没有行为决策。

### 2.2 音频中间件（FMOD，214 文件）

- `FMOD` 162 + `FMOD.Studio` 52：Event/Bank/Bus/Snapshot/参数/3D 衰减/遮挡。
- 我们：`Framework/Audio/AudioService.cs` 基于 `AudioSource`，提供 BGM/SFX/三路音量与音频池；无 bank 热更、无 studio 参数、无 occlusion。
- 版本数据里仍保留 `XVersionData.FMOD` 元包列表，但运行时没有消费方。
- **P9-5.1 决策：冻结 Unity AudioSource 方案，不接入 FMOD**，见 `adr/fmod-vs-unity-audio.md`（含重审条件）。

### 2.3 Lua 生态（ToLua + Hotfix）

- `LuaInterface` 40 文件；`LuaScriptMgr` 2060 行（`Loader/DoFile/DoString/CallLuaFunction/RegisterLib` 全套）。
- `ToLuaExport` 2569 行 + 90 个 `*Wrap.cs` + 71 个 `Lua_*.cs`（含 NGUI/Unity 全量绑定）。
- `Hotfix.cs`（785 行）依赖 `ILuaNetwork/IModalDlg/IUiUtility/ILuaExtion/IGameSysMgr`，做远程 Lua 热修（URL + `PlayerPrefs["hotfixversion"]`）。
- `HotfixManager` + `IHotfixManager` + `LuaUIManager`（`Load/Hide/GetDlgObj/IDDestroy/Clear`）。
- 我们：xLua + `LuaScriptService` + `LuaUIBridge`(7 个函数) + `LuaGameBridge`(9 个函数)。
  P9-2.1 补齐：`LuaTypeRegistry`（导出清单 UIMgr/XSceneMgr/TaskService/XDebug，单例实例导出）+ `LuaBinder`
  （反射自动导出 public 方法/属性/字段 + ToCallback 回调包装）+ `XLuaGenConfig` 代码生成（`XLua/Generate Code`
  + link.xml 保底 IL2CPP）+ 绑定清单生成（`Tools/Lua/导出绑定清单`）；
  Lua 已可直调三类服务并覆盖 string/number/bool/table/回调参数，错参数返回 false 带 Lua 堆栈。
  仍缺：Lua 面板管理（P9-2.3）、热修管理（P9-2.2）、Lua 网络（P9-2.4）。

### 2.4 UI 组件体系（NGUI + UILib）

- NGUI 核心 94 个 `UI*.cs`：`UIPanel/UIWidget/UILabel/UICamera/UIDrawCall/UIScrollView/UIGrid/UITweener/UIAtlas/UIFont/UIInput/UIPopupList/UIProgressBar/UISprite/NGUIText/NGUIMath` 等。
- 组件契约 72 个 `IXUI*`：`IXUIWrapContent`、`IXUIList/Table`、`IXUILabelSymbol`、`IXUICheckBox/ComboBox/Slider/ScrollBar/Progress/TextList`、`IXUIPlayTweenGroup`、`IXUIRadarMap`、`IXUISthCollector`、长按/双击/拖拽事件族。
- 特色实现：`XUILabelSymbol`（1045 行，图标/超链接/变量富文本）、`UILocalize`+`Localization`、`UIPointTrail`、`XSthCollector`、`XRadarMap`。
- 我们：`UIMgr` 分层 + `UIWindow` 生命周期 + `UILoadingBridge`，无上述组件。

### 2.5 实时语音（Apollo，9 文件）

- `ApolloManager/ApolloVoiceRole/ApolloVoice_lib/ApolloVoiceErr/ApolloVoiceMode` + `ChatApollo`。
- 我们：0。

### 2.6 统计 / 安全 / 网络优化 / 自动化

- `com.tencent.pandora` 77（日志、埋点、CSharpInterface）、`GSDK` 6（安全）、`HttpDns` 1、`WeTest.U3DAutomation` 51。
- 我们：0（仅 `XDebug`）。

### 2.7 渠道 SDK（85 个渠道）

- `Assets.SDK` 112 文件：`I3RDPlatformSDK`(5)、`I3RDPlatformSDKEX`(6)、`IDeviceInfomation`、`IAdvertisement`、`IBaiduStat`、`IGameRecord(_DelayInit)`、`IHuanlePlatform`、`IJoyYouCB`，以及 85 个 `Init*Attribute`。
- 原生：`Assets.JoyYouSDK.NativeImpl`(3) + Android(5) + iOS(2)、`Gamesir`(3)、`JoyyouInput`(1)。
- 我们：`ISDK`(17 成员，覆盖 I3RD+EX 主链路) + `MockSDK` + `AndroidSDK/IOSSdk` 骨架 + 2 个渠道特性；缺广告/统计/游戏时长/实名认证扩展、真实 JNI/OC 调用。

### 2.8 压缩与校验

- `Ionic.Zlib` 27 + `Unity.IO.Compression` 27 + `Ionic.Crc` 2。
- 我们：无 zlib/deflate；`Caching.Extract` 仅下载/复制，不解压。

### 2.9 后处理 / 武器拖尾 / 画质

- `FxProNS`：`BloomHelper/DOFHelper/RenderTextureManager/EffectsQuality`。
- `Xft`：`Spline/SplineControlPoint/VertexPool/XWeaponTrail`。
- 我们：`FxService` 只有预制体池化、跟随、延时回收；无后处理与武器拖尾。

### 2.10 场景特性

- `IXSceneOperation.SetLightMap()`、`XSceneOperation`、`LoadABScene`、`XSceneFx`。
- 我们：`XSceneMgr` 只有 `LoadScene/UnloadScene/进度`。

---

## 3. 骨架级 / 降级实现（能跑但偏离原版）

### 3.1 热更链路（最高风险）

| 能力 | 原始 | 我们 |
|---|---|---|
| 阶段机 | 10 阶段 switch-case + 协程 | 已对齐（`eUpdatePhase`） |
| manifest | XML + 前 16 字节 MD5；Patch/Dev/Live 前缀 | 已对齐 + JSON 降级 |
| meta 包下载 | `XMetaResPackage` / `Download` / 大小校验 | 已对齐 |
| 热更 UI | `XLoadingUI`：Loading、下载确认弹窗、容量提示、版本号 | **已实现（P9-1.4）**：`HotUpdateUIFlow` 驱动阶段文案/版本号（原版 SetStatus/SetVersion 语义）；`DownLoadConfirm` 弹窗（版本号+包体 `FormatSize`+确认/取消，取消→Error 不下载不进游戏）；`ShowError` 失败弹窗（原因+重试，按 `FailedPhase` 续跑）；`DownloadProgress` 0→1 事件刷条；Editor Mock 下载器按速率模拟（10MB fixture）；场景 Loading 走 `UILoadingBridge` 不变 |
| 入口程序集 | 从下载包 `Assembly.Load(bytes)` → 反射 `XMainClient.XGameEntrance.Fire` | **已实现（P9-1.2 + P9-1.5）**：脚本包 dll（持久化目录 / StreamingAssets）+ md5 校验 → AOT 元数据补充 → `Assembly.Load(byte[])` → `GameShell` 反射 `Fire` 并接管；失败回退 `DummyEntrance` |
| C# 热更运行时 | 原版自带 IL2CPP 热更（il2cpp_plus，自研） | **HybridCLR 7.10.0**：Android IL2CPP/ARM64 + Windows IL2CPP；AOT 元数据 `RuntimeApi.LoadMetadataForAOTAssembly`；Windows Player 实测 `ok=4 fail=0` 并成功接管入口，Android 真机未验证 |
| 压缩包解压 | `XCaching.Decompress/Extract`（zlib） | **已实现（P9-1.1）**：`ZipExtractor`（标准 ZIP 容器 + deflate，与原版 DeflateStream 数据段一致）+ `Caching.Decompress` + marker 防重复；断点续传经核实原版不存在（裸 WWW 无 Range） |
| 资源分级 | `AssetLevel { Memory, Image, Disk }` | **已实现（P9-1.3）**：分级下载（Memory 立即加载 / Image bytes 常驻 `_persistImages` / Disk 留盘按需）+ `AssetBundleInfo.Level` + `AddBundle(key, bundle, level)`；Disk 级 RefCount 归零 → `CheckUnusedBundle` 闲置回收 |
| 运行特性 | `XShell`：`TargetFrame=30`、`sleepTimeout=-1`、`Reboot→LoadLevel`、`TimeMagic/Pause`、`MonoObjectRegister` | 部分（Pause），其余缺 |

### 3.2 资源加载层

原始 `XResourceLoaderMgr` 30+ API：
`Init/InitAnim/InitAsync/Return/Clear/ReleasePool/CanDestroy/SetUnloadCallback/CallUnloadCallback/ReadText/ReadLuaBytes/CreateInAdvance/GetObjectAsync/CreateFromPrefab(Async)/GetAnimation/LoadABScene/GetCurve/AssetsRefRetain/AssetsRefRelease/AddDelayProcess/UpdateDelayProcess/PostUpdate`。

我们已有 API：`ReadText/ReadFile/CreateInAdvance/Release/Dump/Preload(s)/PreloadUpdate` + **P9-1.3 新增** `CreateFromPrefab(Async)/Return/ReleasePool/SetUnloadCallback/LoadABScene/AssetsRefRetain/AssetsRefRelease/AddDelayProcess/RemoveDelayProcess/PostUpdate/GetAnimation`（对象池整合、instanceID 反查、Retain/Release 引用闭环、延迟加载队列均已实测）。仍缺：曲线资源 `GetCurve`、Lua 字节缓存 `ReadLuaBytes`（P9-2.x 覆盖）、`GetObjectAsync`。

### 3.3 战斗 / 技能 / AI 判定

- src 残留数据结构：`XSkillData`（`XJAComboSkill/XArtsSkill/XUltraSkill/XCombinedSkill` 与 16 条 JA 指令、连招/合体指令表）、`IXAIGeneralMgr`（HP/MP 区间、QTE、施法/晕眩/目标/仇恨判定 20+ 方法）、`XSkillScriptGen`、`XPlayerDataClip`、`CallMonsterData/DropList/BuffTable`。
- 我们：`Combat` 4 文件（属性、伤害、参数提供者），无技能状态机、Buff/冷却、目标选择、QTE、技能脚本生成。

### 3.4 业务数据结构

缺失的 284 个非表类集中在：
公会（矿战/工资/权限/排名）、拍卖、聊天（含 Apollo）、活动/任务/签到、宠物/伙伴/坐骑、时装/卡片/龙玉/纹章、烹饪/钓鱼/花园、掉落/召唤怪、排行榜/首通等。
表 130 张齐全，但“表 → 运行时对象”的业务驱动层基本为空。

### 3.5 平台与 SDK 抽象

- `IPlatform` 接口规模基本对齐（原始约 43 成员 vs 我们 48）。
- `ISDK` 覆盖 `I3RDPlatformSDK` + `I3RDPlatformSDKEX` 主链路，但缺 `IAdvertisement/IBaiduStat/IGameRecord/IHuanlePlatform/RequestRealUserRegister/ShowLoginViewWithType`。
- `AndroidPlatform/iOSPlatform` 为占位实现，无真实原生调用。

---

## 4. 底层/特性细节缺口

| 项 | 原始 | 我们 |
|---|---|---|
| 加密 | `XCryptography` 异或 0x99、MD5 16 字节头、CRC | manifest 头校验有；bundle 加密/CRC 无 |
| 多语言 | `Localization` + `UILocalize` + `LocalizationWrap` | 仅 `StringTable` 数据，无 UI 管线 |
| 帧率/省电 | `Screen.sleepTimeout=-1` + 30 FPS 目标 | 无 |
| 画质分级 | `EffectsQuality` + `IPlatform.GetQualityLevel/SetQualityLevel` | 接口有，运行未消费 |
| 日志 | 多通道 + Pandora Logger | `XDebug` 5 通道 |
| 内存池 | `XDataPool/MemoryPool/HashPool/CommonObjectPool` | `ObjectPool/BufferPool` 基础已有，具体类型缺 |
| 相机 | `CameraMotionSpace(World/Self/Camera)`、`CameraMotionType` | 仅 `CameraCurveRig/Track` |
| 过场 | `XCutSceneClip/XPlayerDataClip/XCutsceneWall` | `CutSceneService/CutSceneTimeline`（Timeline） |
| 自动化 | WeTest U3DAutomation 51 | 无 |

---

## 5. 结论

1. **已对齐且可用**：Core/Pool/Table（130/131）/Update 阶段机/Version 骨架/Platform 抽象/AssetBundle 基础/Additive 场景/UI 分层/Lua 基础桥/SDK 抽象/最小业务闭环（登录→主城→商店/任务→副本→结算）。
2. **最大缺口不是已实现模块的代码质量，而是“外壳级中间件 + 业务驱动层”**：Lua 导出与热修、NGUI 组件体系、BehaviorDesigner、FMOD、85 个渠道、压缩与分级加载、284 个业务数据结构。
3. **不可达边界**：`XMainClient` 玩法主逻辑不在 `src/`；战斗/AI/任务/公会等只能自建，不能宣称与原版 1:1。
4. 建议按 `docs/p9-tasks.md` 的 P9-1 → P9-5 顺序推进；**P9-1.1 压缩包解压**、**P9-1.2 入口程序集**、**P9-1.5 HybridCLR（IL2CPP）** 与 **P9-1.6 Windows IL2CPP 运行时验证** 已完成，P9-1 剩余 **P9-1.3 资源层能力**、**P9-1.4 热更 UI**。
