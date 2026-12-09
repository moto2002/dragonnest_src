using System.Collections.Generic;

namespace NewFramework.Content
{
    /// <summary>内容校验汇总（P0）：三类内容的数量与合并后的校验报告。</summary>
    public sealed class ContentValidationSummary
    {
        public int FamilyCount;
        public int SkillCount;
        public int BuffCount;
        public readonly ContentValidationReport Report = new ContentValidationReport();

        public bool HasErrors { get { return Report.HasErrors; } }
        public bool HasWarnings { get { return Report.Warnings.Count > 0; } }

        public override string ToString()
        {
            return "[Content] 家族=" + FamilyCount + " 技能=" + SkillCount + " Buff=" + BuffCount
                   + " errors=" + Report.Errors.Count + " warnings=" + Report.Warnings.Count;
        }
    }

    /// <summary>
    /// 内容校验汇总服务（P0）：把敌人家族 / 技能清单 / Buff 清单三类校验合并为一份带域前缀的报告。
    /// 纯 C#，编辑器窗口与单测共用；不依赖 Unity 运行时或业务单例。
    /// </summary>
    public static class ContentValidationService
    {
        public static ContentValidationSummary Validate(IReadOnlyList<XEnemyFamilyDef> families,
                                                        IReadOnlyList<SkillManifestEntry> skills,
                                                        IReadOnlyList<BuffManifestEntry> buffs)
        {
            var summary = new ContentValidationSummary();
            summary.FamilyCount = families != null ? families.Count : 0;
            summary.SkillCount = skills != null ? skills.Count : 0;
            summary.BuffCount = buffs != null ? buffs.Count : 0;

            var catalog = new ContentCatalog();
            if (families != null)
                for (int i = 0; i < families.Count; i++) catalog.AddFamily(families[i]);

            Merge(summary.Report, "家族", catalog.Validate());
            Merge(summary.Report, "技能", SkillManifestValidator.Validate(skills));
            Merge(summary.Report, "Buff", BuffManifestValidator.Validate(buffs));
            return summary;
        }

        private static void Merge(ContentValidationReport target, string domain, ContentValidationReport source)
        {
            if (source == null) return;
            for (int i = 0; i < source.Errors.Count; i++)
                target.Error("[" + domain + "] " + source.Errors[i]);
            for (int i = 0; i < source.Warnings.Count; i++)
                target.Warn("[" + domain + "] " + source.Warnings[i]);
        }
    }
}
