# 敌人 AI 系统设计（S2：感知/状态机/技能决策/群体协作）

- 日期：2026-11-28
- 状态：设计待评审
- 范围：子项目 2「敌人 AI」的 S2 边界
- 关联：P9-4.6~P9-4.32 敌人战斗表现、P9-4.42 技能脚本解析、P9-4.76 精英怪、S1 职业技能设计

## 1. 背景与目标

当前副本敌人没有决策层，行为是一条隐式循环：`追到射程 → 按固定间隔普攻 → 攻击池顺序轮换`。
逻辑集中在 [GameUIFlow.TickEnemyAttacks](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs#L1665-L1891)，
状态由 8+ 个布尔/队列散射维护（攻击动画待机、run 待机、受击链、浮空链、恢复链、死亡标记），
技能只有硬编码的 `EnemyFamily.AttackPool` 与精英固定技能，`XSkillData` 只用来取 `resultAt` 做延迟结算。

S2 目标：

1. 引入独立**敌人决策层**（纯 C#、固定步长可单测），把隐式循环收敛为显式状态机。
2. 敌人技能**数据驱动**：编译 `skillpackage/monster_*` 为家族技能池，按距离/冷却/权重选择。
3. 仇恨参与选目标（`XEnmityRuntime` 从"只累计"变为"驱动 CurrentTarget"）。
4. 群体协作：攻击令牌错峰（默认同时 2 人）、近战包夹角、远程保持射程。
5. 表现层（动画/音效/FX/血条/击杀链）保持现状，只替换决策与移动/出手入口。

非目标（留给其它子项目或后续）：

- 不改玩家侧、不改伤害公式与数值曲线（归子项目 3「数值成长」）。
- 不新增模型/动画/美术资源。
- 不执行召唤、Buff、被动、传送类怪物技能（编译时过滤）。
- 不做寻路/避障（沿用直线移动 + 分离）。
- 不做 1:1 原版行为树复刻（原版 BD 树资源未随 APK 导出）。

## 2. 已确认决策

| 编号 | 决策项 | 结论 |
|---|---|---|
| D1 | 决策层选型 | **方案 C**：纯 C# `XEnemyBrain` 打底；接口预留 BD 适配，后续可选接入 |
| D2 | 敌人技能口径 | 编译 5 家族（含 broo 精英技）全部**可用** monster_* 技能：有判定帧 + clip 存在 + 过滤名单 |
| D3 | 群体规模 | 引入攻击令牌，默认**同时 2 人**出手；可配置 |
| D4 | 改动边界 | 保留 GameUIFlow 表现代码，仅替换决策/移动/出手入口；保留旧路径回退开关 |

## 3. 架构总览

```text
原版数据                                  决策层（S2 新增）                      宿主（复用/微调）
textassets/skillpackage/monster_*.txt ─► XEnemySkillLibrary ─┐
  (1864 条，按家族分组/过滤/懒编译)        (技能条目+缓存)     │
                                                            ▼
                         XEnemyGroupDirector ──► XEnemyBrain（每敌人一个）
                         (攻击令牌/站位环/错峰)      (Idle→Alert→Chase→Cast→Stagger→Dead)
                                                            │ 意图/事件
                                                            ▼
                         GameUIFlow（执行器）：移动+分离、转向、动画、FX/音效、伤害结算、HUD
                                                            │
                                                            ▼
                         XCombatSystem / XHitReaction / XSuperArmor / XEnmity / HUD（不变）
```

职责边界：

- `XEnemySkillLibrary`：只做数据（扫描/过滤/编译/缓存/查询），不认识场景。
- `XEnemyBrain`：只做决策（感知判定、状态迁移、技能选择、时序推进），通过事件/意图输出，不操作 GameObject。
- `XEnemyGroupDirector`：只做群体协调（令牌、站位槽、出手错峰），不直接动实体。
- `GameUIFlow`：唯一的执行者与表现编排者，负责把意图落到 `XCombatEntity.Position` / Transform / 动画 / 伤害。
- 既有 `XEnemyAttackDriver` 保留：旧路径与 `EnemyCombatTest` 继续使用，S2 不删除。

## 4. 数据层：`XEnemySkillLibrary`

文件：`FMK/Assets/Scripts/Framework/Combat/Enemy/XEnemySkillLibrary.cs`（`NewFramework.Combat`）

### 4.1 扫描与家族分组

1. `Init()` 扫描 `StreamingAssets/OriginalRes/textassets/skillpackage/**/monster_*.txt` 建索引（复用 `SkillDataLoader.Init` 的目录索引）。
2. 家族键 = 文件名第二段（`monster_` 之后到下一个 `_`）：`monster_koboldwarrior_attack` → `koboldwarrior`。
3. 按家族键分组，组内按 `SkillId` 稳定排序。

### 4.2 过滤规则（D2）

条目录入需同时满足：

| 条件 | 说明 |
|---|---|
| `SkillDataLoader.Load(id) != null` | 解析成功 |
| `raw.resultAt > 0` | 有判定帧（纯表现/增益/召唤技能排除） |
| `!string.IsNullOrEmpty(raw.clip) && OriginalResLoader.AnimExists(raw.clip)` | 动画已导出 |
| `raw.resultRange > 0` | 有判定距离 |
| 名称不在排除名单 | 见下 |

排除名单（包含即排除）：

```text
_start  _loop  _end  _end2  _change  _preview  _greatadventure  _firstchapter
_heianshendian  _nest  _opposer  _summon  _expression  _nanmu  _weak_start
_immortal  _teleport  _buff  _recovery  _mobunit  _victory  _run  _stand  _idle
_elite  _boss
```

`_elite/_boss` 变体留给精英 `EliteSkill` 显式指定，不进入普通家族技能池。

同一家族内按 `clip` 去重（多脚本复用同一动画时保留 `SkillId` 较小者）。

### 4.3 编译映射 `monster 脚本 → XSkillData`

复用 S1 的编译思路（`SkillLibrary.BuildSingle`），不新增运行时类型：

| 原版字段 | 编译结果 |
|---|---|
| `Time` | 总时长（缺省 0.6s） |
| `Result.At` | `WindUp`（命中帧），`Active` 固定 0.08s |
| `Time - Result.At - Active` | `Recovery`（最小 0.05s） |
| `Result.Range` | `XSkillSegment.Range`、条目 `Range` |
| `Result.Loop/Cycle/Loop_Count` | 多段判定（保留在 `Raw`，S2 首版按单段结算，见第 12 节） |
| `CoolDown` | 条目冷却（<=0 时默认 3s） |
| `StrickenMask / CanReplacedby / Rotate_* / CanCancelAt` | `XSkillLogicalData`（复用 `BuildLogical`） |
| `TypeToken` | `XSkillType` |
| `ClipName` 末段 | 段动画 clip / 条目 `Clip` |

条目结构：

```csharp
public enum XEnemySkillKind { Melee, Dash, Ranged, Warning }

public sealed class XEnemySkillEntry
{
    public string SkillId;
    public string FamilyKey;
    public string Clip;
    public XEnemySkillKind Kind;
    public float Range;          // 判定距离
    public float CoolDown;       // 冷却秒
    public float Weight;         // 选择权重（默认 1）
    public float DamageRate = 1; // 宿主可覆盖（沿用 EnemyFamily.AttackRates）
    public XSkillData Data;      // 编译结果
    public SkillDataLoader.XSkillData Raw;
}
```

分类规则：

- `SkillId` 含 `dashattack` → `Dash`。
- 远程家族（`koboldarcher`）或名字含 `throwboom/ball/fireball/arrow/shot/lightning/ice` → `Ranged`。
- `Raw.warningAt > 0` → `Warning`（预警前摇，结算在 `warningDuration` 后）。
- 其余 → `Melee`。

### 4.4 查询 API

```csharp
public static class XEnemySkillLibrary
{
    public static void Init();                                     // 幂等
    public static IReadOnlyList<XEnemySkillEntry> GetFamilySkills(string familyKey);
    public static bool TryGet(string skillId, out XEnemySkillEntry entry); // 懒编译+缓存
    public static int TotalCount { get; }
}
```

### 4.5 数据基线

脚本条数（实测，2026-11-28）：goblin 28、hopgoblin 22、koboldwarrior 7、koboldarcher 5、orc 38、broo 68。
经 4.2 过滤后的可用数在实现首任务实测并登记（预期每家族 2~8 条）。

## 5. 决策层：`XEnemyBrain`

文件：`FMK/Assets/Scripts/Framework/Combat/Enemy/XEnemyBrain.cs`（纯 C#）

### 5.1 状态机

```csharp
public enum XEnemyBrainState { Idle, Alert, Chase, Cast, Stagger, Dead }
```

| 状态 | 进入条件 | 行为 | 退出 |
|---|---|---|---|
| `Idle` | 无目标 | 原地待机/面向 | 目标进入 `DetectRadius` → `Alert` |
| `Alert` | 首次发现目标 | 面向目标，等待 `AlertDelay`（默认 0.35s） | 到时 → `Chase`；目标离开 `LoseRadius` → `Idle` |
| `Chase` | 有目标且不在射程 | 向站位点移动（见 5.4） | 进入 PreferredRange → `Cast`；超出 `LoseRadius` 且持续 `LoseDelay`（3s）→ `Idle` |
| `Cast` | 在射程且选到可用技能 | 推进 `XSkillStateMachine`；命中帧抛 `OnHit` | 技能结束 → `Chase`/`Cast`；受击 → `Stagger` |
| `Stagger` | `XHitReaction.IsStaggered` | 不移动、不出手；打断施法 | 硬直结束 → `Chase` |
| `Dead` | `entity.IsDead` | 释放令牌、停止一切 | — |

状态迁移统一走 `OnStateChanged(brain, state)` 事件，宿主可据此改动画。

### 5.2 API

```csharp
public sealed class XEnemyBrain
{
    public XEnemyBrain(XCombatEntity self, IReadOnlyList<XEnemySkillEntry> skills,
                       EnemyBrainConfig config, Func<float> random01);

    public XEnemyBrainState State { get; }
    public XCombatEntity Target { get; }
    public XSkillStateMachine Machine { get; }      // 当前施法（空闲为 null）
    public XEnemySkillEntry CurrentSkill { get; }

    // 意图（每次 Tick 后读取，宿主执行）
    public bool MoveRequested { get; }
    public Vector3 MoveDir { get; }
    public float MoveSpeed { get; }
    public bool FaceRequested { get; }
    public Vector3 FaceDir { get; }

    // 事件
    public event Action<XEnemyBrain, XEnemySkillEntry> OnCastStarted;
    public event Action<XEnemyBrain, XEnemySkillEntry, XSkillSegment> OnHit;
    public event Action<XEnemyBrain, XEnemySkillEntry, float> OnWarning;  // 延迟秒
    public event Action<XEnemyBrain, XEnemyBrainState> OnStateChanged;

    public void Tick(float deltaTime, XCombatEntity target, bool staggered, bool externalBusy);
    public void SetAttackToken(bool granted);
    public void CancelCast(bool startCooldown);
}
```

`EnemyBrainConfig`：

```csharp
public struct EnemyBrainConfig
{
    public float DetectRadius;    // 默认 8
    public float LoseRadius;      // 默认 14
    public float LoseDelay;       // 默认 3
    public float AlertDelay;      // 默认 0.35
    public float PreferredRange;  // 家族攻击距离（远程 7 / 近战 2.5）
    public float MinCastRange;    // 远程近身脱离阈值（默认 PreferredRange*0.6）
    public float MoveSpeed;       // 默认 1.6
    public float MinAttackGap;    // 两次出手最小间隔（默认 0.4）
}
```

### 5.3 技能选择

按顺序过滤技能槽（上限 6：`PreferredSkills` + 最多 2 条高权重扩展）：

1. 冷却中（`Machine.IsCoolingDown`）→ 跳过。
2. 距离不满足：`dist > entry.Range + target.Radius` → 跳过；`Ranged` 且 `dist < MinCastRange` → 跳过（先脱离）。
3. `Warning` 技能仅精英/BOSS 家族启用。
4. 剩余技能按权重用 `random01` 做**累加轮盘**选择（确定性可测），相同权重按 `SkillId` 排序稳定。

选不到技能：若最近可用技能的 `Range` 大于当前距离 → 继续 `Chase` 靠近。

### 5.4 移动与站位

- 追击目标点 = `target.Position + slotOffset`（`slotOffset` 由群体层分配，见 6.3）。
- 近战：目标点半径 `PreferredRange * 0.85`；远程：半径 `PreferredRange * 0.9`，且 `dist < MinCastRange` 时向反方向后撤。
- 到位后停止移动、面向目标；`MoveRequested=false` 时宿主回待机动画。
- 位移与分离由宿主执行；brain 不写 `entity.Position`。

### 5.5 施法时序

- 每槽一个 `XSkillStateMachine`（懒创建），每帧 `Tick` 推进全部槽（冷却在空闲时也走）。
- `TryCast` 成功后：`OnCastStarted` → 宿主播动画/FX/音效；`OnHit` → 宿主 `XCombatSystem.Resolve(enemy, target, segment.DamageRate)`。
- `Warning` 技能：入 `Cast` 时先抛 `OnWarning(entry, warningDuration)`，宿主播预警 FX 并延迟结算；预警期间被打断则取消。
- 多段（`Result.Loop`）：S2 首版只结算首段，`Raw` 保留完整数据，多段归后续增强（见 12 节）。
- 普攻间隔：`MinAttackGap` 由 brain 内部计时，避免同一敌人连续两段技能零间隔。

### 5.6 受击与死亡

- `staggered=true`（宿主的 `XHitReaction.IsStaggered`）→ 进入 `Stagger`：
  - 当前施法按 `Logical.StrickenMask` 处理（`Cease` → `CancelCast(true)` 进冷却；其余不打断）。
  - 释放攻击令牌。
- `externalBusy=true`（浮空链/受击待机/恢复链播放中）→ 冻结决策与移动，不改变状态。
  注意：攻击动画播放**不算** `externalBusy`（施法时序由 brain 自己推进）。
- `entity.IsDead` → `Dead`：取消施法、释放令牌、清空目标。

## 6. 群体层：`XEnemyGroupDirector`

文件：`FMK/Assets/Scripts/Framework/Combat/Enemy/XEnemyGroupDirector.cs`（纯 C#）

### 6.1 攻击令牌（D3）

```csharp
public sealed class XEnemyGroupDirector
{
    public int MaxConcurrentAttackers = 2;
    public float MinStartGap = 0.3f;          // 两次出手开始的最小时间差

    public void Register(XEnemyBrain brain);
    public void Unregister(XEnemyBrain brain);
    public void Tick(float deltaTime);         // 统一发放/回收令牌
    public bool HasToken(XEnemyBrain brain);
    public Vector3 GetSlotOffset(XEnemyBrain brain);
}
```

发放规则：

1. 每帧按"距离目标由近到远"排序请求出手的 brain。
2. 令牌数 ≤ `MaxConcurrentAttackers`，且距上次发放 ≥ `MinStartGap` 才发放。
   请求来自上一帧（最多 1 帧延迟），避免同帧"请求→发放→施法"耦合。
3. 施法结束、进入 `Stagger`/`Dead`、脱战立即回收。
4. 未获令牌的 brain 只做 `Chase`（围绕站位点），不施法。

### 6.2 站位槽

- 近战：以玩家为圆心、半径 `PreferredRange*0.85` 的圆均分；角度 = `2π * slotIndex / meleeCount`，避免全部挤在正面。
- 远程：半径 `PreferredRange*0.9`，槽位偏后方（+90° 偏移），与近战错开。
- 槽位在注册/死亡/脱战时重排；无槽位时退回默认追击点（玩家正前方）。

### 6.3 与仇恨的关系

- 选目标由宿主提供（7.3），群体层不参与仇恨计算。
- `Fightgroup` 仅用于令牌分组：同组共享出手预算，不同组独立（当前副本单组）。

## 7. 执行层接线：`GameUIFlow`

### 7.1 开关与回退

- 新增 `private bool _enemyBrainEnabled;`
- 初始化：`XEnemySkillLibrary.Init()` 成功且当前家族有可用技能 → `true`；否则 `false`。
- `true` 时走新决策路径；`false` 时逐字保留现有 `UpdateEnemyChase + driver.Tick` 旧路径（回归兜底）。

### 7.2 创建（`CreateCombatEntities`）

- 新增字段：
  - `XEnemyBrain[] _enemyBrains;`
  - `XEnemyGroupDirector _enemyDirector;`
- 每个敌人构建技能槽：
  - `PreferredSkills`：沿用家族 `AttackPool`（无则用 `Attack` 脚本名）。
  - 扩展：从 `XEnemySkillLibrary.GetFamilySkills(familyKey)` 取权重最高且未入选的 2 条。
  - 伤害倍率：`PreferredSkills[k]` 映射 `EnemyFamily.AttackRates[k]`（沿用 P9-4.29）。
  - 精英：仅 `EliteSkill` + 普攻，且 `Warning` 技能启用。
- 旧 `_enemyDrivers` 仍创建（回退用），新路径下不 `Tick`。

### 7.3 目标解析

`ResolveEnemyTarget(i)`：

1. `_enemyEnmities[i].CurrentTarget` 存活且在 `LoseRadius` 内 → 用它。
2. 否则 `_playerEntity` 存活且在 `DetectRadius` 内 → 用它。
3. 否则 `null`。

战斗开始时对每个敌人 `AddThreat(_playerEntity, InitEnmity)`，保证 `CurrentTarget` 从第一帧可用。

### 7.4 每帧流程（`TickEnemyAttacks`）

保持现有 Buff/超甲/仇恨/受击/死亡/浮空/恢复链逻辑不动，仅在"敌人循环"内部替换：

```text
for each enemy i:
  跳过死亡/浮空（现有分支提前 continue）
  反应 Tick → staggered
  externalBusy = 浮空链非空 || 受击动画待机 || 恢复链非空（不含攻击动画）
  director.Tick 在本循环前统一调用一次
  brain.Tick(dt, ResolveEnemyTarget(i), staggered, externalBusy)
  应用意图：
    MoveRequested → enemy.Position += MoveDir*MoveSpeed*dt（再跑现有分离）
    FaceRequested → transform.rotation
    run/idle 动画切换（复用 _enemyRunPending 逻辑）
  事件：
    OnCastStarted → PlayEnemyAttackAnim(i, entry.Clip)；Dash → _enemyDashes；Ranged → SpawnEnemyArrow
    OnWarning     → 播预警 FX + `_pendingEliteWarnings`（沿用）
    OnHit         → _combatSystem.Resolve(enemy, target, segment.DamageRate)
```

### 7.5 表现保持不变

- 动画：`PlayEnemyAttackAnim` / `PlayEnemyHitAnim` / `StartEnemyFlyChain` / `StartEnemyRollChain` / `PlayEnemyDeathAnim` 不改。
- FX/音效：沿用 `PlayEnemyAttackAnim` 内的家族 FX、`AttackPoolFxs` 段级覆盖、家族音效。
- 伤害表现：`HandleDamageResolved` 不改（闪白、超甲、击退、受击音、HUD 全复用）。

## 8. 家族配置扩展

`EnemyFamily` 增加字段（均给默认值，旧行为不变）：

| 字段 | 默认 | 用途 |
|---|---|---|
| `FamilyKey` | 必填 | 关联 `XEnemySkillLibrary` 家族（goblin/hopgoblin/koboldwarrior/koboldarcher/orc） |
| `PreferredSkills` | `AttackPool ?? [Attack]` | 技能槽优先序列 |
| `DetectRadius` | 8 | 发现距离 |
| `LoseRadius` | 14 | 脱战距离 |
| `MoveSpeed` | 1.6 | 家族移速（远程可更慢） |
| `MaxConcurrentAttackers` | 全局 2 | 家族级覆盖（远程可放宽） |

`DungeonEnemyFamilies` 6 条逐一填 `FamilyKey`；精英变体复用 `koboldwarrior`。

## 9. 改动清单

| 文件 | 改动 |
|---|---|
| `Framework/Combat/Enemy/XEnemySkillLibrary.cs` | 新增：monster 技能扫描/过滤/编译/缓存 |
| `Framework/Combat/Enemy/XEnemyBrain.cs` | 新增：状态机 + 感知 + 技能选择 + 时序 |
| `Framework/Combat/Enemy/XEnemyGroupDirector.cs` | 新增：攻击令牌 + 站位槽 |
| `Framework/Combat/Enemy/XEnemyBrainTest.cs` | 新增：纯 C# 决策/群体自测 |
| `GameUI/GameUIFlow.cs` | 接线：开关、创建、目标解析、每帧流程、事件→表现/结算 |
| `Framework/OriginalRes/OriginalResTest.cs` | 技能库数据断言（家族/条目/编译非空） |
| `docs/p9-tasks.md` | S2 任务登记 |

不改：`XEnemyAttackDriver`、`XHitReaction`、`XCombatEntity`、`XCombatSystem`、HUD、技能表现层。

## 10. 测试方案

### 10.1 纯 C# 单测（`XEnemyBrainTest.RunAll()`）

固定步长、注入 `random01`，覆盖：

1. Idle→Alert→Chase 迁移与 `AlertDelay`。
2. Chase 到位停止、面向目标。
3. 射程内选技能并 `TryCast`；`OnCastStarted` 触发一次。
4. 冷却中不重复选同一技能。
5. 超出射程不施法、继续追击。
6. `Stagger` 打断施法并释放令牌；硬直结束回 Chase。
7. `Dead` 后不再移动/施法。
8. 远程 `dist < MinCastRange` 后撤。
9. 令牌上限：3 个 brain 同时请求，仅 2 个获准。
10. 攻击错峰：连续两次发放间隔 ≥ `MinStartGap`。
11. 站位槽角度均分、槽位重排。
12. 权重轮盘确定性（同一随机序列结果稳定）。
13. `OnHit` 段倍率与 `DamageRate` 一致。

### 10.2 数据层（`OriginalResTest` 追加）

- `XEnemySkillLibrary.Init()` 后 `TotalCount > 0`。
- `GetFamilySkills("orc"/"goblin"/"koboldwarrior"/"koboldarcher"/"hopgoblin")` 均非空。
- 每个条目 `Data.Segments.Count > 0`、`Clip` 在 `AnimExists` 为真。

### 10.3 Play 实机（Unity MCP）

- 进副本：3 敌人 → 仅 ≤2 人同时出手；近战分散、远程保持距离。
- 击杀流程与结算不变；无 error 日志。
- 关闭开关走旧路径，行为与当前一致（回归对照）。

### 10.4 回归套件

`OriginalResTest`、`NativeResIntegrationTest`、`XSkillStateMachineTest`、`XSkillRuntimeTest`、`PlayerSkillControllerTest`、`XBattlePresentationTest`、`CoreCombatTest`、`EnemyCombatTest`。

## 11. 验收标准

1. 编译 0 error；新增测试全绿；10.4 全部套件无回归。
2. 敌人行为显式状态化，`TickEnemyAttacks` 中不再有"追/打"内联判断（仅在执行意图）。
3. 技能来自数据（`XEnemySkillLibrary`），家族硬编码池仅作为优先序列。
4. 令牌/站位生效：实机 ≤2 人同时出手、近战不重叠。
5. 表现与现版本一致（动画/FX/音效/血条/击杀链）。

## 12. 已知差异与风险

| 项 | 说明 | 处理 |
|---|---|---|
| 无原版行为树资源 | 原版 BD 树在 APK bundle 内未导出 | 语义对齐的状态机（方案 C），后续可加 BD 适配 |
| 多段判定 | `Result.Loop` 暂只结算首段 | `Raw` 保留数据，后续增强 |
| 召唤/Buff/被动技能 | 已过滤不执行 | 归后续 |
| 无寻路/避障 | 直线移动 + 分离 | 场景为开阔副本，可接受 |
| 伤害倍率近似 | 家族 `AttackRates` 沿用 | 归子项目 3 数值成长 |
| 技能冷却来源 | 原版 `CoolDown` 多为 0 | 默认 3s，攻击节奏由 `MinAttackGap` 兜底 |
| 同屏多目标 | 当前仅玩家 | 仇恨链路已预留，多目标后续 |

## 13. 后续（可选）

- 方案 B：提供 `XEnemyBrain ↔ Behavior Designer` 适配（`XAIEntityState` 同步 + 每敌人一棵手建树），在 S2 验收后单独评估，不影响本设计接口。
- 敌人技能 FX 时间轴（`XSkillData.fxs/fxAts`）接入与 `Hit.Fx` 受击特效，归表现增强。
- 多段判定、召唤、Buff 技能执行，归 S3+。
