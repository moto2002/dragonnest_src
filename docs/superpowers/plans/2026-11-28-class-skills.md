# 职业技能系统 S1 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 用原版 `skilllist ∩ skillpackage` 建立玩家全量技能库，接通 6 槽释放/连招/取消/霸体，并把 HUD 扩到 6 槽。

**Architecture:** 新增数据中间层 `SkillLibrary`（名册→分类→编译→缓存）与纯逻辑 `PlayerSkillController`（6 槽裁决）；复用现有 `XSkillRuntime`/`XSkillStateMachine` 的时序与 Logical 能力；`GameUIFlow` 只做输入/结算/表现编排，失败时回退旧 3 槽路径。

**Tech Stack:** Unity 2019 C#（NewFramework）、XML（skillpackage）、UGUI、Unity MCP `execute_code` 自测。

**规格来源：** `docs/superpowers/specs/2026-11-28-class-skills-design.md`

**执行约定：**

- 测试入口统一为 Unity MCP `execute_code`（`mcp_unityMCP_execute_code`），编译检查用 `mcp_unityMCP_refresh_unity` + `mcp_unityMCP_read_console`。
- 本仓库约定：**仅在用户明确要求时执行 Git 提交**；各任务最后一步为“可选提交”。
- 每个任务结束都必须保证编译 0 error，且该任务新增测试全绿。

---

## 文件结构

| 文件 | 责任 |
|---|---|
| `FMK/Assets/Scripts/Framework/OriginalRes/SkillDataLoader.cs`（改） | 原版 XML 解析，补 TypeToken/StrickenMask/CanReplacedby/Rotate_* |
| `FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs`（新建） | 名册、分类、编译、缓存、`SkillEntry`、`SkillCategory` |
| `FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillController.cs`（新建） | 6 槽、冷却、施法互斥、取消、缓冲、霸体 |
| `FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillControllerTest.cs`（新建） | 运行时纯逻辑自测 |
| `FMK/Assets/Scripts/Framework/Combat/XHitReaction.cs`（改） | `Apply` 增加硬直缩放 |
| `FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs`（改） | 3→6 槽、布局、纯显示冷却、测试访问器 |
| `FMK/Assets/Scripts/Framework/Combat/Presentation/ClassSkillIconLibrary.cs`（改） | 每职业切 6 格图标 |
| `FMK/Assets/Scripts/Framework/Combat/Presentation/XBattlePresentationTest.cs`（改） | 6 槽 UI 断言 |
| `FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs`（改） | 数据层字段与技能库断言 |
| `FMK/Assets/Scripts/GameUI/GameUIFlow.cs`（改） | 键位 1-6、AI、事件接线、移动/转向锁、回退分支 |
| `docs/p9-tasks.md`（改） | 任务登记 |

---

## Task 1: SkillDataLoader 补逻辑字段

**Files:**
- Modify: `FMK/Assets/Scripts/Framework/OriginalRes/SkillDataLoader.cs`
- Test: `FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs`

- [ ] **Step 1: 先加失败断言**

在 `OriginalResTest.cs` 中，锚点行（唯一）：

```csharp
            Check(SkillDataLoader.Load("__not_exists__") == null, "P9-4.44 缺失安全 null 不回归");
```

在其后插入：

```csharp
            // ===== S1：技能脚本逻辑字段（TypeToken/StrickenMask/CanReplacedby/Rotate）=====
            var s1A1 = SkillDataLoader.Load("player_warrior_attack_a1");
            Check(s1A1 != null && s1A1.typeToken == 0, "S1 A1 TypeToken=0（JACombo）");
            Check(s1A1 != null && s1A1.strickenMask == "Cease", "S1 A1 StrickenMask=Cease 实际=" + (s1A1 != null ? s1A1.strickenMask : "null"));
            Check(s1A1 != null && s1A1.canReplacedby == 10, "S1 A1 CanReplacedby=10 实际=" + (s1A1 != null ? s1A1.canReplacedby : -999));
            Check(s1A1 != null && Mathf.Abs(s1A1.notMoveEnd - 0.7f) < 0.01f, "S1 A1 Not_Move_End=0.7");
            Check(s1A1 != null && Mathf.Abs(s1A1.rotateEnd - 1.1666667f) < 0.01f, "S1 A1 Rotate_End≈1.1667");

            var s1Byz = SkillDataLoader.Load("player_warrior_attack_banyuezhan");
            Check(s1Byz != null && Mathf.Abs(s1Byz.rotateEnd - 2f) < 0.01f, "S1 banyuezhan Rotate_End=2");
            Check(s1Byz != null && Mathf.Abs(s1Byz.rotateSpeed - 2f) < 0.01f, "S1 banyuezhan Rotate_Speed=2");
            Check(s1Byz != null && Mathf.Abs(s1Byz.notMoveEnd - 3f) < 0.01f, "S1 banyuezhan Not_Move_End=3");
            Check(s1Byz != null && Mathf.Abs(s1Byz.canCancelAt - 3f) < 0.01f, "S1 banyuezhan CanCancelAt=3");
```

- [ ] **Step 2: 运行确认编译失败**

执行：`refresh_unity` → `execute_code` 内容 `return NewFramework.OriginalRes.OriginalResTest.RunAll();`
预期：Console 报 `XSkillData` 不包含 `typeToken/strickenMask/canReplacedby/rotateEnd/rotateSpeed` 的编译错误。

- [ ] **Step 3: 实现字段与解析**

`SkillDataLoader.XSkillData` 在 `public float castScope;` 之后加：

```csharp
            // S1：逻辑与类型（对齐原版 TypeToken / XLogicalData）
            public int typeToken = 1;     // <TypeToken> 0=JACombo 1=Arts 2=Ultra 3=Combined
            public string strickenMask;   // <Logical/StrickenMask> Cease/Half_Endure/Full_Endure/Invincible
            public int canReplacedby;     // <Logical/CanReplacedby> 0=不可替换 -1=任意替换 >0=位掩码
            public float notMoveAt;       // <Logical/Not_Move_At>
            public float rotateAt;        // <Logical/Rotate_At>
            public float rotateEnd;       // <Logical/Rotate_End>
            public float rotateSpeed;     // <Logical/Rotate_Speed>
```

在 `ParseFile` 中，`d.castScope = Float(rootEl, "Cast_Scope");` 之后加：

```csharp
                d.typeToken = Int(rootEl, "TypeToken");
                if (d.typeToken < 0 || d.typeToken > 3) d.typeToken = 1;
```

把现有 Logical 解析块：

```csharp
                var logical = rootEl.SelectSingleNode("Logical") as XmlElement;
                if (logical != null)
                {
                    d.notMoveEnd = Float(logical, "Not_Move_End");
                    d.canCancelAt = Float(logical, "CanCancelAt");
                }
```

替换为：

```csharp
                var logical = rootEl.SelectSingleNode("Logical") as XmlElement;
                if (logical != null)
                {
                    d.strickenMask = Text(logical, "StrickenMask");
                    d.canReplacedby = Int(logical, "CanReplacedby");
                    d.notMoveAt = Float(logical, "Not_Move_At");
                    d.notMoveEnd = Float(logical, "Not_Move_End");
                    d.rotateAt = Float(logical, "Rotate_At");
                    d.rotateEnd = Float(logical, "Rotate_End");
                    d.rotateSpeed = Float(logical, "Rotate_Speed");
                    d.canCancelAt = Float(logical, "CanCancelAt");
                }
```

- [ ] **Step 4: 运行测试**

执行：`refresh_unity` → `read_console`（0 error）→ `execute_code: return NewFramework.OriginalRes.OriginalResTest.RunAll();`
预期：`[P9-4.14] PASS S1 ...` 全部通过，无 FAIL。

- [ ] **Step 5: （可选）提交**

```bash
git add FMK/Assets/Scripts/Framework/OriginalRes/SkillDataLoader.cs FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs
git commit -m "feat(skill): parse TypeToken and Logical fields from skillpackage"
```

---

## Task 2: SkillLibrary 名册与分类

**Files:**
- Create: `FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs`
- Test: `FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs`

- [ ] **Step 1: 加失败断言**

在 `OriginalResTest.cs` 的音效块之前，锚点行（唯一）：

```csharp
            // ===== P9-4.16：原版音效 =====
```

在其前插入：

```csharp
            // ===== S1：技能库名册与分类 =====
            NewFramework.Combat.SkillLibrary.Init();
            Check(NewFramework.Combat.SkillLibrary.TotalCount >= 300,
                "S1 技能库条目≥300 实际=" + NewFramework.Combat.SkillLibrary.TotalCount);
            for (int tag = 1; tag <= 5; tag++)
            {
                var list = NewFramework.Combat.SkillLibrary.GetClassSkills(tag);
                Check(list != null && list.Count >= 60,
                    "S1 职业 " + tag + " 可用技能≥60 实际=" + (list != null ? list.Count : 0));
                var ids = new HashSet<string>();
                bool unique = true, hasCombo = false, hasArts = false, hasBuff = false;
                if (list != null)
                {
                    foreach (var e in list)
                    {
                        if (!ids.Add(e.SkillId)) unique = false;
                        if (e.Category == NewFramework.Combat.SkillCategory.Combo) hasCombo = true;
                        if (e.Category == NewFramework.Combat.SkillCategory.Arts) hasArts = true;
                        if (e.Category == NewFramework.Combat.SkillCategory.Buff) hasBuff = true;
                    }
                }
                Check(unique, "S1 职业 " + tag + " 技能 id 唯一");
                Check(hasCombo && hasArts && hasBuff, "S1 职业 " + tag + " Combo/Arts/Buff 齐全");
            }
            Check(!NewFramework.Combat.SkillLibrary.TryGet("__not_exists__", out _), "S1 未知技能返回 false");
```

- [ ] **Step 2: 运行确认失败**

执行：`refresh_unity` → `execute_code: return NewFramework.OriginalRes.OriginalResTest.RunAll();`
预期：编译错误 `SkillLibrary` / `SkillCategory` 未定义。

- [ ] **Step 3: 新建 SkillLibrary（名册 + 分类）**

创建 `FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.Combat
{
    /// <summary>技能分类。</summary>
    public enum SkillCategory
    {
        /// <summary>普攻连招段（A1..A5 或 attack/mid/final 链）。</summary>
        Combo = 0,

        /// <summary>主动技能。</summary>
        Arts = 1,

        /// <summary>增益技能。</summary>
        Buff = 2,

        /// <summary>被动（不进槽）。</summary>
        Passive = 3,
    }

    /// <summary>技能库条目（S1）。</summary>
    public sealed class SkillEntry
    {
        public string SkillId;
        public int ClassTag;
        public SkillCategory Category;
        public bool IsExVariant;
        public string DisplayName;
        public string Clip;
        public float CoolDown;
        public float Rate;
        public XSkillData Data;                                  // 编译结果（懒编译）
        public SkillDataLoader.XSkillData Raw;                   // 原版表现数据
    }

    /// <summary>
    /// S1 技能库：skilllist 名册 ∩ skillpackage 文件 → 分类 → 懒编译 Combat.XSkillData → 缓存。
    /// 详见 docs/superpowers/specs/2026-11-28-class-skills-design.md。
    /// </summary>
    public static class SkillLibrary
    {
        private static readonly string[] ClassDirs = { "warrior", "archer", "sorceress", "cleric", "academic" };
        private static readonly Dictionary<int, List<SkillEntry>> ByClass = new Dictionary<int, List<SkillEntry>>();
        private static readonly Dictionary<string, SkillEntry> ById = new Dictionary<string, SkillEntry>();
        private static bool _inited;

        /// <summary>全部可用条目数（5 职业合计）。</summary>
        public static int TotalCount { get; private set; }

        /// <summary>名册是否成功读取（false 时按目录扫描 + 排除名单兜底）。</summary>
        public static bool RosterLoaded { get; private set; }

        public static void Init()
        {
            if (_inited) return;
            _inited = true;

            SkillDataLoader.Init();
            var roster = LoadRoster();
            RosterLoaded = roster != null && roster.Count > 0;

            string root = Path.Combine(OriginalResLoader.Root, "textassets", "skillpackage");
            for (int tag = 1; tag <= ClassDirs.Length; tag++)
            {
                var files = new HashSet<string>();
                string dir = Path.Combine(root, "player_" + ClassDirs[tag - 1]);
                if (Directory.Exists(dir))
                {
                    foreach (var f in Directory.GetFiles(dir, "*.txt", SearchOption.AllDirectories))
                        files.Add(Path.GetFileNameWithoutExtension(f).ToLowerInvariant());
                }

                var list = new List<SkillEntry>();
                foreach (var id in files)
                {
                    if (RosterLoaded && !roster.Contains(id)) continue;
                    if (!RosterLoaded && !id.StartsWith("player_" + ClassDirs[tag - 1] + "_")) continue;
                    if (!IsUsable(id)) continue;

                    var e = new SkillEntry
                    {
                        SkillId = id,
                        ClassTag = tag,
                        Category = Classify(id),
                        IsExVariant = id.Contains("_ex"),
                        DisplayName = DisplayOf(id),
                        Rate = DefaultRate(id),
                    };
                    list.Add(e);
                }

                list.Sort((a, b) => string.CompareOrdinal(a.SkillId, b.SkillId));
                ByClass[tag] = list;
                foreach (var e in list) ById[e.SkillId] = e;
                TotalCount += list.Count;
            }
        }

        public static IReadOnlyList<SkillEntry> GetClassSkills(int classTag)
        {
            Init();
            if (ByClass.TryGetValue(classTag, out var list)) return list;
            return Array.Empty<SkillEntry>();
        }

        public static bool TryGet(string skillId, out SkillEntry entry)
        {
            Init();
            entry = null;
            if (string.IsNullOrEmpty(skillId)) return false;
            if (!ById.TryGetValue(skillId.ToLowerInvariant(), out entry)) return false;
            Compile(entry);
            return true;
        }

        /// <summary>6 槽默认配置；preferredIds 由宿主传入（如 GameUIFlow.PlayerClassSkills）。</summary>
        public static SkillEntry[] GetSlots(int classTag, IReadOnlyList<string> preferredIds = null)
        {
            Init();
            var slots = new SkillEntry[6];
            var list = GetClassSkills(classTag);
            if (list.Count == 0) return slots;

            var used = new HashSet<string>();
            foreach (var e in list)
            {
                if (e.Category != SkillCategory.Combo) continue;
                slots[0] = e;
                used.Add(e.SkillId);
                break;
            }

            int index = 1;
            if (preferredIds != null)
            {
                for (int i = 0; i < preferredIds.Count && index < 6; i++)
                {
                    string id = preferredIds[i];
                    if (string.IsNullOrEmpty(id)) continue;
                    string key = id.ToLowerInvariant();
                    if (used.Contains(key)) continue;
                    if (!TryGet(key, out var e)) continue;
                    slots[index++] = e;
                    used.Add(e.SkillId);
                }
            }

            for (int i = 0; i < list.Count && index < 6; i++)
            {
                var e = list[i];
                if (e.Category != SkillCategory.Arts && e.Category != SkillCategory.Buff) continue;
                if (used.Contains(e.SkillId)) continue;
                if (!TryGet(e.SkillId, out var entry)) continue;
                slots[index++] = entry;
                used.Add(e.SkillId);
            }
            return slots;
        }

        // ============================================================
        //  名册 / 分类
        // ============================================================

        private static HashSet<string> LoadRoster()
        {
            try
            {
                string path = Path.Combine(OriginalResLoader.Root, "textassets", "table", "skilllist.txt");
                if (!File.Exists(path)) return null;
                string text = File.ReadAllText(path);
                var set = new HashSet<string>();
                foreach (Match m in Regex.Matches(text, "Player_(?:warrior|archer|sorceress|cleric|academic)_[A-Za-z0-9_]+"))
                    set.Add(m.Value.ToLowerInvariant());
                return set;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool IsUsable(string id)
        {
            if (id.Contains("_stand")) return false;
            // 分部脚本与变体（名册正常时已被排除，此处保证目录兜底路径一致）
            if (id.EndsWith("_start") || id.EndsWith("_loop") || id.EndsWith("_end") || id.EndsWith("_end2")) return false;
            if (id.EndsWith("_combo") || id.EndsWith("_strat")) return false;
            if (id.EndsWith("_preview") || id.EndsWith("_herobattlefield") || id.EndsWith("_herabattlefield")) return false;
            if (id.EndsWith("_hero") || id.EndsWith("_newlevel") || id.EndsWith("_noviceguide")) return false;
            if (id.EndsWith("_weekendnest") || id.EndsWith("_monster") || id.EndsWith("_passive") || id.EndsWith("_run")) return false;
            if (id.Contains("_zhiyezhangwo")) return false;
            if (id.EndsWith("_summon") || id.EndsWith("_victory")) return false;
            if (id.Contains("_dash") || id.Contains("_charge") || id.EndsWith("_fishing") || id.Contains("_jump")) return false;
            return true;
        }

        private static SkillCategory Classify(string id)
        {
            if (id.Contains("_buff_")) return SkillCategory.Buff;
            if (id.EndsWith("_passive")) return SkillCategory.Passive;
            if (IsComboMember(id)) return SkillCategory.Combo;
            return SkillCategory.Arts;
        }

        private static bool IsComboMember(string id)
        {
            if (id.EndsWith("_attack")) return true;
            if (id.EndsWith("_attack_mid") || id.EndsWith("_attack_final")) return true;
            return Regex.IsMatch(id, "_attack_a\\d+$");
        }

        private static string DisplayOf(string id)
        {
            int i = id.LastIndexOf('_');
            return i >= 0 && i + 1 < id.Length ? id.Substring(i + 1) : id;
        }

        private static float DefaultRate(string id)
        {
            if (id.Contains("_buff_")) return 0f;
            return IsComboMember(id) ? 1f : 2f;
        }

        // ============================================================
        //  编译（Task 3 实现）
        // ============================================================

        private static void Compile(SkillEntry entry)
        {
            // Task 3 填充
        }
    }
}
```

- [ ] **Step 4: 运行测试**

执行：`refresh_unity` → `execute_code: return NewFramework.OriginalRes.OriginalResTest.RunAll();`
预期：S1 名册/分类断言全 PASS；`GetSlots` 相关断言尚未加入。

- [ ] **Step 5: （可选）提交**

```bash
git add FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs
git commit -m "feat(skill): add SkillLibrary roster and classification"
```

---

## Task 3: 技能编译与 6 槽配置

**Files:**
- Modify: `FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs`
- Test: `FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs`

- [ ] **Step 1: 加失败断言**

紧随 Task 2 插入块的末尾（`"S1 未知技能返回 false"` 之后）追加：

```csharp
            for (int tag = 1; tag <= 5; tag++)
            {
                var list = NewFramework.Combat.SkillLibrary.GetClassSkills(tag);
                int segOk = 0, clipOk = 0;
                foreach (var e in list)
                {
                    if (!NewFramework.Combat.SkillLibrary.TryGet(e.SkillId, out var entry)) continue;
                    if (entry.Data != null && entry.Data.SegmentCount >= 1) segOk++;
                    if (!string.IsNullOrEmpty(entry.Clip)) clipOk++;
                }
                Check(segOk == list.Count, "S1 职业 " + tag + " 全部可编译出段 " + segOk + "/" + list.Count);
                Check(clipOk * 100 >= list.Count * 85,
                    "S1 职业 " + tag + " 有 clip 比例≥85% 实际=" + clipOk + "/" + list.Count);

                var slots = NewFramework.Combat.SkillLibrary.GetSlots(tag);
                Check(slots.Length == 6 && slots[0] != null && slots[0].Category == NewFramework.Combat.SkillCategory.Combo,
                    "S1 职业 " + tag + " 6 槽含普攻");
                var slotIds = new HashSet<string>();
                bool dup = false;
                foreach (var s in slots)
                {
                    if (s == null) continue;
                    if (!slotIds.Add(s.SkillId)) dup = true;
                }
                Check(!dup, "S1 职业 " + tag + " 6 槽无重复");
            }
            Check(NewFramework.Combat.SkillLibrary.TryGet("player_warrior_attack_banyuezhan", out var ce1)
                  && NewFramework.Combat.SkillLibrary.TryGet("player_warrior_attack_banyuezhan", out var ce2)
                  && ReferenceEquals(ce1, ce2), "S1 编译缓存复用同一引用");
```

- [ ] **Step 2: 运行确认失败**

执行：`refresh_unity` → `execute_code: return NewFramework.OriginalRes.OriginalResTest.RunAll();`
预期：`segOk == 0`、`slots[0] == null` 的 FAIL。

- [ ] **Step 3: 实现 Compile**

把 `SkillLibrary.cs` 末尾的 `Compile` 方法替换为：

```csharp
        private static void Compile(SkillEntry entry)
        {
            if (entry == null || entry.Data != null) return;

            var raw = SkillDataLoader.Load(entry.SkillId);
            entry.Raw = raw;
            entry.Clip = raw != null ? raw.clip : null;
            entry.CoolDown = raw != null && raw.coolDown > 0f ? raw.coolDown : 1f;
            entry.Data = entry.Category == SkillCategory.Combo
                ? BuildCombo(entry)
                : BuildSingle(entry, raw);
        }

        /// <summary>普攻链：跟随 Ja.Next 串成多段（最多 6 段）。</summary>
        private static XSkillData BuildCombo(SkillEntry entry)
        {
            var data = new XSkillData
            {
                Name = entry.SkillId,
                Type = XSkillType.JACombo,
                Cooldown = entry.CoolDown,
                ComboWindow = 0.5f,
            };

            var raws = new List<SkillDataLoader.XSkillData>();
            var seen = new HashSet<string>();
            string id = entry.SkillId;
            while (!string.IsNullOrEmpty(id) && raws.Count < 6 && seen.Add(id))
            {
                var raw = SkillDataLoader.Load(id);
                if (raw == null) break;
                raws.Add(raw);
                id = raw.jaNext;
            }
            if (raws.Count == 0) return data;

            for (int i = 0; i < raws.Count; i++)
            {
                var raw = raws[i];
                float total = raw.time > 0f ? raw.time : 0.6f;
                float hit = Mathf.Clamp(raw.resultAt > 0f ? raw.resultAt : 0.2f, 0.05f, Mathf.Max(0.06f, total - 0.05f));
                data.Segments.Add(new XSkillSegment
                {
                    Command = string.IsNullOrEmpty(raw.name) ? entry.SkillId : raw.name,
                    OverrideKey = new string('A', i + 1),
                    WindUp = hit,
                    Active = 0.08f,
                    Recovery = Mathf.Max(0.05f, total - hit - 0.08f),
                    DamageRate = 1f + 0.15f * i,
                    Range = raw.resultRange > 0f ? raw.resultRange : 2.5f,
                });
            }

            for (int i = 0; i + 1 < raws.Count; i++)
            {
                var raw = raws[i];
                if (raw.jaEnd <= raw.jaAt) continue;
                data.Ja.Add(new XJAData
                {
                    Name = new string('A', i + 2),
                    Next_Name = data.Segments[i + 1].Command,
                    At = raw.jaAt,
                    End = raw.jaEnd,
                });
            }

            data.Logical = BuildLogical(raws[0]);
            return data;
        }

        /// <summary>主动/增益：单段编译。</summary>
        private static XSkillData BuildSingle(SkillEntry entry, SkillDataLoader.XSkillData raw)
        {
            var data = new XSkillData
            {
                Name = entry.SkillId,
                Type = ToType(raw),
                Cooldown = entry.CoolDown,
                ComboWindow = 0.5f,
            };

            float total = raw != null && raw.time > 0f ? raw.time : 0.6f;
            float hit = raw != null && raw.resultAt > 0f ? raw.resultAt : 0.2f;
            hit = Mathf.Clamp(hit, 0.05f, Mathf.Max(0.06f, total - 0.05f));

            data.Segments.Add(new XSkillSegment
            {
                Command = "ToSkill",
                OverrideKey = null,
                WindUp = hit,
                Active = 0.08f,
                Recovery = Mathf.Max(0.05f, total - hit - 0.08f),
                DamageRate = entry.Category == SkillCategory.Buff ? 0f : entry.Rate,
                Range = raw != null && raw.resultRange > 0f ? raw.resultRange : 2.5f,
            });
            data.Logical = BuildLogical(raw);
            return data;
        }

        private static XSkillType ToType(SkillDataLoader.XSkillData raw)
        {
            if (raw == null) return XSkillType.Arts;
            switch (raw.typeToken)
            {
                case 0: return XSkillType.JACombo;
                case 2: return XSkillType.Ultra;
                case 3: return XSkillType.Combined;
                default: return XSkillType.Arts;
            }
        }

        private static XSkillLogicalData BuildLogical(SkillDataLoader.XSkillData raw)
        {
            var logical = new XSkillLogicalData();
            if (raw == null) return logical;

            switch (raw.strickenMask)
            {
                case "Invincible": logical.StrickenMask = XStrickenResponse.Invincible; break;
                case "Half_Endure": logical.StrickenMask = XStrickenResponse.Half_Endure; break;
                case "Full_Endure": logical.StrickenMask = XStrickenResponse.Full_Endure; break;
                default: logical.StrickenMask = XStrickenResponse.Cease; break;
            }
            logical.CanReplacedby = raw.canReplacedby;
            logical.Not_Move_At = raw.notMoveAt;
            logical.Not_Move_End = raw.notMoveEnd;
            logical.Rotate_At = raw.rotateAt;
            logical.Rotate_End = raw.rotateEnd;
            logical.Rotate_Speed = raw.rotateSpeed;
            logical.CanCancelAt = raw.canCancelAt;
            return logical;
        }
```

- [ ] **Step 4: 运行测试**

执行：`refresh_unity` → `read_console`（0 error）→ `execute_code: return NewFramework.OriginalRes.OriginalResTest.RunAll();`
预期：5 个职业 `segOk == list.Count`、clip 比例 ≥85%、6 槽无重复、缓存复用全部 PASS。

- [ ] **Step 5: （可选）提交**

```bash
git add FMK/Assets/Scripts/Framework/Combat/Skill/SkillLibrary.cs FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs
git commit -m "feat(skill): compile skillpackage entries into runtime XSkillData"
```

---

## Task 4: PlayerSkillController 运行时

**Files:**
- Create: `FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillController.cs`
- Create: `FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillControllerTest.cs`

- [ ] **Step 1: 写失败测试**

创建 `PlayerSkillControllerTest.cs`：

```csharp
using System.Collections.Generic;
using NewFramework.Core;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// S1 技能运行时自测（纯逻辑、固定步长、不依赖场景）。
    /// 调用：execute_code → NewFramework.Combat.PlayerSkillControllerTest.RunAll()
    /// </summary>
    public static class PlayerSkillControllerTest
    {
        private const float Dt = 0.02f;
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestSlotsAndEmpty();
            TestCooldown();
            TestBusyAndBuffer();
            TestBufferExpire();
            TestTimeCancel();
            TestEarlyReplace();
            TestSuperArmor();
            TestMoveLock();
            TestCombo();

            bool ok = _pass == _total;
            string summary = "[S1] 技能运行时测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[S1] 失败: " + _failures[i]);
            return summary;
        }

        private static void TestSlotsAndEmpty()
        {
            var c = Build(Entry("a", XSkillType.Arts, 0.1f, 0.1f, 0.1f, 1f, 0, XStrickenResponse.Cease, 0f));
            Check(c.TryCastSlot(1, out var r1) == false && r1 == XSkillCastReject.EmptySlot, "空槽拒绝 EmptySlot");
            Check(c.TryCastSlot(0, out var r0) && r0 == XSkillCastReject.Ok, "有效槽释放成功");
        }

        private static void TestCooldown()
        {
            var c = Build(Entry("a", XSkillType.Arts, 0.05f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f));
            Check(c.TryCastSlot(0, out _), "释放成功");
            Step(c, 0.3f);
            Check(c.TryCastSlot(0, out var r) == false && r == XSkillCastReject.CoolingDown, "冷却中拒绝 CoolingDown");
            Check(c.CooldownRemaining(0) > 0f, "冷却剩余>0");
            Step(c, 1.1f);
            Check(c.TryCastSlot(0, out _), "冷却结束可再放");
        }

        private static void TestBusyAndBuffer()
        {
            var a = Entry("a", XSkillType.Arts, 0.1f, 0.1f, 0.3f, 1f, 0, XStrickenResponse.Cease, 0f);
            var b = Entry("b", XSkillType.Arts, 0.05f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c = Build(a, b);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.25f);
            Check(c.TryCastSlot(1, out var r) == false && r == XSkillCastReject.Busy, "后摇不可取消 → Busy");
            Step(c, 0.3f);
            Check(c.ActiveRuntime != null && c.ActiveRuntime.Data.Name == "b", "施法结束自动释放缓冲槽");
        }

        private static void TestBufferExpire()
        {
            var a = Entry("a", XSkillType.Arts, 0.1f, 0.1f, 2f, 1f, 0, XStrickenResponse.Cease, 0f);
            var b = Entry("b", XSkillType.Arts, 0.05f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c = Build(a, b);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.25f);
            c.TryCastSlot(1, out _);          // 入缓冲，0.25s 后过期
            Step(c, 2.1f);                    // A 总时长 2.2s，缓冲已过期
            Check(c.ActiveRuntime == null, "缓冲 0.25s 过期后不释放");
        }

        private static void TestTimeCancel()
        {
            var a = Entry("a", XSkillType.Arts, 0.2f, 0.1f, 0.5f, 1f, 0, XStrickenResponse.Cease, 0.1f);
            var b = Entry("b", XSkillType.Arts, 0.1f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c = Build(a, b);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.15f);
            Check(c.TryCastSlot(1, out _) && c.ActiveRuntime.Data.Name == "b", "CanCancelAt 后换槽成功");
            Check(c.CooldownRemaining(0) > 0f, "时间取消后旧技能进 CD");
        }

        private static void TestEarlyReplace()
        {
            var a = Entry("a", XSkillType.Arts, 0.2f, 0.1f, 0.5f, 1f, 2, XStrickenResponse.Cease, 0f);
            var b = Entry("b", XSkillType.Arts, 0.1f, 0.05f, 0.05f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c = Build(a, b);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.05f);
            Check(c.TryCastSlot(1, out _) && c.ActiveRuntime.Data.Name == "b", "CanReplacedby 命中前摇替换");
            Check(c.CooldownRemaining(0) <= 0f, "前摇替换不进 CD");
        }

        private static void TestSuperArmor()
        {
            var a = Entry("a", XSkillType.Arts, 0.2f, 0.1f, 0.5f, 1f, 0, XStrickenResponse.Full_Endure, 0f);
            var c = Build(a);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.05f);
            c.NotifyPlayerHit();
            Check(c.ActiveRuntime != null, "Full_Endure 受击不打断");

            var b = Entry("b", XSkillType.Arts, 0.2f, 0.1f, 0.5f, 1f, 0, XStrickenResponse.Cease, 0f);
            var c2 = Build(b);
            Check(c2.TryCastSlot(0, out _), "B 释放");
            Step(c2, 0.05f);
            c2.NotifyPlayerHit();
            Check(c2.ActiveRuntime == null, "Cease 受击打断");
            Check(c2.CooldownRemaining(0) > 0f, "打断后进 CD");
        }

        private static void TestMoveLock()
        {
            var e = Entry("a", XSkillType.Arts, 0.1f, 0.1f, 0.3f, 1f, 0, XStrickenResponse.Cease, 0f);
            e.Data.Logical.Not_Move_At = 0f;
            e.Data.Logical.Not_Move_End = 0.3f;
            var c = Build(e);
            Check(c.TryCastSlot(0, out _), "A 释放");
            Step(c, 0.1f);
            Check(c.IsMoveLocked, "技能窗口内移动锁定");
            Step(c, 0.3f);
            Check(!c.IsMoveLocked, "窗口结束后解除移动锁定");
        }

        private static void TestCombo()
        {
            var a = Entry("a", XSkillType.JACombo, 0.1f, 0.05f, 0.1f, 5f, 0, XStrickenResponse.Cease, 0f, 3);
            var c = Build(a);
            Check(c.TryAttackInput(null, out _), "普攻起手");
            Step(c, 0.2f);                                          // 第 1 段后摇
            Check(c.TryAttackInput(null, out _), "连招输入推进");
            Step(c, 0.1f);
            Check(c.ActiveMachine != null && c.ActiveMachine.SegmentIndex == 1, "推进到第 2 段");
            Step(c, 2.0f);                                          // 连招窗口超时 → 整段结束
            Check(c.ActiveRuntime == null && c.CooldownRemaining(0) > 0f, "整段结束进入冷却");
        }

        // ============================================================
        //  辅助
        // ============================================================

        private static PlayerSkillController Build(params SkillEntry[] entries)
        {
            var slots = new SkillEntry[6];
            for (int i = 0; i < entries.Length && i < 6; i++) slots[i] = entries[i];
            var c = new PlayerSkillController();
            c.Bind(slots);
            return c;
        }

        private static SkillEntry Entry(string id, XSkillType type, float windUp, float active, float recovery,
            float cd, int replacedBy, XStrickenResponse mask, float cancelAt, int segments = 1)
        {
            var data = new XSkillData
            {
                Name = id,
                Type = type,
                Cooldown = cd,
                ComboWindow = 0.5f,
                Logical = new XSkillLogicalData
                {
                    StrickenMask = mask,
                    CanReplacedby = replacedBy,
                    CanCancelAt = cancelAt,
                },
            };
            for (int i = 0; i < segments; i++)
            {
                data.Segments.Add(new XSkillSegment
                {
                    Command = "ToJA_" + (i + 1) + "_0",
                    OverrideKey = new string('A', i + 1),
                    WindUp = windUp,
                    Active = active,
                    Recovery = recovery,
                    DamageRate = 1f,
                    Range = 2f,
                });
            }
            return new SkillEntry
            {
                SkillId = id,
                ClassTag = 1,
                Category = type == XSkillType.JACombo ? SkillCategory.Combo : SkillCategory.Arts,
                DisplayName = id,
                CoolDown = cd,
                Rate = 1f,
                Data = data,
            };
        }

        private static void Step(PlayerSkillController c, float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / Dt);
            for (int i = 0; i < steps; i++) c.Tick(Dt);
        }

        private static void Check(bool ok, string what)
        {
            _total++;
            if (ok) _pass++;
            else _failures.Add(what);
        }
    }
}
```

- [ ] **Step 2: 运行确认失败**

执行：`refresh_unity` → `execute_code: return NewFramework.Combat.PlayerSkillControllerTest.RunAll();`
预期：编译错误 `PlayerSkillController` 未定义。

- [ ] **Step 3: 实现 PlayerSkillController**

创建 `PlayerSkillController.cs`：

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>释放拒绝原因。</summary>
    public enum XSkillCastReject
    {
        Ok = 0,
        EmptySlot = 1,
        CoolingDown = 2,
        OutOfRange = 3,
        Busy = 4,
    }

    /// <summary>
    /// S1 玩家技能控制器：6 槽、冷却、施法互斥、取消裁决、输入缓冲、霸体。
    /// 纯 C#，由宿主每帧 Tick；不直接操作 GameObject。
    /// </summary>
    public sealed class PlayerSkillController
    {
        private const int SlotCount = 6;
        private const float BufferTtl = 0.25f;

        private readonly SkillEntry[] _slots = new SkillEntry[SlotCount];
        private readonly ISkillRuntime[] _runtimes = new ISkillRuntime[SlotCount];
        private ISkillRuntime _active;
        private int _bufferedSlot = -1;
        private float _bufferRemaining;

        /// <summary>总开关。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>当前目标距离（由宿主每帧写入，用于 Cast_Range_Upper 判定）。</summary>
        public float TargetDistance { get; set; }

        public SkillEntry[] Slots => _slots;

        public ISkillRuntime ActiveRuntime => _active;

        public XSkillStateMachine ActiveMachine => _active != null ? _active.Machine : null;

        public event Action<int, SkillEntry> OnCast;
        public event Action<int, XSkillSegment, SkillEntry> OnHit;
        public event Action<int, XSkillCastReject> OnRejected;

        public PlayerSkillController() { }

        /// <summary>按职业绑定 6 槽（技能库无数据时保留空槽，由宿主回退）。</summary>
        public PlayerSkillController(int classTag, IReadOnlyList<string> preferredIds = null)
        {
            this.RebindClass(classTag, preferredIds);
        }

        /// <summary>切换职业：重建 6 槽并清零冷却。</summary>
        public void RebindClass(int classTag, IReadOnlyList<string> preferredIds = null)
        {
            Bind(SkillLibrary.GetSlots(classTag, preferredIds));
        }

        /// <summary>直接用外部槽位绑定（测试/自定义配装）。</summary>
        public void Bind(SkillEntry[] slots)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                _slots[i] = slots != null && i < slots.Length ? slots[i] : null;
                _runtimes[i] = null;
                if (_slots[i] == null || _slots[i].Data == null) continue;

                int slot = i;
                var runtime = XSkillRuntimeFactory.Create(_slots[i].Data);
                runtime.Machine.OnHit += (index, segment) => OnHit?.Invoke(slot, segment, _slots[slot]);
                _runtimes[i] = runtime;
            }
            _active = null;
            _bufferedSlot = -1;
            _bufferRemaining = 0f;
        }

        public bool TryCastSlot(int slot, out XSkillCastReject reject)
        {
            reject = XSkillCastReject.Ok;
            if (!Enabled || slot < 0 || slot >= SlotCount)
            {
                reject = XSkillCastReject.EmptySlot;
                return false;
            }

            var runtime = _runtimes[slot];
            var entry = _slots[slot];
            if (runtime == null || entry == null)
            {
                reject = XSkillCastReject.EmptySlot;
                return false;
            }

            bool replacing = _active != null && !ReferenceEquals(_active, runtime);
            bool startCooldown = false;
            if (replacing && !CanReplace(_active, runtime, out startCooldown))
            {
                reject = XSkillCastReject.Busy;
                this.Buffer(slot);
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            // 先确认新技能可放，再取消旧技能，避免白丢当前技能。
            if (runtime.Machine.IsCoolingDown)
            {
                reject = XSkillCastReject.CoolingDown;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            float maxRange = entry.Raw != null ? entry.Raw.castRangeUpper : 0f;
            if (maxRange > 0f && TargetDistance > maxRange + 0.01f)
            {
                reject = XSkillCastReject.OutOfRange;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            if (replacing)
            {
                _active.Cancel(startCooldown);
                _active = null;
            }

            if (!runtime.TryCast(out _))
            {
                reject = XSkillCastReject.Busy;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            _active = runtime;
            _bufferedSlot = -1;
            _bufferRemaining = 0f;
            OnCast?.Invoke(slot, entry);
            return true;
        }

        /// <summary>普攻输入：当前 JA 施法中推进连招，否则按 slot0 释放。</summary>
        public bool TryAttackInput(string direction, out string reason)
        {
            reason = null;
            if (!Enabled) return false;

            if (_active != null && _active.Type == XSkillType.JACombo && _active.IsCasting)
                return _active.TryInput(XSkillInput.Attack(direction), out reason);

            if (this.TryCastSlot(0, out var reject)) return true;
            reason = reject.ToString();
            return false;
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            for (int i = 0; i < SlotCount; i++) _runtimes[i]?.Tick(deltaTime);

            if (_active != null && !_active.IsCasting) _active = null;

            if (_bufferRemaining > 0f)
            {
                _bufferRemaining -= deltaTime;
                if (_bufferRemaining <= 0f)
                {
                    _bufferedSlot = -1;
                }
                else if (_active == null && _bufferedSlot >= 0)
                {
                    int slot = _bufferedSlot;
                    _bufferedSlot = -1;
                    _bufferRemaining = 0f;
                    this.TryCastSlot(slot, out _);
                }
            }
        }

        /// <summary>玩家受击：仅可打断等级才中断（霸体/无敌不打断）。</summary>
        public void NotifyPlayerHit()
        {
            if (_active == null) return;
            _active.Machine.Interrupt();
            if (!_active.IsCasting) _active = null;
        }

        public bool IsMoveLocked => _active != null && _active.Machine.IsMoveLocked;

        public bool IsTurnLocked => _active != null && _active.Machine.IsTurnLocked;

        public float RotateSpeed => _active != null && _active.Data.Logical != null ? _active.Data.Logical.Rotate_Speed : 0f;

        /// <summary>当前受击响应等级（无施法则为 Cease）。</summary>
        public XStrickenResponse StrickenMask => _active != null ? _active.Machine.StrickenMask : XStrickenResponse.Cease;

        public float CooldownRemaining(int slot)
        {
            var runtime = slot >= 0 && slot < SlotCount ? _runtimes[slot] : null;
            return runtime != null ? runtime.Machine.CooldownRemaining : 0f;
        }

        public float CooldownTotal(int slot)
        {
            var runtime = slot >= 0 && slot < SlotCount ? _runtimes[slot] : null;
            return runtime != null ? runtime.Machine.Data.Cooldown : 0f;
        }

        public float Cooldown01(int slot)
        {
            float total = this.CooldownTotal(slot);
            return total > 0f ? Mathf.Clamp01(this.CooldownRemaining(slot) / total) : 0f;
        }

        /// <summary>Buff 减冷却：作用于指定槽。</summary>
        public void ReduceCooldown(int slot, float seconds)
        {
            var runtime = slot >= 0 && slot < SlotCount ? _runtimes[slot] : null;
            runtime?.Machine.ReduceCooldown(seconds);
        }

        // ============================================================
        //  裁决 / 缓冲
        // ============================================================

        private static bool CanReplace(ISkillRuntime current, ISkillRuntime next, out bool startCooldown)
        {
            startCooldown = false;
            if (current.Machine.CanCancelNow)
            {
                startCooldown = true;
                return true;
            }

            int mask = current.Data.Logical != null ? current.Data.Logical.CanReplacedby : 0;
            if (mask < 0) return true;
            if (mask == 0) return false;

            int bit = next.Type == XSkillType.JACombo ? 1 : (next.Type == XSkillType.Ultra ? 4 : 2);
            return (mask & bit) != 0;
        }

        private void Buffer(int slot)
        {
            if (_active == null) return;
            if (_active.Phase != XSkillPhase.Recovery && _active.Phase != XSkillPhase.ComboWait) return;
            _bufferedSlot = slot;
            _bufferRemaining = BufferTtl;
        }
    }
}
```

- [ ] **Step 4: 运行测试**

执行：`refresh_unity` → `read_console`（0 error）→ `execute_code: return NewFramework.Combat.PlayerSkillControllerTest.RunAll();`
预期：`[S1] 技能运行时测试 PASS n/n`（n 为实际断言数，必须全部 PASS，Console 无 `[S1] 失败:` 行）。

- [ ] **Step 5: （可选）提交**

```bash
git add FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillController.cs FMK/Assets/Scripts/Framework/Combat/Skill/PlayerSkillControllerTest.cs
git commit -m "feat(skill): add six-slot player skill controller"
```

---

## Task 5: HUD 扩到 6 槽

**Files:**
- Modify: `FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs`
- Modify: `FMK/Assets/Scripts/Framework/Combat/Presentation/ClassSkillIconLibrary.cs`
- Test: `FMK/Assets/Scripts/Framework/Combat/Presentation/XBattlePresentationTest.cs`

- [ ] **Step 1: 加失败断言**

在 `XBattlePresentationTest.TestFeedbackUI()` 末尾（`ui.Dispose();` 之前）插入：

```csharp
            Check(ui.ClassSlotCount == 6, "S1 反馈：职业技能槽=6 实际=" + ui.ClassSlotCount);
            ui.SetClassSkillCooldown(5, 1.5f, 2f);
            Check(ui.GetClassSlotLabel(5) != "就绪", "S1 反馈：第 6 槽冷却显示");
            ui.PressSlot(5);
            Check(ui.ActivePressSlot == 5, "S1 反馈：第 6 槽按压反馈");
            ui.RejectSlot(4);
            Check(ui.ActiveShakeSlot == 4, "S1 反馈：第 5 槽抖动");
            var icons = ClassSkillIconLibrary.Load(1);
            Check(icons != null && icons.Length >= 3 && icons.Length <= 6, "S1 反馈：图标切格 1~6");
```

- [ ] **Step 2: 运行确认失败**

执行：`refresh_unity` → `execute_code: return NewFramework.Combat.Presentation.XBattlePresentationTest.RunAll();`
预期：`ClassSlotCount/GetClassSlotLabel` 未定义编译错误。

- [ ] **Step 3: 实现 6 槽**

`XBattleFeedbackUI.cs` 做以下替换（全部 `3` 槽上限改 `6`）：

```csharp
        private RectTransform[] _classSkillRoots;
        private Image[] _classSkillFills;
        private Image[] _classSkillIcons;
        private Text[] _classSkillTexts;
        private Text[] _classSkillKeyTexts;
        private readonly Color[] _classSkillTints = new Color[6];
        private readonly float[] _classFlash = new float[6];
        private readonly float[] _classPrevRemaining = new float[6];
        private readonly float[] _classRemaining = new float[6];
        private readonly float[] _classTotal = new float[6];
```

新增公开访问器（放在 `SetClassSkillCooldown` 之前）：

```csharp
        /// <summary>职业技能槽数量（S1：6）。</summary>
        public int ClassSlotCount => _classSkillRoots != null ? _classSkillRoots.Length : 0;

        /// <summary>槽位冷却文字（测试/调试用）。</summary>
        public string GetClassSlotLabel(int slot)
        {
            if (_classSkillTexts == null || slot < 0 || slot >= _classSkillTexts.Length || _classSkillTexts[slot] == null)
                return null;
            return _classSkillTexts[slot].text;
        }
```

`SetClassSkillCooldown` 与 `SetClassSkillIcon` 的 `slot >= 3` 改为 `slot >= _classSkillRoots.Length`（`SetClassSkillIcon` 用 `_classSkillIcons.Length`）。

`RejectSlot` / `PressSlot` 中的 `slot >= 0 && slot < 3` 改为 `slot >= 0 && slot < _classSkillRoots.Length`。

`BuildClassSkillSlots` 全量改为 6 槽：

```csharp
        private void BuildClassSkillSlots()
        {
            const int count = 6;
            _classSkillRoots = new RectTransform[count];
            _classSkillFills = new Image[count];
            _classSkillIcons = new Image[count];
            _classSkillTexts = new Text[count];
            _classSkillKeyTexts = new Text[count];

            Color[] iconColors =
            {
                new Color(0.25f, 0.65f, 1f, 0.8f),
                new Color(1f, 0.6f, 0.2f, 0.8f),
                new Color(0.4f, 0.85f, 0.4f, 0.8f),
                new Color(0.75f, 0.45f, 1f, 0.8f),
                new Color(1f, 0.85f, 0.35f, 0.8f),
                new Color(0.35f, 0.9f, 0.9f, 0.8f),
            };

            for (int i = 0; i < count; i++)
            {
                var slotGo = new GameObject("ClassSkillSlot" + i, typeof(RectTransform));
                RectTransform root = slotGo.GetComponent<RectTransform>();
                root.SetParent(_root, false);
                root.anchorMin = new Vector2(1f, 0f);
                root.anchorMax = new Vector2(1f, 0f);
                root.pivot = new Vector2(1f, 0f);
                // 两行三列：下排 1-3，上排 4-6
                root.anchoredPosition = new Vector2(-150f - (i % 3) * 66f, 42f + (i / 3) * 62f);
                root.sizeDelta = new Vector2(56f, 56f);
```

其余建槽代码（Bg/Icon/Cooldown/Text/KeyLabel 与赋值）保持原样，仅将 `i < 3` 的循环改 `i < count`、键位文字仍为 `(i + 1).ToString()`。

`UpdateClassSkillSlots` 改为纯显示（删除自减）：

```csharp
        private void UpdateClassSkillSlots()
        {
            for (int i = 0; i < _classSkillRoots.Length; i++)
            {
                if (_classFlash[i] > 0f)
                {
                    _classFlash[i] = Mathf.Max(0f, _classFlash[i] - Time.unscaledDeltaTime);
                    if (_classSkillIcons[i] != null)
                    {
                        float p = 1f - _classFlash[i] / ClassFlashDuration;
                        _classSkillIcons[i].color = Color.Lerp(Color.white, _classSkillTints[i], p);
                    }
                }
            }
        }
```

- [ ] **Step 4: 图标库切 6 格**

`ClassSkillIconLibrary.cs`：

```csharp
        private const int IconsPerClass = 6;
```

- [ ] **Step 5: 运行测试**

执行：`refresh_unity` → `execute_code: return NewFramework.Combat.Presentation.XBattlePresentationTest.RunAll();`
预期：S1 反馈断言全 PASS，且原 `[P9-4.11]` 用例不回归。

- [ ] **Step 6: （可选）提交**

```bash
git add FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs FMK/Assets/Scripts/Framework/Combat/Presentation/ClassSkillIconLibrary.cs FMK/Assets/Scripts/Framework/Combat/Presentation/XBattlePresentationTest.cs
git commit -m "feat(skill): six-slot skill HUD and six-icon slicing"
```

---

## Task 6: GameUIFlow 接线与回退

**Files:**
- Modify: `FMK/Assets/Scripts/GameUI/GameUIFlow.cs`
- Modify: `FMK/Assets/Scripts/Framework/Combat/XHitReaction.cs`

- [ ] **Step 1: XHitReaction 支持硬直缩放**

`XHitReaction.cs` 把整个 `Apply(Vector3 sourcePosition)` 方法替换为：

```csharp
        public void Apply(Vector3 sourcePosition)
        {
            this.Apply(sourcePosition, 1f);
        }

        /// <summary>受击反馈（带硬直缩放：半霸体传 0.5）。</summary>
        public void Apply(Vector3 sourcePosition, float staggerScale)
        {
            if (this.Entity.IsDead) return;
            if (staggerScale < 0f) staggerScale = 0f;

            Vector3 direction = this.Entity.Position - sourcePosition;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 1e-5f ? direction.normalized : this.Entity.Forward;

            this.Entity.Position += direction * this.KnockbackDistance;
            this._remaining = Mathf.Max(this._remaining, this.StaggerDuration * staggerScale);
            this.OnStaggered?.Invoke(this.Entity, direction);
        }
```

- [ ] **Step 2: 字段与初始化**

在 `private readonly float[] _classSkillCd = new float[3];` 附近加：

```csharp
        /// <summary>S1 技能控制器（null = 回退旧 3 槽路径）。</summary>
        private PlayerSkillController _playerSkills;

        private static readonly KeyCode[] SkillSlotKeys =
        {
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3,
            KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6,
        };
```

在 `_classSkillCd` 清零的两处（副本进入时 `for (int i = 0; i < 3; i++) { _classSkillCd[i] = 0f; _classSkillCdTotal[i] = 0f; }` 之后；切职业 `Sprite[] icons = ClassSkillIconLibrary.Load(_playerClass);` 同类块之后）各插入一次（方法幂等）：

```csharp
                this.RefreshPlayerSkills();
```

新增方法：

```csharp
        /// <summary>按当前职业构建 6 槽控制器；技能库为空则保持 null（回退旧路径）。</summary>
        private void RefreshPlayerSkills()
        {
            _playerSkills = null;
            int tag = Mathf.Clamp(_playerClass, 1, 5);
            var preferred = GameUIFlow.PlayerClassSkills[tag - 1];
            var controller = new PlayerSkillController(tag, preferred);

            bool any = false;
            for (int i = 0; i < controller.Slots.Length; i++)
            {
                if (controller.Slots[i] != null) { any = true; break; }
            }
            if (!any) return;

            controller.OnCast += this.HandlePlayerSkillCast;
            controller.OnHit += this.HandlePlayerSkillHit;
            controller.OnRejected += this.HandlePlayerSkillRejected;
            _playerSkills = controller;
        }

        private void HandlePlayerSkillCast(int slot, SkillEntry entry)
        {
            _feedbackUI?.PressSlot(slot);
            _feedbackUI?.ShowSkillLabel(entry.DisplayName);
            if (_playerOriginalAnim != null && !string.IsNullOrEmpty(entry.Clip))
                _playerOriginalAnim.Play(entry.Clip, false);
            if (entry.Raw != null)
            {
                this.PlayClassSkillFxOriginal(entry.Raw);
                this.PlayClassSkillSound(slot, entry.Raw);
            }
        }

        private void HandlePlayerSkillHit(int slot, XSkillSegment segment, SkillEntry entry)
        {
            this.HandleSkillHit(slot, segment);
        }

        private void HandlePlayerSkillRejected(int slot, XSkillCastReject reject)
        {
            if (reject == XSkillCastReject.CoolingDown || reject == XSkillCastReject.OutOfRange)
                _feedbackUI?.RejectSlot(slot);
        }

        private float CurrentTargetDistance()
        {
            XCombatEntity target = this.FindCurrentTarget();
            if (target == null || _playerEntity == null) return 0f;
            Vector3 d = target.Position - _playerEntity.Position;
            d.y = 0f;
            return d.magnitude;
        }

        private void RefreshSkillSlotHud()
        {
            for (int i = 0; i < 6; i++)
                _feedbackUI?.SetClassSkillCooldown(i, _playerSkills.CooldownRemaining(i), _playerSkills.CooldownTotal(i));

            // 普攻主槽（-1）显示 slot0 冷却
            _feedbackUI?.SetSkillCooldown(_playerSkills.CooldownRemaining(0), _playerSkills.CooldownTotal(0));

            var machine = _playerSkills != null ? _playerSkills.ActiveMachine : null;
            _feedbackUI?.SetComboStep(machine != null && machine.Phase != XSkillPhase.Idle ? machine.SegmentIndex : -1);
        }
```

- [ ] **Step 3: 战斗循环分支**

把 `HandleBattleTick` 中 `_attackInputTimer` 到 HUD 刷新区间替换为：

```csharp
            _attackInputTimer += deltaTime;
            if (_attackInputTimer >= DungeonAttackInterval)
            {
                _attackInputTimer -= DungeonAttackInterval;
                bool casted = _playerSkills != null
                    ? this.TryCastSkillAi()
                    : (_skillMachine.Phase == XSkillPhase.Idle && this.TryCastClassSkillAi());
                if (!casted) this.IssueAttackCommand();
            }

            for (int i = 0; i < SkillSlotKeys.Length; i++)
                if (Input.GetKeyDown(SkillSlotKeys[i])) this.IssueSkillCommand(i);
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.J)) this.IssueAttackCommand();

            if (_playerSkills != null) _playerSkills.Tick(deltaTime);
            else _skillMachine.Tick(deltaTime);

            _scriptHooks?.Update(deltaTime);
            TickEnemyAttacks(deltaTime);
            if (_playerSkills == null)
            {
                this.TickClassSkillCooldowns(deltaTime);
                this.ProcessClassSkillHits(deltaTime);
            }
            this.ProcessClassSkillFxs(deltaTime);
            this.ProcessEliteWarnings(deltaTime);

            UpdatePresentationAnchors();
            _presentationSink?.Tick(deltaTime);

            if (_playerSkills != null)
            {
                this.RefreshSkillSlotHud();
            }
            else
            {
                _feedbackUI?.SetSkillCooldown(_skillMachine.CooldownRemaining, _skillMachine.Data.Cooldown);
                _feedbackUI?.SetComboStep(_skillMachine.Phase != XSkillPhase.Idle ? _skillMachine.SegmentIndex : -1);
                for (int i = 0; i < 3; i++)
                    _feedbackUI?.SetClassSkillCooldown(i, _classSkillCd[i], _classSkillCdTotal[i]);
            }
```

新增 AI（旧 `TryCastClassSkillAi` 保留）：

```csharp
        /// <summary>S1 技能 AI：6 槽轮换，空闲帧尝试。</summary>
        private bool TryCastSkillAi()
        {
            if (_playerSkills == null) return false;
            for (int n = 0; n < 6; n++)
            {
                int slot = (_classSkillCursor + n) % 6;
                if (_playerSkills.CooldownRemaining(slot) > 0f) continue;
                _playerSkills.TargetDistance = this.CurrentTargetDistance();
                if (!_playerSkills.TryCastSlot(slot, out _)) continue;
                _classSkillCursor = (slot + 1) % 6;
                return true;
            }
            return false;
        }
```

- [ ] **Step 4: 释放入口分支**

`IssueSkillCommand(int slot)` 开头插入：

```csharp
            if (_playerSkills != null)
            {
                _playerSkills.TargetDistance = this.CurrentTargetDistance();
                return _playerSkills.TryCastSlot(slot, out _);
            }
```

`IssueAttackCommand()` 开头插入：

```csharp
            if (_playerSkills != null)
            {
                string deny;
                if (_playerSkills.TryAttackInput(null, out deny)) return;
                XDebug.singleton.AddLog("[副本战斗] 普攻被拒: ", deny);
                _feedbackUI?.RejectSlot(-1);
                return;
            }
```

- [ ] **Step 5: 受击与移动/转向锁**

`HandlePlayerDamaged` 中把：

```csharp
            bool interrupted = _skillMachine != null && _skillMachine.Interrupt();
```

替换为：

```csharp
            bool interrupted = _playerSkills != null
                ? (_playerSkills.ActiveMachine != null && _playerSkills.ActiveMachine.Interrupt())
                : (_skillMachine != null && _skillMachine.Interrupt());
```

受击反应处（`_playerReaction?.Apply(attacker.Position);`）替换为：

```csharp
                float staggerScale = _playerSkills != null && _playerSkills.StrickenMask == XStrickenResponse.Half_Endure ? 0.5f : 1f;
                _playerReaction?.Apply(attacker.Position, staggerScale);
```

`UpdatePlayerChase` 在 `XCombatEntity target = this.FindCurrentTarget();` 与 `if (target == null) { StopPlayerRun(); return; }` 之后加：

```csharp
            if (_playerSkills != null && _playerSkills.IsTurnLocked)
            {
                Vector3 face = target.Position - _playerEntity.Position;
                face.y = 0f;
                if (face.sqrMagnitude > 0.0001f)
                {
                    float degPerSec = _playerSkills.RotateSpeed > 0f ? _playerSkills.RotateSpeed : 360f;
                    _playerEntity.Forward = Vector3.RotateTowards(_playerEntity.Forward, face.normalized,
                        degPerSec * Mathf.Deg2Rad * deltaTime, 0f);
                }
            }
            if (_playerSkills != null && _playerSkills.IsMoveLocked)
            {
                StopPlayerRun();
                return;
            }
```

`ApproachTarget` 改为：

```csharp
        private void ApproachTarget()
        {
            XCombatEntity target = this.FindCurrentTarget();
            if (target == null || _playerEntity == null) return;

            bool moveLocked = _playerSkills != null && _playerSkills.IsMoveLocked;
            bool turnLocked = _playerSkills != null && _playerSkills.IsTurnLocked;

            if (!moveLocked)
            {
                Vector3 approach = target.Position + Vector3.back * DungeonEngageDistance;
                _playerEntity.Position = new Vector3(approach.x, target.Position.y, approach.z);
            }
            if (!turnLocked)
            {
                Vector3 dir = target.Position - _playerEntity.Position;
                _playerEntity.Forward = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
            }
        }
```

Buff 减 CD 处（`if (reduce > 0f) _skillMachine.ReduceCooldown(reduce);`）替换为：

```csharp
            if (reduce > 0f)
            {
                _skillMachine.ReduceCooldown(reduce);
                if (_playerSkills != null)
                    for (int i = 0; i < 6; i++) _playerSkills.ReduceCooldown(i, reduce);
            }
```

- [ ] **Step 6: 编译与手测**

执行：`refresh_unity` → `read_console`（0 error）。
Play 进副本手测：1~6 键与 HUD 点击均可释放、普攻/连招正常、冷却扇形与闪光、技能动画+FX+音效、霸体技能受击不断、切职业后槽位重建。
预期：无异常日志；回退路径（临时把 `_playerSkills` 置 null）仍可普攻。

- [ ] **Step 7: （可选）提交**

```bash
git add FMK/Assets/Scripts/GameUI/GameUIFlow.cs FMK/Assets/Scripts/Framework/Combat/XHitReaction.cs
git commit -m "feat(skill): wire six-slot skills into dungeon battle flow"
```

---

## Task 7: 回归与任务登记

**Files:**
- Modify: `docs/p9-tasks.md`

- [ ] **Step 1: 全量回归**

依次执行并记录结果：

```text
execute_code: return NewFramework.OriginalRes.OriginalResTest.RunAll();
execute_code: return NewFramework.OriginalRes.NativeResIntegrationTest.RunAll();
execute_code: return NewFramework.Combat.XSkillStateMachineTest.RunAll();
execute_code: return NewFramework.Combat.XSkillRuntimeTest.RunAll();
execute_code: return NewFramework.Combat.PlayerSkillControllerTest.RunAll();
execute_code: return NewFramework.Combat.Presentation.XBattlePresentationTest.RunAll();
execute_code: return NewFramework.Combat.CoreCombatTest.RunAll();
```

预期：全部 PASS；`OriginalResTest` 无 FAIL 行；`read_console` 0 error。

- [ ] **Step 2: 登记任务**

在 `docs/p9-tasks.md` 追加：

```markdown
## S1 职业技能系统（2026-11-28）

- [x] T1 SkillDataLoader 补 TypeToken/StrickenMask/CanReplacedby/Rotate_* 解析
- [x] T2 SkillLibrary 名册（skilllist ∩ skillpackage）与分类
- [x] T3 技能编译（普攻链/主动单段）+ 6 槽配置 + 缓存
- [x] T4 PlayerSkillController（冷却/裁决/缓冲/霸体/移动锁）
- [x] T5 HUD 6 槽（两行三列、纯显示冷却、图标 6 格）
- [x] T6 GameUIFlow 接线 + 旧 3 槽回退
- [x] T7 回归全绿 + 手测
```

- [ ] **Step 3: （可选）提交**

```bash
git add docs/p9-tasks.md docs/superpowers/specs/2026-11-28-class-skills-design.md docs/superpowers/plans/2026-11-28-class-skills.md
git commit -m "docs: record class skill S1 implementation"
```

---

## 验收清单

- [ ] `SkillLibrary` 5 职业可用条目 ≥60/职业、合计 ≥300。
- [ ] 6 槽释放、冷却、施法互斥、0.25s 缓冲、时间取消进 CD、前摇替换不进 CD、霸体不打断全部单测通过。
- [ ] HUD 6 槽两行三列、键位 1-6、CD 扇形与闪光、图标 6 格。
- [ ] 默认走新路径；`_playerSkills == null` 时旧 3 槽路径可用。
- [ ] 既有测试套件全绿、编译 0 error。
