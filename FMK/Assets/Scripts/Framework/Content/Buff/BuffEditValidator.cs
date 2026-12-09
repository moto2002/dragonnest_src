using System.Collections.Generic;
using NewFramework.Combat;

namespace NewFramework.Content
{
    /// <summary>
    /// Buff 编辑文档校验（P7-3）：保存前门禁。检查主键/时长/层数合法性、
    /// 修正与持续伤害配置、比例字段范围，以及触发/光环 Buff 引用存在性
    /// （knownBuffIds 来自 Buff 清单，可空 = 跳过参考校验）。纯 C#，供窗口与单测复用。
    /// </summary>
    public static class BuffEditValidator
    {
        /// <summary>触发条件有效上界（XBuffTriggerCondition.HpBelowPercent）。</summary>
        private const int MaxTriggerCondition = 5;

        /// <summary>光环目标类型有效值：0 自身 / 1 同阵营 / 2 敌对。</summary>
        private const int MaxTargetType = 2;

        public static ContentValidationReport Validate(BuffEditDocument doc, ICollection<int> knownBuffIds = null)
        {
            var report = new ContentValidationReport();
            if (doc == null)
            {
                report.Error("Buff 编辑文档为 null");
                return report;
            }

            string where = "Buff " + doc.Id + "/" + doc.Level;

            // ---- 主键与基础字段 ----
            if (doc.Id <= 0) report.Error("BuffId 非法（<=0）：" + doc.Id);
            if (doc.Level < 0) report.Error("Buff 等级为负：" + where);
            if (string.IsNullOrEmpty(doc.Name)) report.Warn("Buff 缺少名称：" + where);
            // 原版以 <=0 表示永久/特殊时长，运行时 Apply 拒绝 <=0，保留原值属数据约定
            if (doc.Duration <= 0f) report.Warn("Buff 时长为永久/特殊（<=0）：" + where);
            if (doc.MaxStack < 1) report.Error("Buff 最大层数 < 1：" + where);

            // ---- 属性修正 ----
            for (int i = 0; i < doc.Modifiers.Count; i++)
            {
                XBuffModifier m = doc.Modifiers[i];
                if ((int)m.Attribute <= 0 || (int)m.Attribute >= (int)AttributeType.Count)
                    report.Error("属性修正 id 越界：" + where + " [" + i + "] attribute=" + (int)m.Attribute);
                if (m.Value == 0f) report.Warn("属性修正数值为 0（无效果）：" + where + " [" + i + "]");
            }

            // ---- 持续伤害 ----
            for (int i = 0; i < doc.Dots.Count; i++)
            {
                XBuffDot dot = doc.Dots[i];
                if (dot.Interval <= 0f) report.Error("持续伤害跳伤间隔 <=0：" + where + " [" + i + "]");
                if (dot.Value == 0f && dot.FromCasterAttributeId < 0)
                    report.Warn("持续伤害既无固定值也无属性折算：" + where + " [" + i + "]");
            }

            // ---- 触发 ----
            if (doc.TriggerCondition < 0 || doc.TriggerCondition > MaxTriggerCondition)
                report.Error("触发条件越界：" + where + " cond=" + doc.TriggerCondition);
            if (doc.TriggerRate < 0f || doc.TriggerRate > 1f)
                report.Error("触发概率超出 0~1：" + where + " rate=" + doc.TriggerRate.ToString("0.###"));
            if (doc.TriggerCondition != 0 && doc.TriggerBuffId == 0 && doc.TriggerSkillId == 0)
                report.Warn("配置了触发条件但没有触发目标（TriggerBuff/TriggerSkill 均为 0）：" + where);
            if (doc.TriggerBuffId != 0 && knownBuffIds != null && !knownBuffIds.Contains(doc.TriggerBuffId))
                report.Error("触发目标 Buff 不在清单中：" + where + " → " + doc.TriggerBuffId);
            if (doc.TriggerBuffId != 0 && doc.TriggerBuffId == doc.Id && doc.TriggerBuffLevel == doc.Level)
                report.Error("触发目标指向自身（无限递归）：" + where);

            // ---- 光环 ----
            if (doc.AuraBuffId != 0)
            {
                if (knownBuffIds != null && !knownBuffIds.Contains(doc.AuraBuffId))
                    report.Error("光环 Buff 不在清单中：" + where + " → " + doc.AuraBuffId);
                if (doc.AuraBuffId == doc.Id && doc.AuraBuffLevel == doc.Level)
                    report.Error("光环目标指向自身（无限递归）：" + where);
                if (doc.AuraInterval <= 0f) report.Error("光环间隔 <=0：" + where);
                if (doc.AuraRange <= 0f) report.Error("光环范围 <=0：" + where);
                if (doc.TargetType < 0 || doc.TargetType > MaxTargetType)
                    report.Error("光环目标类型越界：" + where + " targetType=" + doc.TargetType);
            }
            else if (doc.AuraInterval != 1f || doc.AuraRange != 5f)
            {
                // 无光环却改了间隔/范围，多为误编辑，提示确认
                report.Warn("未配置光环 Buff 但间隔/范围偏离默认值：" + where);
            }

            // ---- 比例字段 ----
            if (doc.DamageReduce < 0f || doc.DamageReduce > 1f)
                report.Error("减伤比例超出 0~1：" + where + " = " + doc.DamageReduce.ToString("0.###"));
            if (doc.DamageReflection < 0f || doc.DamageReflection > 1f)
                report.Error("反射比例超出 0~1：" + where + " = " + doc.DamageReflection.ToString("0.###"));
            if (doc.LifeSteal < 0f || doc.LifeSteal > 1f)
                report.Error("吸血比例超出 0~1：" + where + " = " + doc.LifeSteal.ToString("0.###"));
            if (doc.ReduceSkillCdSeconds < 0f)
                report.Error("减 CD 秒数为负：" + where);

            // ---- 展示引用（无可靠存在性路径规则，缺失仅提示） ----
            if (string.IsNullOrEmpty(doc.IconPath) && string.IsNullOrEmpty(doc.FxPath))
                report.Warn("Buff 无图标与特效引用（UI 将走名称兜底）：" + where);

            return report;
        }
    }
}
