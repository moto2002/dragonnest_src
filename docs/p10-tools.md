# P10 工具线：离线资源原生化

> 目标：把 python 离线导出的运行时 JSON 资源（.omodel/.oanim/.ofx）转成 Unity 可编辑原生资产，双轨并存——运行时 JSON 链（OriginalResLoader，P9-4.14 起 423 项测试覆盖）不动。

## 任务表

| 任务 | 内容 | 规模 | 依赖 | 状态 | 备注 |
|------|------|------|------|------|------|
| P10-1 | .omodel → Unity 原生 prefab（贴图 PNG + Mesh asset + .mat + 骨骼层级 + SMR） | medium | - | completed | 16/16 模型导入成功 |
| P10-2 | .oanim → AnimationClip 原生资产（骨骼轨道曲线 + AnimatorController 可预览） | medium | P10-1 | completed | 697/919 导入（222 个 Main_Camera_* 非角色 rig 跳过） |
| P10-3 | .ofx → FX prefab 原生化（序列帧/粒子结构） | large | P10-1 | completed | 1689 个 FX：836 导入（含 210 带材质动画 clip），853 空壳跳过 |
| P10-4 | 原生资源接入副本（可选：模型/FX 换 prefab 实例化） | small | P10-2/P10-3 | completed | 默认关闭；开启后战斗优先用原生 prefab，失败回退 JSON 链 |
| P10-5 | 原生骨骼动画接管（Animator + AnimationClip）+ 进包资源清单 | medium | P10-2/P10-4 | completed | 默认跟随 P10-4 开关；玩家/敌人动画优先原生，失败回退 JSON 轨道 |

## P10-1 .omodel → Unity 原生 prefab（completed）

**实现记录（completed）**（[OriginalModelImporter.cs](../FMK/Assets/Editor/OriginalRes/OriginalModelImporter.cs)）

- 菜单：`Tools/OriginalRes/Import All Models`（全量 16 个）+ `Import Single Model`（选中 .omodel.json 或默认 goblin）；
- 输出 `Assets/Generated/OriginalRes/<模型名>/`：`textures/*.png`（原文件复制走 Unity 导入管线）+ `meshes/*.asset`（复用运行时 `OriginalResLoader.BuildMesh`）+ `mats/*.mat`（Standard，引用导入贴图）+ `<模型名>.prefab`（两遍建树骨骼层级 + OriginalBonePath 标记 + SkinnedMeshRenderer/MeshRenderer）；
- 运行时 JSON 链零改动。

**验证证据**：
- 编译 0 error；ImportAll：`全量导入完成 ok=16 fail=0`（goblin 6/hopgoblin 2/koboldarcher/koboldwarrior/orc/玩家 6 职业）；
- prefab 结构抽查（monster_goblin_green）：SMR bones=25 / verts=589 / bindposes=25，与运行时链一致；mesh/mat/tex 全为资产引用（可编辑）；
- 回归：P9-4.14 423/423 + P9-5.9 53/53 + P9-6.2 43/43（运行时链不受影响）。

## P10-2 .oanim → AnimationClip（completed）

**实现记录（completed）**（[OriginalAnimImporter.cs](../FMK/Assets/Editor/OriginalRes/OriginalAnimImporter.cs)）

- 菜单：`Tools/OriginalRes/Import All Anims` + `Import Single Anim`；全量导入先清理上次 `anims/` 与 `.controller`，保证幂等；
- **rig 归属自动解析**：用动画轨道路径（TOS 路径）与各模型 prefab 的骨骼路径集合算命中率，≥0.8 才归属；亲和度优先「clip 名完整包含模型名」，其次公共前缀，仍平票按模型名序数（同 rig 家族如 6 个 goblin 变体统一落到确定性代表模型，避免 6 份重复资产）；
- **轨道转曲线**：a=1→`m_LocalPosition` 3 条、a=2→`m_LocalRotation` 4 条（按时间并集采样 + 归一化 + 符号连续，防分量翻转自旋）、a=3→`m_LocalScale` 3 条；全部线性切线，与运行时通道线性采样一致；常值通道用单关键帧（避免把时长撑到 1s）；
- **绑定路径**由 prefab 层级反查得出（TOS 路径 → 层级路径），空路径绑定根；
- 输出：`<模型>/anims/<clip>.anim` + `<模型>/<模型>.controller`（每个 clip 一个状态，可直接拖到 prefab 预览）。

**验证证据**：
- 编译 0 error（仅 nullable 提示级 warning）；ImportAll：`anim=697 skip=222 fail=0`（skip 全为 `Main_Camera_*` 摄像机动画，无对应角色 prefab）；
- 结构与数值抽查：
  - `Monster_goblin_idle` curves=260（pos 78/rot 104/scale 78，对应运行时 78 轨）、时长 0.667 = 运行时 0.667、wrap=Loop；
  - `Player_warrior_attack_A1` curves=290、时长 1.167 = 运行时、wrap=ClampForever；
- **保真对比**（原生 clip 采样 vs 运行时 `OriginalAnimPlayer` 采样同一骨骼）：goblin 4 个时间点 rotDot=1.0000 / posDelta=0.00000；玩家 31 骨 × 3 个时间点 minRotDot=1.0000 / maxPosDelta=0.00000；
- 回归：P9-4.14 423/423 + P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

## P10-3 .ofx → FX prefab 原生化（completed）

**实现记录（completed）**（[OriginalFxImporter.cs](../FMK/Assets/Editor/OriginalRes/OriginalFxImporter.cs)）

- 菜单：`Tools/OriginalRes/Import All FX` + `Import Single FX`（选中 .ofx.json 或默认 koboldwarrior_att）；
- 输出 `Assets/Generated/OriginalRes/FX/`：
  - `textures/*.png`（原版贴图，全局共享只复制一次）；
  - `Shared/Quad.asset`（1×1 单位面片，所有渲染节点共用，必须走资产引用否则 prefab 丢 Mesh）；
  - `Materials/<fx>/<节点>_mat.mat`（每渲染节点独立材质，便于逐节点动画；复用已有资产保证 GUID 稳定）；
  - `Anims/<fx>.anim`（legacy clip：`_MainTex_ST.z/.w` UV 偏移；仅材质有 `_TintColor` 时生成 `_TintColor.a` 透明度）；
  - `Prefabs/<fx>.prefab`（节点层级 + `quad` 面片子物体 + legacy `Animation` 组件）；
- 渲染节点还原运行时语义：AABB 面片（`e`=半宽高、`c[2]`=z 偏移）、材质 shader 映射（add→Particles/Additive、alphatest→Cutout、默认→Alpha Blended）、`_TintColor.a` 取 tint[3]；
- 动画通道按 `p` 分组扁平化（与运行时一致）：`ch[1]`→UV x、`ch[2]`→UV y、`ch[4]`×AlphaBase→alpha；
- 幂等：无可用通道的 FX 不落 clip（避免空资产）；clip 复用并 `ClearCurves` 重设。
- **编辑器预览**（[OriginalFxPreviewWindow.cs](../FMK/Assets/Editor/OriginalRes/OriginalFxPreviewWindow.cs)）：菜单 `Tools/OriginalRes/FX Preview Window`，选中 FX prefab 即可在编辑模式（不进 Play）预览贴图滚动/透明度变化，支持播放/暂停/时间轴。

**关键技术点（踩坑）**：
- **材质曲线绑定类型必须是 `typeof(Material)`（classID 21），属性名不带 `material.` 前缀**。实测 `typeof(MeshRenderer)+"material._TintColor.a"` 在 Unity 2022.3 runtime 完全不生效。
- **曲线必须显式写线性斜率**：手建 `Keyframe` 默认斜率为 0，仅 `SetKeyLeftTangentMode(Linear)` 不会变线性（会缓入缓出），与运行时 `SampleChannel` 线性采样不一致。
- **alpha 需精确 Clamp01**：运行时 `ApplyAt` 对 alpha 夹取，曲线在越界段插入 0/1 穿越键并夹值，保证与运行时逐点等价（UV 不夹取）。
- **先建好 clip 再 `CreateAsset`**：先 `CreateAsset` 再改内存对象不会落盘（同帧资产时序），会得到 legacy=false 的空 clip。
- 新建目录用物理 `Directory.CreateDirectory`（`AssetDatabase.CreateFolder + CreateAsset` 同帧解析为 null）。
- **编辑期材质预览必须调 `AnimationMode.InitializePropertyModificationForGameObject(go, clip)`**（私有，Animation 窗口内部会调）：只调 `SampleAnimationClip` 不会驱动材质属性，预览窗口通过反射补齐此步。
- **alpha 仅绑定 `_TintColor`**：运行时 `ApplyAt` 只对 `_TintColor` 应用 alpha，无该属性的材质（如 `Unlit/Transparent Cutout`）不生成 alpha 曲线，避免绑定不存在的属性。

**验证证据**：
- 编译 0 error；ImportAll：`ok=836 skip=853（空壳）fail=0`，产物 prefabs=836 / anims=210 / mats=1405 / textures=237；
- **动画覆盖与运行时对齐**：`runtimeAnimatable`（渲染节点命中通道且 ch≥5）统计 = 210，与生成 clip 数完全一致；210/210 clip 均 legacy 且非空；
- **逐点保真对比**（原生 clip 采样 vs `OriginalResLoader.SampleChannel` × AlphaBase）：全库 210 FX / 474 渲染节点 / 9 个时间点 = **4266 次比较，0 不一致**，maxA=0.000000、maxZ=0.000001、maxW=0.000002；alpha 曲线与 `_TintColor` 门控一致（缺曲线 0 / 多曲线 0）；
- **编辑器预览（非 Play，正确配方）**：210 FX × 3 时间点 = **1422 次比较，0 不一致，maxErr=0.000001**（`InitializePropertyModificationForGameObject` + AnimationMode 采样真正写入材质）；
- **Play 运行时抽查**：8 个 FX × 独立材质实例 × 3 个时间点 = 75 次比较，**0 不一致，maxErr=0.000000**（Animation 组件真正驱动渲染器材质）；
- 回归：P9-4.14 423/423 + P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

## P10-4 原生资源接入副本（completed）

**实现记录（completed）**（[NativeResProvider.cs](../FMK/Assets/Scripts/Framework/OriginalRes/NativeResProvider.cs)）

- 开关：`NativeResProvider.Enabled`（PlayerPrefs 持久化，**默认关闭**）；菜单 `Tools/OriginalRes/Toggle Native Res In Battle` 切换，改变后需重进战斗生效；
- 接线点（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs) 共 4 处，均「原生优先 → 失败回退 JSON 链」）：
  1. 玩家模型：`NativeResProvider.TryBuildModel` → 失败 `OriginalResLoader.BuildModel`；
  2. 敌人模型：同上（Elite/普通共用）；
  3. 技能 FX 模板：`TryBuildFx` → 失败 `OriginalFxPlayer.Build`；
  4. 敌人受击 FX 模板：同上；
- 原生模型 prefab 保留 `OriginalBonePath`（TOS 路径）标记，因此战斗中的骨骼动画仍由运行时 `OriginalAnimPlayer`（JSON 轨道）驱动，与原生网格/骨骼无缝配合；
- 原生 FX prefab 自带 legacy `Animation`，FxService 模板池复用时 `SetActive` 即自动播放；
- 打包加载：P10-4 阶段原生资产位于 `Assets/Generated`，仅编辑器（含 Play）可加载；**P10-5 已补 `Assets/Resources/NativeResManifest.asset` 进包清单**，运行时 `Resources.Load` 取引用即可，见下节。

**验证证据**：
- 编译 0 error；`NativeResIntegrationTest`（[NativeResIntegrationTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/NativeResIntegrationTest.cs)）Play 运行 **PASS 13/13**：
  - 原生模型实例化、SMR 25 骨、`OriginalBonePath` 28 个、`OriginalAnimPlayer` 绑定 idle 并驱动 15/25 骨变化（与运行时 BuildModel 一致）；
  - 原生 FX 实例化、含 legacy `Animation`+clip、含材质；关闭开关后模型/FX 均返回 null；
- 回归（默认关闭，运行时链不受影响）：P9-4.14 423/423 + P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

## P10-5 原生骨骼动画接管 + 进包资源清单（completed）

**实现记录（completed）**

- **动画导入修正**（[OriginalAnimImporter.cs](../FMK/Assets/Editor/OriginalRes/OriginalAnimImporter.cs)）：
  - 每个 clip 写 `AnimationClipSettings.loopTime = .oanim.loop`（Animator 的循环只认 loopTime，`wrapMode` 仅对 legacy Animation 生效）；
  - rig 归属 tie-break 改为「同命中率优先已分配 clip 更多的 rig，再按模型名序数」→ 同 rig 家族（goblin / hopgoblin 变体）的全部 clip 落到**同一个代表控制器**，避免 `Monster_goblin_run` 因名字前缀漂移到 `monster_goblin_red` 导致黑控制器缺状态；清理覆盖所有模型目录，幂等。
- **动画抽象**（[IXClipAnimPlayer.cs](../FMK/Assets/Scripts/Framework/OriginalRes/IXClipAnimPlayer.cs)）：`IsPlaying/Speed/Duration/HasClip/Play(clip,loop,speed)/PlayAt/SetSpeed/Stop`；`OriginalAnimPlayer`（JSON 轨道）实现之；`OriginalAnimPlayerAdapter` 改为面向该接口（`HasClip/PlayAt/Duration`），两种实现可互换。
- **原生播放器**（[NativeClipAnimPlayer.cs](../FMK/Assets/Scripts/Framework/OriginalRes/NativeClipAnimPlayer.cs)）：Animator + P10-2 的 AnimationClip 播放骨骼；状态名==clip 名；`IsPlaying` 以 `AnimatorStateInfo.loop/normalizedTime` 判定非循环结束。
- **控制器解析**（[NativeResProvider.cs](../FMK/Assets/Scripts/Framework/OriginalRes/NativeResProvider.cs)）：`GetController(模型)` = 自身 `<模型>.controller`；否则按 **TOS 骨骼路径集合命中率** 找同 rig 代表（goblin 变体→black、hopgoblin green→black）；`CreateClipPlayer(模型, root)` 挂 Animator + NativeClipAnimPlayer。
- **战斗接线**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：玩家 `_playerOriginalAnim` 与敌人 `_enemyAnims` 改为 `IXClipAnimPlayer`；开启时原生优先、失败回退 `OriginalAnimPlayer`（JSON）；`_enemyAnims` 始终按目标索引占位，修正原先播放失败导致索引错位的隐患；玩家状态/受击链的 warrior 命名经 `MapPlayerAnimClip` 转成**本职业真版 clip**（idle/run 命名不统一，单独映射）。
- **进包管线**（[NativeResManifest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/NativeResManifest.cs)）：菜单 `Tools/OriginalRes/Build Native Res Manifest` 扫描 Generated，生成 `Assets/Resources/NativeResManifest.asset`（模型 prefab/控制器/FX prefab 直接引用）；编辑器仍走 AssetDatabase，打包运行时 `Resources.Load` 索引。

**关键技术点（踩坑）**：
- **Animator 无 Avatar 也能播放**：泛型 clip 按层级路径绑定，实测无 Avatar 时 `Animator.Play` 正常驱动骨骼；不需要 `AvatarBuilder`。
- **循环必须写 `loopTime`**：只设 `clip.wrapMode=Loop` 时 Animator 状态 `loop=false`、播完停在末帧；修正后 idle/run 状态 `loop=true`，attack/dead 为非循环。
- **玩家各职业骨骼层级名不同**（`Bip01_zhanshi` / `Bip01_archer` / `Bip01_sorceress` / `Bip01_cleric`），JSON 链靠 TOS 路径同构可复用 warrior clip，但原生 clip 按层级名绑定 → 必须用**本职业控制器 + 职业 clip 名**；共享 warrior 控制器对各职业只命中 0 骨，已废弃。
- **敌人同 rig 变体**（goblin/hopgoblin）靠 TOS 路径命中率复用代表控制器，武器/根节点命名差异只丢对应轨道。

**验证证据**：
- 编译 0 error（含游戏脚本与编辑器脚本）；
- 重跑 `Import All Anims`：`anim=697 skip=222 fail=0`；`Monster_goblin_idle` 的 `m_LoopTime=1`、`Monster_goblin_attack` 的 `m_LoopTime=0`；goblin 黑控制器 33 状态（含 `Monster_goblin_run`），red/green 目录不再持有 anim/controller；
- `Build Native Res Manifest`：`models=16（含控制器 16） fx=836`；解析抽查：goblin_green→monster_goblin_black、hopgoblin_green→monster_hopgoblin_black、orc/kobold→自身、四个战斗职业→自身控制器；
- **原生骨骼实测**（编辑器 `Animator.Update`）：goblin 15/25 骨变化、hopgoblin 27/34、warrior 26/34、archer 27/34、sorceress 38/47、cleric 41/52；idle `loop=true`、attack `loop=false`；
- `NativeResIntegrationTest`（Play）**PASS 32/32**：涵盖原生模型/FX、原生 Animator 骨骼变化与循环、玩家职业控制器与受击链、Resources 清单（16 模型全含控制器 / 836 FX）、关闭后回退 null；
- 回归（默认关闭，运行时链不受影响）：P9-4.14 423/423 + P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**遗留**：
- 原生资产默认开关仍关闭（`NativeResProvider.Enabled`，菜单切换后需重进战斗）；每次重跑模型/动画/FX 导入后需重新执行 `Build Native Res Manifest` 以刷新进包引用；
- 预览用的 `<模型>.controller` 与运行时控制器同源；非代表变体目录不再生成控制器，由 TOS 路径解析复用代表控制器。
