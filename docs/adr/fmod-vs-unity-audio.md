# ADR：FMOD 接入决策（冻结 Unity AudioSource 方案）

- 状态：已采纳（P9-5.1，2026-11-24）
- 日期：2026-11-24
- 关联任务：P9-5.1（本 ADR）、P9-5.5（bundle 加密/过场）、后续音频表现扩展

## 背景

- 原版（反编译 src/）音频链路基于 **FMOD Studio**：`FMOD` 162 文件 + `FMOD.Studio` 52 文件，覆盖 Event/Bank/Bus/Snapshot/参数/3D 衰减/遮挡。
- FMK 当前工程 **不含 FMOD 插件、FMOD native 库、Bank 资产或 .bank 构建管线**；反编译产物只有托管调用方，没有可复用的 FMOD 运行时。
- 框架已按原版接口语义预留抽象：
  - `IXFmodBus`（SetBusVolume / SetMainVolume / SetBGMVolume / SetSFXVolume / PlayOneShot / StartEvent / StopEvent）
  - `IXFmod`（StartEvent / Play / Stop / IsPlaying / Update3DAttributes / PlayOneShot）
  - 已有实现 `Framework/Audio/AudioService.cs`，基于 Unity `AudioSource`，`Bootstrap` 已注册进 `InterfaceRegistry`。
- 工程已收敛到 **IL2CPP + HybridCLR** 热更链路，对“新增 native 插件”高度敏感（`link.xml`、AOT 元数据、各平台 .so/.a/.dll 均需重做）。

## 备选方案

| 方案 | 内容 | 优点 | 缺点 |
|---|---|---|---|
| A | 接入 FMOD Studio | 与原版 Event/Bank/Bus/Snapshot/参数体系完全对齐；专业音频表现上限高 | 需引入 SDK + 各平台 native 库 + `.bank` 构建管线 + 授权；IL2CPP/HybridCLR 需重新验证 AOT 与链接；工程内无任何现成 Bank/Event 资产，接入后无内容可播 |
| B | 冻结 Unity AudioSource 方案 | 纯托管、零 native 依赖；现有 `AudioService` 已覆盖 BGM/SFX/总线/3D；IL2CPP 与 Android 构建链路已验证 | 无 Snapshot、无 Studio 参数、无 occlusion、无 bank 热更；复杂交互音乐需自行编排 |

## 决策

**选 B：冻结 Unity AudioSource 替代方案，本阶段不接入 FMOD。**

理由：
1. 工程内无 FMOD 插件与 Bank 资产，方案 A 需要从零引入 SDK、native 库与音频构建流程，收益无法在本阶段兑现。
2. 项目当前音频需求（BGM 切换、SFX 2D/3D、Master/BGM/SFX 总线）已被 `AudioService` 完整覆盖，且接口保持 `IXFmodBus` 语义，后续替换实现不影响业务层。
3. IL2CPP + HybridCLR 刚完成验证，方案 A 会重新引入多平台 native 依赖与 AOT 风险，与当前“先稳定框架链路”的目标冲突。

## 实现与降级约定

- **BGM**：`StartBgm/StopBgm` 单实例循环；同名重复起播幂等；切换时先停旧再挂新 clip。
- **SFX**：预建 8 声道池；`PlayOneShot` 支持 3D 世界坐标（`spatialBlend=1`），`PlayOneShot2D` 为 2D；池满轮转覆盖最早声道。
- **持续 3D 音源**：`PlayLoop3D` 创建独立 AudioSource 并每帧跟随目标，`AudioLoopHandle` 可单独停止。
- **总线**：Master / BGM / SFX 三路；`SetBusVolume` 与 `SetMasterVolume/SetBGMVolume/SetSFXVolume` 双向同步，`GetBusVolume` 可查询；未知总线只记录不报错。
- **缺失降级（对应 FMOD bank 缺失场景）**：clip/key 找不到时输出警告并返回 false/null，不抛异常、不影响启动与其他系统。
- **Snapshot 替代**：本阶段不提供 Snapshot；需要“整体音量预设”时由业务组合调用三路总线实现（如压低 BGM、静音 SFX）。

## 后果

- `XVersionData.FMOD` 元包列表保留但不消费（与 `gap-analysis` 记录一致），不阻塞热更链路。
- 无 occlusion / Studio 参数 / 交互音乐分段；若后续产品明确需要，再按本 ADR 的“重审条件”重新评估方案 A。
- `IXFmod` 目前无运行时实现（仅接口保留），业务统一走 `IXFmodBus`；如需要多实例音效控制再补实现。

## 重审条件

满足任一条件时重新评估接入 FMOD：
1. 项目获得正式音频资源与 `.bank` 构建管线，且需要 Snapshot / Studio 参数 / 遮挡等能力；
2. 需要 bank 级热更与资源分包，且 Unity AudioSource + AssetBundle 方案无法满足；
3. 音频团队明确要求使用 FMOD 工程协作。

## 验证

- Play 自测：`NewFramework.Audio.AudioServiceTest.RunAll()`，覆盖 BGM 起播/切换/停止、Master×BGM 联动、总线同步、3D/2D SFX 定位、持续 3D 音源、缺失资源降级、Init 幂等。
- 平台：本方案不新增 native 插件，Android/IL2CPP 构建链路与既有产物一致；后续 APK 复验按发布流程执行。
