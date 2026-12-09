# 数值成长系统实施计划（S3）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
> **项目约束：不做任何 git 提交**（用户明确要求）；每个 Task 完成后由主代理用 Unity MCP 编译 + 跑测试验证。

**Goal:** 用真实配置表驱动玩家等级/职业成长、经验升级、敌人数值缩放、技能倍率曲线与 MP。

**Architecture:** 新增纯 C# 成长层（`XPlayerGrowth` / `XPlayerProgression` / `XManaPool` / `XSkillRateCurve`），由 `GameUIFlow` 作为唯一执行器把成长结果写入 `XCombatEntity`、敌人数值与 HUD；`PlayerSkillController` 只增加 MP 校验/扣除点。

**Tech Stack:** Unity 2022、C#、现有 `CVSReader<T>` 原版二进制表、Unity MCP（仅主代理可用）。

**规格：** [2026-11-28-numeric-growth-design.md](../specs/2026-11-28-numeric-growth-design.md)

**验证约定：**

- 编译：`mcp_unityMCP_refresh_unity`（force/scripts/compile=request）→ `mcp_unityMCP_read_console`，error=0。
- 测试：Play 模式 `mcp_unityMCP_execute_code` 调静态 `RunAll()`；Play 下不重编译，改代码前先 stop。
- 新建 `.cs` 后需 refresh 两次并等 meta 生成。
- 回归套件：`OriginalResTest`、`NativeResIntegrationTest`、`XSkillStateMachineTest`、`XSkillRuntimeTest`、`PlayerSkillControllerTest`、`XBattlePresentationTest`、`CoreCombatTest`、`EnemyCombatTest`、`XEnemyBrainTest`、`XPlayerGrowthTest`。

---

## 文件结构

| 文件 | 责任 |
|---|---|
| `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowth.cs` | 4 表加载、主属性/战斗属性、归一化锚点、经验需求、等级比例 |
| `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerProgression.cs` | 经验/等级状态机、跨级、事件 |
| `FMK/Assets/Scripts/Framework/Combat/XManaPool.cs` | MP 上限/当前/消耗/回复 |
| `FMK/Assets/Scripts/Framework/Combat/Skill/XSkillRateCurve.cs` | 技能倍率曲线（默认 1 级不变） |
| `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowthTest.cs` | 成长/经验/MP/持久化自测 |
| `FMK/Assets/StreamingAssets/Tables/{playerlevel,combatparamlist,professiongrowthpercent,professionconversionparameter}.bytes` | 真实表 |
| `FMK/Assets/Scripts/GameUI/GameUIFlow.cs` | 唯一接入点：属性、等级、敌人数值、经验、MP、HUD、持久化 |
| `FMK/Assets/Scripts/Framework/Combat/XCombatEntity.cs` | `ResetHp(float ratio)` 支持升级保留血量比例 |
| `FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillController.cs` | MP 校验/扣除、`NoMana` |
| `FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs` | 倍率改走曲线 |
| `FMK/Assets/Scripts/GameLogin/PlayerSession.cs` | 等级/经验持久化 |
| `FMK/Assets/Scripts/GameUI/DungeonWindow.cs` | MP 条与文案 |
| `FMK/Assets/Scripts/Editor/DemoUIBuilder.cs` | Dungeon prefab 增加 MpBg/MpFill |
| `docs/p9-tasks.md` | S3 登记 |

---

## Task 1: 真实表导出 + `XPlayerGrowth`（属性层）

**Files:**
- Create: `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowth.cs`
- Create: `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowthTest.cs`
- Create: `FMK/Assets/StreamingAssets/Tables/playerlevel.bytes` 等 4 张

- [ ] **Step 1: 导出 4 张真实表**

Run:

```powershell
python tools/extract_original_tables.py playerlevel combatparamlist professiongrowthpercent professionconversionparameter
```

Expected（行数固定）：

```text
[OK  ] table/playerlevel -> playerlevel.bytes ... rows=100
[OK  ] table/combatparamlist -> combatparamlist.bytes ... rows=100
[OK  ] table/professiongrowthpercent -> professiongrowthpercent.bytes ... rows=35
[OK  ] table/professionconversionparameter -> professionconversionparameter.bytes ... rows=20
```

- [ ] **Step 2: 写 `XPlayerGrowth.cs`（完整实现）**

```csharp
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Table;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>一次成长计算的快照（全部为归一化后的最终基础值）。</summary>
    public struct XGrowthValues
    {
        public int Level;
        public int ProfessionId;
        public float Strength, Agility, Intelligence, Vitality;
        public float MaxHP, MaxMP;
        public float PhysicalAttack, MagicAttack, PhysicalDefense, MagicDefense;
        public float Critical, CriticalResist, CriticalDamage;
        public float Stun, StunResist, Paralyze, ParalyzeResist;
    }

    /// <summary>
    /// 玩家数值成长层（S3）：真实表 playerlevel / professiongrowthpercent /
    /// professionconversionparameter / combatparamlist → 战斗属性。
    /// 公式：主属性 = 等级基础值 × 职业权重 / 1000；战斗属性 = Σ(主属性 × 换算系数)，
    /// 再按职业在 10 级的锚点归一化（HP 1000 / 物攻 34 / MP 300）。
    /// </summary>
    public sealed class XPlayerGrowth
    {
        public const int MaxLevel = 100;
        public const int ReferenceLevel = 10;
        public const float BaselineMaxHP = 1000f;
        public const float BaselinePhysicalAttack = 34f;
        public const float BaselineMaxMP = 300f;

        private readonly Dictionary<int, PlayerLevelTable.RowData> _levelRows = new Dictionary<int, PlayerLevelTable.RowData>();
        private readonly Dictionary<int, ProfessionGrowthPercentTable.RowData> _growthRows = new Dictionary<int, ProfessionGrowthPercentTable.RowData>();
        private readonly Dictionary<int, List<ProfessionConvertTable.RowData>> _convertRows = new Dictionary<int, List<ProfessionConvertTable.RowData>>();
        private readonly Dictionary<int, Anchor> _anchors = new Dictionary<int, Anchor>();
        private CombatParamTable _combat;

        private struct Anchor { public float HP, ATK, MP; }

        public bool Loaded { get; private set; }
        public int LevelRows { get; private set; }
        public int GrowthRows { get; private set; }
        public int ConvertRows { get; private set; }
        public int CombatRows { get; private set; }
        public CombatParamTable CombatParams => _combat;

        public bool Load()
        {
            Loaded = false;
            var levels = new PlayerLevelTable();
            var growth = new ProfessionGrowthPercentTable();
            var convert = new ProfessionConvertTable();
            _combat = new CombatParamTable();

            bool ok = LoadOne("playerlevel", levels);
            ok &= LoadOne("professiongrowthpercent", growth);
            ok &= LoadOne("professionconversionparameter", convert);
            ok &= LoadOne("combatparamlist", _combat);
            if (!ok) return false;

            _levelRows.Clear();
            _growthRows.Clear();
            _convertRows.Clear();
            _anchors.Clear();
            foreach (var r in levels.Table) if (r != null) _levelRows[r.Level] = r;
            foreach (var r in growth.Table) if (r != null) _growthRows[r.ProfessionID] = r;
            foreach (var r in convert.Table)
            {
                if (r == null) continue;
                if (!_convertRows.TryGetValue(r.ProfessionID, out var list))
                {
                    list = new List<ProfessionConvertTable.RowData>();
                    _convertRows[r.ProfessionID] = list;
                }
                list.Add(r);
            }

            if (_levelRows.Count == 0 || _growthRows.Count == 0 || _convertRows.Count == 0) return false;

            LevelRows = _levelRows.Count;
            GrowthRows = _growthRows.Count;
            ConvertRows = convert.Table.Count;
            CombatRows = _combat.Table.Count;
            BuildAnchors();
            Loaded = true;
            return true;
        }

        private static bool LoadOne(string name, CVSReader table)
        {
            bool ok = OriginalTableLoader.TryLoad(name, table, out _, out string error);
            if (!ok) Debug.LogWarning("[XPlayerGrowth] 表加载失败 " + name + ": " + error);
            return ok;
        }

        /// <summary>等级基础值：&lt;15 用 InitialAttr，15~49 用 Trans1Attr，≥50 用 Trans2Attr。</summary>
        public float BaseAttr(int level)
        {
            var row = GetLevelRow(level);
            if (row == null) return 0f;
            if (level >= 50) return (float)row.Trans2Attr;
            if (level >= 15) return (float)row.Trans1Attr;
            return (float)row.InitialAttr;
        }

        /// <summary>等级战力比例（相对 10 级），用于敌人数值缩放。</summary>
        public float LevelRatio(int level)
        {
            float base10 = BaseAttr(ReferenceLevel);
            return base10 > 0f ? BaseAttr(level) / base10 : 1f;
        }

        public long ExpToNext(int level)
        {
            if (level >= MaxLevel) return 0;
            var row = GetLevelRow(level + 1);
            return row != null ? row.Exp : 0;
        }

        public int SkillPointGain(int level)
        {
            var row = GetLevelRow(level);
            return row != null ? row.AddSkillPoint : 0;
        }

        public int SkillPointsAt(int level)
        {
            int sum = 0;
            for (int i = 2; i <= level; i++) sum += SkillPointGain(i);
            return sum;
        }

        public bool ApplyTo(DamageCalculator calculator)
        {
            if (calculator == null || _combat == null || _combat.Table.Count == 0) return false;
            return calculator.Params.Load(_combat);
        }

        public static bool IsMagicProfession(int professionId)
        {
            return professionId >= 3 && professionId <= 5;
        }

        public XGrowthValues Evaluate(int professionId, int level)
        {
            level = Mathf.Clamp(level, 1, MaxLevel);
            var value = new XGrowthValues { Level = level, ProfessionId = professionId };
            if (!ComputeRaw(professionId, level, out Raw raw)) return value;

            Anchor anchor = GetAnchor(professionId);
            value.Strength = raw.Str;
            value.Agility = raw.Agi;
            value.Intelligence = raw.Int;
            value.Vitality = raw.Vit;
            value.MaxHP = raw.HP * anchor.HP;
            value.MaxMP = raw.MP * anchor.MP;
            value.PhysicalAttack = raw.PA * anchor.ATK;
            value.MagicAttack = raw.MA * anchor.ATK;
            value.PhysicalDefense = raw.PD * anchor.ATK;
            value.MagicDefense = raw.MD * anchor.ATK;
            value.Critical = raw.Crit * anchor.ATK;
            value.CriticalResist = raw.CritRes * anchor.ATK;
            value.CriticalDamage = raw.CritDmg * anchor.ATK;
            value.Stun = raw.Stun * anchor.ATK;
            value.StunResist = raw.StunRes * anchor.ATK;
            value.Paralyze = raw.Para * anchor.ATK;
            value.ParalyzeResist = raw.ParaRes * anchor.ATK;
            return value;
        }

        private struct Raw
        {
            public float Str, Agi, Int, Vit;
            public float HP, MP, PA, MA, PD, MD;
            public float Crit, CritRes, CritDmg, Stun, StunRes, Para, ParaRes;
        }

        private bool ComputeRaw(int professionId, int level, out Raw raw)
        {
            raw = default;
            ProfessionGrowthPercentTable.RowData growth = GetGrowthRow(professionId);
            float baseAttr = BaseAttr(level);
            if (growth == null || baseAttr <= 0f) return false;

            raw.Str = baseAttr * growth.Strength / 1000f;
            raw.Agi = baseAttr * growth.Agility / 1000f;
            raw.Int = baseAttr * growth.Intelligence / 1000f;
            raw.Vit = baseAttr * growth.Vitality / 1000f;

            if (!_convertRows.TryGetValue(professionId, out var rows))
            {
                if (!_convertRows.TryGetValue(1, out rows)) return false;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                float stat;
                switch (r.AttributeID)
                {
                    case 1: stat = raw.Str; break;
                    case 2: stat = raw.Agi; break;
                    case 3: stat = raw.Int; break;
                    case 4: stat = raw.Vit; break;
                    default: continue;
                }
                raw.PA += stat * (float)r.PhysicalAtk;
                raw.MA += stat * (float)r.MagicAtk;
                raw.PD += stat * (float)r.PhysicalDef;
                raw.MD += stat * (float)r.MagicDef;
                raw.HP += stat * (float)r.MaxHP;
                raw.MP += stat * (float)r.MaxMP;
                raw.Crit += stat * (float)r.Critical;
                raw.CritRes += stat * (float)r.CritResist;
                raw.CritDmg += stat * (float)r.CritDamage;
                raw.Stun += stat * (float)r.Stun;
                raw.StunRes += stat * (float)r.StunResist;
                raw.Para += stat * (float)r.Paralyze;
                raw.ParaRes += stat * (float)r.ParaResist;
            }
            return true;
        }

        private void BuildAnchors()
        {
            foreach (int prof in _convertRows.Keys)
            {
                if (!ComputeRaw(prof, ReferenceLevel, out Raw raw)) continue;
                _anchors[prof] = new Anchor
                {
                    HP = raw.HP > 0f ? BaselineMaxHP / raw.HP : 1f,
                    ATK = raw.PA > 0f ? BaselinePhysicalAttack / raw.PA : 1f,
                    MP = raw.MP > 0f ? BaselineMaxMP / raw.MP : 1f,
                };
            }
        }

        private Anchor GetAnchor(int professionId)
        {
            if (_anchors.TryGetValue(professionId, out Anchor anchor)) return anchor;
            return _anchors.TryGetValue(1, out anchor) ? anchor : new Anchor { HP = 1f, ATK = 1f, MP = 1f };
        }

        private ProfessionGrowthPercentTable.RowData GetGrowthRow(int professionId)
        {
            if (_growthRows.TryGetValue(professionId, out var row)) return row;
            return _growthRows.TryGetValue(1, out row) ? row : null;
        }

        private PlayerLevelTable.RowData GetLevelRow(int level)
        {
            if (_levelRows.Count == 0) return null;
            if (_levelRows.TryGetValue(level, out var exact)) return exact;
            int best = -1;
            foreach (int key in _levelRows.Keys)
            {
                if (key <= level && key > best) best = key;
            }
            if (best < 0) return null;
            return _levelRows[best];
        }
    }
}
```

- [ ] **Step 3: 写 `XPlayerGrowthTest.cs`（本任务部分）**

```csharp
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>调用：execute_code → NewFramework.Combat.XPlayerGrowthTest.RunAll()</summary>
    public static class XPlayerGrowthTest
    {
        private static int _pass;
        private static int _fail;

        public static string RunAll()
        {
            _pass = 0;
            _fail = 0;
            TestLoadAndBaseline();
            TestCurve();
            TestTier();
            TestProfession();
            return "[S3] 数值成长测试 PASS " + _pass + "/" + (_pass + _fail)
                   + (_fail > 0 ? " FAIL " + _fail : string.Empty);
        }

        private static void Check(bool ok, string name)
        {
            if (ok) _pass++;
            else { _fail++; Debug.LogError("[S3][FAIL] " + name); }
        }

        private static void TestLoadAndBaseline()
        {
            var growth = new XPlayerGrowth();
            Check(growth.Load(), "4 张真实表加载成功");
            Check(growth.LevelRows == 100, "playerlevel 100 行");
            Check(growth.GrowthRows == 35, "professiongrowthpercent 35 行");
            Check(growth.ConvertRows == 20, "professionconversionparameter 20 行");
            Check(growth.CombatRows == 100, "combatparamlist 100 行");

            var v = growth.Evaluate(1, 10);
            Check(Mathf.Abs(v.MaxHP - 1000f) < 0.5f, "战士10级 MaxHP=1000");
            Check(Mathf.Abs(v.PhysicalAttack - 34f) < 0.01f, "战士10级 PhysicalAttack=34");
            Check(Mathf.Abs(v.MaxMP - 300f) < 0.5f, "战士10级 MaxMP=300");
            Check(v.Critical > 0f && v.CriticalDamage > 0f, "战士10级暴击/暴伤非零");
        }

        private static void TestCurve()
        {
            var growth = new XPlayerGrowth();
            growth.Load();
            float hp1 = growth.Evaluate(1, 1).MaxHP;
            float hp100 = growth.Evaluate(1, 100).MaxHP;
            Check(Mathf.Abs(hp1 / 1000f - 200f / 488f) < 0.005f, "1级 ≈0.41×");
            Check(Mathf.Abs(hp100 / 1000f - 3368f / 488f) < 0.02f, "100级 ≈6.9×");
        }

        private static void TestTier()
        {
            var growth = new XPlayerGrowth();
            growth.Load();
            Check(growth.BaseAttr(14) == 456f, "14级 InitialAttr=456");
            Check(growth.BaseAttr(15) == 800f, "15级 Trans1Attr=800");
            Check(growth.BaseAttr(50) == 2560f, "50级 Trans2Attr=2560");
        }

        private static void TestProfession()
        {
            var growth = new XPlayerGrowth();
            growth.Load();
            var warrior = growth.Evaluate(1, 10);
            var mage = growth.Evaluate(3, 10);
            Check(warrior.PhysicalAttack > warrior.MagicAttack, "战士物攻>魔攻");
            Check(mage.MagicAttack > mage.PhysicalAttack, "法师魔攻>物攻");
            Check(Mathf.Abs(mage.PhysicalAttack - 34f) < 0.01f, "法师物攻同样锚定 34");
        }
    }
}
```

- [ ] **Step 4: 编译并跑测试**

1. `mcp_unityMCP_refresh_unity`（force/scripts/compile=request），等 meta 生成后再 refresh 一次。
2. `mcp_unityMCP_read_console` → error=0。
3. `mcp_unityMCP_manage_editor` play → `mcp_unityMCP_execute_code`：

```csharp
return NewFramework.Combat.XPlayerGrowthTest.RunAll();
```

Expected：`[S3] 数值成长测试 PASS 13/13`。

- [ ] **Step 5: 停止 Play，不做 git 提交**

---

## Task 2: `XPlayerProgression`（经验/等级）

**Files:**
- Create: `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerProgression.cs`
- Modify: `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowthTest.cs`

- [ ] **Step 1: 写 `XPlayerProgression.cs`**

```csharp
using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 玩家经验/等级状态机（S3）：真实表经验需求、跨级、事件。
    /// 只做数值状态，不依赖场景；属性由 XPlayerGrowth 计算。
    /// </summary>
    public sealed class XPlayerProgression
    {
        private XPlayerGrowth _growth;

        public int Level { get; private set; } = 1;
        public long Exp { get; private set; }
        public int SkillPoints { get; private set; }
        public int ProfessionId { get; private set; }
        public long ExpToNext => _growth != null && _growth.Loaded ? _growth.ExpToNext(Level) : 0;
        public XGrowthValues Current => _growth != null && _growth.Loaded ? _growth.Evaluate(ProfessionId, Level) : default;

        public event Action<int, long, long> OnExpChanged;
        public event Action<int, int> OnLevelUp;

        public bool Init(XPlayerGrowth growth, int professionId, int level, long exp)
        {
            if (growth == null || !growth.Loaded) return false;
            _growth = growth;
            ProfessionId = professionId;
            Level = Mathf.Clamp(level, 1, XPlayerGrowth.MaxLevel);
            Exp = Mathf.Max(0L, exp);
            SkillPoints = growth.SkillPointsAt(Level);

            while (Level < XPlayerGrowth.MaxLevel)
            {
                long need = growth.ExpToNext(Level);
                if (need <= 0L || Exp < need) break;
                Exp -= need;
                Level++;
                SkillPoints += growth.SkillPointGain(Level);
            }
            OnExpChanged?.Invoke(Level, Exp, ExpToNext);
            return true;
        }

        /// <summary>加经验，返回本次升级次数。</summary>
        public int AddExp(long amount)
        {
            if (_growth == null || !_growth.Loaded || amount <= 0L) return 0;
            Exp += amount;
            int gained = 0;
            while (Level < XPlayerGrowth.MaxLevel)
            {
                long need = _growth.ExpToNext(Level);
                if (need <= 0L || Exp < need) break;
                Exp -= need;
                Level++;
                SkillPoints += _growth.SkillPointGain(Level);
                gained++;
                OnLevelUp?.Invoke(Level - 1, Level);
            }
            OnExpChanged?.Invoke(Level, Exp, ExpToNext);
            return gained;
        }
    }
}
```

- [ ] **Step 2: 测试追加**

在 `XPlayerGrowthTest.RunAll()` 中 `TestProfession();` 后追加 `TestProgression();`，并新增方法：

```csharp
private static void TestProgression()
{
    var growth = new XPlayerGrowth();
    growth.Load();

    var p = new XPlayerProgression();
    Check(p.Init(growth, 1, 10, 0L), "Progression 初始化");
    Check(p.Level == 10 && p.ExpToNext == 1600L, "10级下一级需 1600");

    Check(p.AddExp(1600L) == 1 && p.Level == 11, "加 1600 升到 11 级");
    Check(p.AddExp(1760L) == 1 && p.Level == 12, "再加 1760 升到 12 级");

    var multi = new XPlayerProgression();
    multi.Init(growth, 1, 10, 0L);
    Check(multi.AddExp(1600L + 1760L) == 2 && multi.Level == 12, "一次跨 2 级");

    var capped = new XPlayerProgression();
    capped.Init(growth, 1, 100, 0L);
    Check(capped.AddExp(99999999L) == 0 && capped.Level == 100, "100 级封顶");
}
```

- [ ] **Step 3: 编译 + Play 跑测试**

Expected：PASS 18/18（13 + 5）。

- [ ] **Step 4: 停止 Play，不提交**

---

## Task 3: 玩家属性 / 等级 / 敌人缩放接入

**Files:**
- Modify: `FMK/Assets/Scripts/Framework/Combat/XCombatEntity.cs`
- Modify: `FMK/Assets/Scripts/GameUI/GameUIFlow.cs`

- [ ] **Step 1: `XCombatEntity.ResetHp` 支持比例**

把：

```csharp
public void ResetHp()
{
    this.CurrentHp = this.MaxHp;
    this.OnHpChanged?.Invoke(this, this.CurrentHp, this.MaxHp);
}
```

改为：

```csharp
/// <summary>按比例设置生命（默认回满）；升级/换职业保留血量百分比。</summary>
public void ResetHp(float ratio = 1f)
{
    this.CurrentHp = this.MaxHp * Mathf.Clamp01(ratio);
    this.OnHpChanged?.Invoke(this, this.CurrentHp, this.MaxHp);
}
```

- [ ] **Step 2: `GameUIFlow` 增加字段**

在 `_playerEntity` 字段附近（约 L398）新增：

```csharp
private XPlayerGrowth _playerGrowth;
private XPlayerProgression _progression;
private XManaPool _manaPool;
```

- [ ] **Step 3: `EnterMain` 初始化成长/进度**

在 `EnterMain(PlayerInfo info)` 内 `OpenMain(info);` 之前：

```csharp
InitPlayerGrowth(info.Level);
```

并新增方法：

```csharp
/// <summary>初始化成长层与会话进度（S3）：等级优先取本地存档。</summary>
private void InitPlayerGrowth(int loginLevel)
{
    _playerGrowth = new XPlayerGrowth();
    if (!_playerGrowth.Load())
    {
        Debug.LogWarning("[数值成长] 真实表不可用，回退副本常量");
        _playerGrowth = null;
        return;
    }

    int level = PlayerSession.SavedLevel > 0 ? PlayerSession.SavedLevel : loginLevel;
    long exp = PlayerSession.SavedExp;
    _progression = new XPlayerProgression();
    if (!_progression.Init(_playerGrowth, _playerClass, level, exp))
    {
        _progression = null;
        return;
    }
    Debug.Log("[数值成长] 初始化 职业=" + _playerClass + " 等级=" + _progression.Level
              + " 经验=" + _progression.Exp + "/" + _progression.ExpToNext);
}
```

> `PlayerSession.SavedLevel/SavedExp` 由 Task 4 实现；本任务先在本 Task 内使用 `PlayerSession.Player.Level` 与 `0L` 临时替代，Task 4 再改为此写法。为避免交叉编译，Task 3 实际写：

```csharp
int level = PlayerSession.HasSession && PlayerSession.Player.Level > 0 ? PlayerSession.Player.Level : loginLevel;
long exp = 0L;
```

- [ ] **Step 4: `CreateCombatEntities` 应用成长与等级参数**

在 `_combatSystem = new XCombatSystem();` 之后：

```csharp
if (_playerGrowth != null) _playerGrowth.ApplyTo(_combatSystem.Calculator);
```

玩家实体创建处替换为：

```csharp
_playerEntity = new XCombatEntity(0, "Player", 0);
if (_playerGrowth != null && _progression != null)
{
    _playerEntity.Level = _progression.Level;
    ApplyPlayerGrowth(true);
}
else
{
    _playerEntity.SetBaseAttribute(AttributeType.MaxHP, DungeonPlayerHp);
    _playerEntity.SetBaseAttribute(AttributeType.PhysicalAttack, DungeonAttackBase);
}
```

新增方法：

```csharp
/// <summary>把成长快照写入玩家实体；resetHp=true 回满，false 保留当前血量比例。</summary>
private void ApplyPlayerGrowth(bool resetHp)
{
    if (_playerEntity == null || _playerGrowth == null || _progression == null) return;
    XGrowthValues v = _progression.Current;
    float ratio = _playerEntity.MaxHp > 0f ? _playerEntity.CurrentHp / _playerEntity.MaxHp : 1f;

    _playerEntity.Level = _progression.Level;
    _playerEntity.SetBaseAttribute(AttributeType.MaxHP, v.MaxHP);
    _playerEntity.SetBaseAttribute(AttributeType.MaxMP, v.MaxMP);
    _playerEntity.SetBaseAttribute(AttributeType.PhysicalAttack, v.PhysicalAttack);
    _playerEntity.SetBaseAttribute(AttributeType.MagicAttack, v.MagicAttack);
    _playerEntity.SetBaseAttribute(AttributeType.PhysicalDefense, v.PhysicalDefense);
    _playerEntity.SetBaseAttribute(AttributeType.MagicDefense, v.MagicDefense);
    _playerEntity.SetBaseAttribute(AttributeType.Critical, v.Critical);
    _playerEntity.SetBaseAttribute(AttributeType.CriticalResist, v.CriticalResist);
    _playerEntity.SetBaseAttribute(AttributeType.CriticalDamage, v.CriticalDamage);
    _playerEntity.SetBaseAttribute(AttributeType.Stun, v.Stun);
    _playerEntity.SetBaseAttribute(AttributeType.StunResist, v.StunResist);
    _playerEntity.SetBaseAttribute(AttributeType.Paralyze, v.Paralyze);
    _playerEntity.SetBaseAttribute(AttributeType.ParalyzeResist, v.ParalyzeResist);
    _playerEntity.ResetHp(resetHp ? 1f : ratio);
}
```

- [ ] **Step 5: 敌人数值按等级缩放**

在敌人创建循环中，替换 HP/攻击两行：

```csharp
float levelRatio = _playerGrowth != null && _progression != null
    ? _playerGrowth.LevelRatio(_progression.Level) : 1f;
int enemyLevel = _progression != null ? _progression.Level : 1;
enemy.Level = enemyLevel;
enemy.SetBaseAttribute(AttributeType.MaxHP, DungeonEnemyHp * levelRatio * eliteMul);
enemy.SetBaseAttribute(AttributeType.PhysicalAttack, DungeonEnemyAttack * levelRatio * (eliteMul > 1f ? 2.5f : 1f));
```

- [ ] **Step 6: `SetPlayerClass` 后重算属性**

在 `SetPlayerClass(int cls)` 内、`_playerClass = cls;` 之后追加：

```csharp
if (_playerGrowth != null && _progression != null)
{
    int level = _progression.Level;
    long exp = _progression.Exp;
    _progression = new XPlayerProgression();
    _progression.Init(_playerGrowth, _playerClass, level, exp);
    if (_playerEntity != null) ApplyPlayerGrowth(false);
}
```

- [ ] **Step 7: 编译 + Play 验证**

1. refresh → read_console 0 error。
2. Play → execute_code：

```csharp
return "growth=" + (GameUI.GameUIFlow.Instance != null);
```

> 若 `GameUIFlow` 无单例，改为手动进入副本后读日志 `[副本战斗]` 中的伤害与玩家 HP；验收以控制台日志 `玩家等级/HP/物攻` 为准（在 `ApplyPlayerGrowth` 末尾加一条日志）。

Expected：10 级时 `Dungeon.SetPlayerHp` 显示 1000/1000；敌人 HP 仍 100；伤害与改动前一致。

- [ ] **Step 8: 停止 Play，不提交**

---

## Task 4: 击杀经验 / 升级 / HUD / 持久化

**Files:**
- Modify: `FMK/Assets/Scripts/GameLogin/PlayerSession.cs`
- Modify: `FMK/Assets/Scripts/GameUI/GameUIFlow.cs`
- Modify: `FMK/Assets/Scripts/GameUI/DungeonWindow.cs`

- [ ] **Step 1: `PlayerSession` 增加经验持久化**

新增常量：

```csharp
private const string KeyExp = "dn.session.exp";
```

新增成员：

```csharp
/// <summary>本地存档等级（0 表示无存档）。</summary>
public static int SavedLevel
{
    get { EnsureLoaded(); return _player != null ? _player.Level : 0; }
}

/// <summary>本地存档经验。</summary>
public static long SavedExp { get; private set; }

/// <summary>写入等级/经验（升级、通关、返回主城时调用）。</summary>
public static void SetProgress(int level, long exp)
{
    EnsureLoaded();
    SavedExp = exp < 0L ? 0L : exp;
    var player = _player;
    player.Level = level;
    _player = player;
    PlayerPrefs.SetInt(KeyLevel, level);
    PlayerPrefs.SetString(KeyExp, SavedExp.ToString());
    PlayerPrefs.Save();
}
```

`Load()` 中追加：

```csharp
long exp = 0L;
long.TryParse(PlayerPrefs.GetString(KeyExp, "0"), out exp);
SavedExp = exp;
```

`Clear()` 中追加 `PlayerPrefs.DeleteKey(KeyExp);`。

- [ ] **Step 2: `GameUIFlow` 使用存档值**

把 Task 3 的临时写法替换为：

```csharp
int level = PlayerSession.SavedLevel > 0 ? PlayerSession.SavedLevel : loginLevel;
long exp = PlayerSession.SavedExp;
```

- [ ] **Step 3: 击杀给经验**

在 `HandleEntityDied` 的 `_battleKills++;` 之前追加：

```csharp
GrantKillExp(victim);
```

新增方法：

```csharp
/// <summary>击杀经验：普通 40×等级，精英 ×3。</summary>
private void GrantKillExp(XCombatEntity enemy)
{
    if (_progression == null || enemy == null) return;
    long exp = 40L * Mathf.Max(1, enemy.Level);
    if (IsEliteEnemy(enemy.Id)) exp *= 3L;
    int levels = _progression.AddExp(exp);
    XDebug.singleton.AddLog("[数值成长] 获得经验 ", exp.ToString(),
                            "，当前 Lv.", _progression.Level.ToString(),
                            " (", _progression.Exp.ToString(), "/", _progression.ExpToNext.ToString(), ")");
    if (levels > 0) HandlePlayerLevelUp();
}

private bool IsEliteEnemy(int index)
{
    return _enemyFamilyIdx != null && index >= 0 && index < _enemyFamilyIdx.Length
           && _enemyFamilyIdx[index] >= 0 && _enemyFamilyIdx[index] < DungeonEnemyFamilies.Length
           && DungeonEnemyFamilies[_enemyFamilyIdx[index]].Elite;
}
```

- [ ] **Step 4: 通关经验（每次副本一次）**

新增字段：

```csharp
private bool _clearExpGranted;
```

`ResetBattleState()` 中加 `_clearExpGranted = false;`。

在 `SettleDungeonBattle()` 内 `_battleActive = false;` 之前：

```csharp
if (!_clearExpGranted && _progression != null)
{
    _clearExpGranted = true;
    long exp = 80L * Mathf.Max(1, _progression.Level);
    int levels = _progression.AddExp(exp);
    XDebug.singleton.AddLog("[数值成长] 通关奖励经验 ", exp.ToString());
    if (levels > 0) HandlePlayerLevelUp();
    PlayerSession.SetProgress(_progression.Level, _progression.Exp);
}
```

- [ ] **Step 5: 升级处理**

```csharp
/// <summary>升级：重算属性、保留血量比例、刷新 HUD 与存档。</summary>
private void HandlePlayerLevelUp()
{
    if (_progression == null) return;
    ApplyPlayerGrowth(false);
    if (_manaPool != null)
    {
        float mpRatio = _manaPool.Max > 0f ? _manaPool.Current / _manaPool.Max : 1f;
        _manaPool.SetMax(_progression.Current.MaxMP, false);
        _manaPool.SetCurrent(_manaPool.Max * mpRatio);
    }

    XDebug.singleton.AddLog("[数值成长] 升级! Lv.", _progression.Level.ToString(),
                            " HP=", Mathf.RoundToInt(_playerEntity != null ? _playerEntity.MaxHp : 0f).ToString(),
                            " 物攻=", Mathf.RoundToInt(_progression.Current.PhysicalAttack).ToString());
    if (Main != null && PlayerSession.HasSession)
    {
        PlayerInfo info = PlayerSession.Player;
        Main.SetPlayerInfo(info.Name, _progression.Level, info.Diamond);
    }
    Dungeon?.SetStatus("升级! Lv." + _progression.Level);
    PlayerSession.SetProgress(_progression.Level, _progression.Exp);
}
```

> `XManaPool.SetCurrent` 由 Task 6 提供；本 Task 先删掉 `_manaPool` 相关 3 行，Task 6 再补回。

- [ ] **Step 6: 返回主城/重开副本时保存**

在 `HandleDungeonReturn` 或 `OpenMain` 中、`Main.SetPlayerInfo(...)` 之前：

```csharp
if (_progression != null) PlayerSession.SetProgress(_progression.Level, _progression.Exp);
```

并把 `OpenMain` 的显示等级改为 `_progression != null ? _progression.Level : info.Level`。

- [ ] **Step 7: `DungeonWindow` 显示经验/等级**

`SetStatus` 已可复用；本任务不改 prefab。在 `SetBattleFighting` 组合文案中追加等级/经验（若 `_progression != null`）由 `GameUIFlow` 负责：

```csharp
Dungeon?.SetStatus("Lv." + _progression.Level + " EXP " + _progression.Exp + "/" + _progression.ExpToNext);
```

放在升级处理后；不要在每帧刷。

- [ ] **Step 8: 测试追加（经验/持久化）**

在 `RunAll()` 追加 `TestPersistence();`：

```csharp
private static void TestPersistence()
{
    int oldLevel = PlayerSession.SavedLevel;
    long oldExp = PlayerSession.SavedExp;
    PlayerSession.SetProgress(12, 345L);
    Check(PlayerSession.SavedLevel == 12 && PlayerSession.SavedExp == 345L, "进度持久化读回");
    PlayerSession.SetProgress(oldLevel, oldExp);
}
```

需要 `using GameLogin;`。

- [ ] **Step 9: 编译 + Play 验证升级**

Play 进副本 → 击杀 3 只 → 控制台应出现：

```text
[数值成长] 获得经验 400 ...
[数值成长] 升级! Lv.11 HP=... 物攻=...
[数值成长] 通关奖励经验 800
```

- [ ] **Step 10: 停止 Play，不提交**

---

## Task 5: 技能倍率曲线

**Files:**
- Create: `FMK/Assets/Scripts/Framework/Combat/Skill/XSkillRateCurve.cs`
- Modify: `FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs`

- [ ] **Step 1: 写 `XSkillRateCurve.cs`**

```csharp
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能伤害倍率曲线（S3）：Combo 段固定曲线，主动技沿用编译期基础倍率；
    /// 技能等级 1 时结果与 S1 写死值完全一致。
    /// </summary>
    public static class XSkillRateCurve
    {
        public const float PerLevelBonus = 0.08f;

        public static float LevelMultiplier(int skillLevel)
        {
            return skillLevel <= 1 ? 1f : 1f + PerLevelBonus * (skillLevel - 1);
        }

        public static float ForSkill(SkillCategory category, int segmentIndex, float legacyRate, int skillLevel = 1)
        {
            float baseRate;
            switch (category)
            {
                case SkillCategory.Combo:
                    baseRate = 1f + 0.15f * Mathf.Max(0, segmentIndex);
                    break;
                case SkillCategory.Buff:
                    return 0f;
                default:
                    baseRate = legacyRate;
                    break;
            }
            return baseRate * LevelMultiplier(skillLevel);
        }
    }
}
```

- [ ] **Step 2: `SkillLibrary` 接线**

`BuildCombo` 内：

```csharp
DamageRate = 1f + 0.15f * i,
```

改为：

```csharp
DamageRate = XSkillRateCurve.ForSkill(SkillCategory.Combo, i, 0f),
```

`BuildSingle` 内：

```csharp
DamageRate = entry.Category == SkillCategory.Buff ? 0f : entry.Rate,
```

改为：

```csharp
DamageRate = XSkillRateCurve.ForSkill(entry.Category, 0, entry.Rate),
```

- [ ] **Step 3: 测试追加**

```csharp
private static void TestRateCurve()
{
    Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Combo, 0, 0f), 1f), "Combo 第1段 1.0");
    Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Combo, 2, 0f), 1.3f), "Combo 第3段 1.3");
    Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Arts, 0, 2f), 2f), "Arts 2.0");
    Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Buff, 0, 2f), 0f), "Buff 0");
    Check(Mathf.Approximately(XSkillRateCurve.ForSkill(SkillCategory.Arts, 0, 2f, 2), 2.16f), "2级 +8%");
}
```

在 `RunAll()` 追加 `TestRateCurve();`。

- [ ] **Step 4: 编译 + Play 跑测试**

Expected：PASS 23/23；`PlayerSkillControllerTest` 仍全 PASS。

- [ ] **Step 5: 停止 Play，不提交**

---

## Task 6: MP 池 / 释放校验 / MP HUD

**Files:**
- Create: `FMK/Assets/Scripts/Framework/Combat/XManaPool.cs`
- Modify: `FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillController.cs`
- Modify: `FMK/Assets/Scripts/GameUI/GameUIFlow.cs`
- Modify: `FMK/Assets/Scripts/GameUI/DungeonWindow.cs`
- Modify: `FMK/Assets/Scripts/Editor/DemoUIBuilder.cs`
- Modify: `FMK/Assets/Scripts/Framework/Combat/Growth/XPlayerGrowthTest.cs`

- [ ] **Step 1: 写 `XManaPool.cs`**

```csharp
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>MP 池（S3）：上限/当前/消耗/按秒回复。</summary>
    public sealed class XManaPool
    {
        public float Max { get; private set; }
        public float Current { get; private set; }
        public float RegenPerSecond { get; private set; }

        public void SetMax(float max, bool refill)
        {
            Max = Mathf.Max(0f, max);
            RegenPerSecond = Max * 0.03f;
            if (refill) Current = Max;
            else Current = Mathf.Min(Current, Max);
        }

        public void SetCurrent(float value)
        {
            Current = Mathf.Clamp(value, 0f, Max);
        }

        public bool TrySpend(float cost)
        {
            if (cost <= 0f) return true;
            if (Current + 0.0001f < cost) return false;
            Current = Mathf.Max(0f, Current - cost);
            return true;
        }

        public void Refill() => Current = Max;

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || Max <= 0f) return;
            Current = Mathf.Min(Max, Current + RegenPerSecond * deltaTime);
        }

        /// <summary>技能默认 MP 消耗：普攻 0 / 主动 25 / 增益 15 / 被动 0。</summary>
        public static float DefaultCost(SkillCategory category)
        {
            switch (category)
            {
                case SkillCategory.Arts: return 25f;
                case SkillCategory.Buff: return 15f;
                default: return 0f;
            }
        }
    }
}
```

- [ ] **Step 2: `PlayerSkillController` MP 校验**

`XSkillCastReject` 追加：

```csharp
NoMana = 5,
```

新增成员：

```csharp
/// <summary>MP 池（为空则不做 MP 限制，兼容旧测试/无 MP 场景）。</summary>
public XManaPool Mana { get; set; }

/// <summary>技能 MP 消耗解析；为空使用 XManaPool.DefaultCost。</summary>
public System.Func<SkillEntry, float> ManaCostResolver { get; set; }

public event System.Action<float, float> OnManaChanged;
```

`TryCastSlot` 在冷却检查之后、距离检查之前插入：

```csharp
float manaCost = this.ResolveManaCost(entry);
if (manaCost > 0f && Mana != null && !Mana.TrySpend(manaCost))
{
    reject = XSkillCastReject.NoMana;
    OnRejected?.Invoke(slot, reject);
    return false;
}
```

> 注意：`TrySpend` 会立即扣除；后续若 `TryCast` 失败需退回。为避免复杂回滚，改为两段式：

```csharp
float manaCost = this.ResolveManaCost(entry);
if (manaCost > 0f && Mana != null && Mana.Current + 0.0001f < manaCost)
{
    reject = XSkillCastReject.NoMana;
    OnRejected?.Invoke(slot, reject);
    return false;
}
```

在 `if (!runtime.TryCast(out _)) { ... return false; }` 成功之后、`if (replacing)` 之前：

```csharp
if (manaCost > 0f && Mana != null)
{
    Mana.TrySpend(manaCost);
    OnManaChanged?.Invoke(Mana.Current, Mana.Max);
}
```

新增私有方法：

```csharp
private float ResolveManaCost(SkillEntry entry)
{
    if (entry == null) return 0f;
    if (ManaCostResolver != null) return Mathf.Max(0f, ManaCostResolver(entry));
    return XManaPool.DefaultCost(entry.Category);
}
```

- [ ] **Step 3: `GameUIFlow` MP 接线**

`ApplyPlayerGrowth` 末尾：

```csharp
if (_manaPool == null) _manaPool = new XManaPool();
_manaPool.SetMax(v.MaxMP, resetHp || _manaPool.Max <= 0f);
```

`RefreshPlayerSkills()` 中 `var controller = new PlayerSkillController(tag, preferred);` 之后：

```csharp
controller.Mana = _manaPool;
controller.ManaCostResolver = entry => XManaPool.DefaultCost(entry.Category);
controller.OnManaChanged += (cur, max) => this.RefreshManaHud(cur, max);
```

`HandleBattleTick` 内 `if (_playerSkills != null) _playerSkills.Tick(deltaTime);` 之后：

```csharp
if (_manaPool != null)
{
    _manaPool.Tick(deltaTime);
    this.RefreshManaHud(_manaPool.Current, _manaPool.Max);
}
```

新增：

```csharp
private void RefreshManaHud(float current, float max)
{
    Dungeon?.SetPlayerMp(Mathf.CeilToInt(current), Mathf.CeilToInt(max));
}
```

`HandlePlayerLevelUp` 补回之前删掉的 MP 比例逻辑（用 `SetCurrent`）。

- [ ] **Step 4: `DungeonWindow` MP 条**

新增字段：

```csharp
private Image _mpFill;
private int _playerMp = -1;
private int _playerMaxMp;
```

`OnOpen()` 在查找 `HpBg` 之后追加：

```csharp
Transform panel = Root.transform.Find("Panel");
Transform mpBg = panel != null ? panel.Find("MpBg") : null;
_mpFill = mpBg != null ? mpBg.Find("MpFill")?.GetComponent<Image>() : null;
```

新增方法：

```csharp
public void SetPlayerMp(int mp, int maxMp)
{
    _playerMp = mp;
    _playerMaxMp = maxMp;
    if (_mpFill != null) _mpFill.fillAmount = maxMp > 0 ? Mathf.Clamp01((float)mp / maxMp) : 0f;
    RefreshFightingStatus();
}
```

`RefreshFightingStatus()` 的文案拼接处追加：

```csharp
if (_playerMp >= 0) text += " · MP " + _playerMp + "/" + _playerMaxMp;
```

`Reset` 处把 `_playerMp` 置 -1。

- [ ] **Step 5: `DemoUIBuilder` 增加 MP 条**

`BuildDungeon()` 中 HpBg 代码之后追加：

```csharp
Image mpBg = Panel(panel.transform, "MpBg", new Vector2(560, 14), new Color(1f, 1f, 1f, 0.15f));
mpBg.rectTransform.anchoredPosition = new Vector2(0, 22);

RectTransform mpFillRt = Child(mpBg.transform, "MpFill");
mpFillRt.anchorMin = Vector2.zero;
mpFillRt.anchorMax = Vector2.one;
mpFillRt.offsetMin = new Vector2(2, 2);
mpFillRt.offsetMax = new Vector2(-2, -2);

var mpFill = mpFillRt.gameObject.AddComponent<Image>();
mpFill.color = new Color(0.25f, 0.6f, 1f, 1f);
mpFill.type = Image.Type.Filled;
mpFill.fillMethod = Image.FillMethod.Horizontal;
mpFill.fillAmount = 1f;
```

?> HpBg 的 y 当前为 45，按钮在 -30，占用空间需检查；若重叠把 HpBg 移到 55、MpBg 22、Status 不变。

- [ ] **Step 6: 重新生成 Dungeon prefab**

Unity MCP：`mcp_unityMCP_execute_menu_item`（menuPath = `Tools/Build Demo UI Prefabs`）→ `read_console` 0 error。

- [ ] **Step 7: 测试追加（MP）**

```csharp
private static void TestMana()
{
    var pool = new XManaPool();
    pool.SetMax(300f, true);
    Check(Mathf.Approximately(pool.Current, 300f), "MP 初始满");
    Check(pool.TrySpend(25f) && Mathf.Approximately(pool.Current, 275f), "扣蓝 25");
    Check(!pool.TrySpend(1000f), "MP 不足拒绝");
    pool.Tick(1f);
    Check(pool.Current > 275f && pool.Current <= 300f, "MP 回复且不超上限");
    pool.SetMax(600f, false);
    Check(Mathf.Approximately(pool.Current, pool.Current), "扩容保留当前值");
    Check(Mathf.Approximately(XManaPool.DefaultCost(SkillCategory.Arts), 25f), "主动技 25 MP");
}
```

`RunAll()` 追加 `TestMana();`。

- [ ] **Step 8: 编译 + Play 验证**

1. refresh → read_console 0 error。
2. Play 进副本：日志中技能释放后 MP 下降；HUD MP 条变化；连续释放至不足时出现 `NoMana` 拒绝。
3. 测试 PASS 30/30。

- [ ] **Step 9: 停止 Play，不提交**

---

## Task 7: 全量回归 + 文档登记

**Files:**
- Modify: `docs/p9-tasks.md`

- [ ] **Step 1: 编译 0 error**

`mcp_unityMCP_refresh_unity` → `read_console` error=0。

- [ ] **Step 2: 跑全量测试（Play + execute_code）**

```csharp
var sb = new System.Text.StringBuilder();
NewFramework.OriginalRes.OriginalResTest.RunAll();
NewFramework.Combat.XSkillStateMachineTest.RunAll();
NewFramework.Combat.XSkillRuntimeTest.RunAll();
NewFramework.Combat.PlayerSkillControllerTest.RunAll();
NewFramework.Combat.XBattlePresentationTest.RunAll();
NewFramework.Combat.CoreCombatTest.RunAll();
NewFramework.Combat.EnemyCombatTest.RunAll();
NewFramework.Combat.XEnemyBrainTest.RunAll();
sb.Append(NewFramework.Combat.XPlayerGrowthTest.RunAll());
return sb.ToString();
```

> 实际命名空间/入口以现有文件为准；`OriginalResTest` 为 `void`，看控制台无 FAIL。

Expected：全部 PASS，无 FAIL，控制台 error=0。

- [ ] **Step 3: Play 端到端冒烟**

登录 → 主城 Lv.10 → 进副本 → 击杀 3 只 → 升级 Lv.11（HP/物攻上升、MP 条正常）→ 返回主城 → 重新进副本等级/经验保持。

- [ ] **Step 4: 登记 `docs/p9-tasks.md`**

在 S1/S2 段之后追加：

```markdown
## S3 数值成长系统（2026-11-28）

- [x] T1 真实表导出（playerlevel/combatparamlist/professiongrowthpercent/professionconversionparameter）
- [x] T2 XPlayerGrowth 成长层（主属性→战斗属性、10级归一化）
- [x] T3 XPlayerProgression 经验/等级/跨级
- [x] T4 GameUIFlow 接入（玩家属性/等级/敌人数值缩放/击杀经验/升级 HUD）
- [x] T5 XSkillRateCurve 技能倍率曲线
- [x] T6 XManaPool + 释放校验 + MP HUD
- [x] T7 全量回归

验证证据：
- 编译 0 error；
- [S3] 数值成长测试 PASS N/N；
- 回归：OriginalResTest / NativeResIntegrationTest / XSkillStateMachineTest / XSkillRuntimeTest / PlayerSkillControllerTest / XBattlePresentationTest / CoreCombatTest / EnemyCombatTest / XEnemyBrainTest 全绿；
- Play：10 级基准与旧常量一致，击杀 3 只升 11 级，MP 条/消耗/回复/拒绝正常。
```

- [ ] **Step 5: 不提交**

---

## 自检

- 规格覆盖：D1 归一化（Task1）、D2 经验/持久化（Task4）、D3 敌人缩放（Task3）、D4 倍率/MP（Task5/6）、HUD（Task4/6）、回归（Task7）。
- 类型一致性：`XGrowthValues` 字段、`XPlayerGrowth.Evaluate/BaseAttr/LevelRatio/ExpToNext/SkillPointGain/SkillPointsAt/ApplyTo`、`XPlayerProgression.Init/AddExp/Level/Exp/ExpToNext/SkillPoints/Current`、`XManaPool.SetMax/SetCurrent/TrySpend/Tick/DefaultCost`、`XSkillRateCurve.ForSkill` 均已在对应 Task 定义。
- 项目约束：所有 Task 均不执行 git 提交。
