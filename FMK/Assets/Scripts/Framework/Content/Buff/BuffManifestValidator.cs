using System.Collections.Generic;

namespace NewFramework.Content
{
    /// <summary>
    /// Buff 清单校验（P0）：Id 合法、Id+等级唯一、时长/层数合法、名称缺失给警告。
    /// 纯 C#，供编辑器导入与单测复用。
    /// </summary>
    public static class BuffManifestValidator
    {
        public static ContentValidationReport Validate(IEnumerable<BuffManifestEntry> buffs)
        {
            var report = new ContentValidationReport();
            if (buffs == null)
            {
                report.Error("Buff 清单为 null");
                return report;
            }

            var seen = new HashSet<long>();
            int index = 0;
            foreach (BuffManifestEntry buff in buffs)
            {
                if (buff == null)
                {
                    report.Error("Buff 清单存在空条目（index=" + index + "）");
                    index++;
                    continue;
                }

                if (buff.Id <= 0) report.Error("BuffId 非法：" + buff.Id);
                if (buff.Level < 0) report.Error("Buff 等级为负：" + buff.Id + "/" + buff.Level);

                long key = ((long)buff.Id << 32) | (uint)System.Math.Max(0, buff.Level);
                if (!seen.Add(key)) report.Error("BuffId+等级重复：" + buff.Id + "/" + buff.Level);

                // 原版以 <=0 表示永久/特殊时长；当前运行时不直接施加（Apply 拒绝 <=0），
                // 属数据约定而非损坏，按警告提示。
                if (buff.Duration <= 0f) report.Warn("Buff 时长为永久/特殊（<=0）：" + buff.Id);
                if (buff.MaxStack < 1) report.Error("Buff 最大层数 < 1：" + buff.Id);
                if (string.IsNullOrEmpty(buff.Name)) report.Warn("Buff 缺少名称：" + buff.Id);

                index++;
            }

            return report;
        }
    }
}
