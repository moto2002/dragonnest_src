using System.Collections.Generic;
using System.Text;
using UnityEngine;
using NewFramework.Combat;

namespace NewFramework.Content
{
    /// <summary>
    /// P7-3：Buff 编辑文档与校验自测（纯 C#，合成 Raw，不读文件）。
    /// 调用：NewFramework.Content.BuffEditDocumentTest.RunAll()
    /// </summary>
    public static class BuffEditDocumentTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            TestBuildFromRaw();
            TestRoundtrip();
            TestNullRaw();
            TestOverrideStoreApply();
            TestValidatorValid();
            TestValidatorPrimaryKey();
            TestValidatorModifier();
            TestValidatorDot();
            TestValidatorTrigger();
            TestValidatorAura();
            TestValidatorRatio();
            TestValidatorSelfReference();
            TestValidatorNullDoc();

            string result = "[P7-3] Buff 编辑文档测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        /// <summary>合成一份带全套扩展字段的运行时 Buff 数据（模拟表行解析产物）。</summary>
        private static XBuffData Raw()
        {
            var data = new XBuffData
            {
                Id = 101,
                Name = "测试增益",
                Duration = 8f,
                MaxStack = 3,
                StackRule = XBuffStackRule.AddStack,
                IsDebuff = false,
                SubType = 1,
                States = new[] { (int)XBuffStateFlags.Stun, (int)XBuffStateFlags.Silence },
                TriggerCondition = (int)XBuffTriggerCondition.OnDamageDealt,
                TriggerRate = 0.5f,
                TriggerCooldown = 2f,
                TriggerMaxCount = 5,
                TriggerBuffId = 202,
                TriggerBuffLevel = 2,
                TriggerSkillId = 0,
                AuraBuffId = 303,
                AuraBuffLevel = 1,
                AuraInterval = 1.5f,
                AuraRange = 4f,
                TargetType = 1,
                DamageReduce = 0.2f,
                ClearType = 1,
                DamageReflection = 0.1f,
                LifeSteal = 0.15f,
                ReduceSkillCdSeconds = 3f,
                ReduceSkillCdId = 0,
                Icon = "Buff_Data000001",
                Fx = "Fx/Buff/glow",
                ClearTypes = new[] { 1, 2 },
                Tags = new uint[] { 7 },
                TriggerParams = new[] { "0.3" },
            };
            data.Modifiers.Add(new XBuffModifier(AttributeType.PhysicalAttack, 12f, false));
            data.Dots.Add(new XBuffDot { Value = 5f, Interval = 1f, Ticks = 0 });
            return data;
        }

        private static BuffEditDocument RawDoc()
        {
            // 带 Icon/Fx 引用，避免「无图标与特效」警告混入各断言计数
            return new BuffEditDocument { Id = 101, Level = 1, Name = "v", Duration = 5f, MaxStack = 1, IconPath = "Icon", FxPath = "Fx/x" };
        }

        private static void TestBuildFromRaw()
        {
            BuffEditDocument doc = BuffEditDocumentBuilder.FromRaw(Raw(), 2);
            Check(doc.Id == 101 && doc.Level == 2 && doc.Name == "测试增益", "主键/名称应来自 Raw");
            Check(Mathf.Approximately(doc.Duration, 8f) && doc.MaxStack == 3
                && doc.StackRule == XBuffStackRule.AddStack && !doc.IsDebuff, "基础字段应完整映射");
            Check(doc.StateFlags == ((int)XBuffStateFlags.Stun | (int)XBuffStateFlags.Silence),
                "状态位数组应聚合为位或");
            Check(doc.Modifiers.Count == 1 && doc.Modifiers[0].Attribute == AttributeType.PhysicalAttack
                && Mathf.Approximately(doc.Modifiers[0].Value, 12f) && !doc.Modifiers[0].IsPercent,
                "属性修正应完整映射");
            Check(doc.Dots.Count == 1 && Mathf.Approximately(doc.Dots[0].Value, 5f)
                && Mathf.Approximately(doc.Dots[0].Interval, 1f) && doc.Dots[0].Ticks == 0, "持续伤害应完整映射");
            Check(doc.TriggerCondition == (int)XBuffTriggerCondition.OnDamageDealt
                && Mathf.Approximately(doc.TriggerRate, 0.5f) && doc.TriggerBuffId == 202 && doc.TriggerBuffLevel == 2,
                "触发字段应完整映射");
            Check(doc.AuraBuffId == 303 && Mathf.Approximately(doc.AuraInterval, 1.5f)
                && Mathf.Approximately(doc.AuraRange, 4f) && doc.TargetType == 1, "光环字段应完整映射");
            Check(Mathf.Approximately(doc.DamageReduce, 0.2f) && Mathf.Approximately(doc.LifeSteal, 0.15f)
                && doc.ClearType == 1 && Mathf.Approximately(doc.ReduceSkillCdSeconds, 3f), "防御/特殊字段应完整映射");
            Check(doc.IconPath == "Buff_Data000001" && doc.FxPath == "Fx/Buff/glow", "图标/特效引用应保留");
            Check(doc.ClearTypes != null && doc.ClearTypes.Length == 2 && doc.Tags != null && doc.Tags.Length == 1,
                "驱散类型/标签数组应保留");
        }

        private static void TestRoundtrip()
        {
            XBuffData source = Raw();
            BuffEditDocument doc = BuffEditDocumentBuilder.FromRaw(source, 2);

            var back = new XBuffData { Modifiers = new List<XBuffModifier>(), Dots = new List<XBuffDot>() };
            BuffEditDocumentBuilder.ApplyTo(doc, back);

            Check(back.Id == 101 && back.Name == "测试增益" && back.MaxStack == 3
                && back.StackRule == XBuffStackRule.AddStack && !back.IsDebuff, "回写后主键/基础字段应一致");
            Check(Mathf.Approximately(back.Duration, 8f), "回写后时长应一致");
            Check(back.StateFlags == source.StateFlags, "回写后状态位聚合应一致");
            Check(back.Modifiers.Count == 1 && back.Modifiers[0].Attribute == AttributeType.PhysicalAttack
                && Mathf.Approximately(back.Modifiers[0].Value, 12f), "回写后属性修正应一致");
            Check(back.Dots.Count == 1 && Mathf.Approximately(back.Dots[0].Value, 5f)
                && Mathf.Approximately(back.Dots[0].Interval, 1f), "回写后持续伤害应一致");
            Check(back.TriggerBuffId == 202 && back.TriggerBuffLevel == 2
                && Mathf.Approximately(back.TriggerRate, 0.5f), "回写后触发字段应一致");
            Check(back.AuraBuffId == 303 && Mathf.Approximately(back.AuraInterval, 1.5f)
                && Mathf.Approximately(back.AuraRange, 4f) && back.TargetType == 1, "回写后光环字段应一致");
            Check(Mathf.Approximately(back.DamageReduce, 0.2f) && Mathf.Approximately(back.LifeSteal, 0.15f)
                && back.ClearType == 1, "回写后防御字段应一致");
            Check(back.Icon == "Buff_Data000001" && back.Fx == "Fx/Buff/glow", "回写后图标/特效应一致");
            Check(back.ClearTypes != null && back.ClearTypes.Length == 2 && back.Tags != null
                && back.Tags.Length == 1 && back.Tags[0] == 7u, "回写后数组字段应一致");

            // 状态位清零：回写应为 null（无状态）
            doc.StateFlags = 0;
            BuffEditDocumentBuilder.ApplyTo(doc, back);
            Check(back.StateFlags == XBuffStateFlags.None, "状态位清零后回写应无状态");
        }

        private static void TestNullRaw()
        {
            BuffEditDocument doc = BuffEditDocumentBuilder.FromRaw(null, 1);
            Check(doc.Id == 0 && doc.Modifiers.Count == 0 && doc.Dots.Count == 0, "空 Raw 应返回仅含等级的空文档");
        }

        private static void TestOverrideStoreApply()
        {
            // 命中：按 (Id, Level) 精确匹配写回运行时数据
            BuffEditDocument doc = BuffEditDocumentBuilder.FromRaw(Raw(), 2);
            doc.Duration = 99f;
            doc.MaxStack = 7;
            BuffEditOverrideStore.SetOverridesForTest(doc);
            var target = Raw();
            BuffEditOverrideStore.Apply(target, 101, 2);
            Check(Mathf.Approximately(target.Duration, 99f) && target.MaxStack == 7,
                "覆盖合并：命中文档应写回运行时数据");

            // 等级不匹配不命中
            var other = Raw();
            BuffEditOverrideStore.Apply(other, 101, 1);
            Check(Mathf.Approximately(other.Duration, 8f) && other.MaxStack == 3,
                "覆盖合并：等级不匹配不应命中");

            // 清空后不命中（重新走空 Resources 表）
            BuffEditOverrideStore.ClearOverridesForTest();
            var plain = Raw();
            BuffEditOverrideStore.Apply(plain, 101, 2);
            Check(Mathf.Approximately(plain.Duration, 8f), "覆盖合并：空覆盖表应零变化");

            // 恒等性：未编辑文档 FromRaw → ApplyTo 写回应与原值一致
            BuffEditDocument identity = BuffEditDocumentBuilder.FromRaw(Raw(), 2);
            BuffEditOverrideStore.SetOverridesForTest(identity);
            var round = Raw();
            BuffEditOverrideStore.Apply(round, 101, 2);
            Check(Mathf.Approximately(round.Duration, 8f) && round.MaxStack == 3
                && round.Modifiers.Count == 1 && round.Dots.Count == 1
                && round.TriggerBuffId == 202 && round.AuraBuffId == 303
                && round.Icon == "Buff_Data000001" && round.Fx == "Fx/Buff/glow",
                "覆盖合并：未编辑文档应用应恒等");

            // P8-2：Reload 失效后重新走 Resources（空表 → 不命中）
            BuffEditOverrideStore.SetOverridesForTest(doc);
            BuffEditOverrideStore.Reload();
            var fresh = Raw();
            BuffEditOverrideStore.Apply(fresh, 101, 2);
            Check(Mathf.Approximately(fresh.Duration, 8f) && fresh.MaxStack == 3,
                "覆盖合并：Reload 后注入表应失效走空 Resources");
            BuffEditOverrideStore.ClearOverridesForTest();
        }

        private static void TestValidatorValid()
        {
            var known = new HashSet<int> { 101, 202, 303 };
            var report = BuffEditValidator.Validate(BuffEditDocumentBuilder.FromRaw(Raw(), 2), known);
            Check(!report.HasErrors, "合法文档应无错误");
            Check(report.Warnings.Count == 0, "合法文档应无警告");
        }

        private static void TestValidatorPrimaryKey()
        {
            var doc = RawDoc();
            doc.Id = 0;
            doc.MaxStack = 0;
            var report = BuffEditValidator.Validate(doc);
            Check(report.Errors.Count == 2, "Id<=0 与层数<1 应各报一条错误");

            var perm = RawDoc();
            perm.Duration = -1f;
            var report2 = BuffEditValidator.Validate(perm);
            Check(!report2.HasErrors && report2.Warnings.Count == 1, "永久时长应按数据约定只给警告");
        }

        private static void TestValidatorModifier()
        {
            var doc = RawDoc();
            doc.Modifiers.Add(new XBuffModifier((AttributeType)999, 1f, false));
            var report = BuffEditValidator.Validate(doc);
            Check(report.HasErrors, "属性 id 越界应报错");

            var zero = RawDoc();
            zero.Modifiers.Add(new XBuffModifier(AttributeType.MaxHP, 0f, false));
            var report2 = BuffEditValidator.Validate(zero);
            Check(!report2.HasErrors && report2.Warnings.Count == 1, "零值修正应只给警告");
        }

        private static void TestValidatorDot()
        {
            var doc = RawDoc();
            doc.Dots.Add(new XBuffDot { Value = 5f, Interval = 0f, Ticks = 3 });
            var report = BuffEditValidator.Validate(doc);
            Check(report.HasErrors, "跳伤间隔 <=0 应报错");

            var empty = RawDoc();
            empty.Dots.Add(new XBuffDot { Value = 0f, Interval = 1f, Ticks = 3 });
            var report2 = BuffEditValidator.Validate(empty);
            Check(!report2.HasErrors && report2.Warnings.Count == 1, "无值无折算的持续伤害应只给警告");
        }

        private static void TestValidatorTrigger()
        {
            var doc = RawDoc();
            doc.TriggerCondition = 99;
            doc.TriggerRate = 1.5f;
            var report = BuffEditValidator.Validate(doc);
            Check(report.Errors.Count == 2, "触发条件越界与概率越界应各报一条错误");

            var noTarget = RawDoc();
            noTarget.TriggerCondition = (int)XBuffTriggerCondition.OnKill;
            noTarget.TriggerRate = 1f;
            var report2 = BuffEditValidator.Validate(noTarget);
            Check(!report2.HasErrors && report2.Warnings.Count == 1, "有条件无目标应只给警告");

            var ghost = RawDoc();
            ghost.TriggerCondition = (int)XBuffTriggerCondition.OnKill;
            ghost.TriggerBuffId = 999999;
            var report3 = BuffEditValidator.Validate(ghost, new HashSet<int> { 101 });
            Check(report3.HasErrors, "触发目标不在清单应报错");
        }

        private static void TestValidatorAura()
        {
            var doc = RawDoc();
            doc.AuraBuffId = 303;
            doc.AuraInterval = 0f;
            doc.AuraRange = -1f;
            doc.TargetType = 5;
            var report = BuffEditValidator.Validate(doc);
            Check(report.Errors.Count == 3, "光环间隔/范围/目标类型非法应各报一条错误");

            var ghost = RawDoc();
            ghost.AuraBuffId = 888888;
            var report2 = BuffEditValidator.Validate(ghost, new HashSet<int> { 101 });
            Check(report2.HasErrors, "光环目标不在清单应报错");

            var stray = RawDoc();
            stray.AuraInterval = 2f;
            var report3 = BuffEditValidator.Validate(stray);
            Check(!report3.HasErrors && report3.Warnings.Count == 1, "无光环却改间隔应只给警告");
        }

        private static void TestValidatorRatio()
        {
            var doc = RawDoc();
            doc.DamageReduce = 1.2f;
            doc.DamageReflection = -0.1f;
            doc.LifeSteal = 2f;
            var report = BuffEditValidator.Validate(doc);
            Check(report.Errors.Count == 3, "三个比例字段越界应各报一条错误");
        }

        private static void TestValidatorSelfReference()
        {
            var doc = RawDoc();
            doc.TriggerCondition = (int)XBuffTriggerCondition.OnDamageDealt;
            doc.TriggerBuffId = 101;
            doc.TriggerBuffLevel = 1;
            doc.AuraBuffId = 101;
            doc.AuraBuffLevel = 1;
            var report = BuffEditValidator.Validate(doc, new HashSet<int> { 101 });
            Check(report.Errors.Count == 2, "触发/光环指向自身应各报一条错误");
        }

        private static void TestValidatorNullDoc()
        {
            Check(BuffEditValidator.Validate(null).HasErrors, "null 文档应报错");
        }
    }
}
