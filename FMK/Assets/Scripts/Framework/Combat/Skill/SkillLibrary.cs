using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using NewFramework.Combat.Presentation;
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
        /// <summary>普攻各段动画 clip，与 Data.Segments 对齐（主动技能为 null）。</summary>
        public string[] SegmentClips;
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
        /// <summary>技能末段（*_end2）接续候选：只参与 QTE 位掩码接续，不进槽位与技能表。</summary>
        private static readonly Dictionary<int, List<SkillEntry>> _continuations = new Dictionary<int, List<SkillEntry>>();
        private static readonly Dictionary<string, SkillEntry> ById = new Dictionary<string, SkillEntry>();
        private static bool _inited;

        /// <summary>全部可用条目数（5 职业合计）。</summary>
        public static int TotalCount { get; private set; }

        /// <summary>名册是否成功读取（false 时按目录扫描 + 排除名单兜底）。</summary>
        public static bool RosterLoaded { get; private set; }

        public static void Init()
        {
            if (_inited) return;

            SkillDataLoader.Init();
            var roster = LoadRoster();
            RosterLoaded = roster != null && roster.Count > 0;

            string root = Path.Combine(OriginalResLoader.Root, "textassets", "skillpackage");
            int total = 0;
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
                    if (!id.StartsWith("player_" + ClassDirs[tag - 1] + "_", StringComparison.Ordinal)) continue;

                    // 技能末段（*_end2）：不进槽位/技能表（也不受名册过滤），
                    // 只作为 QTE 位掩码（17~19 末段阶段位）的接续技能
                    if (id.EndsWith("_end2"))
                    {
                        GetContinuations(tag).Add(new SkillEntry
                        {
                            SkillId = id,
                            ClassTag = tag,
                            Category = Classify(id),
                            IsExVariant = id.Contains("_ex"),
                            DisplayName = DisplayOf(id),
                            Rate = DefaultRate(id),
                        });
                        continue;
                    }

                    if (RosterLoaded && !roster.Contains(id)) continue;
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
                total += list.Count;
            }

            foreach (var pair in _continuations) pair.Value.Sort((a, b) => string.CompareOrdinal(a.SkillId, b.SkillId));

            TotalCount = total;
            // 全部构建成功后才标记完成，异常时可重试
            _inited = true;
        }

        public static IReadOnlyList<SkillEntry> GetClassSkills(int classTag)
        {
            Init();
            if (ByClass.TryGetValue(classTag, out var list)) return list;
            return Array.Empty<SkillEntry>();
        }

        /// <summary>取（或创建）指定职业的末段接续候选列表。</summary>
        private static List<SkillEntry> GetContinuations(int classTag)
        {
            if (!_continuations.TryGetValue(classTag, out var list))
            {
                list = new List<SkillEntry>();
                _continuations[classTag] = list;
            }
            return list;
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

        /// <summary>
        /// 查询"在当前 QTE 状态集合下可以接的技能"（原版 CanCastAt_QTE 位掩码，按位与取交集）：
        /// 冲锋中（22=ChargeState）→ 冲锋斩/冲击拳；冲锋攻击中（23=DashAttackState）→ 冲锋连击/踢飞连击；
        /// 浮空/空中（24=StayInAir）→ 空中技；29（双飞腿追击窗口）→ 鹰击长空。
        /// 同时成立多个状态时，状态值越高越具体（29 &gt; 24 &gt; 23），优先按高位匹配。
        /// preferredId 传当前技能的 Ja 接续名可消除同状态歧义；普攻连段（Combo）由 Ja 管线自己推进，不参与本查询。
        /// </summary>
        public static bool TryGetCastableAtQTE(int classTag, int stateMask, out SkillEntry entry,
                                               string preferredId = null, string excludeId = null)
        {
            entry = null;
            if (stateMask == 0) return false;
            Init();

            // 优先按当前技能的 Ja 接续名取（脚本数据里唯一确定的接续关系）
            if (!string.IsNullOrEmpty(preferredId) && preferredId != excludeId
                && TryGet(preferredId, out entry) && entry != null && entry.Data != null
                && entry.Data.Logical != null && entry.Data.Logical.CanCastAtQTEAny(stateMask))
            {
                return true;
            }
            entry = null;

            // 阶段位优先；CanDash(20) 是"任何技能都可取消"的通用窗口，放到最后，
            // 否则会把 17~19 等具体末段接续抢掉。
            for (int pass = 0; pass < 2; pass++)
            {
                for (int bit = 30; bit >= 1; bit--)
                {
                    bool canDash = bit == (int)XQTEState.CanDash;
                    if (pass == 0 && canDash) continue;
                    if (pass == 1 && !canDash) continue;
                    if ((stateMask & (1 << bit)) == 0) continue;
                    if (TryPickAtBit(classTag, bit, excludeId, out entry)) return true;
                }
            }

            entry = null;
            return false;
        }

        /// <summary>
        /// 在单个状态位上找可接技能：先常规技能（按名排序），再技能末段（*_end2）。
        /// excludeId 用于跳过当前正在施放的技能（同状态位下它会命中自己，如冰锥刺声明 13 且掩码也含 13）。
        /// </summary>
        private static bool TryPickAtBit(int classTag, int bit, string excludeId, out SkillEntry entry)
        {
            entry = null;
            int flag = 1 << bit;

            // 末段优先接"本技能自己的末段"（父技能 id + _end2）：
            // 同一阶段位常被同职业多个技能共用（如 穿透射击/穿透射击EX 都声明 17）。
            var ends = GetContinuations(classTag);
            if (!string.IsNullOrEmpty(excludeId))
            {
                string own = excludeId + "_end2";
                for (int i = 0; i < ends.Count; i++)
                {
                    SkillEntry e = ends[i];
                    if (e == null || e.SkillId != own) continue;
                    if ((SkillDataLoader.PeekCanCastAtQTE(e.SkillId) & flag) == 0) continue;
                    Compile(e);
                    if (e.Data != null)
                    {
                        entry = e;
                        return true;
                    }
                }
            }

            var list = GetClassSkills(classTag);
            for (int i = 0; i < list.Count; i++)
            {
                SkillEntry e = list[i];
                if (e == null || e.Category == SkillCategory.Passive) continue;
                // 普攻连段不进 QTE 接续（由 JA 输入树负责），避免出现并列的普攻运行时
                if (e.Category == SkillCategory.Combo) continue;
                if (excludeId != null && e.SkillId == excludeId) continue;
                if ((SkillDataLoader.PeekCanCastAtQTE(e.SkillId) & flag) == 0) continue;
                if (TryGet(e.SkillId, out entry) && entry != null && entry.Data != null) return true;
                entry = null;
            }

            // 常规技能无命中 → 技能末段（*_end2）：原版用 17~19 位声明"末段阶段"，
            // 如 火球术(17)/超大型炸弹(18)/火球术EX·聚能激光EX(19) → *_end2
            for (int i = 0; i < ends.Count; i++)
            {
                SkillEntry e = ends[i];
                if (e == null || (excludeId != null && e.SkillId == excludeId)) continue;
                if ((SkillDataLoader.PeekCanCastAtQTE(e.SkillId) & flag) == 0) continue;
                Compile(e);
                if (e.Data == null) continue;
                entry = e;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 强制加载（跳过名册与 IsUsable 过滤）：dash / charge / jump 等移动类脚本不进战斗技能表，
        /// 但需要复用同一套解析、曲线与时间轴编译（玩家冲刺、后续 QTE 取消都依赖它）。
        /// </summary>
        public static bool TryGetForced(string skillId, out SkillEntry entry)
        {
            Init();
            entry = null;
            if (string.IsNullOrEmpty(skillId)) return false;

            string id = skillId.ToLowerInvariant();
            if (ById.TryGetValue(id, out entry))
            {
                Compile(entry);
                return entry.Data != null;
            }

            if (SkillDataLoader.Load(id) == null) return false;
            var forced = new SkillEntry
            {
                SkillId = id,
                ClassTag = ClassTagOf(id),
                Category = Classify(id),
                IsExVariant = id.Contains("_ex"),
                DisplayName = DisplayOf(id),
                Rate = DefaultRate(id),
            };
            Compile(forced);
            if (forced.Data == null) return false;

            entry = forced;
            return true;
        }

        /// <summary>脚本 id → 职业 Tag（1=warrior … 5=academic；无法识别返回 0）。</summary>
        private static int ClassTagOf(string id)
        {
            for (int i = 0; i < ClassDirs.Length; i++)
            {
                if (id.StartsWith("player_" + ClassDirs[i] + "_", StringComparison.OrdinalIgnoreCase))
                    return i + 1;
            }
            return 0;
        }

        /// <summary>
        /// 构造 QTE 接续提示文本：当前状态集合下可接技能名 + 原版 QTE_Key 按键编号。
        /// 数据实锤：腾空调正（被击飞瞬间 bit4，键 1）、急闪（受击硬直 bits1~3，键 1）、
        /// 回避斩（受击链 bits1~11，键 10）——QTE_Key 是接续目标的提示按键编号；
        /// 无脚本值时省略按键段。无可接技能返回 null（提示隐藏）。
        /// </summary>
        public static string BuildQteHint(int classTag, int stateMask,
                                          string preferredId = null, string excludeId = null)
        {
            if (stateMask == 0) return null;
            if (!TryGetCastableAtQTE(classTag, stateMask, out SkillEntry entry, preferredId, excludeId)
                || entry == null)
                return null;

            int key = entry.Data != null && entry.Data.Logical != null ? entry.Data.Logical.QTE_Key : 0;
            string display = ChineseName(entry.SkillId) ?? entry.DisplayName;
            return key > 0 ? "QTE→" + display + "（按键 " + key + "）" : "QTE→" + display;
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
                // slot0 也必须经 TryGet 编译，否则运行时拿不到 Data
                if (!TryGet(e.SkillId, out var combo)) continue;
                slots[0] = combo;
                used.Add(combo.SkillId);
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
                    if (!TryGet(key, out var e))
                    {
                        // 配装表里写了但被名册/可用性过滤掉的技能（例如只有位移曲线、
                        // 没有 Result/Hit 的表现子脚本）——显式告警，避免静默丢槽位。
                        NewFramework.Core.XDebug.singleton.AddLog("[技能库] 配装技能不可用，已跳过: ", key);
                        continue;
                    }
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
                // 原版 ForCombinedOnly（组合链子段/合击附属，编译后才能读到 Raw）：不占技能栏槽位
                if (entry.Raw != null && entry.Raw.forCombinedOnly) continue;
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

        /// <summary>
        /// 技能拼音 token → 中文名。原版表没有名字字段，这里按 skillpackage 脚本名手工映射
        /// （5 职业 6 槽实际出现的全部技能 + 常用 EX 变体）；未收录返回 null。
        /// </summary>
        private static readonly Dictionary<string, string> ChineseTokens =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // 战士
                { "banyuezhan", "半月斩" },
                { "chengjiebo", "惩戒波" },
                { "chengfagongji", "惩罚攻击" },
                { "chongfengzhan", "冲锋斩" },
                { "chongjiquan", "冲击拳" },
                { "chongfenglianji", "冲锋连击" },
                { "tifeilianji", "踢飞连击" },
                { "yingjichangkong", "鹰击长空" },
                { "shuangfeitui", "双飞腿" },
                { "huibizhan", "回避斩" },
                // 弓箭手
                { "baolieti", "爆裂踢" },
                { "baozhajianshi", "爆炸箭矢" },
                { "mihuanxinxing", "迷幻新星" },
                { "baowei", "包围" },
                // 魔法师
                { "bingjianzhu", "冰尖柱" },
                { "bingwu", "冰雾" },
                { "baofengxue", "暴风雪" },
                { "bingci", "冰刺" },
                // 牧师
                { "chongjizhishou", "冲击之手" },
                { "dunchong", "盾冲" },
                { "dianguangjian", "电光箭" },
                // 学者
                { "aiqingbingdu", "爱情病毒" },
                { "bingzhushifang", "冰柱释放" },
                { "bingxueliantian", "冰雪连天" },
                { "bingguangshu", "冰光束" },
            };

        /// <summary>
        /// 技能中文名：从脚本名尾段取拼音 token 查表，EX 变体追加 " EX"。
        /// 普攻/连招（attack / a1）统一显示「普通攻击」；查不到返回 null（调用方保留原名或隐藏）。
        /// </summary>
        public static string ChineseName(string skillId)
        {
            if (string.IsNullOrEmpty(skillId)) return null;

            string id = skillId.ToLowerInvariant();
            bool ex = id.EndsWith("_ex");
            if (ex) id = id.Substring(0, id.Length - 3);

            string token = DisplayOf(id);
            string name;
            if (!ChineseTokens.TryGetValue(token, out name))
            {
                // 普攻/连招段：attack / attack_run / attack_stand / a1 / a2...
                if (token == "attack" || Regex.IsMatch(token, "^a\\d+$")) name = "普通攻击";
                else return null;
            }
            return ex ? name + " EX" : name;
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
            if (entry == null || entry.Data != null) return;

            var raw = SkillDataLoader.Load(entry.SkillId);
            entry.Raw = raw;
            entry.Clip = raw != null ? raw.clip : null;
            entry.CoolDown = raw != null && raw.coolDown > 0f ? raw.coolDown : 1f;

            // Strangler：Adapter 只负责用 SkillDataLoader 解析 Raw（含 Combo 链），
            // 编译本身交给 SkillCompiler；旧编译逻辑已迁出。
            var input = new SkillCompileInput
            {
                SkillId = entry.SkillId,
                Category = entry.Category,
                Rate = entry.Rate,
                CoolDown = entry.CoolDown,
                IsCombo = entry.Category == SkillCategory.Combo,
                Raws = entry.Category == SkillCategory.Combo
                    ? ResolveComboRaws(entry.SkillId)
                    : new List<SkillDataLoader.XSkillData> { raw },
            };
            SkillCompileResult result = SkillCompiler.Compile(input);
            entry.Data = result.Data;
            entry.SegmentClips = result.SegmentClips;
        }

        /// <summary>解析普攻链：沿 Ja.Next 串起各段 Raw（最多 6 段，去重防环）。</summary>
        private static List<SkillDataLoader.XSkillData> ResolveComboRaws(string skillId)
        {
            var raws = new List<SkillDataLoader.XSkillData>();
            var seen = new HashSet<string>();
            string id = skillId;
            while (!string.IsNullOrEmpty(id) && raws.Count < 6 && seen.Add(id))
            {
                var raw = SkillDataLoader.Load(id);
                if (raw == null) break;
                raws.Add(raw);
                id = raw.jaNext;
            }
            return raws;
        }
    }
}
