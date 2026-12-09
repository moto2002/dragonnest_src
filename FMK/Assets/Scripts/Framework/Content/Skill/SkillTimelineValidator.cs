using System.Collections.Generic;

namespace NewFramework.Content
{
    /// <summary>
    /// 技能时间轴校验（P7-2）：保存前门禁。检查事件时刻合法性、引用键、
    /// 时间轴越界与同轨重叠。纯 C#，供编辑器窗口与单测复用。
    /// </summary>
    public static class SkillTimelineValidator
    {
        /// <summary>同轨重叠警告上限（避免大技能刷屏）。</summary>
        private const int MaxOverlapWarns = 10;

        /// <summary>
        /// 校验编辑文档。knownScriptKeys 为技能清单脚本键集合（可空），
        /// 提供时对 Ja/Chain 的下接技能做引用存在性检查。
        /// </summary>
        public static ContentValidationReport Validate(SkillTimelineDocument doc,
            ICollection<string> knownScriptKeys = null)
        {
            var report = new ContentValidationReport();
            if (doc == null)
            {
                report.Error("时间轴文档为 null");
                return report;
            }
            if (string.IsNullOrEmpty(doc.ScriptKey))
            {
                report.Error("时间轴文档缺少 ScriptKey");
            }
            // 原版部分脚本未写 <Time>，运行时按 0.6s 兜底，属可接受数据
            if (doc.TotalTime <= 0f) report.Warn("技能未配置时长（运行时按 0.6s 兜底）：" + doc.ScriptKey);

            float total = doc.TotalTime;
            int overlapWarns = 0;

            for (int i = 0; i < doc.Events.Count; i++)
            {
                SkillTimelineEventDoc evt = doc.Events[i];
                if (evt == null)
                {
                    report.Error("事件条目为 null（index=" + i + "）");
                    continue;
                }
                string where = doc.ScriptKey + " [" + evt.Track + "#" + evt.Id + "]";

                if (evt.At < 0f) report.Error("事件时刻为负：" + where + " At=" + evt.At.ToString("0.###"));
                if (evt.End > 0f && evt.End < evt.At) report.Error("事件结束早于开始：" + where
                    + " At=" + evt.At.ToString("0.###") + " End=" + evt.End.ToString("0.###"));

                // 时间轴越界：开始越界为错误（事件必然触发不到或脱离技能），结束越界为警告
                if (total > 0f && evt.At > total + 0.05f)
                    report.Error("事件开始超出技能时长：" + where + " At=" + evt.At.ToString("0.###")
                        + " > " + total.ToString("0.###"));
                else if (total > 0f && evt.End > total + 0.05f)
                    report.Warn("事件结束超出技能时长：" + where + " End=" + evt.End.ToString("0.###")
                        + " > " + total.ToString("0.###"));

                // 引用键：特效/预警/音效缺失无法播放；接续窗口缺失无法跳转
                if (evt.Track == SkillTimelineTrack.Fx || evt.Track == SkillTimelineTrack.Warning)
                {
                    if (string.IsNullOrEmpty(evt.Key)) report.Error("特效/预警事件缺少引用键：" + where);
                }
                else if (evt.Track == SkillTimelineTrack.Ja)
                {
                    if (string.IsNullOrEmpty(evt.Key)) report.Error("连招接续事件缺少下接技能：" + where);
                    else if (knownScriptKeys != null && !knownScriptKeys.Contains(evt.Key))
                        report.Warn("接续目标脚本不在技能清单中：" + doc.ScriptKey + " → " + evt.Key);
                }

                // 同轨窗口重叠：持续事件之间时间相交会互相覆盖，提示策划确认
                if (evt.Enabled && evt.End > evt.At)
                {
                    for (int j = i + 1; j < doc.Events.Count && overlapWarns < MaxOverlapWarns; j++)
                    {
                        SkillTimelineEventDoc other = doc.Events[j];
                        if (other == null || !other.Enabled || other.Track != evt.Track || other.End <= other.At) continue;
                        bool overlap = other.At < evt.End && evt.At < other.End;
                        if (overlap)
                        {
                            report.Warn("同轨事件窗口重叠：" + where + " × [" + other.Track + "#" + other.Id + "]");
                            overlapWarns++;
                        }
                    }
                }
            }

            return report;
        }
    }
}
