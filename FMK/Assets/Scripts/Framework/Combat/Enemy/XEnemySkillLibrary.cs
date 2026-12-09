using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.Combat
{
    /// <summary>敌人技能分类（S2）：近战 / 冲撞 / 远程 / 预警。</summary>
    public enum XEnemySkillKind
    {
        Melee = 0,
        Dash = 1,
        Ranged = 2,
        Warning = 3,
    }

    /// <summary>敌人技能库条目（S2）：原版 monster_* 脚本的编译结果。</summary>
    public sealed class XEnemySkillEntry
    {
        public string SkillId;
        public string FamilyKey;
        public string Clip;
        public XEnemySkillKind Kind;
        /// <summary>判定距离（米，原版 Result.Range）。</summary>
        public float Range;
        /// <summary>施法距离上限（米，原版 Cast_Range_Upper；0 = 不限制）。AI 出手条件之一。</summary>
        public float CastRangeUpper;
        /// <summary>施法张角（度，原版 Cast_Scope；0 = 不限角）。仅当面向目标的角度在张角内才出手。</summary>
        public float CastScope;
        /// <summary>冷却秒（原版 CoolDown；&lt;=0 时默认 3s）。</summary>
        public float CoolDown;
        /// <summary>选择权重（默认 1）。</summary>
        public float Weight = 1f;
        /// <summary>伤害倍率（宿主可覆盖，沿用 EnemyFamily.AttackRates）。</summary>
        public float DamageRate = 1f;
        /// <summary>编译结果（懒编译，缓存）。</summary>
        public XSkillData Data;
        /// <summary>原版表现数据（动画/FX/预警等）。</summary>
        public SkillDataLoader.XSkillData Raw;

        /// <summary>按宿主倍率生成副本（共享 Data/Raw，仅覆盖 DamageRate）。</summary>
        public XEnemySkillEntry Clone(float damageRate)
        {
            return new XEnemySkillEntry
            {
                SkillId = this.SkillId,
                FamilyKey = this.FamilyKey,
                Clip = this.Clip,
                Kind = this.Kind,
                Range = this.Range,
                CastRangeUpper = this.CastRangeUpper,
                CastScope = this.CastScope,
                CoolDown = this.CoolDown,
                Weight = this.Weight,
                DamageRate = damageRate,
                Data = this.Data,
                Raw = this.Raw,
            };
        }
    }

    /// <summary>
    /// 敌人技能库（S2）：扫描 skillpackage/monster_*.txt → 家族分组 → 过滤 → 编译 XSkillData → 缓存。
    /// 只做数据，不认识场景；详见 docs/superpowers/specs/2026-11-28-enemy-ai-design.md 第 4 节。
    /// </summary>
    public static class XEnemySkillLibrary
    {
        /// <summary>参与编译的家族（副本实际使用 + broo 精英技）。</summary>
        private static readonly string[] FamilyWhitelist =
        {
            "goblin", "hopgoblin", "koboldwarrior", "koboldarcher", "orc", "broo",
        };

        /// <summary>名称包含即排除（分部动画/召唤/Buff/变体等，D2 过滤名单）。</summary>
        private static readonly string[] Excludes =
        {
            "_start", "_loop", "_end", "_end2", "_change", "_preview", "_greatadventure", "_firstchapter",
            "_heianshendian", "_nest", "_opposer", "_summon", "_expression", "_nanmu", "_weak_start",
            "_immortal", "_teleport", "_buff", "_recovery", "_mobunit", "_victory", "_run", "_stand", "_idle",
            "_elite", "_boss",
        };

        /// <summary>远程技能名称特征。</summary>
        private static readonly string[] RangedTokens =
        {
            "throwboom", "ball", "fireball", "arrow", "shot", "lightning", "ice",
        };

        private static readonly Dictionary<string, List<XEnemySkillEntry>> ByFamily =
            new Dictionary<string, List<XEnemySkillEntry>>();

        private static readonly Dictionary<string, XEnemySkillEntry> ById =
            new Dictionary<string, XEnemySkillEntry>();

        private static bool _inited;

        /// <summary>全部可用条目数（6 家族合计）。</summary>
        public static int TotalCount { get; private set; }

        /// <summary>扫描并编译（幂等；资源目录缺失时保持未初始化以便重试）。</summary>
        public static void Init()
        {
            if (_inited) return;

            SkillDataLoader.Init();

            string root = Path.Combine(OriginalResLoader.Root, "textassets", "skillpackage");
            if (!Directory.Exists(root)) return;

            string[] files = Directory.GetFiles(root, "monster_*.txt", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            // 同家族同 clip 去重：保留 SkillId 较小者
            var byClip = new Dictionary<string, XEnemySkillEntry>();
            for (int i = 0; i < files.Length; i++)
            {
                string id = Path.GetFileNameWithoutExtension(files[i]).ToLowerInvariant();
                string family = FamilyOf(id);
                if (family == null) continue;
                if (IsExcluded(id)) continue;

                var raw = SkillDataLoader.Load(id);
                if (raw == null) continue;
                if (raw.resultAt <= 0f || raw.resultRange <= 0f) continue;
                if (string.IsNullOrEmpty(raw.clip) || !OriginalResLoader.AnimExists(raw.clip)) continue;

                var entry = new XEnemySkillEntry
                {
                    SkillId = id,
                    FamilyKey = family,
                    Clip = raw.clip,
                    Kind = Classify(id, family, raw),
                    Range = raw.resultRange,
                    CastRangeUpper = raw.castRangeUpper,
                    CastScope = raw.castScope,
                    CoolDown = raw.coolDown > 0f ? raw.coolDown : 3f,
                    Weight = 1f,
                    Raw = raw,
                };

                string clipKey = family + "|" + raw.clip.ToLowerInvariant();
                if (byClip.TryGetValue(clipKey, out XEnemySkillEntry exist))
                {
                    if (string.CompareOrdinal(id, exist.SkillId) >= 0) continue;
                }
                byClip[clipKey] = entry;
            }

            foreach (var kv in byClip)
            {
                XEnemySkillEntry entry = kv.Value;
                Compile(entry);
                if (!ByFamily.TryGetValue(entry.FamilyKey, out List<XEnemySkillEntry> list))
                {
                    list = new List<XEnemySkillEntry>();
                    ByFamily[entry.FamilyKey] = list;
                }
                list.Add(entry);
                ById[entry.SkillId] = entry;
            }

            foreach (var kv in ByFamily)
                kv.Value.Sort((a, b) => string.CompareOrdinal(a.SkillId, b.SkillId));

            TotalCount = byClip.Count;
            _inited = true;
        }

        /// <summary>家族技能列表（按 SkillId 稳定排序）；未知家族返回空。</summary>
        public static IReadOnlyList<XEnemySkillEntry> GetFamilySkills(string familyKey)
        {
            Init();
            if (!string.IsNullOrEmpty(familyKey) &&
                ByFamily.TryGetValue(familyKey.ToLowerInvariant(), out List<XEnemySkillEntry> list))
            {
                return list;
            }
            return Array.Empty<XEnemySkillEntry>();
        }

        /// <summary>
        /// 按脚本 id 精确查询（懒编译+缓存）。
        /// 家族池（白名单）已收录的直接返回；白名单外的 monster_* 脚本（BOSS/表现管线用）
        /// 懒编译缓存到 ById，不进家族池、不计入 TotalCount。
        /// </summary>
        public static bool TryGet(string skillId, out XEnemySkillEntry entry)
        {
            Init();
            entry = null;
            if (string.IsNullOrEmpty(skillId)) return false;
            string id = skillId.ToLowerInvariant();
            if (!ById.TryGetValue(id, out entry))
            {
                if (!id.StartsWith("monster_", StringComparison.Ordinal) || IsExcluded(id)) return false;

                var raw = SkillDataLoader.Load(id);
                if (raw == null) return false;

                // 懒条目放宽扫描过滤（无 Result/无动画的蓄力表现技也收录），Range 缺省 0
                entry = new XEnemySkillEntry
                {
                    SkillId = id,
                    FamilyKey = FamilyOf(id) ?? string.Empty,
                    Clip = raw.clip,
                    Kind = Classify(id, FamilyOf(id), raw),
                    Range = raw.resultRange,
                    CastRangeUpper = raw.castRangeUpper,
                    CastScope = raw.castScope,
                    CoolDown = raw.coolDown > 0f ? raw.coolDown : 3f,
                    Weight = 1f,
                    Raw = raw,
                };
                Compile(entry);
                if (entry.Data == null)
                {
                    entry = null;
                    return false;
                }
                ById[id] = entry;
            }
            Compile(entry);
            return true;
        }

        // ============================================================
        //  扫描 / 分类
        // ============================================================

        private static string FamilyOf(string id)
        {
            const string prefix = "monster_";
            if (string.IsNullOrEmpty(id) || !id.StartsWith(prefix, StringComparison.Ordinal)) return null;
            string rest = id.Substring(prefix.Length);
            int k = rest.IndexOf('_');
            if (k <= 0) return null;
            string family = rest.Substring(0, k);
            for (int i = 0; i < FamilyWhitelist.Length; i++)
                if (FamilyWhitelist[i] == family) return family;
            return null;
        }

        private static bool IsExcluded(string id)
        {
            for (int i = 0; i < Excludes.Length; i++)
                if (id.Contains(Excludes[i])) return true;
            return false;
        }

        private static XEnemySkillKind Classify(string id, string family, SkillDataLoader.XSkillData raw)
        {
            if (id.Contains("dashattack")) return XEnemySkillKind.Dash;

            bool ranged = family == "koboldarcher";
            if (!ranged)
            {
                for (int i = 0; i < RangedTokens.Length; i++)
                {
                    if (!id.Contains(RangedTokens[i])) continue;
                    ranged = true;
                    break;
                }
            }
            if (ranged) return XEnemySkillKind.Ranged;
            if (raw.warningAt > 0f) return XEnemySkillKind.Warning;
            return XEnemySkillKind.Melee;
        }

        // ============================================================
        //  编译（monster 脚本 → XSkillData）
        // ============================================================

        private static void Compile(XEnemySkillEntry entry)
        {
            if (entry == null || entry.Data != null) return;

            var raw = entry.Raw ?? SkillDataLoader.Load(entry.SkillId);
            if (raw == null) return;
            entry.Raw = raw;

            float total = raw.time > 0f ? raw.time : 0.6f;
            float hit = raw.resultAt > 0f ? raw.resultAt : 0.2f;
            hit = Mathf.Clamp(hit, 0.05f, Mathf.Max(0.06f, total - 0.05f));

            var data = new XSkillData
            {
                Name = entry.SkillId,
                Type = ToType(raw),
                Cooldown = entry.CoolDown,
                ComboWindow = 0.5f,
            };
            data.Segments.Add(new XSkillSegment
            {
                Command = "ToSkill",
                OverrideKey = null,
                WindUp = hit,
                Active = 0.08f,
                Recovery = Mathf.Max(0.05f, total - hit - 0.08f),
                DamageRate = entry.DamageRate,
                Range = entry.Range,
            });
            data.Logical = BuildLogical(raw);

            // 原版 Combined：组合技子阶段（与玩家 SkillLibrary.AssignCombined 同规则，
            // 按 Index 稳定排序，供敌方施放表现按 At~End 窗口切换子阶段动画）
            if (raw.combined != null && raw.combined.Count > 0)
            {
                data.Combined = new List<XCombinedData>(raw.combined);
                data.Combined.Sort((a, b) => a.Index.CompareTo(b.Index));
            }
            entry.Data = data;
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
            logical.Not_Selected_At = raw.notSelectedAt;
            logical.Not_Selected_End = raw.notSelectedEnd;
            logical.Rotate_At = raw.rotateAt;
            logical.Rotate_End = raw.rotateEnd;
            logical.Rotate_Speed = raw.rotateSpeed;
            logical.CanCancelAt = raw.canCancelAt;
            return logical;
        }
    }
}
