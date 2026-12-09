# 数值成长系统设计（S3：等级 / 主属性 / 战斗属性 / 经验 / 技能倍率与 MP）

- 日期：2026-11-28
- 状态：设计待评审
- 范围：子项目 3「数值成长」的 S3 边界
- 关联：P9-4.13 真实配置表导出、P9-4.5 战斗实体与伤害管线、S1 职业技能设计（等级/MP/数值曲线归本轮）、S2 敌人 AI（敌人数值缩放消费方）

## 1. 背景与目标

当前战斗数值全部写死：

- 玩家实体只有 `MaxHP=1000`、`PhysicalAttack=34`，`XCombatEntity.Level` 从未赋值（恒 1）。
- `DamageCalculator` 依赖的 `CombatParamTable` 运行期从未加载，暴击基数 / 防御 K / 元素基数全为 0。
- 敌人数值固定 `HP=100`、`Attack=10`，只按家族/精英做倍率。
- 没有经验、升级、MP；技能倍率写死为 Combo `1+0.15i`、Arts `2.0`。

真实表已验证可闭合成长链（`playerlevel` 100 行、`combatparamlist` 100 行、`professiongrowthpercent` 35 行、`professionconversionparameter` 20 行）：

```text
等级(含转职档位) ─► 基础值 InitialAttr / Trans1Attr / Trans2Attr
职业成长权重     ─► 力量 / 敏捷 / 智力 / 体力
属性换算系数     ─► 物攻 / 魔攻 / 双防 / 暴击 / 抗暴 / 硬直 / HP / MP / 暴伤
```

S3 目标：

1. 新增纯 C# 成长层，用真实表计算玩家按等级/职业的最终战斗属性。
2. 玩家实体按成长结果初始化；升级/切职业即时重算。
3. 加载 `combatparamlist` 真实等级参数，打通暴击/防御/元素的真实结算。
4. 经验/升级闭环：击杀给经验 → 可连升多级 → 升级刷新 HUD → 会话持久化。
5. 敌人数值随玩家等级同比缩放，保持现有“几刀一杀 / 挨打比例”的手感。
6. 技能倍率改为曲线函数（默认 1 级保持现值）；加入 MP 池、消耗与不足拒绝，副本 HUD 增加 MP 条。

非目标：

- 装备 / 强化 / 宝石 / 技能树加点（表已导出，归后续子项目）。
- 原版公式 1:1（`XMainClient` 源码缺失，采用可解释近似）。
- 新增美术资源；MP 条用 DemoUIBuilder 代码生成，复用内置 Sprite。
- 改敌人 AI 决策、技能状态机、表现层链路。
- 技能等级上限与加点 UI（本轮技能等级恒为 1，只预留曲线接口）。

## 2. 已确认决策

| 编号 | 决策项 | 结论 |
|---|---|---|
| D1 | 成长口径与手感锚点 | 真实表比例 + **10 级战士归一化**到现有基准（HP 1000 / 物攻 34）；1 级 ≈0.41×、10 级 1.0×、100 级 ≈6.9× |
| D1b | 暴击率口径 | 沿用 `DamageCalculator` 现公式（10 级战士约 66%）；先 Play 观测，暂不改公式 |
| D2 | 经验来源与持久化 | 副本击杀给经验 + 通关奖励；`PlayerSession` 新增经验持久化；登录等级（10）作为演示起点 |
| D3 | 敌人数值来源 | 家族常量 × 与玩家同曲线的等级系数；不接 `xentitystatistics`（FMK 表类字段少于原版） |
| D4 | 技能数值 / MP | 技能等级 1 + 倍率曲线接口 + 按技能类别 MP 消耗 + 不足拒绝 + 副本 HUD MP 条；技能树不做 |

## 3. 架构总览

```text
StreamingAssets/Tables/*.bytes                       成长层（S3 新增，纯 C#）
playerlevel / combatparamlist          ┌─► XPlayerGrowth ──┐
professiongrowthpercent                │   (查表/换算/归一化) │
professionconversionparameter ─────────┘                     ▼
                                              XPlayerProgression（经验/等级/跨级）
                                                             │ 属性快照 + 升级事件
                                                             ▼
                         GameUIFlow（执行器）：玩家实体属性、敌人数值缩放、
                                              击杀经验、HUD、会话持久化
                                                             │
                     XManaPool ◄── PlayerSkillController（释放扣蓝/不足拒绝）
                                                             │
                                                             ▼
                         XCombatSystem / DamageCalculator（加载 combatparamlist）
```

职责边界：

- `XPlayerGrowth`：只做数据与公式（表加载、主属性、战斗属性、归一化、经验需求），不依赖场景。
- `XPlayerProgression`：只做经验/等级状态机（加经验、跨级、事件、等级上限），属性通过 `XPlayerGrowth` 计算。
- `XManaPool`：只做 MP 数值（上限、当前、消耗、回复、重置）。
- `GameUIFlow`：唯一执行者，把成长结果写入 `XCombatEntity`、驱动敌人缩放、HUD 与持久化。
- `PlayerSkillController`：只增加 MP 校验与扣除点，技能状态机逻辑不变。

## 4. 数据层：`XPlayerGrowth`

文件：`FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowth.cs`（`NewFramework.Combat`）

### 4.1 真实表导出

用现有 `tools/extract_original_tables.py` 追加导出 4 张表到 `FMK/Assets/StreamingAssets/Tables/`：

| 文件 | 行数 | 表类 | 用途 |
|---|---|---|---|
| `playerlevel.bytes` | 100 | `PlayerLevelTable`（已有） | 等级基础值、转职列、经验、超甲、技能点 |
| `combatparamlist.bytes` | 100 | `CombatParamTable`（已有） | 暴击/抗暴/硬直/防御 K/元素基数 |
| `professiongrowthpercent.bytes` | 35 | `ProfessionGrowthPercentTable`（已有） | 职业 → 四维权重 |
| `professionconversionparameter.bytes` | 20 | `ProfessionConvertTable`（已有） | 四维 → 战斗属性系数 |

说明：

- 容器 key 为 `combatparamlist`，FMK 表类名仍是 `CombatParamTable`，加载时显式传表名。
- 容器 key `professionconversionparameter` 对应源类 `ProfessionConvertTable`，字段顺序已逐字节验证一致。
- `attributelist` / `characterattributes` 本轮不消费（无 FMK 表类，仅用于后续属性面板分组）。

### 4.2 主属性计算

输入：`professionId`（1~5）、`level`（1~100）。

1. 转职档位基础值 `B`：
   - `level < 15` → `InitialAttr`
   - `15 ≤ level < 50` → `Trans1Attr`
   - `level ≥ 50` → `Trans2Attr`
2. 职业四维权重 `G` 取 `professiongrowthpercent[professionId]`；缺失回退职业 1。
3. 主属性：

```text
Strength     = B × G.Strength     / 1000
Agility      = B × G.Agility      / 1000
Intelligence = B × G.Intelligence / 1000
Vitality     = B × G.Vitality     / 1000
```

### 4.3 战斗属性换算

`professionconversionparameter` 每行 = `(ProfessionID, AttributeID, 14 个 double)`，`AttributeID` 与主属性映射（按系数反推并写入代码常量）：

| AttributeID | 主属性 |
|---|---|
| 1 | 力量 Strength |
| 2 | 敏捷 Agility |
| 3 | 智力 Intelligence |
| 4 | 体力 Vitality |

对每个目标属性求和：

```text
raw.PhysicalAttack  = Σ stat_i × convert[i].PhysicalAtk
raw.MagicAttack     = Σ stat_i × convert[i].MagicAtk
raw.PhysicalDefense = Σ stat_i × convert[i].PhysicalDef
raw.MagicDefense    = Σ stat_i × convert[i].MagicDef
raw.MaxHP           = Σ stat_i × convert[i].MaxHP
raw.MaxMP           = Σ stat_i × convert[i].MaxMP
raw.Critical        = Σ stat_i × convert[i].Critical
raw.CriticalResist  = Σ stat_i × convert[i].CritResist
raw.CriticalDamage  = Σ stat_i × convert[i].CritDamage
raw.Stun / StunResist / Paralyze / ParalyzeResist 同理
```

### 4.4 归一化锚点（D1）

为保证“10 级战士 = 现有副本手感”，按职业在 10 级计算锚点（加载时缓存）：

```text
kHP  = 1000 / raw.MaxHP(prof, 10)
kATK = 34   / raw.PhysicalAttack(prof, 10)
kMP  = 300  / raw.MaxMP(prof, 10)
```

最终属性：

```text
MaxHP            = raw.MaxHP × kHP
MaxMP            = raw.MaxMP × kMP
PhysicalAttack   = raw.PhysicalAttack × kATK
MagicAttack      = raw.MagicAttack × kATK
PhysicalDefense  = raw.PhysicalDefense × kATK
MagicDefense     = raw.MagicDefense × kATK
Critical / CriticalResist / CriticalDamage / Stun / StunResist /
Paralyze / ParalyzeResist = raw.X × kATK
```

基准值（10 级战士，归一化后）：`MaxHP=1000`、`PhysicalAttack=34`、`MaxMP=300`；等级比例只由 `B(level)/B(10)` 决定，因此全部属性同比成长。

### 4.5 API

```csharp
public struct XGrowthValues
{
    public int Level, ProfessionId;
    public float Strength, Agility, Intelligence, Vitality;
    public float MaxHP, MaxMP;
    public float PhysicalAttack, MagicAttack, PhysicalDefense, MagicDefense;
    public float Critical, CriticalResist, CriticalDamage;
    public float Stun, StunResist, Paralyze, ParalyzeResist;
}

public sealed class XPlayerGrowth
{
    public bool Loaded { get; }
    public int RowCount { get; }                       // 4 张表行数汇总（供测试/日志）
    public CombatParamTable CombatParams { get; }

    public bool Load();                                // OriginalTableLoader 逐表加载
    public XGrowthValues Evaluate(int professionId, int level);
    public long ExpToNext(int level);                  // = playerlevel[level+1].Exp，满级返回 0
    public int SkillPointsAt(int level);               // 累计 AddSkillPoint（本轮只记录）
    public bool ApplyTo(DamageCalculator calculator);  // Params.Load(CombatParams)
    public static bool IsMagicProfession(int professionId); // 3/4/5 → 魔法
}
```

加载失败策略：任一张表缺失/解析失败时 `Loaded=false` 并告警，`GameUIFlow` 回退现有常量（`DungeonPlayerHp/DungeonAttackBase`），不阻塞战斗。

## 5. 经验与等级：`XPlayerProgression`

文件：`FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerProgression.cs`

```csharp
public sealed class XPlayerProgression
{
    public int Level { get; }
    public long Exp { get; }
    public long ExpToNext { get; }
    public int SkillPoints { get; }
    public int ProfessionId { get; }

    public event Action<int, long, long> OnExpChanged;   // (level, exp, expToNext)
    public event Action<int, int> OnLevelUp;             // (oldLevel, newLevel)

    public bool Init(XPlayerGrowth growth, int professionId, int level, long exp);
    public int AddExp(long amount);                      // 返回本次升级次数；自动跨级
    public XGrowthValues Current { get; }                // 当前快照
}
```

规则：

- 升级需求：`ExpToNext = playerlevel[Level + 1].Exp`（表语义为“升到该级所需经验”），满 100 级为 0。
- `AddExp` 循环：`Exp += amount`，当 `Exp >= ExpToNext` 且未满级时扣除并 `Level++`（支持一次结算多级），每级累加 `AddSkillPoint`。
- 经验来源（`GameUIFlow` 常量，可调）：
  - 普通击杀：`40 × 敌人等级`（10 级 = 400）
  - 精英击杀：`× 3`
  - 副本通关（`_battleKills >= DungeonKillTarget`）：`80 × 玩家等级`（10 级 = 800）
- 演示预期：10 级首次通关 3 只普通怪 + 奖励 = 2000 经验，`playerlevel[11]=1600`，可在一次副本内升到 11 级。
- 升级时 HP 处理：保留当前 HP 百分比（`newHp = oldHpRatio × newMaxHp`），不直接回满。

## 6. 战斗接入：`GameUIFlow`

### 6.1 玩家实体创建

`CreateCombatEntities()`：

1. 创建 `XCombatSystem` 后调用 `_playerGrowth.ApplyTo(_combatSystem.Calculator)` 加载 `combatparamlist`。
2. 玩家实体：

```csharp
_playerEntity = new XCombatEntity(0, "Player", 0);
_playerEntity.Level = _progression.Level;
ApplyPlayerGrowth();          // 写入四维换算后的全部基础属性
_playerEntity.OnHpChanged += HandlePlayerHpChanged;
_playerEntity.OnDied += HandlePlayerDied;
```

3. `ApplyPlayerGrowth()`：取 `_progression.Current`，对 `MaxHP/MaxMP/PhysicalAttack/MagicAttack/PhysicalDefense/MagicDefense/Critical/CriticalResist/CriticalDamage/Stun/...` 逐个 `SetBaseAttribute`，随后 `ResetHp()`。
4. 成长层不可用时沿用现有 `DungeonPlayerHp/DungeonAttackBase`，`Level` 用登录等级。

`SetPlayerClass(int cls)`：切换后重建 `_progression`（同等级、同经验、新职业）并 `ApplyPlayerGrowth()`，保持当前 HP 百分比；随后重建技能槽（现有逻辑）。

### 6.2 敌人数值缩放（D3）

`CreateCombatEntities()` 中：

```text
levelRatio   = B(playerLevel) / B(10)              // B 取当前玩家等级对应转职列
enemy.MaxHP  = DungeonEnemyHp  × levelRatio × eliteMul
enemy.Attack = DungeonEnemyAttack × levelRatio × (elite ? 2.5 : 1)
enemy.Level  = playerLevel
```

- `eliteMul` 仍为 5（现有）。
- 10 级时 `levelRatio = 1`，数值与当前完全一致。
- 敌人 `Level` 同步，保证 `DamageCalculator` 查同一等级行。

### 6.3 击杀经验与升级

- `HandleEntityDied`（敌人死亡分支）：计算击杀经验并 `_progression.AddExp`，日志输出 `[数值成长] 获得经验 X，当前 Lv.Y (exp/next)`。
- 通关判定处（`_battleKills >= DungeonKillTarget`）：追加一次通关经验（每副本一次，用 `_clearExpGranted` 防重）。
- 升级事件：
  - `ApplyPlayerGrowth()` 重算属性（保留 HP 百分比）。
  - 刷新 `Main.SetPlayerInfo`（主界面存在时）。
  - `Dungeon.SetStatus("升级! Lv.X")` + 日志。
  - `PlayerSession.SetProgress(level, exp)`。

### 6.4 HUD

- 主界面：`MainWindow.SetPlayerInfo` 已有等级文本，升级后重调即可，不改表结构。
- 副本：`DungeonWindow` 增加 MP 条（`MpBg/MpFill`），`SetPlayerMp(current, max)`；`SetStatus` 组合文案追加 `MP x/y`。
- Prefab 由 `DemoUIBuilder.BuildDungeon()` 增加 `MpBg/MpFill`（位于 HpBg 下方 y=20，蓝色 `Image.Type.Filled`），重新生成 `DungeonWindow.prefab`，不新增美术资源。

## 7. 技能倍率与 MP（D4）

### 7.1 倍率曲线

新增 `FMK/Assets/Scripts/Framework/Combat/Skill/XSkillRateCurve.cs`：

```csharp
public static class XSkillRateCurve
{
    // 默认 1 级与现有写死值完全一致，避免回归
    public static float BaseRate(SkillCategory category, int segmentIndex, float legacyRate);
    public static float ForSkill(SkillCategory category, int segmentIndex, float legacyRate, int skillLevel);
    public static float LevelMultiplier(int skillLevel); // 1 + 0.08 × (skillLevel - 1)
}
```

- Combo 段：`1 + 0.15 × segmentIndex`；Arts：`legacyRate`（现 2.0）；Buff：0。
- `skillLevel` 本轮恒为 1 → 结果与现状一致；后续技能系统直接接 `ForSkill`。
- `SkillLibrary.BuildCombo/BuildSingle` 改为调用该曲线，不改变参数来源。

### 7.2 MP 池

新增 `FMK/Assets/Scripts/Framework/Combat/XManaPool.cs`：

```csharp
public sealed class XManaPool
{
    public float Max { get; }
    public float Current { get; }
    public float RegenPerSecond { get; }   // 默认 Max × 0.03
    public void SetMax(float max, bool refill = false);
    public bool TrySpend(float cost);
    public void Refill();
    public void Tick(float deltaTime);
}
```

- `GameUIFlow` 在玩家实体创建/升级/切职业后 `SetMax(growth.MaxMP)`，升级时按比例保留当前 MP。
- 战斗 Tick 中调用 `_manaPool.Tick(dt)`。

### 7.3 释放校验

`PlayerSkillController`：

- 新增 `public XManaPool Mana { get; set; }` 与 `public Func<SkillEntry, float> ManaCostResolver { get; set; }`。
- `XSkillCastReject` 追加 `NoMana = 5`。
- `TryCastSlot` 校验顺序：空槽 → 冷却 → **MP 不足** → 距离 → 起手；成功起手后扣蓝，并触发 `OnManaChanged`（或由宿主读取）。
- 连招输入（`TryAttackInput`）advance 段不扣蓝，仅槽 0 首次释放扣费（Combo 费用为 0）。
- 默认费用（`GameUIFlow` 注入）：Combo 0 / Arts 25 / Buff 15 / Passive 0。
- 拒绝表现复用现有 `_feedbackUI.RejectSlot(slot)`；日志输出 `[数值成长] MP 不足`。

## 8. 持久化

`PlayerSession` 追加（不修改登录协议）：

- `KeyExp = "dn.session.exp"`（long，用 `PlayerPrefs.SetString` 存）。
- `public static int SavedLevel`、`public static long SavedExp`、`SetProgress(int level, long exp)`。
- `GameUIFlow.EnterMain`：若 `SavedLevel > 0` 用其覆盖服务器等级（服务器仍返回 10 作演示），`Init(growth, class, level, SavedExp)`。
- 保存时机：升级、副本通关、返回主城。

## 9. 改动清单

新增：

| 文件 | 说明 |
|---|---|
| `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowth.cs` | 4 表加载、主属性/战斗属性/归一化、经验需求 |
| `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerProgression.cs` | 经验/等级/跨级/事件 |
| `FMK/Assets/Scripts/Framework/Combat/XManaPool.cs` | MP 池 |
| `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowthTest.cs` | 纯 C# 自测（静态 `RunAll`） |
| `FMK/Assets/StreamingAssets/Tables/playerlevel.bytes` 等 4 张 | 真实表导出 |
| `docs/superpowers/plans/2026-11-28-numeric-growth.md` | 后续实施计划（本 spec 确认后生成） |

修改：

| 文件 | 说明 |
|---|---|
| `FMK/Assets/Scripts/GameUI/GameUIFlow.cs` | 玩家属性初始化/升级重算；敌人数值缩放；击杀经验；MP 池；HUD；持久化 |
| `FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillController.cs` | MP 校验/扣除、`NoMana` |
| `FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs` | 倍率改走 `XSkillRateCurve` |
| `FMK/Assets/Scripts/GameLogin/PlayerSession.cs` | 等级/经验持久化 |
| `FMK/Assets/Scripts/GameUI/DungeonWindow.cs` | `SetPlayerMp`、MP 文案 |
| `FMK/Assets/Scripts/Editor/DemoUIBuilder.cs` | Dungeon prefab 增加 MpBg/MpFill |
| `docs/p9-tasks.md` | 登记 S3 任务与验证证据 |

## 10. 测试方案

### 10.1 纯 C# 自测（`XPlayerGrowthTest.RunAll()`）

1. 表加载：4 张表均成功，行数 100/100/35/20。
2. 基准：战士 10 级 `MaxHP≈1000`（±0.5）、`PhysicalAttack≈34`（±0.01）、`MaxMP≈300`（±0.5）。
3. 曲线：战士 1 级 ≈0.41×、100 级 ≈6.9×（相对 10 级，±1%）。
4. 转职：等级 14/15/49/50 的 `B` 分别取 Initial/Trans1/Trans1/Trans2。
5. 职业差异：法师 10 级 `MagicAttack > PhysicalAttack`；战士反之。
6. 经验：`AddExp` 单次升级、一次跨多级、满级 100 封顶、`ExpToNext` 与表一致。
7. MP：`TrySpend` 成功/不足失败、`Tick` 回复不超上限、`SetMax(refill)`。
8. 持久化：`PlayerSession.SetProgress` 写入后 `SavedLevel/SavedExp` 读回一致（测试结束清理）。

### 10.2 回归

- `mcp_unityMCP_refresh_unity` → `read_console` 0 error。
- Play 依次执行：`XPlayerGrowthTest`、`OriginalResTest`、`NativeResIntegrationTest`、`XSkillStateMachineTest`、`XSkillRuntimeTest`、`PlayerSkillControllerTest`、`XBattlePresentationTest`、`CoreCombatTest`、`EnemyCombatTest`、`XEnemyBrainTest`，全部无 FAIL。
- 现有写死倍率在技能等级 1 时不变，`PlayerSkillControllerTest` 应保持原断言通过。

### 10.3 Play 实机（Unity MCP）

1. 登录进入主城：`Main` 等级文本 = 保存等级或 10。
2. 进入副本开战：日志输出玩家等级/HP/物攻/魔攻/暴击；敌人 HP 与当前一致（10 级 ratio=1）。
3. 击杀 3 只：日志出现经验获取；累计经验 ≥1600 时出现 `升级 → Lv.11`，玩家 maxHP/物攻同比上升，HP 百分比保持。
4. MP：技能释放后 MP 下降，HUD MP 条同步；MP 不足时出现拒绝日志与槽位抖动。
5. 返回主城再进副本：等级/经验保持（会话持久化）。

## 11. 验收标准

- [ ] 4 张真实表导出并在运行期加载成功，行数断言通过。
- [ ] 玩家 10 级属性与旧常量一致（HP 1000 / 物攻 34），升级/切职业后按真实表曲线变化。
- [ ] `combatparamlist` 生效：伤害日志中的暴击/减伤/元素系数非恒零。
- [ ] 副本内可完成一次升级，HUD 与日志同步。
- [ ] MP 条显示、消耗、回复、不足拒绝完整可用。
- [ ] 技能倍率在 1 级时与现状一致，回归全绿。
- [ ] 编译 0 error，`docs/p9-tasks.md` 登记 S3 与验证证据。

## 12. 已知差异与风险

| 项 | 说明 |
|---|---|
| 暴击率偏高 | 现公式下 10 级战士约 66%；D1b 决定先观测，若影响手感再加“评分→百分比”曲线 |
| 经验表语义假设 | `playerlevel.Exp` 按“升到该级所需经验”解释；若实际为累计值，仅影响升级节奏，不改架构 |
| MP 消耗非原版 | 原版技能脚本无 MP 字段，按技能类别常量近似 |
| 属性 ID 映射 | 1/2/3/4 = 力/敏/智/体 由换算系数反推，已用战士/法师系数交叉验证 |
| 敌人数值同曲线 | 不接 `xentitystatistics`（FMK 表类字段缺失），怪物差异仍靠家族倍率/精英倍率 |
| 归一化按职业 | 每个职业在 10 级都锚定 HP 1000/物攻 34，跨职业切换不跳变 |

## 13. 后续（可选）

- 属性面板 UI（消费 `attributelist` / `characterattributes` 分组与战力）。
- 技能树 / 技能等级加点（`SkillTreeConfigTable` + `AddSkillPoint`）。
- 装备/强化/宝石接入 `XAttributes.Add/AddPercent` 三层。
- 暴击/命中评分曲线细化，替换现公式。
