using System;
using System.Collections.Generic;

namespace NewFramework.Content
{
    /// <summary>
    /// 内容审计报告（P7-1）：ID 索引 + 缺失资源 + 时间轴越界三类结果。
    /// 纯数据容器，由 ContentAuditService 产出、Editor 目录窗口展示。
    /// </summary>
    public sealed class ContentAuditReport
    {
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();

        /// <summary>ID 索引：技能 ScriptKey → 条目（冲突时保留首个）。</summary>
        public readonly Dictionary<string, SkillManifestEntry> SkillIndex =
            new Dictionary<string, SkillManifestEntry>(StringComparer.Ordinal);

        /// <summary>ID 索引：Buff Id → 条目（同 Id 多 Level 合理，保留首个供查询）。</summary>
        public readonly Dictionary<int, BuffManifestEntry> BuffIndex =
            new Dictionary<int, BuffManifestEntry>();

        /// <summary>ID 索引：家族 FamilyKey → 定义（多家族可共享技能库 Key，保留首个供查询）。</summary>
        public readonly Dictionary<string, XEnemyFamilyDef> FamilyIndex =
            new Dictionary<string, XEnemyFamilyDef>(StringComparer.Ordinal);

        public int SkillCount, BuffCount, FamilyCount;
        public int SkillConflicts, BuffConflicts;
        /// <summary>家族 FamilyKey 是技能库关联键（多家族可共享），重复不算冲突，此值仅统计。</summary>
        public int SharedFamilyKeys;
        public int MissingResources;
        public int TimelineOverflows;

        /// <summary>缺失资源去重集合（类别:资源名 → 只报一次日志，计数不减）。</summary>
        internal readonly HashSet<string> SeenMissing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool HasErrors { get { return Errors.Count > 0; } }

        /// <summary>登记一处缺失资源：计数必加，日志按 dedupeKey 去重（全局首见）。</summary>
        public void AddMissing(string dedupeKey, bool isError, string log)
        {
            MissingResources++;
            if (SeenMissing.Add(dedupeKey))
            {
                if (isError) Errors.Add(log);
                else Warnings.Add(log);
            }
        }

        public override string ToString()
        {
            return string.Format("审计: 技能={0}(冲突{1}) Buff={2}(冲突{3}) 家族={4}(共享Key{5}) 缺资源={6} 时间轴越界={7} 错误={8} 警告={9}",
                SkillCount, SkillConflicts, BuffCount, BuffConflicts, FamilyCount, SharedFamilyKeys,
                MissingResources, TimelineOverflows, Errors.Count, Warnings.Count);
        }
    }

    /// <summary>
    /// 内容审计服务（P7-1 校验基座）：对技能/Buff/家族三类内容做
    /// ①ID 索引与冲突检测 ②跨引用完整性 ③缺失资源（存在性谓词注入，运行时语义由调用方装配）
    /// ④时间轴越界（事件时刻 vs 技能时长）。
    /// 纯 C# 无 Unity 依赖，谓词为 null 时跳过对应资源检查（单测注入假谓词）。
    /// 数据语义：bufflist 表主键是 (BuffID, BuffLevel)，同 Id 不同 Level 合理，仅同 Id 同 Level 算冲突；
    /// 家族 FamilyKey 是技能库关联键（goblin 系多家族共享），重复降为警告；
    /// 缺失资源日志按「类别+资源名」全局去重（计数保留原始数量）。
    /// </summary>
    public static class ContentAuditService
    {
        /// <summary>时间轴越界容差（秒）：事件卡在时长边缘（浮点/帧对齐误差）不算越界。</summary>
        public const float TimelineTolerance = 0.05f;

        /// <summary>
        /// 执行审计。谓词缺失（null）的类别不检查；报告分 [技能]/[Buff]/[家族] 域前缀。
        /// </summary>
        public static ContentAuditReport Audit(
            IList<SkillManifestEntry> skills,
            IList<BuffManifestEntry> buffs,
            IList<XEnemyFamilyDef> families,
            Func<string, bool> animExists = null,
            Func<string, bool> fxExists = null,
            Func<string, bool> modelExists = null,
            Func<string, bool> sndExists = null,
            Func<string, bool> treeExists = null)
        {
            var r = new ContentAuditReport();

            // ---------- ① ID 索引构建与冲突 ----------
            if (skills != null)
            {
                r.SkillCount = skills.Count;
                for (int i = 0; i < skills.Count; i++)
                {
                    var s = skills[i];
                    if (s == null || string.IsNullOrEmpty(s.ScriptKey)) continue;
                    if (r.SkillIndex.ContainsKey(s.ScriptKey))
                    {
                        r.SkillConflicts++;
                        r.Errors.Add("[技能] ScriptKey 重复: " + s.ScriptKey);
                    }
                    else r.SkillIndex.Add(s.ScriptKey, s);
                }
            }
            if (buffs != null)
            {
                r.BuffCount = buffs.Count;
                var seenLevels = new Dictionary<int, HashSet<int>>();
                for (int i = 0; i < buffs.Count; i++)
                {
                    var b = buffs[i];
                    if (b == null) continue;
                    HashSet<int> lv;
                    if (!seenLevels.TryGetValue(b.Id, out lv))
                    {
                        lv = new HashSet<int>();
                        seenLevels.Add(b.Id, lv);
                        r.BuffIndex.Add(b.Id, b);
                    }
                    if (!lv.Add(b.Level))
                    {
                        r.BuffConflicts++;
                        r.Errors.Add("[Buff] Id+Level 重复: " + b.Id + " Lv" + b.Level + "（" + b.Name + "）");
                    }
                }
            }
            if (families != null)
            {
                r.FamilyCount = families.Count;
                for (int i = 0; i < families.Count; i++)
                {
                    var f = families[i];
                    if (f == null || string.IsNullOrEmpty(f.FamilyKey)) continue;
                    if (r.FamilyIndex.ContainsKey(f.FamilyKey))
                    {
                        r.SharedFamilyKeys++;
                        r.Warnings.Add("[家族] 家族共享技能库 Key: " + f.FamilyKey);
                    }
                    else r.FamilyIndex.Add(f.FamilyKey, f);
                }
            }

            // ---------- ②④ 技能：时间轴越界 + 缺失资源 ----------
            if (skills != null)
            {
                for (int i = 0; i < skills.Count; i++)
                {
                    var s = skills[i];
                    if (s == null) continue;
                    if (s.MaxEventTime > s.Time + TimelineTolerance)
                    {
                        r.TimelineOverflows++;
                        r.Warnings.Add(string.Format("[技能] 时间轴越界: {0} 事件 {1:0.00}s > 时长 {2:0.00}s",
                            s.ScriptKey, s.MaxEventTime, s.Time));
                    }
                    if (animExists != null && !string.IsNullOrEmpty(s.Clip) && !animExists(s.Clip))
                        r.AddMissing("anim:" + s.Clip, false, "[技能] 动画缺失: " + s.ScriptKey + " → " + s.Clip);
                    if (fxExists != null && s.FxPaths != null)
                        for (int k = 0; k < s.FxPaths.Length; k++)
                            if (!string.IsNullOrEmpty(s.FxPaths[k]) && !fxExists(s.FxPaths[k]))
                                r.AddMissing("fx:" + s.FxPaths[k], false,
                                    "[技能] FX 缺失: " + s.ScriptKey + " → " + s.FxPaths[k]);
                    if (sndExists != null && s.AudioClips != null)
                        for (int k = 0; k < s.AudioClips.Length; k++)
                            if (!string.IsNullOrEmpty(s.AudioClips[k]) && !sndExists(s.AudioClips[k]))
                                r.AddMissing("snd:" + s.AudioClips[k], false,
                                    "[技能] 音效缺失: " + s.ScriptKey + " → " + s.AudioClips[k]);
                }
            }

            // ---------- ② Buff：引用完整性（跨 BuffId，任一 Level 存在即通过） ----------
            if (buffs != null)
            {
                for (int i = 0; i < buffs.Count; i++)
                {
                    var b = buffs[i];
                    if (b == null) continue;
                    CheckBuffRef(r, b.TriggerBuffId, b, "触发");
                    CheckBuffRef(r, b.AuraBuffId, b, "光环");
                }
            }

            // ---------- ③ 家族：缺失资源（模型/B树/FX/音效） ----------
            if (families != null)
            {
                for (int i = 0; i < families.Count; i++)
                {
                    var f = families[i];
                    if (f == null) continue;
                    if (modelExists != null && f.Models != null)
                        for (int k = 0; k < f.Models.Length; k++)
                            if (!string.IsNullOrEmpty(f.Models[k]) && !modelExists(f.Models[k]))
                                r.AddMissing("model:" + f.Models[k], true,
                                    "[家族] 模型缺失: " + f.FamilyKey + " → " + f.Models[k]);
                    if (treeExists != null && !string.IsNullOrEmpty(f.BehaviorTree) && !treeExists(f.BehaviorTree))
                        r.AddMissing("tree:" + f.BehaviorTree, true,
                            "[家族] 行为树资产缺失: " + f.FamilyKey + " → " + f.BehaviorTree);
                    if (fxExists != null)
                    {
                        if (!string.IsNullOrEmpty(f.FxKey) && !fxExists(f.FxKey))
                            r.AddMissing("fx:" + f.FxKey, false,
                                "[家族] FX 缺失: " + f.FamilyKey + " → " + f.FxKey);
                        if (f.AttackPoolFxs != null)
                            for (int k = 0; k < f.AttackPoolFxs.Length; k++)
                                if (!string.IsNullOrEmpty(f.AttackPoolFxs[k]) && !fxExists(f.AttackPoolFxs[k]))
                                    r.AddMissing("fx:" + f.AttackPoolFxs[k], false,
                                        "[家族] 攻击段 FX 缺失: " + f.FamilyKey + " → " + f.AttackPoolFxs[k]);
                    }
                    if (sndExists != null)
                    {
                        CheckFamilySnd(r, f, f.SndAttack, "攻击音效", sndExists);
                        CheckFamilySnd(r, f, f.SndDead, "死亡音效", sndExists);
                        CheckFamilySnd(r, f, f.SndHit, "受击音效", sndExists);
                    }
                }
            }
            return r;
        }

        private static void CheckBuffRef(ContentAuditReport r, int refId, BuffManifestEntry from, string label)
        {
            if (refId == 0 || r.BuffIndex.ContainsKey(refId)) return;
            r.AddMissing("buffref:" + refId, true,
                "[Buff] " + label + " BuffId 不存在: " + from.Id + " → " + refId);
        }

        private static void CheckFamilySnd(ContentAuditReport r, XEnemyFamilyDef f, string snd, string label,
            Func<string, bool> sndExists)
        {
            if (string.IsNullOrEmpty(snd) || sndExists(snd)) return;
            r.AddMissing("snd:" + snd, false, "[家族] " + label + "缺失: " + f.FamilyKey + " → " + snd);
        }
    }
}
