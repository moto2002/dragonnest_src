# DragonNest 反编译框架复刻指南

本仓库基于 DragonNest 反编译源码（`src/`）重建了一套可持续演进的 Unity 框架与最小可玩 Demo。
目标：**新手可以照着本文档，从零复刻出同样的工程结构与运行链路**。

- Unity 可运行工程：`FMK/`（Unity 2022.3.62f3c1）
- 纯 C# 框架骨架：`NewFramework/`（7 个 csproj，可脱离 Unity 编译）
- 设计规格与任务记录：`.trae/specs/framework-architecture-design/`（`spec.md` / `tasks.md` / `review.md`）

---

## 1. 交付物构成

| 目录 | 说明 |
|---|---|
| `NewFramework/` | 纯 C# 骨架：Core / Pool / Table / Update / AssetBundle / Platform / Version，每个目录一个 csproj |
| `FMK/Assets/Scripts/Framework/` | 同一套框架在 Unity 内的落地实现（新增 Net / UI / Lua / SDK / Scene / Combat / Audio / Effect / Camera / Npc / Redpoint / CutScene 等） |
| `FMK/Assets/Scripts/GameUI/` | 业务示例：登录、主界面、背包、商店、任务、副本、Loading |
| `FMK/Assets/Scripts/GameLogin/` | 业务示例：登录协议、登录服务、会话守护、本地开发登录服 |
| `FMK/Assets/Scripts/Editor/` | 编辑器工具：Demo 窗口 Prefab 生成、manifest 打包 |
| `FMK/Assets/Resources/UI/*.prefab` | 运行时通过 `Resources.Load("UI/xxx")` 加载的窗口 |
| `FMK/Assets/Resources/Lua/ui_flow.txt` | Lua 驱动 UI 的示例脚本（可热重载） |
| `FMK/Assets/Scenes/SampleScene.unity` | 启动场景（挂 `Bootstrap`） |
| `FMK/Assets/Scenes/Dungeon.unity` | 副本场景（Build Settings 中作为 Additive 加载） |
| `FMK/Assets/XLua/` | xLua 2.1.15（Tencent，Lua 5.3 运行时 + 源码 + Gen 产物） |
| `FMK/Assets/Plugins/Android/` | Android Gradle 模板 + 渠道 SDK 占位 AAR |

---

## 2. 环境要求

- Unity **2022.3.62f3c1**（版本差异过大时，UGUI/TMP 的 API 可能有出入）
- 依赖包：`com.unity.ugui`、`com.unity.textmeshpro`、`com.unity.timeline`
- xLua：`Assets/XLua`（源码 + Gen）+ `Assets/Plugins`（xlua.dll 等原生库）
- Android 打包：Unity 内置 JDK 11、Android SDK/NDK（通过 Unity Hub 安装 Android Build Support）
- 可选：Unity MCP（`com.coplaydev.unity-mcp` 为本地 file 包，换机器时删除该依赖即可）

---

## 3. 快速开始（5 分钟跑通）

1. 用 Unity Hub 打开 `FMK/`。
2. 打开 `Assets/Scenes/SampleScene.unity`，确认场景里有且只有一个挂 `Bootstrap` 的空物体。
3. 点击 Play。控制台应依次出现：
   - `[Bootstrap] ========= Framework Init ===========`
   - `[Bootstrap] 📌 Phase → Prepare ... Finish`
   - `[Bootstrap] 🎉 XUpdater reached Finish`
   - `[Bootstrap] 游戏期开始 → 启动业务 UI`
4. 登录界面出现后，点“游客登录”（Editor 会自动启动本地登录服 `127.0.0.1:7777`）。
5. 进入主界面后可以验证：
   - 背包 / 商店 / 任务（Lua 驱动数据与点击）
   - “场景”按钮 → Loading → 副本场景 → 自动战斗（血条、击杀 3 个）→ 结算 +200 钻石
   - 任务领取 → 真实加钻石、主界面同步刷新

---

## 4. 运行链路

```
Bootstrap（MonoBehaviour，唯一 Unity 入口，只做注入 + 每帧驱动）
  └─ GameShell（主循环调度）
       ├─ XUpdater（热更状态机）
       │    Prepare → FetchVersion → LoadVersion → CompareVersion
       │    → DownLoadConfirm → DownLoadBundle → ShowVersion
       │    → LaunchGame → Ending → Finish
       └─ IEntrance（游戏期入口，缺省 DummyEntrance）
            └─ Bootstrap.OnStartGame → GameUIFlow.Start()
                 └─ 登录 → 主界面 → 各业务窗口 / 副本场景
```

关键点：

- `Bootstrap.Awake` 负责所有静态注入：`IPlatform`、`AudioService`、红点、特效、`UIMgr`、Lua、SDK、登录服地址、`Caching`、manifest URL。
- `Bootstrap.Update` 只做一件事：`_shell.Update(dt)` + `_shell.PostUpdate()`。
- `GameShell` 是唯一主循环调度入口，业务代码不要自己开 Update 循环；需要周期逻辑用 `TickManager`。
- 场景切换统一走 `XSceneMgr`，资源读取统一走 `XResourceLoaderMgr` / `UnityWebRequest`。

---

## 5. 框架模块速查

| 模块 | 位置 | 职责 |
|---|---|---|
| Core | `Framework/Core` | `Singleton<T>`、`InterfaceRegistry`、`Hash`、`XDebug`、`TickManager`、文件/路径工具 |
| Pool | `Framework/Pool` | 对象池、List/Dictionary 池、BufferPool、对象池化 GameObject |
| Table | `Framework/Table` | 强类型 CSV/二进制配置表（`CVSReader` + `Generated/*Table.cs`） |
| Update | `Framework/Update` | `eUpdatePhase`、`GameUpdater`、`GameShell`、`IEntrance` |
| Version | `Framework/Version` | `XUpdater` 热更状态机、`XVersionData`、下载与缓存 |
| AssetBundle | `Framework/AssetBundle` | `AssetBundleManager`（引用计数 + 依赖链 + 闲置回收）、`XResourceLoaderMgr` |
| Platform | `Framework/Platform` | `IPlatform` 抽象 + Editor/Android/iOS 实现、渠道 Attribute 扫描 |
| Net | `Framework/Net` | 帧协议 `NetProtocol`、`XNetClient`、`NetManager` 请求/推送分发 |
| Scene | `Framework/Scene` | `XSceneMgr`（Additive 加载/卸载、进度回调）、`SceneLoadOperation` |
| UI | `Framework/UI` | `UIMgr` 分层 Canvas、Prefab 注册、窗口生命周期、`UILoadingBridge` |
| Lua | `Framework/Lua` | `LuaScriptService`、`XLuaLuaVM`、`LuaBinder`/`LuaTypeRegistry`（P9-2.1 自动导出）、`LuaUIBridge` / `LuaButtonBinding` |
| SDK | `Framework/SDK` | `ISDK` / `IPeripheral` 抽象、Mock 实现、原生桥、设备信息 |
| Combat | `Framework/Combat` | 属性容器 `XAttributes`、伤害公式 `DamageCalculator` |
| Audio / Effect / Camera / Npc / CutScene / Redpoint / Input | 同名目录 | 音频通道、特效池化、相机曲线、NPC、过场、红点树、输入门面 |

### UI 约定（新手最容易踩坑）

- 窗口 Prefab 结构统一为 `Root/Panel/...`，脚本继承 `UIWindow`。
- `UIMgr` 分层：`Background / Scene / Hud / Window / Popup / Top / Toast / Loading`，数值越大越靠前。
- 窗口关闭只隐藏不销毁；**每次打开都会先 `OnOpen` 再 `OnShow`**。
  - 事件绑定写在 `OnOpen`，解绑写在 `OnClose`，否则复用窗口时按钮会失效。
- Lua 通过 `UIMgr.Open(prefabKey, layer)` 打开窗口时，需要先 `RegisterWindow(prefabKey, factory)`，否则拿不到具体窗口类型。

### Lua 约定

`Resources/Lua/ui_flow.txt` 在 `Bootstrap` 中被 `DoFile` 加载，热重载调用 `Lua_Reload()`。

**类型自动导出（P9-2.1 修订，选型 B：xLua）**：`LuaTypeRegistry` 里的类型由 `LuaBinder` 在
bridge 注册前统一导出为 Lua 全局（public 方法/属性/字段全部可用，单例服务为实例导出，
冒号调用；`CS.` 全局表可访问任意 public 静态类型）。枚举参数传 `CS.NewFramework.UI.UILayer.Popup`
（生成 wrap 的 Assignable 只认枚举 userdata）。回调函数直接传 Lua function
（经 `LuaBinder.ToCallback` 包装）。清单由 `Tools/Lua/导出绑定清单` 生成
`StreamingAssets/Lua/binding_manifest.txt`；改导出类型后跑 `XLua/Generate Code` 更新
`Assets/XLua/Gen`（IL2CPP 必需，link.xml 已保底）；选型依据见 [docs/adr/lua-binding.md](docs/adr/lua-binding.md)。

```lua
UIMgr:Open("UI/BagWindow")                       -- 返回窗口对象（nil 失败）
UIMgr:Open("UI/BagWindow", CS.NewFramework.UI.UILayer.Popup)
UIMgr:Close("UI/BagWindow")
XSceneMgr:LoadScene("Dungeon")                   -- 返回 bool
TaskService:Claim(1)                             -- 返回提示文案
XDebug:AddLog("[Lua] ", "hello")
```

| 函数 | 作用 |
|---|---|
| `UI_Open / UI_IsOpen / UI_Close` | 打开/查询/关闭窗口（prefabKey 如 `"UI/ShopWindow"`） |
| `UI_SetText / UI_GetText / UI_SetActive` | 读写文本、显隐节点 |
| `UI_BindButton(prefabKey, path, luaFunc)` | 按钮点击转 Lua，回调参数 `(prefabKey, path)` |
| `Game_GetPlayerName/Level/Diamond` | 读玩家数据 |
| `Game_GetTaskCount/Title/Reward/IsTaskClaimed` | 读任务数据 |
| `Game_ClaimTask(i)` | 领取任务（真实结算钻石并落盘） |

业务侧调用约定：`GameUIFlow` 先调 Lua `on_function(key)`，返回 `true` 表示 Lua 已处理，否则走 C# 兜底逻辑。

---

## 6. 从零复刻步骤

### 步骤 1：创建工程

1. Unity Hub 新建 3D（URP 或 Built-in 均可）工程，版本 2022.3.62f3c1。
2. 安装 `com.unity.ugui`、`com.unity.textmeshpro`、`com.unity.timeline`。
3. 将 `FMK/Assets/Scripts` 整体拷入；将 `FMK/Assets/XLua` 整体拷入，原生库（xlua.dll 等）放 `Assets/Plugins`（与本仓库同布局）。

### 步骤 2：搭启动场景

1. 新建 `Assets/Scenes/SampleScene.unity`。
2. 创建空物体 `Bootstrap`，挂 `Bootstrap` 脚本。
3. 不需要手动创建 Canvas / EventSystem：`UIMgr.Initialize()` 会创建 `[UIRoot]` 与各层 Canvas、EventSystem。

### 步骤 3：生成 UI Prefab

菜单 `Tools/Build Demo UI Prefabs`，会在 `Assets/Resources/UI/` 生成 7 个窗口：
`LoginWindow / MainWindow / BagWindow / ShopWindow / TaskWindow / DungeonWindow / LoadingWindow`。

> 修改了 Prefab 结构（例如新增按钮）后，改 `DemoUIBuilder.cs` 并重新执行该菜单，不要手改 Prefab 后又重生成。

### 步骤 4：准备 manifest

菜单二选一：

- `Tools/Build Test Manifest Bundle`：JSON 格式，开发期联调最快。
- `Tools/Build Real Manifest Bundle (XML+MD5)`：原版格式（XML + 前 16 字节 MD5 头）。

产物：`Assets/StreamingAssets/manifest.1.0.0.assetbundle`。
`Bootstrap` 默认把 manifest URL 指向该本地文件（`file://.../manifest.1.0.0.assetbundle`），正式环境改成 CDN 地址即可。

### 步骤 5：配置 Build Settings

`File → Build Settings` 加入：

1. `Assets/Scenes/SampleScene.unity`
2. `Assets/Scenes/Dungeon.unity`

### 步骤 6：运行验证

按第 3 节“快速开始”逐项验证；再执行一次全链路回归（见第 9 节）。

入口程序集热更新验证：`FMK/Assets/StreamingAssets/TestScripts/TestEntrance.dll`（同名 `.md5` 可选）存在时，Play 日志应出现：

```
[ScriptAssembly] 已加载: …/TestEntrance.dll asm=TestEntrance
[GameShell] XGameEntrance.Fire 已执行
[GameShell] 入口已接管: XMainClient.TestEntrance
```

删除该 dll 后应回退 `DummyEntrance`，游戏 UI 仍能正常启动。测试程序集源码在 `tools/TestEntrance/`，用 `dotnet build tools/TestEntrance/TestEntrance.csproj -c Release` 重新生成（若 Unity 安装路径不同，修改 csproj 里 `UnityEngine.CoreModule` 的 HintPath）。

### 步骤 7：Android 打包

1. `File → Build Settings → Android → Switch Platform`。
2. Player Settings：
   - `Other Settings → Minimum API Level 22`（与当前工程一致）
   - `Scripting Backend` 必须为 **IL2CPP**（HybridCLR 依赖；工程已切换）
   - `Target Architectures` 当前为 **ARM64**
   - `Package Name`：当前工程解析为 `com.DefaultCompany.FMK`（未显式设置时 Unity 自动生成），正式发布前请改成自己的包名，例如 `com.example.dragonnest`
   - `Version`：当前 `0.1`
3. Gradle 模板：`Assets/Plugins/Android/settingsTemplate.gradle` 已加入阿里云 Maven 镜像，避免 `google()/mavenCentral()` 不可达。
4. 渠道占位 AAR：`Assets/Plugins/Android/channel-sdk-release.aar`，会随包打进 APK；真实渠道 SDK 只需替换该 AAR 并实现 `AndroidSDK` 的 JNI 调用。
5. Build 输出建议放在 `FMK/_TempBuild/Android/`，当前参考产物：`DragonNestPlaceholder_il2cpp.apk`（约 25 MB，IL2CPP/ARM64，含 `SampleScene` + `Dungeon`、HybridCLR AOT 元数据、热更 dll）。

### 步骤 8：C# 热更（HybridCLR）

工程使用 [HybridCLR](https://hybridclr.doc.code-philosophy.com/) 7.10.0（`com.code-philosophy.hybridclr`）实现 C# 热更。

1. **安装**：Unity 菜单 `HybridCLR/Installer...` → 安装（会拉取 il2cpp_plus 到 `FMK/HybridCLRData/`）。
2. **配置**（`ProjectSettings/HybridCLRSettings.asset`）：
   - `enable = true`
   - `hotUpdateAssemblies = ["TestEntrance"]`
   - `externalHotUpdateAssembliyDirs = ["<repo>/tools/TestEntrance/bin/Release/net472"]`
   - `patchAOTAssemblies = ["mscorlib","System","System.Core","UnityEngine.CoreModule"]`
3. **编译热更 dll**（按目标平台执行一次）：
   - 设为目标平台后执行 `HybridCLR/CompileDll/<平台>`（生成 `HybridCLRData/HotUpdateDlls/<平台>/Assembly-CSharp.dll`）
   - `dotnet build tools/TestEntrance/TestEntrance.csproj -c Release`（net472，引用上一步的 `Assembly-CSharp`）
   - 复制 `bin/Release/net472/TestEntrance.dll` 到 `FMK/Assets/StreamingAssets/TestScripts/`，并生成同名 `.md5`（32 位小写十六进制，无换行）
4. **生成 HybridCLR 代码**：`HybridCLR/Generate/All`（生成 link.xml、AOT 签名、MethodBridge、AOTGenericReferences）。
5. **导出 AOT 元数据**：`Tools/HybridCLR/Export AOT Metadata to StreamingAssets` → 生成 `StreamingAssets/HybridCLR/AOTDlls/<平台>/{index.txt, *.bytes}`（平台名取运行时 `RuntimePlatform`，如 `Android` / `WindowsPlayer`）。**导出只保留当前平台**，切换平台后需重新导出，避免把其它平台的 dll 打进包体；运行时优先读平台子目录，找不到再回退根目录。
5b. **Preload 整包解压（P9-1.1）**：`Tools/Build Real Manifest Bundle` → `Tools/Build Compressed Bundle Fixture` 生成 `StreamingAssets/Preload/main.zip + .md5`（与 manifest MD5 同源）。运行时 XUpdater Prepare 阶段首启解压到 `persistentDataPath/update/` 并写 `.preload_md5` marker；整包更新（MD5 变化）自动重新解压。
5c. **资源层能力（P9-1.3）**：`XResourceLoaderMgr` 已具备 Prefab 创建/对象池（`CreateFromPrefab(Async)` + `Return`，创建→释放→再创建池命中）、`ReleasePool`、`SetUnloadCallback`（bundle 卸载前回调）、`LoadABScene`、`AssetsRefRetain/AssetsRefRelease`（bundle RefCount 归零 → `CheckUnusedBundle` 闲置回收）、`AddDelayProcess/PostUpdate` 延迟加载队列（每帧限量 + started/pending 日志）。AssetLevel 分级（Memory 立即加载 / Image bytes 常驻 / Disk 留盘按需）见 gap-analysis §3.1。
5d. **热更 Loading / 下载确认 UI（P9-1.4）**：`HotUpdateUIFlow` 在热更期驱动 LoadingWindow（阶段文案 Prepare→Finish、标题带服务器版本号、`DownloadProgress` 0→1 刷进度条）；包体 ≥1MB 且有更新时弹下载确认框（版本号 + 需下载大小 + 确认/取消，取消→Error 不下载不进游戏）；失败弹窗（原因 + 重试，按 `FailedPhase` 从失败阶段续跑）；Editor 无 CDN 走 Mock 下载器（`MockDownloadSpeed` 3MB/s，fixture 待下载总量恰 10MB）。场景加载 Loading 走 `UILoadingBridge` 不变。
6. **运行时链路**：`ScriptAssemblySource` → `HybridCLRMetaLoader`（`RuntimeApi.LoadMetadataForAOTAssembly`）→ `Assembly.Load(热更 dll)` → `XGameEntrance.Fire()` → `IEntrance` 接管。
7. **Windows Standalone IL2CPP 验证**：
   - 前置：Unity 的 Windows IL2CPP 模块 + **Visual Studio 2022 生成工具（“使用 C++ 的桌面开发”工作负载）+ Windows 10/11 SDK**。只装 Unity 模块会报 `Could not set up a toolchain for Architecture x64`。
   - 切到 `StandaloneWindows64` + IL2CPP → `HybridCLR/CompileDll/StandaloneWindows64` → `Generate/All` → 导出 AOT 元数据 → Build 到 `FMK/_TempBuild/Windows/FMK.exe`。
   - 运行 `FMK.exe -logFile <path>`，日志应出现 `[HybridCLR] AOT 元数据加载完成 ok=4 fail=0`、`[ScriptAssembly] 已加载: …/TestEntrance.dll`、`[GameShell] 入口已接管: XMainClient.TestEntrance`。
8. **限制**：
   - `Assembly.Load(byte[])` 只在 Mono/IL2CPP + HybridCLR 下可用；未安装 HybridCLR 的纯 IL2CPP 构建无法加载。
   - 热更 dll 若使用泛型（`List<T>` 等），必须把对应泛型实例加入 `AOTGenericReferences`（通过 `hotUpdateAssemblies` 扫描或手动补充），否则真机会缺元数据。
   - Windows IL2CPP 运行时已验证；Android 真机仍需装 APK 后抓 logcat 复验。

---

## 7. 业务 Demo 说明（照着写就能扩展）

- 登录：`LoginService` 走 `NetManager` RPC（`type=1001`）；Editor 下 `DevLoginServer` 自动监听 `127.0.0.1:7777`，游客登录 token 直接复用账号名。
- 主界面：`GameUIFlow.OpenMain` 刷新玩家信息，再调 Lua `on_enter_main` 覆盖表现。
- 商店/任务：Lua 负责列表文本与按钮绑定；任务数据在 C# `TaskService`，领取后真实加钻石、写 `PlayerSession`、按账号持久化领取记录。
- 副本：`XSceneMgr.LoadScene("Dungeon", null, Additive)` → Loading UI 显示进度 → 进入副本 HUD → 自动攻击（`TickManager` 每 0.7s 扣 34 血，目标 100 血）→ 3 杀结算 +200 钻石 → `UnloadScene` 返回主城。

---

## 8. 常用菜单

| 菜单 | 用途 |
|---|---|
| `Tools/Build Demo UI Prefabs` | 生成/重建 7 个业务窗口 Prefab |
| `Tools/Build Test Manifest Bundle` | 生成开发用 JSON manifest |
| `Tools/Build Real Manifest Bundle (XML+MD5)` | 生成原版格式 manifest |
| `Tools/Clean StreamingAssets Manifest` | 清理本地 manifest |
| `Tools/Dev Login Server/Start` / `Stop` | 手动启停本地登录服 |

---

## 9. 验收清单（每次改动后跑一遍）

- [ ] Unity Console 0 error、0 warning
- [ ] `Bootstrap` 日志走完 `Prepare → Finish`，无超时
- [ ] 游客登录成功，进入主界面
- [ ] 背包 / 商店 / 任务窗口可打开、可关闭、再次打开按钮仍可用
- [ ] 任务领取：提示正确、主界面钻石增加、重登后领取状态与钻石一致
- [ ] 进入副本：Loading 标题“正在进入副本…”，加载完成后 HUD 正常
- [ ] 自动战斗：血量条递减、击杀 0/3 → 3/3、结算 +200 钻石、无重复发奖
- [ ] 返回主城：Loading 标题“正在返回主城…”，主界面恢复且钻石同步
- [ ] `TickManager.Count` 无战斗 tick 泄漏
- [ ] Android APK 构建成功，可安装启动（有设备时）

---

## 10. 常见问题

**Q：编译报 `Scene` 二义性？**
`NewFramework.Scene` 与 `UnityEngine.SceneManagement` 同名，场景类型请写全 `UnityEngine.SceneManagement.Scene`。

**Q：窗口第二次打开按钮没反应？**
检查事件是否只在 `OnOpen` 绑定；`UIMgr` 复用窗口时会重新执行 `OnOpen`，`OnClose` 里必须解绑。

**Q：Lua 打开窗口后回调拿不到？**
非泛型 `Open` 需要先 `RegisterWindow(prefabKey, () => new XxxWindow())`，否则 `GetInstance` 有对象但事件拿不到。

**Q：Editor 里 manifest 请求失败？**
确认 `Assets/StreamingAssets/manifest.1.0.0.assetbundle` 已生成，且 `Bootstrap.TARGET_VERSION` 与文件名一致。

**Q：Android 打包 Gradle 下载卡住？**
保留 `settingsTemplate.gradle` 中的阿里云镜像；确保使用 Unity 内置 JDK 11。

**Q：退出登录后立刻再登录提示“发送登录请求失败”？**
同一帧内断线与登录会冲突，正常用户点击间隔不会触发；如需强约束，可在 `Logout` 后延迟一帧再允许登录。

---

## 11. 缺口分析与后续计划

对照反编译源码（`src/`，2265 个 `.cs`）的逐系统缺口见 [docs/gap-analysis.md](docs/gap-analysis.md)：

- src 不含 `XMainClient` 玩法主逻辑，可对齐的是外壳/底层/中间件
- 主要缺口：Lua 热修/面板管理/网络接口、NGUI 组件体系、BehaviorDesigner（约 504 文件）、FMOD（214 文件）、85 个渠道、284 个业务数据结构（压缩解压与资源分级已由 P9-1.1 / P9-1.3 补齐，Lua 绑定自动导出已由 P9-2.1 补齐，选型见 [docs/adr/lua-binding.md](docs/adr/lua-binding.md)）
- 热更闭环进度：入口程序集热更新已完成（P9-1.2）；C# 热更已切换到 **HybridCLR 7.10.0 + IL2CPP/ARM64**（见“步骤 8”）；bundle 解压已完成（P9-1.1）；资源层池化/分级/引用释放/延迟队列已完成（P9-1.3）；热更 Loading/下载确认/失败重试 UI 已完成（P9-1.4）；Lua 绑定自动导出已完成（P9-2.1 修订：xLua + XLuaLuaVM + LuaBinder/LuaTypeRegistry + GenConfig 代码生成 + 绑定清单）

可执行任务与验收标准见 [docs/p9-tasks.md](docs/p9-tasks.md)（P9-1 热更闭环 → P9-2 Lua/UI → P9-3 AI/战斗 → P9-4 发行）。

原始设计规格见 `.trae/specs/framework-architecture-design/`（`spec.md` / `tasks.md` / `review.md`）。
