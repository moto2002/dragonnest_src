using System;
using System.Collections.Generic;

namespace NewFramework.Content
{
    /// <summary>
    /// 技能清单校验（P0）：技能名唯一、必填字段、时长/冷却/数值合法。
    /// 纯 C#，供编辑器导入与单测复用。
    /// </summary>
    public static class SkillManifestValidator
    {
        public static ContentValidationReport Validate(IEnumerable<SkillManifestEntry> skills)
        {
            var report = new ContentValidationReport();
            if (skills == null)
            {
                report.Error("技能清单为 null");
                return report;
            }

            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            var seenNames = new HashSet<string>(StringComparer.Ordinal);
            int index = 0;
            foreach (SkillManifestEntry skill in skills)
            {
                if (skill == null)
                {
                    report.Error("技能清单存在空条目（index=" + index + "）");
                    index++;
                    continue;
                }

                // 唯一性以脚本键（文件名）为准：变体/别名脚本允许共享显示名
                string key = skill.ScriptKey ?? string.Empty;
                if (string.IsNullOrEmpty(key)) report.Error("技能缺少脚本键（index=" + index + "）");
                else if (!seenKeys.Add(key)) report.Error("技能脚本键重复：" + key);

                string name = skill.Name ?? string.Empty;
                if (string.IsNullOrEmpty(name)) report.Error("技能缺少 Name（index=" + index + "）");
                else if (!seenNames.Add(name)) report.Warn("技能显示名重复（变体/别名）：" + name + "（key=" + key + "）");

                if (string.IsNullOrEmpty(skill.Clip)) report.Warn("技能缺少 Clip：" + key);
                // 原版部分脚本未写 <Time>，SkillLibrary 以 0.6s 兜底，属可接受数据
                if (skill.Time <= 0f) report.Warn("技能未配置时长（运行时按 0.6s 兜底）：" + key);
                if (skill.Cooldown < 0f) report.Error("技能冷却为负：" + key);
                if (skill.TypeToken < 0 || skill.TypeToken > 3) report.Warn("技能类型令牌越界：" + key + "=" + skill.TypeToken);

                index++;
            }

            return report;
        }
    }
}
