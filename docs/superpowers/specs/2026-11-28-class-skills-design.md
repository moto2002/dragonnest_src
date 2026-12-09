# 职业技能系统设计（S1：全量技能库 + 释放/连招/取消/霸体 + 6 槽）

- 日期：2026-11-28
- 状态：设计待评审
- 范围：子项目 1「职业技能」的 S1 边界
- 关联：P9-4 战斗表现、P10 原生资源接入；后续子项目「数值成长」承接技能树/等级/MP/伤害曲线

## 1. 背景与目标

当前副本战斗的玩家技能是近似实现：`GameUIFlow.PlayerClassSkills` 每职业固定 3 个代表技能，
`IssueSkillCommand` 按 `resultAt` 延迟造伤害，冷却由独立的 `_classSkillCd[3]` 计时，
与已有的 `XSkillStateMachine` / `XSkillRuntime` 能力（前摇/判定/后摇、连招窗口、霸体、取消窗口）没有打通。

S1 目标：

1. 建立原版权威的**全量技能库**（每职业 68~72 条可用技能），按需编译为框架 `XSkillData`。
2. 玩家侧统一走 `ISkillRuntime`：释放、普攻连招、冷却、施法互斥、输入缓冲、取消、霸体、移动/转向锁。
3. HUD 从 3 槽扩到 **6 槽**，键位 1~6，点击/键盘/AI 共用同一释放入口。
4. 默认启用；技能库初始化失败时自动回退现有 3 槽路径，保证回归不退化。

## 2. 已确认决策

| 决策项 | 结论 |
|---|---|
| 技能数据权威来源 | 原版 `skillpackage` 全量解析（方案 A） |
| 本轮边界 | S1：技能库 + 释放/连招/取消/霸体 + 6 槽；技能树/等级/MP/数值归子项目 3 |
| 实现路径 | 方案 2：新增技能中间层（不重写框架） |
| 名册口径 | `skilllist` 名册 ∩ `skillpackage` 实际文件（目录全量仅作存在性校验） |
| 时间取消后冷却 | 旧技能进入冷却（`CanCancelAt` 多在判定帧之后） |
| 前摇替换后冷却 | 旧技能不进冷却（判定未出手） |
| 输入缓冲 | 0.25s、单条、新输入覆盖 |
| HUD 布局 | 两行三列：下排 1-3，上排 4-6；主槽保持原位 |
| 冷却显示 | UI 纯显示，每帧从控制器拉取，UI 不再自减 |
| 图标 | `ClassSkillIconLibrary` 切 6 格，非精确对应（延续 P9-4.55 限制） |

## 3. 架构总览

```text
原版数据                       中间层（本轮新增）                     框架/宿主（复用）
textassets/skillpackage  ─┐
textassets/table/skilllist ├─► SkillLibrary ──► SkillEntry ──► PlayerSkillController ──► XSkillRuntime / XSkillStateMachine
textassets/skillpackage(Fx/音效) ┘   (索引/分类/编译/缓存)      (6 槽/裁决/缓冲/霸体)        (时序/连招/Logical)
                                                                        │
                                                                        ▼
                                                     GameUIFlow（键位/AI/移动锁/结算）+ XBattleFeedbackUI（6 槽 HUD）
```

职责边界：

- `SkillLibrary` 只做数据，不认识场景、不播表现。
- `PlayerSkillController` 纯 C#，只做规则裁决，不直接操作 GameObject。
- `GameUIFlow` 保留编排职责：输入、AI、移动、结算、表现调用。
- `XSkillStateMachine / XSkillRuntime` 不修改语义，只补数据与用法。

## 4. 数据层：`SkillLibrary`

文件：`FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs`（`NewFramework.Combat`）

### 4.1 名册来源

1. `Init()` 扫描 `StreamingAssets/OriginalRes/textassets/skillpackage/**/*.txt` 建索引（复用/对齐 `SkillDataLoader.Init`）。
2. 读取 `textassets/table/skilllist.txt`，按 ASCII 正则提取 `Player_(warrior|archer|sorceress|cleric|academic)_[A-Za-z0-9_]+`，小写去重。
3. 名册与目录索引求交，得到「原版技能条目 ∩ 当前资源实际存在」的集合。
4. 提取失败（文件缺失/正则零命中）时回退：目录扫描 + 排除名单（见 4.2）。

选择理由：`skillpackage` 目录里混有分部脚本与变体（`_start/_loop/_end/_end2/_ex_combo/_herobattlefield/...`），
目录全量不是技能口径；`skilllist` 是原版技能条目表，天然只含真实条目。

### 4.2 分类与过滤

`SkillEntry` 字段：

| 字段 | 说明 |
|---|---|
| `SkillId` | 小写脚本名（唯一键） |
| `ClassTag` | 1=warrior 2=archer 3=sorceress 4=cleric 5=academic |
| `Category` | `Combo`（普攻链成员）/ `Arts`（主动）/ `Buff`（增益）/ `Passive`（被动，不进槽） |
| `IsExVariant` | `_ex` 进阶变体标记 |
| `DisplayName` | S1 用 id 末段；真中文名归子项目 3 |
| `Clip` / `CoolDown` / `Time` / `ResultAt` / `Fxs` / `AudioClip` 等 | 编译后的运行时与表现数据 |

排除名单（在名册之后执行）：

```text
_preview$  _herobattlefield$  _herabattlefield$(原版拼写)  _hero$
_newlevel$  _noviceguide$  _weekendnest$  _monster$  _passive$  _run$  _stand*
^player_*_zhiyezhangwo*   ^player_*_summon$   ^player_*_victory$
^player_*_dash*   ^player_*_charge*   ^player_*_fishing$   ^player_*_jump*
```

普攻链成员（不占技能槽，组装为一个 Combo 条目）：

- warrior / cleric / academic：`<class>_attack_A1..A5`
- archer / sorceress：`<class>_attack` + `_attack_mid` + `_attack_final`

### 4.3 数据基线（实测，2026-11-28）

| 职业 | 名册 ∩ 文件 | 可用条目 | Combo 段 | Buff | Arts |
|---|---|---|---|---|---|
| warrior | 90 | 70 | 4 | 6 | 60 |
| archer | 81 | 68 | 3 | 7 | 58 |
| sorceress | 86 | 72 | 3 | 8 | 61 |
| cleric | 91 | 69 | 5 | 9 | 55 |
| academic | 79 | 69 | 3 | 6 | 60 |
| 合计 | — | 348 | — | — | — |

### 4.4 编译映射 `SkillEntry → Combat.XSkillData`

复用现有 `XSkillData / XSkillSegment / XSkillLogicalData`，不新增运行时类型。

| 原版字段 | 编译结果 |
|---|---|
| `ClipName` 末段 | 段动画 clip（非循环播放） |
| `Time` | 总时长；单段技能的 `Recovery = Time - ResultAt- Active` |
| `Result.At/Range/Scope/Loop/Cycle/Loop_Count` | 判定帧、范围、角度、多段 |
| `Ja.Name/At/End` | JA 段链与覆盖键窗口 |
| `Logical.StrickenMask` | `XSkillLogicalData.StrickenMask`（霸体/无敌） |
| `Logical.CanReplacedby` | `CanReplacedby`（取消裁决，待校准） |
| `Logical.CanCancelAt` | `CanCancelAt` |
| `Logical.Not_Move_At/End`、`Rotate_At/End/Speed` | 移动/转向锁窗口 |
| `TypeToken` | `XSkillType`（JACombo/Arts/Ultra/Combined） |
| `Fx.At/End/Bone/Follow`、`Audio.Clip`、`Hit.Fx` | 表现数据原样带在 entry 上 |

分部合并规则：

- 存在 `_start/_loop/_end` 系列时，按「start → loop → end」合并为多段；每段时长优先用 `Time`/`Result.At` 校准。
- 无分部时按单段编译：前摇 = `Result.At`，判定主动帧 = 0.08s（无数据时的框架默认），后摇 = 剩余时长。
- 伤害倍率：原版 XML 无倍率字段，编译时按类别赋基础值（Combo 段 1.0/1.15/1.3…，Arts 2.0，Buff 0）；精确数值曲线归子项目 3。
- 合并误差登记为已知差异（见第 12 节），不阻塞可玩性。

### 4.5 需要补齐的解析字段

`SkillDataLoader.XSkillData` 当前缺 4 组字段，本轮补上（解析逻辑不变，仅多取节点值）：

`TypeToken`、`Logical.StrickenMask`、`Logical.CanReplacedby`、`Logical.Rotate_At/Rotate_End/Rotate_Speed`。

### 4.6 查询 API

```csharp
public static class SkillLibrary
{
    public static void Init();                                   // 幂等
    public static IReadOnlyList<SkillEntry> GetClassSkills(int classTag);
    public static bool TryGet(string skillId, out SkillEntry entry);   // 懒编译 + 缓存
    public static SkillEntry[] GetSlots(int classTag, IReadOnlyList<string> preferredIds = null); // 长度恒为 6
}
```

`GetSlots` 默认组成：slot0 = 职业普攻 Combo，slot1~3 = 现 `PlayerClassSkills` 三键（脚本存在则用，缺失顺延），
slot4~5 从同职业 Arts 中按稳定顺序补足（排序键 = SkillId，跳过已入选 id），保证同一职业每次结果一致。

## 5. 运行时：`PlayerSkillController`

文件：`FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillController.cs`（`NewFramework.Combat`，纯 C#）

### 5.1 结构与 API

```csharp
public enum XSkillCastReject { Ok, EmptySlot, CoolingDown, OutOfRange, Busy }

public sealed class PlayerSkillController
{
    public bool Enabled { get; set; }                  // 总开关，默认 true
    public SkillEntry[] Slots { get; }                 // 6
    public ISkillRuntime ActiveRuntime { get; }        // null = 空闲
    public XSkillStateMachine ActiveMachine { get; }

    public event Action<int, SkillEntry> OnCast;
    public event Action<int, XSkillSegment, SkillEntry> OnHit;
    public event Action<int, XSkillCastReject> OnRejected;

    public void RebindClass(int classTag);
    public bool TryCastSlot(int slot, out XSkillCastReject reject);
    public bool TryAttackInput(string direction, out string reason);
    public void Tick(float deltaTime);
    public void NotifyPlayerHit();
    public bool IsMoveLocked { get; }
    public bool IsTurnLocked { get; }
    public float Cooldown01(int slot);
}
```

- 每槽独立 `ISkillRuntime`（`XSkillRuntimeFactory` 按 `TypeToken` 创建），冷却存于各自 `Machine.CooldownEndTime`。
- `RebindClass` 重建 6 槽 runtime 并清零各槽冷却（与现有切职业清零行为一致）；无可用技能时槽位为空，由上层回退。
- `Tick` 每帧推进全部 6 个 runtime（空闲也走 `Clock`），冷却正常倒计时。
- 技能事件（Fx/Audio/Result 等）通过现有 `ISkillEventSink` 转给 `XSkillPresentationSink`。

### 5.2 释放裁决

按顺序判定，首个命中即返回：

1. 槽空/无 runtime → `EmptySlot`。
2. 正在施法：
   - 普攻输入且当前为 JA → `runtime.TryInput(Attack/Special, direction)` 推进连招，不换槽。
   - 普攻输入但当前不是 JA → 等价于 `TryCastSlot(0)`，进入下一步。
   - 其他槽输入 → 进入取消裁决（5.3）；不允许则进缓冲（5.4）。
3. 冷却中 → `CoolingDown`（HUD 抖动）。
4. `Cast_Range_Upper > 0` 且当前目标距离超出 → `OutOfRange`。
5. 通过 → `runtime.TryCast` → 发 `OnCast`。

### 5.3 取消裁决

| 条件 | 结果 |
|---|---|
| 当前 `CanCancelNow`（`CanCancelAt` 已到） | 允许换槽；旧技能 `Cancel(true)` 进 CD |
| `CanReplacedby < 0`（原版实测存在 -1） | 视为可被任意技能替换；旧技能 `Cancel(false)` 不进 CD |
| `CanReplacedby` 位掩码 ∩ 新技能类别位（bit0 普攻 / bit1 主动 / bit2 大招） | 允许换槽；旧技能 `Cancel(false)` 不进 CD |
| 其余（含 `CanReplacedby == 0`） | 拒绝（`Busy`），不打断 |

`CanReplacedby` 在原版抽取源码中只有声明、无使用点，按位掩码实现，默认 `0 = 不可替换`，列为待校准项。

### 5.4 输入缓冲

- 施法中被拒的换槽输入，若处于后摇且不可取消，缓存 1 条，TTL 0.25s；新输入覆盖旧缓冲。
- 当前 runtime 回 Idle 的当帧尝试释放一次；过期丢弃。
- JA 连招输入走 `machine.ComboQueued`，不进入该缓冲。

### 5.5 霸体与受击

| `StrickenMask` | 行为 |
|---|---|
| `Cease`（且当前段非 `SuperArmor`） | `Interrupt()` 成功 → 取消并进 CD，硬直 100% |
| `Half_Endure` | 不打断，硬直 ×0.5（`XHitReaction.Apply` 增加可选 `scale` 参数） |
| `Full_Endure` | 不打断，硬直 100% |
| `Invincible` | 不打断；S1 只做“不打断”，免伤归战斗/数值子项目（已知差异） |

移动/转向锁：`IsMoveLocked` 期间冻结玩家位移；`IsTurnLocked` 期间按 `Rotate_Speed` 强制转向并屏蔽手动朝向。

### 5.6 冷却规则

- 普攻 JA：整段结束（`OnComboFinished`）才进 CD。
- 主动技能：单段结束进 CD。
- 减少冷却（Buff）：广播到 6 个槽的 `Machine.ReduceCooldown`。
- CD 时长不足或缺失：`CoolDown <= 0` 时取值 1s（框架默认），不再用 `DungeonClassSkillDefaultCd`。

## 6. 输入与表现

### 6.1 输入映射

| 输入 | 行为 |
|---|---|
| `Alpha1~Alpha6` | `TryCastSlot(0..5)` |
| `Space / J` | `TryAttackInput`（普攻与 JA 连招） |
| HUD 小槽点击 | `ClassSkillClicked(slot)` → `TryCastSlot(slot)` |
| HUD 主槽点击 | `AttackClicked`（不变） |
| 技能 AI | 6 槽轮换光标，空闲帧才尝试 |

### 6.2 HUD（`XBattleFeedbackUI`）

- 槽位数组 `3 → 6`（roots/fills/icons/texts/keyTexts/tints/flash/prevRemaining/remaining/total）。
- 布局两行三列，尺寸 56×56，右下角锚点：

```text
[4] [5] [6]      y = 42 + 62
[1] [2] [3]      y = 42
                 （右侧 110×110 普攻主槽不动）
```

- `SetClassSkillCooldown / RejectSlot / PressSlot / SetClassSkillIcon` 上限 6。
- 新增测试只读访问器：`ClassSlotCount`、`GetClassSlotLabel(slot)`。
- 图标：`ClassSkillIconLibrary.IconsPerClass` 3 → 6，同一图集行优先切格；不足 6 格时剩余槽保留程序化配色。

### 6.3 冷却显示

- `UpdateClassSkillSlots` 删除自减，只保留闪光与刷新；`GameUIFlow` 每帧 `SetClassSkillCooldown(i, remain, total)`。
- CD 归零闪光沿用边沿检测（`remaining` 由上帧 >0 变 ≤0）。

### 6.4 表现接线（事件驱动）

| 事件 | 表现 |
|---|---|
| `OnCast(slot, entry)` | `PressSlot(slot)`、`ShowSkillLabel(entry.DisplayName)`、播 `entry.Clip`（非循环） |
| `OnSegmentStarted` | JA 每段切换动画（复用现有段起手处理） |
| `OnHit(segment, entry)` | 现有 `HandleSkillHit` 结算（倍率取 `segment.DamageRate`） |
| `entry.Fxs / AudioClip` | 复用 `PlayClassSkillFxOriginal`（At/End/Bone/Follow）与 `PlayClassSkillSound` |
| `OnRejected(slot, reason)` | `RejectSlot(slot)`；可选 CD/超距提示 |
| `SetComboStep` | 取 `ActiveMachine.SegmentIndex`，主动技能施法时不点亮 |

关键替换：删除 `_pendingSkillHits` 的 `resultAt` 延迟造伤害，改为状态机判定帧 `OnHit` 结算；
取消/打断后自然不结算，时序与原版一致。

## 7. 改动清单

| 文件 | 改动 |
|---|---|
| `Framework/OriginalRes/SkillDataLoader.cs` | 补 4 类字段解析；现有行为不变 |
| `Framework/Combat/Skill/SkillLibrary.cs` | 新增：名册/分类/编译/缓存/查询 |
| `Framework/Combat/Skill/PlayerSkillController.cs` | 新增：6 槽运行时与裁决 |
| `Framework/Combat/XHitReaction.cs` | `Apply` 增加可选硬直缩放参数 |
| `Framework/Combat/Presentation/XBattleFeedbackUI.cs` | 3→6 槽、布局、纯显示 CD、图标上限 |
| `Framework/Combat/Presentation/ClassSkillIconLibrary.cs` | `IconsPerClass` 3→6 |
| `GameUI/GameUIFlow.cs` | 键位 1-6、AI 轮换、事件接线、移动/转向锁；主路径替换旧 CD/延迟结算，回退分支保留旧逻辑与开关 |
| `Framework/OriginalRes/OriginalResTest.cs` | 新增 `SkillLibrary` 用例块 |
| `Framework/Combat/Skill/PlayerSkillControllerTest.cs` | 新增运行时单测 |
| `Framework/Combat/Presentation/XBattlePresentationTest.cs` | 6 槽 UI 断言 |
| `docs/p9-tasks.md` | 记录本轮任务与结果（实施阶段） |

保留不动（回退与测试依赖）：`PlayerClassSkills`、`DefaultSkillTable`、`DungeonClassSkillRates`、`PlayClassSkillFxOriginal`、`PlayClassSkillSound`、`HandleSkillHit`。

## 8. 测试方案

测试约定：静态 `RunAll()` 返回摘要字符串，Editor Play / Edit 下通过 Unity MCP `execute_code` 调用；固定步长 `Dt=0.02`。

### 8.1 数据层（扩展 `OriginalResTest`）

1. `Init()` 幂等，重复调用条目数不变。
2. 每职业可用条目 ≥ 60，总数 ≥ 300（基线 348）。
3. `GetClassSkills(tag)` 无重复 id。
4. 全部可用项 `TryGet` 成功且 `SegmentCount >= 1`；非空 `clip` 比例 ≥ 85%。
5. 分类齐全：Combo / Arts / Buff 各职业非空。
6. `GetSlots(tag)` 恰 6 项，slot0 为 Combo，无重复。
7. 同 id 两次 `TryGet` 返回同一引用；未知 id 返回 false 不抛异常。
8. 初始化耗时仅记录日志，不做断言。

### 8.2 运行时（新增 `PlayerSkillControllerTest`）

1. 6 槽绑定；空槽返回 `EmptySlot`。
2. 冷却：释放 → 立即再按 `CoolingDown` → Tick 到 0 可再放。
3. 施法互斥 + 缓冲：**后摇阶段**按不可取消槽 → `Busy` 且入缓冲；施法结束当帧自动释放。
4. 缓冲过期：0.3s 无释放则不生效。
5. 时间取消：`CanCancelAt=0.1`，0.2s 换槽成功，旧技能进 CD。
6. 前摇替换：`CanReplacedby` 命中，0.05s 换槽成功，旧技能不进 CD。
7. 霸体：`Full_Endure` 不打断；`Half_Endure` 不打断；`Cease` 打断并进 CD。
8. 移动/转向锁：窗口内为 true，窗口外为 false。
9. 普攻：起手 → 段推进 → 整段结束进 CD；窗口外连招输入被拒。

### 8.3 表现层（扩展 `XBattlePresentationTest.TestFeedbackUI`）

- `ClassSlotCount == 6`；`SetClassSkillCooldown(5, …)` 不越界。
- `RejectSlot(4)` / `PressSlot(5)` 的 `ActiveShakeSlot/ActivePressSlot` 正确。
- `ClassSkillIconLibrary.Load(tag)` 返回 1~6 个 sprite。
- `ClearAll()` 后 6 槽全部隐藏。

### 8.4 回归与手测

- 既有全部 `RunAll` 套件保持通过（基线 423/53/43/77/26/66），重点：`OriginalResTest`、`XSkillStateMachineTest`、`XBattlePresentationTest`、`NativeResIntegrationTest`。
- Unity 编译 0 error；本方案不新增资源，manifest 不变。
- PlayMode 手测：6 槽可见/键位 1-6/点击/CD 扇形与闪光/取消与缓冲手感/霸体不打断/连招夹普攻/AI 6 槽轮换/技能动画+FX+音效/切职业重建。

## 9. 兼容与回退

- `PlayerSkillController.Enabled` 默认 true；`SkillLibrary.Init()` 失败或无可用技能 → 自动回退 3 槽旧路径（`DefaultSkillTable` + `PlayerClassSkills` + `_classSkillCd[3]` 保留在回退分支）。
- 主路径启用时删除 `_classSkillCd` 驱动与 `_pendingSkillHits`；回退分支保留旧逻辑。
- 删除仅限“不再被引用”的部分，不做无意义的兼容层。

## 10. 风险与对策

| 风险 | 对策 |
|---|---|
| `skilllist` ASCII 提取对表格式敏感 | 零命中回退目录扫描 + 排除名单；单测锁定职业下界 |
| `CanReplacedby` 语义未知 | 默认 0；位掩码近似；单测覆盖；文档待校准 |
| 分部脚本合并时序误差 | 用 `Time`/`Result.At` 校准；先单段/近似多段；登记差异 |
| 6 槽小屏遮挡 | 两行三列、尺寸不变、主槽不动；无新资源 |
| 取消/打断后动画与 FX 残留 | `OnSkillFinished` + FX 既有生命周期收尾 |
| 性能 | 初始化一次索引与解析；懒编译缓存；不每帧解析 XML；6 runtime Tick 可忽略 |

## 11. 实施顺序与验收

1. **T1 数据层**：`SkillDataLoader` 补字段 + `SkillLibrary` + 数据层单测。
2. **T2 运行时**：`PlayerSkillController` + 纯逻辑单测。
3. **T3 表现层**：`XBattleFeedbackUI` 6 槽 + 图标 6 格 + UI 单测。
4. **T4 接线**：`GameUIFlow` 键位/AI/受击/移动锁/事件结算 + 回退分支。
5. **T5 验证**：全量回归 + PlayMode 手测 + 任务文档登记。

验收标准：

- 新增单测全绿；既有回归基线不退化；编译 0 error。
- 手测清单全部通过。
- 默认启用，初始化异常可自动回退旧路径。

## 12. 非目标与已知差异

非目标（S1 不做）：

- 技能树/技能等级/MP 消耗/伤害数值曲线/被动加成。
- `skilllist` 中文名、精确图标映射、技能描述文本。
- 新美术资源、新粒子/音效制作。
- QTE 按键、手柄、连招分支可视化教学。

已知差异（明确记录，不阻塞）：

1. `Invincible` 只保证不打断，不免疫伤害（免伤归战斗/数值子项目）。
2. `_start/_loop/_end` 合并为近似多段，个别技能节奏与原版有偏差。
3. `CanReplacedby` 位掩码语义为推断实现，待更多数据校准。
4. 技能图标与具体技能非一一对应（图集 UV 映射不可还原，延续 P9-4.55）。
5. 技能显示名为脚本名末段，非原版中文名。
