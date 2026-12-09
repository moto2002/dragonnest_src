using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Table;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.7 技能 / Buff 表驱动自测（纯 C#）。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Combat.CombatTableTest.RunAll()
    /// 覆盖：BattleCommand 表 → 技能段、空表回退、指令兜底、段序与倍率、技能机起手；
    ///       BuffTable → XBuffData 字段/叠加规则/等级回退/非法属性跳过/施加与到期回滚。
    /// </summary>
    public static class CombatTableTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestSkillFallback();
            TestSkillFromTable();
            TestSkillCommandFallback();
            TestSkillDrivesStateMachine();
            TestBuffFromTable();
            TestBuffLevelFallback();
            TestBuffMissingAndInvalid();
            TestBuffApplyToEntity();

            bool ok = _pass == _total;
            string summary = "[P9-4.7] 表驱动战斗测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.7] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  技能表
        // ============================================================

        private static void TestSkillFallback()
        {
            var provider = new XSkillTableProvider();
            Check(provider.RowCount == 0, "空表 RowCount = 0");

            XSkillData data = provider.Create(1001, "普攻", 1.2f);
            Check(data.SegmentCount == 3, "空表回退标准三段");
            Check(data.GetSegment(0).Command == "ToJA_1_0"
                  && data.GetSegment(1).Command == "ToJA_2_0"
                  && data.GetSegment(2).Command == "ToJA_3_0", "回退指令为 ToJA_1_0 / 2_0 / 3_0");
            Check(Near(data.GetSegment(2).DamageRate, 1.5f), "回退第三段倍率 1.5");
        }

        private static void TestSkillFromTable()
        {
            var table = new BattleCommandTable();
            table.Table.Add(SkillRow(3, "三段", "ToJA_3_0"));
            table.Table.Add(SkillRow(1, "一段", "ToJA_1_0"));
            table.Table.Add(SkillRow(2, "二段", "ToJA_2_0"));

            var provider = new XSkillTableProvider();
            Check(provider.Load(table) && provider.RowCount == 3, "BattleCommand 表加载 3 行");

            XSkillData data = provider.Create(2001, "表驱动普攻", 2.5f, 0.4f);
            Check(data.Id == 2001 && data.Name == "表驱动普攻", "技能 id/名称来自参数");
            Check(data.Type == XSkillType.JACombo, "技能类型为 JACombo");
            Check(Near(data.Cooldown, 2.5f) && Near(data.ComboWindow, 0.4f), "冷却/连招窗口来自参数");
            Check(data.SegmentCount == 3, "段数 = 表行数");
            Check(data.GetSegment(0).Command == "ToJA_1_0" && data.GetSegment(2).Command == "ToJA_3_0",
                "按 id 升序生成指令");
            Check(Near(data.GetSegment(0).DamageRate, 1.0f)
                  && Near(data.GetSegment(1).DamageRate, 1.2f)
                  && Near(data.GetSegment(2).DamageRate, 1.5f), "段倍率默认曲线 1.0 / 1.2 / 1.5");

            var provider2 = new XSkillTableProvider();
            provider2.SetRow(SkillRow(1, "a", "A"));
            provider2.SetRow(SkillRow(2, "b", "B"));
            provider2.SetRow(SkillRow(3, "c", "C"));
            provider2.SetRow(SkillRow(4, "d", "D"));
            provider2.SetRow(SkillRow(5, "e", "E"));
            XSkillData data2 = provider2.Create(2002, "五段", 1f);
            Check(Near(data2.GetSegment(3).DamageRate, 1.7f)
                  && Near(data2.GetSegment(4).DamageRate, 1.9f), "超出默认曲线后每段 +0.2");
        }

        private static void TestSkillCommandFallback()
        {
            var provider = new XSkillTableProvider();
            provider.SetRow(SkillRow(1, "FallbackName", null));
            XSkillData data = provider.Create(2003, "测试", 1f);
            Check(data.GetSegment(0).Command == "FallbackName", "content 为空时用 name 兜底");

            var table = new BattleCommandTable();
            var emptyProvider = new XSkillTableProvider();
            Check(!emptyProvider.Load(table), "空 BattleCommandTable 加载返回 false");
            Check(!emptyProvider.Load(null), "null 表加载返回 false");
            emptyProvider.SetRow(SkillRow(1, "x", "X"));
            Check(emptyProvider.RowCount == 1, "SetRow 注入一行");
            emptyProvider.Clear();
            Check(emptyProvider.RowCount == 0, "Clear 清空");
        }

        private static void TestSkillDrivesStateMachine()
        {
            var provider = new XSkillTableProvider();
            provider.SetRow(SkillRow(1, "一段", "A"));
            provider.SetRow(SkillRow(2, "二段", "AA"));
            XSkillData data = provider.Create(2004, "表驱动技能", 1f);

            var machine = new XSkillStateMachine(data);
            int hits = 0;
            string hitCommand = null;
            machine.OnHit += (index, segment) => { hits++; hitCommand = segment.Command; };

            Check(machine.TryCast(out string reason), "表驱动技能可起手");
            machine.Tick(0.16f);
            Check(hits == 1 && hitCommand == "A", "前摇结束触发第一段命中");
            Check(reason == null, "起手无错误原因");
        }

        // ============================================================
        //  Buff 表
        // ============================================================

        private static void TestBuffFromTable()
        {
            var provider = new XBuffTableProvider();
            provider.SetRow(BuffRow(5001, 1, 8f, 1, 3, "强化", new[]
            {
                new[] { (float)AttributeType.PhysicalAttack, 0.2f, 1f },
                new[] { (float)AttributeType.MaxHP, 50f, 0f },
            }));

            XBuffData data = provider.Create(5001, 1);
            Check(data != null && data.Id == 5001 && data.Name == "强化", "Buff 基础字段来自表");
            Check(Near(data.Duration, 8f), "BuffDuration → Duration");
            Check(data.MaxStack == 3, "StackMaxCount → MaxStack");
            Check(data.StackRule == XBuffStackRule.AddStack, "BuffMergeType=1 → 累加层数");
            Check(data.Modifiers.Count == 2, "两条属性修正");
            Check(data.Modifiers[0].Attribute == AttributeType.PhysicalAttack
                  && Near(data.Modifiers[0].Value, 0.2f) && data.Modifiers[0].IsPercent,
                "百分比修正解析正确");
            Check(data.Modifiers[1].Attribute == AttributeType.MaxHP
                  && Near(data.Modifiers[1].Value, 50f) && !data.Modifiers[1].IsPercent,
                "加法修正解析正确");

            Check(XBuffTableProvider.GetStackRule(0) == XBuffStackRule.RefreshDuration
                  && XBuffTableProvider.GetStackRule(2) == XBuffStackRule.Independent
                  && XBuffTableProvider.GetStackRule(99) == XBuffStackRule.RefreshDuration,
                "BuffMergeType 规则映射与兜底");

            var table = new BuffTable();
            table.Table.Add(BuffRow(5009, 1, 3f, 0, 1, "表加载", null));
            var loaded = new XBuffTableProvider();
            Check(loaded.Load(table) && loaded.RowCount == 1, "BuffTable 表加载");
        }

        private static void TestBuffLevelFallback()
        {
            var provider = new XBuffTableProvider();
            provider.SetRow(BuffRow(5001, 1, 5f, 0, 1, "L1", null));
            provider.SetRow(BuffRow(5001, 3, 8f, 0, 1, "L3", null));

            Check(Near(provider.Get(5001, 1).BuffDuration, 5f), "等级 1 精确命中");
            Check(Near(provider.Get(5001, 2).BuffDuration, 5f), "等级 2 向下取等级 1");
            Check(Near(provider.Get(5001, 5).BuffDuration, 8f), "等级 5 向下取等级 3");
            Check(Near(provider.Get(5001, 3).BuffDuration, 8f), "等级 3 精确命中");

            var provider2 = new XBuffTableProvider();
            provider2.SetRow(BuffRow(5002, 5, 6f, 0, 1, "L5", null));
            Check(Near(provider2.Get(5002, 1).BuffDuration, 6f), "低于最低等级时取最低行");
        }

        private static void TestBuffMissingAndInvalid()
        {
            var provider = new XBuffTableProvider();
            Check(provider.Create(404, 1) == null, "缺失 Buff 返回 null");
            Check(!provider.TryCreate(404, 1, out XBuffData missing) && missing == null, "TryCreate 缺失返回 false");

            provider.SetRow(BuffRow(5003, 1, 0f, 0, 0, null, new[]
            {
                new[] { 999f, 1f, 0f },
                new[] { (float)AttributeType.PhysicalAttack, 10f, 0f },
            }));
            XBuffData data = provider.Create(5003, 1);
            Check(data.Name == "Buff5003", "BuffName 为空时兜底");
            Check(data.MaxStack == 1, "StackMaxCount=0 按 1");
            Check(data.Modifiers.Count == 1, "越界属性 id 被跳过");
            Check(!NewEntity(100f).Buffs.Apply(data), "时长为 0 的 Buff 无法施加");
        }

        private static void TestBuffApplyToEntity()
        {
            var provider = new XBuffTableProvider();
            provider.SetRow(BuffRow(5001, 1, 8f, 1, 3, "强化", new[]
            {
                new[] { (float)AttributeType.PhysicalAttack, 0.2f, 1f },
            }));
            XBuffData data = provider.Create(5001, 1);

            XCombatEntity attacker = NewEntity(100f);
            XCombatEntity defender = NewEntity(0f);
            var system = new XCombatSystem(new DamageCalculator { Random01 = () => 1f });
            system.Calculator.SetLevelParam(new CombatParamTable.RowData
            {
                PlayerLevel = 1,
                PhysicalDef = 100,
                MagicDef = 100,
            });

            Check(attacker.Buffs.Apply(data) && Near(attacker.Attributes.GetFinal(AttributeType.PhysicalAttack), 120f),
                "表驱动 Buff 施加后属性生效");

            attacker.Buffs.Apply(data);
            Check(Near(attacker.Attributes.GetFinal(AttributeType.PhysicalAttack), 140f), "AddStack 叠加两层");

            DamageResult result = system.Resolve(attacker, defender, 1f);
            Check(Near(result.RawDamage, 140f), "表驱动 Buff 参与伤害结算");

            attacker.Tick(8.1f);
            Check(Near(attacker.Attributes.GetFinal(AttributeType.PhysicalAttack), 100f)
                  && attacker.Buffs.Count == 0, "Buff 到期回滚并移除");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static BattleCommandTable.RowData SkillRow(int id, string name, string content)
        {
            return new BattleCommandTable.RowData
            {
                id = id,
                name = name,
                content = content,
                sprite = string.Empty,
            };
        }

        private static BuffTable.RowData BuffRow(int id, int level, float duration, int mergeType,
                                                 int maxStack, string name, float[][] attributes)
        {
            var row = new BuffTable.RowData
            {
                BuffID = id,
                BuffLevel = level,
                BuffDuration = duration,
                BuffMergeType = mergeType,
                StackMaxCount = (uint)Mathf.Max(0, maxStack),
                BuffName = name,
            };

            if (attributes != null)
            {
                var items = new List<float>();
                for (int i = 0; i < attributes.Length; i++) items.AddRange(attributes[i]);
                row.BuffChangeAttribute = new CVSReader.Seq3ListRef<float> { Items = items.ToArray() };
            }
            return row;
        }

        private static XCombatEntity NewEntity(float attack)
        {
            var entity = new XCombatEntity(1, "Test", 0);
            entity.SetBaseAttribute(AttributeType.MaxHP, 1000f);
            entity.SetBaseAttribute(AttributeType.PhysicalAttack, attack);
            entity.ResetHp();
            return entity;
        }

        private static bool Near(float a, float b)
        {
            return Mathf.Abs(a - b) < 0.001f;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.7] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.7] FAIL " + label);
            }
        }
    }
}
