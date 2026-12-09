using System;
using System.Collections.Generic;

namespace NewFramework.Content
{
    /// <summary>
    /// 敌人家族校验（P7-4）：编辑器窗口保存前门禁。检查 FamilyKey/模型必填、
    /// 交战数值范围、攻击池与倍率数组的平行关系、行为树绑定路径与资产存在性
    /// （谓词注入：null 跳过对应类别，与 P7-1 审计同语义）。纯 C#，供窗口与单测复用。
    ///
    /// 与 ContentCatalog.ValidateFamilies / ContentAuditService 的分工：
    ///   本校验器覆盖「参数合法性 + 引用格式」编辑门禁；资源缺失审计（模型/树/FX/音效）
    ///   仍由 P7-1 ContentAuditService 汇总，本校验器仅在提供谓词时同步检查。
    /// </summary>
    public static class EnemyFamilyValidator
    {
        public static ContentValidationReport Validate(IList<XEnemyFamilyDef> families,
            Func<string, bool> modelExists = null,
            Func<string, bool> fxExists = null,
            Func<string, bool> sndExists = null,
            Func<string, bool> treeExists = null)
        {
            var report = new ContentValidationReport();
            if (families == null)
            {
                report.Error("家族列表为 null");
                return report;
            }

            // FamilyKey 是技能库关联键，多家族可共享（koboldwarrior 普通/精英），
            // 重复只统计警告，不阻断。
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < families.Count; i++)
            {
                XEnemyFamilyDef f = families[i];
                if (f == null)
                {
                    report.Error("家族槽位为空（index=" + i + "）");
                    continue;
                }
                string tag = (f.FamilyKey ?? "-") + "#" + i;

                // ---- 必填 ----
                if (string.IsNullOrEmpty(f.FamilyKey)) report.Error("家族缺少 FamilyKey：" + tag);
                else if (!seenKeys.Add(f.FamilyKey))
                    report.Warn("家族共享技能库 Key（合法，仅提示）：" + f.FamilyKey);
                if (f.Models == null || f.Models.Length == 0)
                {
                    report.Error("家族缺少模型：" + tag);
                }
                else
                {
                    for (int k = 0; k < f.Models.Length; k++)
                    {
                        if (string.IsNullOrEmpty(f.Models[k]))
                        {
                            report.Error("家族模型名存在空项：" + tag + " [" + k + "]");
                            continue;
                        }
                        if (modelExists != null && !modelExists(f.Models[k]))
                            report.Error("模型资产缺失：" + tag + " → " + f.Models[k]);
                    }
                }

                // ---- 交战数值 ----
                if (f.AttackInterval <= 0f) report.Error("攻击间隔 <=0：" + tag);
                if (f.AttackRange <= 0f) report.Error("攻击距离 <=0：" + tag);
                if (f.DetectRadius <= 0f) report.Error("发现距离 <=0：" + tag);
                if (f.LoseRadius <= 0f) report.Error("脱战距离 <=0：" + tag);
                if (f.LoseRadius <= f.DetectRadius)
                    report.Warn("脱战距离不大于发现距离（进出战抖动）："
                        + tag + " " + f.LoseRadius.ToString("0.#") + " <= " + f.DetectRadius.ToString("0.#"));
                if (f.MoveSpeed <= 0f) report.Error("移速 <=0：" + tag);
                if (f.MaxConcurrentAttackers < 1) report.Error("同时出手上限 <1：" + tag);

                // ---- 攻击池与倍率 ----
                if (f.AttackPool != null && f.AttackPool.Length > 0)
                {
                    for (int k = 0; k < f.AttackPool.Length; k++)
                        if (string.IsNullOrEmpty(f.AttackPool[k]))
                            report.Error("攻击池存在空段名：" + tag + " [" + k + "]");
                }
                if (f.AttackRates != null)
                {
                    // 运行时缺项按 1f 兜底（XBattleSession），Rates 短于 Pool 合法；长于 Pool 的项永不消费
                    if (f.AttackPool != null && f.AttackRates.Length > f.AttackPool.Length)
                        report.Warn("倍率数量多于攻击池（多余项不生效）："
                            + tag + " rates=" + f.AttackRates.Length + " pool=" + f.AttackPool.Length);
                    for (int k = 0; k < f.AttackRates.Length; k++)
                        if (f.AttackRates[k] <= 0f)
                            report.Error("伤害倍率 <=0：" + tag + " [" + k + "] = " + f.AttackRates[k].ToString("0.###"));
                }

                // ---- 段级 FX 与攻击池平行 ----
                if (f.AttackPoolFxs != null && f.AttackPool != null && f.AttackPoolFxs.Length > f.AttackPool.Length)
                    report.Warn("段级 FX 数量多于攻击池（多余项不生效）："
                        + tag + " fxs=" + f.AttackPoolFxs.Length + " pool=" + f.AttackPool.Length);

                // ---- 精英 ----
                if (f.Elite && string.IsNullOrEmpty(f.EliteSkill))
                    report.Warn("精英家族未配置 EliteSkill（预警技能不播）：" + tag);

                // ---- 行为树绑定 ----
                if (!string.IsNullOrEmpty(f.BehaviorTree))
                {
                    // P3-4 约定：相对 Resources 的资产路径（如 "AI/Enemy_Goblin"），运行时三级回退
                    if (f.BehaviorTree.StartsWith("/") || f.BehaviorTree.EndsWith("/")
                        || f.BehaviorTree.IndexOf("AI/") != 0)
                        report.Warn("行为树路径建议以 AI/ 开头（如 AI/Enemy_Goblin）："
                            + tag + " → " + f.BehaviorTree);
                    if (treeExists != null && !treeExists(f.BehaviorTree))
                        report.Error("行为树资产缺失：" + tag + " → " + f.BehaviorTree);
                }

                // ---- 资源缺失（与 P7-1 审计同语义：warn 不阻断；谓词 null 跳过） ----
                if (fxExists != null)
                {
                    CheckFx(report, fxExists, tag, "攻击 FX", f.FxKey);
                    if (f.AttackPoolFxs != null)
                        for (int k = 0; k < f.AttackPoolFxs.Length; k++)
                            CheckFx(report, fxExists, tag, "段级 FX[" + k + "]", f.AttackPoolFxs[k]);
                }
                if (sndExists != null)
                {
                    CheckSnd(report, sndExists, tag, "攻击音效", f.SndAttack);
                    CheckSnd(report, sndExists, tag, "死亡音效", f.SndDead);
                    CheckSnd(report, sndExists, tag, "受击音效", f.SndHit);
                }
            }

            return report;
        }

        private static void CheckFx(ContentValidationReport report, Func<string, bool> fxExists,
            string tag, string label, string key)
        {
            if (string.IsNullOrEmpty(key) || fxExists(key)) return;
            report.Warn(label + "缺失：" + tag + " → " + key);
        }

        private static void CheckSnd(ContentValidationReport report, Func<string, bool> sndExists,
            string tag, string label, string key)
        {
            if (string.IsNullOrEmpty(key) || sndExists(key)) return;
            report.Warn(label + "缺失：" + tag + " → " + key);
        }
    }
}
