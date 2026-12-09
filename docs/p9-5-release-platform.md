# P9 任务详情 · 发行与平台

> 返回索引：[p9-tasks.md](p9-tasks.md)

---

## P9-5 发行与平台

### P9-5.1 FMOD 接入决策与实现

**验收标准**
1. 先产出 ADR：接入 FMOD 或冻结 Unity AudioSource 替代方案（二选一，不允许含糊）。
2. 若接入：bank 加载/卸载、Event 播放/停止、Bus 音量、Snapshot、3D 定位。
3. 验收：BGM 切换、SFX 3D 定位、总线音量变化均生效；bank 缺失时降级不崩溃。

**验证**：Play + 日志；Android APK 复验。

**实现记录（completed）**

1. **ADR：[docs/adr/fmod-vs-unity-audio.md](./adr/fmod-vs-unity-audio.md)**——决策 **冻结 Unity AudioSource 方案，不接入 FMOD**。理由：工程内无 FMOD 插件/native 库/Bank 资产与构建管线；现有 `AudioService` 已覆盖 BGM/SFX/总线/3D；IL2CPP + HybridCLR 链路刚稳定，不重新引入多平台 native 依赖。ADR 含备选对比、降级约定、后果与重审条件。
2. **实现复用 [AudioService.cs](../FMK/Assets/Scripts/Framework/Audio/AudioService.cs)**：BGM 单实例起播/切换/停止；8 声道 SFX 池支持 2D/3D（spatialBlend + 世界坐标）；`PlayLoop3D` 持续跟随音源；Master/BGM/SFX 总线音量。修复总线查询不同步：`SetMasterVolume/SetBGMVolume/SetSFXVolume` 现在同步写入 `GetBusVolume` 查询表，未知总线仅记录。
3. **缺失降级**：clip/key 找不到时输出 `[AudioService] 找不到音频` 警告并返回 false/null，不抛异常；本次以 `p951_missing_*` 真实触发验证。
4. **自测 [AudioServiceTest.cs](../FMK/Assets/Scripts/Framework/Audio/AudioServiceTest.cs)**：程序化生成测试音轨，覆盖 Init 幂等、BGM 起播/切换/停止、Master×BGM 联动、三路总线同步、3D/2D SFX 定位、持续 3D 音源、缺失资源降级、重复反注册，共 **30 断言全 PASS**（Play 日志）。

**决策边界**：不提供 FMOD Snapshot / Studio 参数 / occlusion / bank 热更；需要整体音量预设时由业务组合三路总线实现。`IXFmod` 仅保留接口，无运行时实现。

**踩坑记录**：
- `GetBusVolume` 之前只返回 `SetBusVolume` 写入的值，直接调 `SetMasterVolume` 后查询不同步；已改为三条 Set 方法同步写查询表。
- 音频自测不能依赖真实音频资源，使用 `AudioClip.Create` + `SetData` 生成正弦波，并用反射读取 `_bgm/_voices` 验证声道状态；测试结束需反注册 clip 并 `DestroyImmediate`。
- 缺失资源在 `XResourceLoaderMgr` 层会先输出黄字警告，属预期降级路径，不要把 warning 当 error。

### P9-5.2 渠道 SDK 首批 3-5 家

**状态：cancelled（2026-11-24，用户决定省略）**

省略原因：本项目定位为**反编译源码学习与框架复刻**，不会接入真实渠道 SDK，也不做商店上架/支付联调。仅保留既有 `ISDK` 抽象、`MockSDK` 与渠道特性扫描作为架构示例，不实现具体渠道实现类。

**原验收标准（不再执行）**
1. 通过 `ISDK` 接入 3-5 个渠道：登录、支付、退出、浮窗、透传配置。
2. 渠道差异只体现在实现类与 `Init*Attribute`，业务层不改。
3. 验收：每个渠道 Editor Mock 全流程通过；至少 1 个渠道真机登录成功；支付回调可模拟成功/失败；退出回调触发。

**验证**：Play + 真机日志；APK 复验。

### P9-5.3 埋点 / 安全 / DNS

**验收标准**
1. 统一事件出口：登录、进入副本、结算、退出；可切换 Console/文件/远端。
2. 若接入 Pandora/GSDK/HttpDNS：初始化失败必须降级且不阻塞启动。
3. 验收：关键事件均有一条结构化日志（字段：event、uid、ts、extra）。

**验证**：日志断言。

**实现记录（completed）**

1. **统一事件出口 [XAnalyticsService.cs](../FMK/Assets/Scripts/Framework/Analytics/XAnalyticsService.cs)**：单例，`Sink` 可在 `Console / File / Remote` 间切换。记录固定结构 `{"event","uid","ts","extra"}`（extra 为成对 key/value），自带 JSON 转义；`LastRecord / EmittedCount` 便于观察。事件名常量 `XAnalyticsEvent`：`login / enter_dungeon / settle / exit`。
2. **三种出口**：
   - Console：`[Analytics] {json}` 走 `XDebug`；
   - File：按天追加 `persistentDataPath/analytics/analytics_yyyyMMdd.jsonl`（目录可覆盖）；
   - Remote：调用注入的 `RemoteSender(json)`，`RemoteEndpoint` 仅作记录，不内置真实网络实现。
3. **降级约定（验收 2）**：文件写失败 → warning + 回落 Console；Remote 未注入 / 抛异常 / 返回 false → 只 warning 一次并回落 Console。任何路径都不向业务抛异常、不阻塞启动。
4. **业务接线**：[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs) 在登录成功（`EnterMain`，同时写入 `Uid`）、副本加载完成（`HandleDungeonLoaded`）、副本结算（`SettleDungeonBattle`）各打一条；[DummyEntrance.cs](../FMK/Assets/Scripts/Framework/Update/DummyEntrance.cs) `Quit()` 打 `exit`。
5. **HttpDNS [XHttpDns.cs](../FMK/Assets/Scripts/Framework/Analytics/XHttpDns.cs)**：`Resolver` 为注入点 + TTL 缓存（默认 300s）；解析失败依次降级 `注入解析器 → 系统 DNS → 返回原域名`，只 warning 不抛异常。
6. **自测 [XAnalyticsTest.cs](../FMK/Assets/Scripts/Framework/Analytics/XAnalyticsTest.cs)**：覆盖字段与转义、奇数参数补齐、Console/文件出口（落盘 + 逐行追加）、Remote 未注入/异常/返回 false/成功四种路径、DNS 缓存与失败降级，**25 断言全 PASS**；结束后恢复 Sink/uid/静态 provider 并删除临时目录。

**决策边界**：不接入真实 Pandora / GSDK / HttpDNS SDK（与 P9-5.2 同因：本项目为学习复刻，不接真实渠道/第三方服务）。仅保留可注入接口与降级骨架；安全类（加固/反调试）不在本任务内。

**验证结果**

- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- 自测：Play 中 `XAnalyticsTest.RunAll()` → `[P9-5.3] 埋点/DNS 测试 PASS 25/25`。
- 真实流程日志（Play 实跑登录 → 进副本 → 自动战斗结算）：
  - `{"event":"login","uid":"10001","ts":"2026-11-24 14:59:28.190","extra":{"name":"guest10001","level":"10"}}`
  - `{"event":"enter_dungeon","uid":"10001","ts":"2026-11-24 15:00:06.434","extra":{"scene":"Dungeon","kills_target":"3"}}`
  - `{"event":"settle","uid":"10001","ts":"2026-11-24 15:00:25.424","extra":{"scene":"Dungeon","kills":"3","reward":"200","diamond":"1200"}}`
- `exit`：由自测覆盖（Editor 停止 Play 不走 `GameShell.Dispose → Entrance.Quit`，真实退出路径需在真机/退出按钮验证）。

**踩坑记录**：
- Editor 里 Stop Play 不会触发 `GameShell.Dispose()`，因此 `exit` 埋点在 Editor 看不到真实触发；不要据此判定接线失败。
- 静态 `NowProvider` 会让文件出口的日期目录/文件名固定，测试必须显式注入固定时间并在 finally 恢复，否则会污染真实日志目录。
- 远端降级 warning 用 `_remoteDegraded` 只报一次，避免断网时每帧刷屏；测试断言仍以 `LastRecord` 为准，不从 Console 文本反推。
- 文件出口在 Android/iOS 写 `persistentDataPath` 需保持 UTF-8 追加；当前实现每次 `AppendAllText`，低频事件够用，高频事件应改批量缓冲。

### P9-5.4 后处理 / 画质 / 相机运动空间

**验收标准**
1. Bloom/DOF 可开关；`EffectsQuality` 三档；“低”档关闭后处理。
2. `SetQualityLevel` 实际改变渲染分辨率/阴影/后处理。
3. 相机运动空间：World/Self/Camera 三种跟随模式可切换。
4. 验收：Play 中切换三档画质，肉眼可见差异且帧率变化符合预期（日志记录）。

**验证**：Play 截图 + 日志。

**实现记录（completed）**

1. **画质档位 [EffectsQuality.cs](../FMK/Assets/Scripts/Framework/Graphics/EffectsQuality.cs)**：对齐原版 `FxProNS.EffectsQuality`，取前三档 `High=0 / Normal=1 / Fast=2`（Fast 即“低”档）。第四档 Fastest 原版用于进一步降采样，本工程用动态分辨率缩放覆盖，不再单列。
2. **画质服务 [XQualityService.cs](../FMK/Assets/Scripts/Framework/Graphics/XQualityService.cs)**：单例。`SetQualityLevel(int)` 兼容 `IEntrance`（0→Fast、1→Normal、其余→High，越界按最近档归并）。每档统一写入：
   - Unity 质量等级：Fast=Low(1) / Normal=Medium(2) / High=High(3)，按名字查找，缺失回退索引；
   - 阴影距离：20 / 35 / 60；阴影质量随质量等级（Low 档 `ShadowQuality.Disable`）；
   - 动态分辨率：`ScalableBufferManager.ResizeBuffers(0.75/0.9/1.0)`；
   - 后处理：Fast=全关 / Normal=仅 Bloom / High=Bloom+DOF；
   - 每次切换输出 `[XQualityService]` 结构化日志（画质、QualityLevel 名(index)、shadows、shadowDistance、renderScale、post）。
   后处理实例由 `XPostProcessEffect` 挂载时自动注册，切相机无需手动绑定。
3. **后处理 [XPostProcessEffect.cs](../FMK/Assets/Scripts/Framework/Graphics/XPostProcessEffect.cs) + [XPostProcess.shader](../FMK/Assets/Shaders/XPostProcess.shader)**：工程为内置渲染管线、无 URP/HDRP 与 Post Processing 包，故用 `OnRenderImage` 自研三 Pass（亮度预筛 → 可分离高斯 → 合成）。Bloom 由亮度阈值控制；DOF 用 `_CameraDepthTexture` + `LinearEyeDepth` 按 `FocusStart/FocusEnd`（4/12 世界单位）做远景虚化；参数面板可调。低档直接 `Graphics.Blit` 直通，零额外 RT。Shader 缺失时降级直通并打 error，不崩溃。
4. **相机运动空间 [XCameraFollowRig.cs](../FMK/Assets/Scripts/Framework/Camera/XCameraFollowRig.cs)**：`XCameraMotionSpace { World, Self, Camera }` 对齐 `XUtliPoolLib.CameraMotionSpace`。World=固定世界偏移；Self=`Target.rotation * SelfOffset` 随目标朝向；Camera=Yaw/Pitch 轨道环绕（Distance/Height）。跟随走 TickManager（不占 `Update`），`Smooth` 用 `1-exp(-k·dt)` 帧率无关平滑；`ApplyNow()` 立即贴合；`CalculateDesiredPosition/CalculateRotation` 抽成纯函数便于测试。空目标返回当前位置/有限值，不抛异常。
5. **入口接线 [DummyEntrance.cs](../FMK/Assets/Scripts/Framework/Update/DummyEntrance.cs)**：`SetQualityLevel(int)` 保留原日志后调用 `XQualityService.Instance.SetQualityLevel(level)`，业务侧切画质即生效。
6. **自测 [XGraphicsCameraTest.cs](../FMK/Assets/Scripts/Framework/Graphics/XGraphicsCameraTest.cs)**：`RunAll()` 覆盖 Shader 加载、三档映射（QualityLevel 名/阴影开关/阴影距离/渲染缩放/Bloom+DOF 组合）、越界归并、World/Self/Camera 三种偏移（含 Yaw 90° 环绕）、ApplyNow 到位与朝向、空目标降级，**28 断言全 PASS**，结束后恢复原 QualitySettings 并销毁临时对象。

**验证结果**

- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- 自测：Play 中 `XGraphicsCameraTest.RunAll()` → `[P9-5.4] 画质/相机测试 PASS 28/28`。
- 档位日志（实测）：
  - `画质=Fast QualityLevel=Low(1) shadows=Disable shadowDistance=20 renderScale=0.75 post=Off`
  - `画质=Normal QualityLevel=Medium(2) shadows=HardOnly shadowDistance=35 renderScale=0.90 post=Bloom`
  - `画质=High QualityLevel=High(3) shadows=All shadowDistance=60 renderScale=1.00 post=Bloom+DOF`
- 帧率（Play，空场景 + 演示物体，Editor 关 vSync）：High ≈ **1182.7 fps**，Fast ≈ **1397.5 fps**（约 +18%，符合“关后处理更快”预期）。
- 截图（High / Fast 对比，High 近处高亮球可见明显泛光、远景更模糊）：
  - [P954_High.png](./p9-artifacts/P9-5.4/P954_High.png)
  - [P954_Fast.png](./p9-artifacts/P9-5.4/P954_Fast.png)

**决策边界**：DOF 为“远景虚化”近似（按相机空间深度阈值加权），不做真实 CoC 圆盘采样与分层；动态分辨率在 Editor 不生效，只记录请求值，真机/打包后才体现；未接入 URP/后处理包，保持内置管线零依赖。

**踩坑记录**：
- `namespace NewFramework.Graphics` 内直接写 `Graphics.Blit` 会被解析为该命名空间自身 → `CS0234: type or namespace name 'Blit' does not exist in 'NewFramework.Graphics'`；必须写 `UnityEngine.Graphics.Blit`（与其他 Unity 类型同样加前缀）。
- Shader 内 `_BloomTex/_DofTex` 若只在合成 Pass 的 `CGPROGRAM` 里声明，前面的 CGINCLUDE 函数引用会编译失败；需移入 `CGINCLUDE` 统一声明。
- `MonoBehaviour.Awake` 在 Edit 模式下 `AddComponent` 不执行，`XPostProcessEffect` 的 Shader 加载与注册只在 Play 生效 → 自测必须在 Play 模式跑，Edit 模式断言 `HasShader` 会误报。
- `Shader.Find` 依赖 Shader 被包含进包；当前未加入 Always Included Shaders / Resources，打包前需补，否则真机可能出现“找不到 Shader”降级直通。
- Editor 下 `ScalableBufferManager`/`allowDynamicResolution` 基本不改变 Game 视图分辨率，验收以日志中的 renderScale 请求值 + 真实质量等级为准，不要用 Editor 截图分辨像素数判断。

### P9-5.5 场景光照 / 过场 / bundle 加密

**验收标准**
1. `SetLightMap`：切场景后应用对应 lightmap（至少 2 套）。
2. `LoadABScene`：bundle 内场景可加载并卸载。
3. 过场：`XPlayerDataClip`（5 段动画 + 出生点）映射到 Timeline 播放。
4. bundle 加密：异或 0x99 + MD5/CRC；篡改包被拒绝加载并提示。

**验证**：Play + 篡改包负例；APK 复验。

**实现记录（completed）**

1. **光照贴图 [XLightMapService.cs](../FMK/Assets/Scripts/Framework/Scene/XLightMapService.cs)**：单例。`Register(name, colorMaps, dirMaps)` 管理多套光照集，`MapScene(sceneName, setName)` 建立场景映射，`SetLightMap(name)` 写入 `LightmapSettings.lightmaps`。现代 Unity 用 `lightmapColor` + `lightmapDir`（对应原版 Far/Near），两侧数量可不同，按索引各自填充。原版 `LightMapSetter` 的组件形态保留为 [XLightMapSetter.cs](../FMK/Assets/Scripts/Framework/Scene/XLightMapSetter.cs)，挂场景根节点可在 `Awake` 自动注册并应用。切场景自动切换由 [XSceneMgr.cs](../FMK/Assets/Scripts/Framework/Scene/XSceneMgr.cs) 的 `Complete()` 调用 `XLightMapService.Instance.ApplyForScene(CurrentScene)`，无映射静默跳过。
2. **bundle 场景 [XResourceLoaderMgr.cs](../FMK/Assets/Scripts/Framework/AssetBundle/XResourceLoaderMgr.cs)**：保留原版 `LoadABScene`（同步预加载 bundle）形状，新增 `LoadABSceneAsync(bundleName, sceneName, mode, cb)` 与 `UnloadABScene(sceneName, cb)`。异步流程：`AssetBundleManager.Load` → `SceneManager.LoadSceneAsync`（先按构建路径，失败再按短名）→ 卸载走 `UnloadSceneAsync`，全程协程驱动、回调返回成功/失败原因。
3. **过场 [XPlayerDataClip.cs](../FMK/Assets/Scripts/Framework/CutScene/XPlayerDataClip.cs) / [XPlayerCutScene.cs](../FMK/Assets/Scripts/Framework/CutScene/XPlayerCutScene.cs)**：`XPlayerDataClip` 对齐原版 5 段 `Clip1..5` + `AppearX/Y/Z`。`XPlayerCutScene.Play(data, playerRoot)` 把 5 段动画依次排到 Timeline 的 `AnimationTrack` 上（运行时生成 `TimelineAsset`，不依赖预制资产），绑定玩家 `Animator`，把玩家移到出生点后 `PlayableDirector.Play()`。动画名由 `XCutSceneClipLibrary` 解析（注册表优先，回退 `Resources.Load`）。
4. **bundle 加密 [XBundleCipher.cs](../FMK/Assets/Scripts/Framework/AssetBundle/XBundleCipher.cs)**：容器为 28 字节头（magic `XBC`+版本、int32 明文长度、MD5(明文)、CRC32(明文)）+ 载荷逐字节 XOR `0x99`。`TryDecrypt` 依次校验 magic/长度/截断/MD5/CRC，任一失败返回可定位错误。加载侧 `AssetBundleManager.EncryptedBundles` 打开后，[UnityAssetBundleLoader.cs](../FMK/Assets/Scripts/Framework/UnityBridge/UnityAssetBundleLoader.cs) 走“读整包 → 解密校验 → `AssetBundle.LoadFromMemoryAsync`”，校验失败直接 `Fail`，不会把坏数据交给 Unity。
5. **fixture [P955FixtureBuilder.cs](../FMK/Assets/Scripts/Editor/P955FixtureBuilder.cs)**：`Tools/P9-5.5/Build Fixtures` 产出 `StreamingAssets/bundles/{Editor,Android}/1/` 下三件：`scene_p955`（内含 `P955ABScene` 的空场景 bundle）、`enc_p955`（TextAsset bundle 加密版）、`enc_p955_tampered`（篡改副本）。
6. **自测 [XSceneLightCutSceneTest.cs](../FMK/Assets/Scripts/Framework/Scene/XSceneLightCutSceneTest.cs)**：`RunAll()` 覆盖光照 2 套/场景映射/缺失集降级、加密包长度/XOR/MD5/CRC/篡改/magic/截断、`XPlayerDataClip` 5 段映射 Timeline/出生点/时长/停止；`RunAsync()` 覆盖 bundle 场景加载与卸载、加密 bundle 真实加载、篡改包拒绝加载，**同步 33 + 异步 12 = 45 断言全 PASS**。

**验证结果**

- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- fixture：`[P955Fixture] ✅ scene=scene_p955 encrypted=enc_p955 size=871 md5=046f350c51011f3e4a899fc64a63b2fc tampered=enc_p955_tampered`。
- 同步自测：`[P9-5.5] 光照/过场/加密测试 PASS 33/33`。
- 异步自测：`[P9-5.5] ASYNC bundle 测试 PASS 12/12`，关键日志：
  - `[UnityAssetBundleLoader] Loading: scene_p955 from ./bundles/Editor/1/scene_p955`
  - `[P9-5.5] ASYNC PASS bundle 内场景加载成功` / `场景已卸载`
  - `[UnityAssetBundleLoader] Loading: enc_p955 ... (encrypted)` → `PASS 加密 bundle 解密后加载成功`
  - `[UnityAssetBundleLoader] 拒绝加载 enc_p955_tampered → bundle 解密/校验失败: MD5 校验失败（包被篡改）` → `PASS 篡改包被拒绝加载`
- Console error：仅篡改包负例产生的 2 条预期 error（拒绝日志 + AssetBundleManager 失败日志），其余 0 error。
- APK 复验：`manage_build(target=android)` → `Build Succeeded`（64.4s，449.07 MB，0 error / 1 warning，产物 `FMK/_TempBuild/Android/P955.apk`）。包内含 `lib/arm64-v8a/libil2cpp.so`、`assets/TestScripts/TestEntrance.dll` 以及 `assets/bundles/Android/1/{scene_p955, enc_p955, enc_p955_tampered}`，加密与场景加载代码已在 IL2CPP 构建链路中通过编译。真机运行未验证（本机无 Android 设备）。

**决策边界**：
- 只为对齐原版接口与流程；光照贴图靠运行时注册的 Texture2D 集合验证，不含真实烘焙资产；`XLightMapSetter` 的 `Awake` 自动应用仅在 Play 生效。
- bundle 加密采用 XOR + MD5 + CRC 的“防误改/防手改”级别，不追求密码学强度（原品种类更多，此任务按要求落 0x99）。加密开关默认关闭，仅 `EncryptedBundles=true` 时生效，避免影响既有 Editor 开发链路。
- APK 产物层已验证（含 Android fixture 与 IL2CPP 运行时），但未在真机安装运行；fixture 与运行时路径规则一致，装包后可直接复验 `[XLightMap] / Load AB Scene Finish / 加密 bundle` 日志。

**踩坑记录**：
- 命名空间 `NewFramework.Scene` 会遮蔽 `UnityEngine.SceneManagement.Scene`，在这些文件里必须写全 `UnityEngine.SceneManagement.Scene`，否则 `CS0118: 'Scene' is a namespace but is used like a type`（`NewFramework.EditorTools` 里同样会解析到 `NewFramework.Scene`）。
- `AssetBundleManager.ForceUnload` 在未加载 manifest（`_deps == null`）时 `GetDirectDeps` 返回 null，旧代码直接 `foreach` 抛 NRE；已补 null 判空，否则场景卸载后的 bundle 回收会中断协程。
- bundle 内场景必须用构建时路径（如 `Assets/_TempP955Scene/P955ABScene.unity`）或场景短名加载；只给 bundle 名不行。fixture 构建后删除临时场景资产不影响已打进 bundle 的路径标识。
- 加密包必须整包读入再 `LoadFromMemoryAsync`，不能走 `LoadFromFileAsync`；`AssetBundleManager.Load` 的失败回调只给 null，错误原因需看 `UnityAssetBundleLoader`/`AssetBundleManager` 的 error 日志。


### P9-5.6 音效模块（BGM 过渡 / 分类音量 / 闪避 / 持久化）

**背景**：P9-5.1 已冻结 Unity AudioSource 并完成 BGM/SFX/3D/循环基础能力；本任务补齐发行常用的音效模块能力。原清单的 Apollo 语音（可选）本次未执行，保留为后续独立可选项。

**验收标准**
1. BGM 支持交叉淡入淡出（CrossFadeBgm）与淡出停止（FadeOutBgm），时长 0 退化为瞬时切换。
2. 音量分为 Master / BGM / SFX / Voice / UI 五路，SFX 播放入口可按分类与音量系数缩放。
3. BGM 闪避：对白/过场时压低音乐并在结束后恢复，支持渐变时长。
4. 五路音量可保存到 PlayerPrefs 并可重新加载。
5. 既有 P9-5.1 音频行为不回归。

**实现记录（completed）**

- [AudioService.cs](../FMK/Assets/Scripts/Framework/Audio/AudioService.cs) 新增：
  - `AudioCategory { SFX, Voice, UI }`、`BusVoice`、`BusUI`；
  - 第二 BGM 声道 `_bgmB` + `CrossFadeBgm(key, duration, loop, onDone)`、`FadeOutBgm(duration, onDone)`，TickManager 驱动双声道交叉淡变；
  - `DuckBgm(scale, duration)` / `RestoreBgm(duration)`，闪避系数与总线音量相乘；
  - `SetVoiceVolume` / `SetUIVolume` / `GetCategoryVolume` / `SetCategoryVolume`；
  - `PlayOneShot2D(key, category, volumeScale)`、`PlayOneShot(key, pos, category, volumeScale)`、`PlayClip2D(clip, category, volumeScale)`；
  - `SaveVolumes()` / `LoadVolumes()`（`audio.master/bgm/sfx/voice/ui`）；
  - `StopAllSfx()`；`LastSfxVolume` / `LastCategory` 观测字段。
- [AudioModuleTest.cs](../FMK/Assets/Scripts/Framework/Audio/AudioModuleTest.cs) 新增 `RunAll()`（同步）与 `RunAsync()`（真实时长）。

**验证结果**

- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- 同步：`[P9-5.6] 音效模块测试 PASS 28/28`（分类音量/实际输出音量、零时长淡变、持久化、瞬时闪避）。
- 异步：`[P9-5.6] ASYNC 音效测试 PASS 15/15`：
  - 交叉淡变：`CrossFadeBgm duration=0.25` → 当前曲目切到 B、旧声道清空、音量回到 1；
  - 闪避：`DuckScale 1 → 0.2 → 1`，BGM 实际音量同步 1 → 0.2 → 1；
  - 淡出：`FadeOutBgm duration=0.15` → 曲目为空、声道停止并清空。
- 回归：`[P9-5.1] 音频测试 PASS 30/30`。
- 合计 **73/73 断言 PASS**，Console 0 error。

**决策边界**
- 仍使用 Unity AudioSource，不引入 AudioMixer 资产/Snapshot；五路音量用线性系数相乘，满足当前框架与测试。
- 交叉淡变使用双 AudioSource 交换引用；闪避只作用于 BGM，不影响 SFX/Voice/UI。
- 持久化不自动加载/保存，由业务在设置界面显式调用 `LoadVolumes/SaveVolumes`，避免覆盖既有运行时配置。
- 原 Apollo 语音未接入（无可选 SDK，本次需求为音效模块）。

**踩坑记录**
- 文件新增 `using System;` 后，`Object.Destroy/DontDestroyOnLoad` 会与 `System.Object` 二义（CS0104），需写 `UnityEngine.Object.*`。
- 交叉淡变完成后必须交换 `_bgm/_bgmB` 引用并停掉旧声道，否则下一次切换会把仍在播放的旧曲当空声道覆盖，出现叠音。
- 淡出期间 `ApplyBgmVolumes` 必须让位于 `TickBgmFade`，否则音量设置调用会把淡变进度重置到满音量。

---

### P9-5.7 网络模块（连接状态机 / 退避重连 / Ping RTT / 收发统计）

**背景**：P9-2 已打通 TCP 长连接（`XNetClient`）、包协议（`NetProtocol`）与 RPC 路由（`NetDispatcher`）。本任务不引入第三方网络库，只补齐发行级工程能力：可观测的连接状态、指数退避重连、Ping/RTT、收发统计与发送包大小保护。

**验收标准**
1. 连接状态可枚举可订阅：Idle / Connecting / Connected / Reconnecting / Disconnected / Failed。
2. 断线自动重连支持指数退避 + 抖动 + 上限，用户主动断开不重连，超次数进入 Failed。
3. 提供 Ping 测往返毫秒数（回调 + 事件 + `LastRttMs`），断线期间未应答的 Ping 以 -1 结束。
4. 收发包数 / 字节数可查询、可清零。
5. 超过协议上限的负载在组包前被拒绝，且不影响连接。
6. 既有登录 / 会话（LoginService / SessionKeeper）行为不回归。

**实现记录（completed）**

- [NetProtocol.cs](../FMK/Assets/Scripts/Framework/Net/NetProtocol.cs)：新增 `PingType=0xFFFFFFFCu`、`PingAckType=0xFFFFFFFBu`（与心跳 0xFFFFFFFE/FD 不冲突）。
- [XNetClient.cs](../FMK/Assets/Scripts/Framework/Net/XNetClient.cs)：
  - `NetLinkState` 枚举 + `State` / `OnStateChanged`，状态切换统一走 `SetState`（仅主线程）；
  - 重连参数 `MaxReconnectDelay` / `ReconnectJitter` / `UseExponentialBackoff`，`ComputeReconnectDelay` 按 `2^attempt × ReconnectDelay` 计算并封顶、叠加 ±抖动，结果存入 `_reconnectTargetDelay` 后由 `Update` 计时；
  - `Ping(Action<float>)` + `_pendingPings` / `_pingResults`，`PingAck` 在 `ParseBuffer` 中截获并用 `Stopwatch` 计算 RTT，主线程 `DrainPingResults` 触发回调与 `OnRttMeasured`；
  - 收发统计 `SentPackets/SentBytes/ReceivedPackets/ReceivedBytes`（`Interlocked`）+ `ResetStats()`；
  - `Send` 组包前校验 `payload.Length ≤ MaxPacketSize - BodyHeaderSize`，成功发送后累加统计；
  - 断线时 `FailPendingPings()` 以 -1 结束未应答 Ping；`ConnectInternal(..., reconnecting)` 区分首连与重连状态。
- [NetManager.cs](../FMK/Assets/Scripts/Framework/Net/NetManager.cs)：代理 `State` / `ReconnectAttempt` / `LastRttMs` / 四项统计，新增 `Ping` / `ResetNetStats` / `OnStateChanged` / `OnRttMeasured`，并在 `Init` 订阅。
- [NetDispatcher.cs](../FMK/Assets/Scripts/Framework/Net/NetDispatcher.cs)：心跳与 Ping 类型统一在传输层忽略，业务层不可见。
- [DevLoginServer.cs](../FMK/Assets/Scripts/GameLogin/DevLoginServer.cs)：`PingType → PingAckType` 同 tag 应答，本地登录链路可直接测 RTT。
- [NetModuleTest.cs](../FMK/Assets/Scripts/Framework/Net/NetModuleTest.cs)：内置 `LoopbackServer`（动态端口 + 多连接），覆盖回显/错误/超时/推送/Ping/超限/断线重连。

**验证结果**

- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- 同步：`[P9-5.7] 网络模块测试 PASS 27/27`（Ping 常量与空包解析、初始状态、主动断开不重连、NetManager 代理）。
- 异步：`[P9-5.7] ASYNC 网络测试 PASS 36/36`：
  - 连接：`Connecting → Connected`，`OnConnected` 一次；
  - RPC：回显负载 `[11,22,33]` 一致，`RpcError` 错误码 42 透传，无响应请求 `Timeout(-1)`；
  - Ptc：服务器推送 `[7,8,9]` 路由到业务处理；
  - Ping：RTT 有效且 `LastRttMs` 与回调一致、`OnRttMeasured` 触发；
  - 超限：`MaxPacketSize` 级负载被拒绝且连接保持；
  - 重连：对端关闭 → `Disconnected(-2)` → `Reconnecting` → 再次 `Connected`，`ReconnectAttempt` 清零，重连后 RPC 仍可用；
  - 主动断开：状态 `Disconnected` 且不再重连；`ResetStats` 清零四项统计与 RTT。
- 合计 **63/63 断言 PASS**，Console 0 error。

**决策边界**
- 不改登录/会话语义：未默认开启离线消息排队，避免登录请求被静默缓存；`SessionKeeper` 的 `ReconnectDelay=2f` 等既有配置保持兼容。
- 退避只在自动重连生效；用户主动 `Disconnect` 后手动 `Connect` 会清零 `ReconnectAttempt`。
- PingAck 不进业务队列，`NetDispatcher` 也不会看到；业务需要 RTT 只读 `LastRttMs` 或订阅事件。
- 统计为单连接累计值，重连不清零，由调用方按需 `ResetNetStats`。

**踩坑记录**
- `Interlocked` 属于 `System.Threading`；文件原本只全限定使用，新增无前缀调用后必须补 `using System.Threading;`。
- PingAck 必须在 `ParseBuffer` 入队前截获，否则会被 `NetDispatcher` 当作未注册的 Ptc 打出「未处理的包」告警，业务层也会看到内部包。
- 退避延迟必须先算好写入 `_reconnectTargetDelay`，`Update` 里仍用旧 `ReconnectDelay` 比较会导致指数退避失效。
- 三元表达式 `delay < 0.05 ? 0.05 : (float)delay` 会把结果提升为 `double`，返回 `float` 方法会编译失败，需写 `0.05f`。
- 异步测试断言入口复用 `Check` 时，需按 `_asyncRunning` 分流到 `AsyncCheck`，否则同步/异步计数串台、汇总显示 0/0。
- `LoopbackServer` 必须监听端口 0 取动态端口，避免与 DevLoginServer 的 7777 冲突；重连测试要求 listener 常驻并允许多次 Accept。

---

### P9-5.8 登录模块（状态机 / 账号校验 / 传输失败重试 / 超时取消）

**背景**：P9-2/P9-3 已打通登录 UI → `LoginService` → TCP RPC → 登录态持久化/会话守护。本任务补齐登录流程的工程化能力：可观测状态机、账号校验、传输类失败自动重试，以及超时/取消的确定性收尾。

**验收标准**
1. 登录状态可枚举可订阅：Idle / Connecting / Authenticating / Succeeded / Failed / Cancelled。
2. 账号在建立连接前校验（非空、长度、空白/控制字符），非法输入不发起网络请求。
3. 传输类失败（连接失败/断线/发送失败/超时）按 `AutoRetry`/`MaxRetries`/`RetryDelay` 自动重试；业务错误不重试。
4. 单次尝试超时（`Timeout`）与主动取消都能结束登录并给出中文原因，且不残留事件/计时器。
5. 登录期间不与 `XNetClient` 自动重连叠加，结束后恢复原 `AutoReconnect` 配置。
6. 既有成功登录、会话持久化、SessionKeeper 守护行为不回归。

**实现记录（completed）**

- [LoginService.cs](../FMK/Assets/Scripts/GameLogin/LoginService.cs)：
  - 新增 `LoginState` + `State` / `OnStateChanged` / `RetryCount` / `LastError`；
  - `ValidateAccount(account, out error)`：非空、≤128、无空白/控制字符；
  - `StartAttempt()` 统一处理「已连接直接认证 / 未连接先连接」，`HandleAttemptFailure` 按错误码判定是否重试；
  - `AutoRetry` / `MaxRetries` / `RetryDelay`，`Tick` 内驱动重试等待与单次尝试超时；
  - 登录期间临时关闭 `NetManager.Client.AutoReconnect`，`Cleanup` 恢复原值；
  - `Cancel()` 进入 `Cancelled`，`FinishOk/FinishFail` 统一收尾（解绑事件、注销 Tick、清理回调）。
- [LoginModuleTest.cs](../FMK/Assets/Scripts/GameLogin/LoginModuleTest.cs)：内置 `LoopbackLoginServer`（动态端口），覆盖成功、账号不存在、业务错误、首连被掐断后重试、超时重试耗尽、主动取消、并发保护。
- 测试固定 `PersistSession=false` / `ArmSession=false`，不污染真实 `PlayerSession` 与 SessionKeeper。

**验证结果**

- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- 同步：`[P9-5.8] 登录模块测试 PASS 22/22`（账号校验、协议编解码、错误码文案、默认重试配置）。
- 异步：`[P9-5.8] ASYNC 登录测试 PASS 27/27`：
  - 成功：`Connecting → Authenticating → Succeeded`，返回 `PlayerId=20001 / Diamond=500`；
  - 并发：登录中再次 `Login` 返回「正在登录中，请稍候」；
  - 业务错误：`bad` → 「账号不存在」，`RetryCount=0`；
  - 重试：首连被服务端掐断 → 自动重试 1 次后成功，`RetryCount=1`；
  - 超时：0.4s 超时 + 1 次重试后失败，`LastError=登录超时`；
  - 取消：`Cancel()` → 「已取消」，状态 `Cancelled`，`IsBusy=false`；
  - 配置复原：登录结束后 `AutoReconnect` 恢复原值。
- 合计 **49/49 断言 PASS**，Console 0 error。

**决策边界**
- 重试仅覆盖传输层错误；账号不存在/维护/参数错误等业务错误直接失败，避免无意义重试。
- 登录流程拥有重试节奏，期间关闭传输层自动重连，避免「客户端重连 + 登录重试」双通道重复发送登录 RPC。
- 账号长度上限放宽到 128，兼容 SDK 渠道返回的 access token（微信/QQ token 常超过 32 字符）。
- 未引入验证码/服务器列表/排队等产品功能；本次聚焦既有登录链路的状态与容错。

**踩坑记录**
- `LoginService` 与 `SessionKeeper` 都监听 `OnConnected`：重试等待期间必须用 `_retryPending` 屏蔽传输层重连回调，否则会重复发送登录请求。
- `HandleConnected` 需用 `_awaitingConnect` 判定本次是否真的在等连接，避免「已连接直接认证」被旧连接事件重复触发。
- 登录时改过 `AutoReconnect` 后必须在 `Cleanup` 恢复快照；否则退出登录/重试失败后会永久改变全局网络行为。
- 取消后未完成的 RPC 仍会在 `NetDispatcher` 超时并回调 `HandleError`，所有网络回调都要先判 `IsBusy`，避免取消后二次结算。
- 测试必须关闭 `PersistSession/ArmSession`，否则会把测试账号（guest10001）写进 PlayerPrefs 并触发 SessionKeeper 改写全局网络配置。

---

### P9-5.9 游戏模块（背包 / 商店 / 任务进度与副本结算接入）

**背景**：P9-3 已有主界面/任务/背包/商店/副本窗口，但除任务外多为 Lua 展示骨架。本任务补齐客户端业务数据层：账号隔离的背包、可购买的商店、带进度与领取门禁的任务，并把副本击杀/通关接入任务事件。

**验收标准**
1. 背包：同物品堆叠（上限 99）、容量 20 格、增删同步事件、按账号持久化。
2. 商店：目录可查询，购买依次校验商品/背包容量/钻石，扣费后入包；入包失败自动退款。
3. 任务：进度 + 目标 + 完成态；仅完成任务可领取，领取记录持久化；副本击杀/通关自动推进对应任务。
4. 副本结算同一轮只结算一次，返回后重进可重新开始。
5. Lua 桥新增背包/商店/任务进度只读与购买接口。
6. 自动化测试置 `Persist=false`，不污染真实存档。

**实现记录（completed）**

- 新增 [BagService.cs](../FMK/Assets/Scripts/GameUI/BagService.cs)：`Capacity=20`、`MaxStack=99`、`Add/Remove/CanAdd/Find/Get`、`OnChanged`、`ResetForAccount`；`dn.bag.<account>` 持久化，物品名 `Uri.EscapeDataString` 转义，`|`/`;` 分隔。
- 新增 [ShopService.cs](../FMK/Assets/Scripts/GameUI/ShopService.cs)：3 件商品（50/120/300 钻）；`ShopBuyResult` + 中文提示；`DiamondSource/SpendDiamond/RefundDiamond` 三委托默认落到 `LoginService`，便于测试与未来改服务器校验。
- [TaskService.cs](../FMK/Assets/Scripts/GameUI/TaskService.cs)：`TaskItem` 增加 `EventKey/Target/Progress/Completed`；`TaskEvents`（login/dungeon_clear/kill）；`ReportProgress` 推进并封顶；`Claim` 增加未完成门禁；新增 `dn.task.progress.<account>`，保留原 `dn.task.claimed.<account>` 兼容旧存档；新增 `Persist` 开关。
- [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)：`EnterMain` 载入背包、`Logout` 清空内存背包；击杀上报 `Kill`、结算上报 `DungeonClear`；`_dungeonSettled` 保证单轮只发一次奖励，`ResetBattleState` 复位。
- [LuaGameBridge.cs](../FMK/Assets/Scripts/GameUI/LuaGameBridge.cs)：新增 `Game_IsTaskCompleted/GetTaskProgress/GetTaskTarget`、`Game_GetBag*/Game_GetShop*/Game_BuyShopItem`。
- 新增 [GameModuleTest.cs](../FMK/Assets/Scripts/GameUI/GameModuleTest.cs)：覆盖堆叠/容量/扣减、购买成功/钻石不足/背包满、任务门禁与进度封顶。

**验证结果**

- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- Play：`[P9-5.9] 游戏模块测试 PASS 53/53`，Console 0 error。
  - 背包：空包、数量 0 拒绝、堆叠 5→8、扣减到 0 移格、满 20 格拒绝新物品、堆叠封顶 99；
  - 商店：越界拒绝、购买扣钻入包、同物品堆叠、钻石不足不扣费不入包、背包满不扣费；
  - 任务：登录任务自动完成、未完成不可领、通关事件完成、领取后不再推进、击杀 2→3 封顶、重复上报不变化、越界提示。

**决策边界**
- 背包/任务为客户端演示数据，真实项目应由服务器校验与下发；商店货币委托是可替换的服务器校验接入点。
- 背包容量按“物品种类”计（同物品聚合），不是格子占用；如需格子背包再引入 slot 概念。
- 任务进度与领取记录分开存 key，避免破坏既有已领取存档；旧账号无需迁移。
- 未改动 Lua 脚本与窗口布局，新增桥接口仅做增量暴露。

**踩坑记录**
- 物品名可能含任意字符，持久化必须转义；直接以 `:`/`|` 拼接会破坏解析。
- 测试若不置 `Persist=false`，会用测试账号写入 `dn.bag.*`/`dn.task.*`，污染真实存档；结束时还要按原 `Persist` 重新 `Reset` 载入真实数据。
- 任务进度若只存已领取 id，重启后会出现“已领取但未完成”的矛盾状态，因此进度必须单独持久化。
- 商店必须先校验背包容量再扣费，否则会出现“扣钱没到货”；入包失败要有退款兜底。
- 副本结算加独立 `_dungeonSettled` 标志，不能只依赖 `_battleActive`（攻击协程与结算帧可能重入）。

---

### P9-5.10 成就模块（事件进度 / 解锁通知 / 领取 / 持久化）

**背景**：P9-5.9 已建立“事件上报 → 进度 → 领取”的业务模型，但缺少跨玩法沉淀的成就系统。本任务复用同一事件模型新增成就数据层，并把登录/副本/击杀/商店购买接入。

**验收标准**
1. 成就具备进度/目标/解锁态/领取态，进度封顶且只增不减。
2. 解锁时触发 `OnUnlocked`（可接 Toast），已领取成就不再推进。
3. 仅已解锁且未领取可领取，奖励真实加钻并持久化。
4. 登录、通关、击杀、商店购买四类事件自动推进对应成就。
5. 按账号持久化进度与领取记录；测试可 `Persist=false` 隔离。
6. Lua 桥增量暴露成就列表/进度/领取。

**实现记录（completed）**

- 新增 [AchievementService.cs](../FMK/Assets/Scripts/GameUI/AchievementService.cs)：`AchievementItem`（Id/Title/Description/EventKey/Target/Progress/Claimed/Unlocked）、4 条成就（登录 1 次 / 通关 1 次 / 击杀 5 个 / 购买 1 次）、`ReportProgress`、`Claim`、`ApplyClaimedRewards`、`OnUnlocked`、`UnlockedCount`。
- `AchievementEvents` 的 `Login/DungeonClear/Kill` 直接引用 `TaskEvents` 常量，`ShopBuy` 独立定义，避免两套事件字符串漂移。
- 持久化：`dn.achievement.progress.<account>` / `dn.achievement.claimed.<account>`，格式与任务一致（`id:progress` / `id`）。
- [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)：`EnterMain` 重置并补记成就奖励；击杀、副本结算分别上报。
- [ShopService.cs](../FMK/Assets/Scripts/GameUI/ShopService.cs)：购买成功后上报 `ShopBuy`。
- [LuaGameBridge.cs](../FMK/Assets/Scripts/GameUI/LuaGameBridge.cs)：新增 `Game_GetAchievementCount/Title/Desc/Progress/Target`、`Game_IsAchievementUnlocked/Claimed`、`Game_ClaimAchievement`。
- 新增 [AchievementModuleTest.cs](../FMK/Assets/Scripts/GameUI/AchievementModuleTest.cs)，并在 [GameModuleTest.cs](../FMK/Assets/Scripts/GameUI/GameModuleTest.cs) 中隔离成就持久化（商店购买会上报成就）。

**验证结果**

- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- Play：`[P9-5.10] 成就模块测试 PASS 32/32`，Console 0 error。
  - 登录成就自动解锁并触发事件；未解锁不可领取；重复领取被拒绝；
  - 通关/击杀/购买事件推进并解锁，进度 5/5 封顶；
  - 全部解锁时 `UnlockedCount=4`、事件 4 次；越界与非法参数安全返回。
- 回归：`[P9-5.9] 游戏模块测试 PASS 53/53`（商店购买新增成就上报后仍全绿）。

**决策边界**
- 成就为客户端演示数据，真实项目应由服务器判定解锁与发奖，客户端只做展示与请求。
- 未新增独立成就窗口；先提供数据层与 Lua 桥，窗口可按 P9-3 的模式增量接。
- 事件键与任务共用，避免同一业务动作需要两处上报不同字符串。
- 已领取成就不再推进进度，减少无意义写盘。

**踩坑记录**
- 商店购买会间接上报成就，任何涉及购买的测试都必须同时把 `AchievementService.Persist` 置 false，否则会写入真实账号存档。
- `Reset()` 内部会上报登录事件并触发 `OnUnlocked`，测试必须“先订阅、后 Reset”才能捕获首个解锁事件。
- 成就进度与领取记录分 key 保存；只存领取 id 会在重启后出现“已领取但进度为 0”的矛盾。
- `const string` 可以引用另一个 `const`，因此事件键复用 `TaskEvents` 不会产生运行时依赖。

---


