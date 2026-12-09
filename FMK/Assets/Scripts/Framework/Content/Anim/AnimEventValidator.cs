using System.Collections.Generic;

namespace NewFramework.Content
{
    /// <summary>
    /// 动画事件校验（P7-5）：保存前门禁。检查事件时刻相对动画时长越界、函数名缺失、
    /// 引用键资源存在性（谓词注入：fx/snd，null 跳过，P7-1 同语义）与同刻重复。
    /// 纯 C#，供编辑器窗口与单测复用。
    /// </summary>
    public static class AnimEventValidator
    {
        /// <summary>时刻越界容差（秒）：卡在动画边缘（浮点/帧对齐）不算越界。</summary>
        public const float TimeTolerance = 0.02f;

        public static ContentValidationReport Validate(AnimEventDocument doc,
            System.Func<string, bool> fxExists = null,
            System.Func<string, bool> sndExists = null)
        {
            var report = new ContentValidationReport();
            if (doc == null)
            {
                report.Error("动画事件文档为 null");
                return report;
            }

            string where = doc.AnimName ?? string.Empty;
            if (string.IsNullOrEmpty(doc.AnimName)) report.Error("动画事件文档缺少动画名");
            if (doc.Duration <= 0f) report.Warn("动画时长非法（<=0，旧产物或解析异常）：" + where);

            var seenTimeFn = new HashSet<string>();
            for (int i = 0; i < doc.Events.Count; i++)
            {
                AnimEventDoc e = doc.Events[i];
                if (e == null)
                {
                    report.Error("事件条目为 null（index=" + i + "）");
                    continue;
                }
                string tag = where + " [" + i + "] @" + e.Time.ToString("0.###") + "s";

                if (e.Time < 0f) report.Error("事件时刻为负：" + tag);
                if (doc.Duration > 0f && e.Time > doc.Duration + TimeTolerance)
                    report.Error("事件时刻超出动画时长：" + tag + " > " + doc.Duration.ToString("0.###"));

                if (string.IsNullOrEmpty(e.Function)) report.Error("事件缺少函数名：" + tag);

                // 引用键资源缺失：提示（原版资源未导出属常态，不阻断）
                if (fxExists != null && !string.IsNullOrEmpty(e.RefKey)
                    && (e.RefKey.StartsWith("Fx/") || e.RefKey.StartsWith("fx/"))
                    && !fxExists(e.RefKey))
                    report.Warn("FX 引用缺失：" + where + " → " + e.RefKey);
                if (sndExists != null && !string.IsNullOrEmpty(e.RefKey)
                    && e.RefKey.StartsWith("snd/", System.StringComparison.OrdinalIgnoreCase)
                    && !sndExists(e.RefKey))
                    report.Warn("音效引用缺失：" + where + " → " + e.RefKey);

                // 同刻同函数重复：多为误编辑
                string key = e.Time.ToString("0.####") + "|" + e.Function;
                if (!seenTimeFn.Add(key) && !string.IsNullOrEmpty(e.Function))
                    report.Warn("同刻同函数事件重复：" + tag + " fn=" + e.Function);
            }

            return report;
        }
    }
}
