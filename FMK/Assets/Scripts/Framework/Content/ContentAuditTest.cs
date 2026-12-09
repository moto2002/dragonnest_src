using System;
using System.Collections.Generic;

namespace NewFramework.Content
{
    /// <summary>
    /// P7-1 内容审计自测（纯 C#，编辑态可跑）。覆盖：ID 索引构建/冲突（技能 ScriptKey、
    /// Buff 同 Id 同 Level）、家族共享 Key 降级、Buff 引用完整性、时间轴越界（含容差）、
    /// 资源缺失（假谓词注入 + 全局去重）、谓词 null 跳过、空输入安全。
    /// 调用：NewFramework.Content.ContentAuditTest.RunAll()
    /// </summary>
    public static class ContentAuditTest
    {
        private static int _pass;
        private static int _total;
        private static readonly System.Text.StringBuilder Fails = new System.Text.StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        private static SkillManifestEntry Skill(string key, float time, float maxEvent, string clip = null,
            string[] fxs = null, string[] snds = null)
        {
            return new SkillManifestEntry
            {
                ScriptKey = key, Name = key, Time = time, MaxEventTime = maxEvent,
                Clip = clip, FxPaths = fxs, AudioClips = snds,
            };
        }

        private static BuffManifestEntry Buff(int id, int level = 0, int trigger = 0, int aura = 0)
        {
            return new BuffManifestEntry { Id = id, Level = level, Name = "B" + id, TriggerBuffId = trigger, AuraBuffId = aura };
        }

        private static XEnemyFamilyDef Family(string key, string[] models = null, string tree = null,
            string fx = null, string snd = null)
        {
            return new XEnemyFamilyDef { FamilyKey = key, Models = models, BehaviorTree = tree, FxKey = fx, SndAttack = snd };
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // ---------- 空输入安全 ----------
            var empty = ContentAuditService.Audit(null, null, null);
            Check(empty != null && empty.SkillCount == 0 && !empty.HasErrors, "空输入安全");

            // ---------- ID 索引构建 ----------
            var skills = new List<SkillManifestEntry> { Skill("a", 1f, 0.5f), Skill("b", 2f, 1f) };
            var buffs = new List<BuffManifestEntry> { Buff(1), Buff(2) };
            var fams = new List<XEnemyFamilyDef> { Family("goblin"), Family("orc") };
            var r = ContentAuditService.Audit(skills, buffs, fams);
            Check(r.SkillIndex.Count == 2 && r.BuffIndex.Count == 2 && r.FamilyIndex.Count == 2
                  && r.SkillConflicts == 0 && r.BuffConflicts == 0 && !r.HasErrors, "索引构建无冲突");
            Check(r.ToString().Contains("技能=2"), "ToString 含统计");

            // ---------- 冲突：技能 ScriptKey / Buff 同 Id 同 Level ----------
            var dupSkills = new List<SkillManifestEntry> { Skill("a", 1f, 0f), Skill("a", 2f, 0f) };
            var dupBuffs = new List<BuffManifestEntry> { Buff(1), Buff(1) };
            var rd = ContentAuditService.Audit(dupSkills, dupBuffs, null);
            Check(rd.SkillConflicts == 1 && rd.BuffConflicts == 1 && rd.Errors.Count == 2
                  && rd.SkillIndex["a"].Time == 1f, "技能/Buff 冲突检测且保留首个");

            // ---------- Buff 同 Id 不同 Level 合理；家族共享 Key 降级为警告 ----------
            var multiLv = new List<BuffManifestEntry> { Buff(1, level: 1), Buff(1, level: 2) };
            var sharedFam = new List<XEnemyFamilyDef> { Family("goblin"), Family("goblin") };
            var rm = ContentAuditService.Audit(null, multiLv, sharedFam);
            Check(rm.BuffConflicts == 0 && rm.BuffIndex.Count == 1 && !rm.HasErrors, "Buff 同 Id 不同 Level 合理");
            Check(rm.SharedFamilyKeys == 1 && rm.Errors.Count == 0 && rm.Warnings.Count == 1
                  && rm.Warnings[0].Contains("共享"), "家族共享 Key 降为警告");

            // ---------- Buff 引用完整性 ----------
            var rref = ContentAuditService.Audit(null, new List<BuffManifestEntry> { Buff(1, trigger: 2, aura: 99) }, null);
            Check(rref.Errors.Count == 2 && rref.Errors[0].Contains("触发") && rref.Errors[0].Contains("2")
                  && rref.Errors[1].Contains("光环") && rref.Errors[1].Contains("99"),
                "触发与光环引用缺失各报一条");

            // ---------- 时间轴越界（含容差） ----------
            var okT = new List<SkillManifestEntry> { Skill("a", 2f, 2.04f) };   // 容差内
            var badT = new List<SkillManifestEntry> { Skill("b", 2f, 2.4f) };   // 越界
            var rt = ContentAuditService.Audit(okT, null, null);
            var rt2 = ContentAuditService.Audit(badT, null, null);
            Check(rt.TimelineOverflows == 0 && rt2.TimelineOverflows == 1 && rt2.Warnings.Count == 1
                  && rt2.Warnings[0].Contains("时间轴越界"), "时间轴越界与容差");

            // ---------- 资源缺失（假谓词 + 全局去重） ----------
            Func<string, bool> anim = n => n != "missAnim";
            Func<string, bool> fx = n => n != "missFx";
            Func<string, bool> model = n => n != "missModel";
            Func<string, bool> snd = n => n != "missSnd";
            Func<string, bool> tree = n => n != "AI/missTree";
            var skillWithRefs = new List<SkillManifestEntry>
            {
                Skill("s1", 1f, 0f, clip: "goodAnim", fxs: new[] { "goodFx", "missFx" }, snds: new[] { "missSnd" }),
                Skill("s2", 1f, 0f, clip: null),  // 空 Clip 不查
            };
            var famWithRefs = new List<XEnemyFamilyDef>
            {
                Family("goblin", models: new[] { "goodModel", "missModel" }, tree: "AI/goodTree",
                    fx: "missFx", snd: "goodSnd"),
                Family("orc"),  // 全空不查
            };
            var rr = ContentAuditService.Audit(skillWithRefs, null, famWithRefs, anim, fx, model, snd, tree);
            // 计数：技能 missFx+missSnd=2，家族 missModel+missFx=2 → 缺 4；
            // 日志去重：fx:missFx 技能首见报一次，家族复用不报 → ERR 1（missModel）+ WARN 2
            Check(rr.MissingResources == 4 && rr.Warnings.Count == 2 && rr.Errors.Count == 1
                  && rr.Errors[0].Contains("missModel"), "资源缺失审计（计数含重复、日志全局去重）");

            // 谓词 null → 跳过对应检查
            var rSkip = ContentAuditService.Audit(skillWithRefs, null, famWithRefs);
            Check(rSkip.MissingResources == 0 && !rSkip.HasErrors, "谓词 null 跳过资源检查");

            string result = "[P7-1] 内容审计测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
