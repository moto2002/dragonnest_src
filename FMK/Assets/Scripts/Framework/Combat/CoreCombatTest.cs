using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.5 核心战斗框架自测（纯 C#、固定步长、随机源注入）。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Combat.CoreCombatTest.RunAll()
    /// 覆盖：实体生命/事件、实体 Buff 计时、圆形/扇形/胶囊命中、Overlap 清理、
    ///       伤害管线、击杀只触发一次、暴击链路、技能倍率/元素、范围结算与阵营过滤。
    /// </summary>
    public static class CoreCombatTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestEntityHpAndDeath();
            TestEntityBuffTick();
            TestHitCircle();
            TestHitSector();
            TestHitCapsule();
            TestOverlapList();
            TestResolveDamage();
            TestResolveKillOnce();
            TestResolveCritical();
            TestResolveSkillRateAndElement();
            TestResolveAreaTeamFilter();

            bool ok = _pass == _total;
            string summary = "[P9-4.5] 核心战斗测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.5] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  实体
        // ============================================================

        private static void TestEntityHpAndDeath()
        {
            XCombatEntity e = NewEntity(1, 1, 100f, 10f, Vector3.zero);

            Check(Near(e.CurrentHp, 100f) && Near(e.MaxHp, 100f), "实体初始血量 = 最大生命");

            int damaged = 0;
            float lastDamage = 0f;
            int died = 0;
            int hpChanged = 0;
            e.OnDamaged += (entity, amount) => { damaged++; lastDamage = amount; };
            e.OnDied += entity => died++;
            e.OnHpChanged += (entity, hp, maxHp) => hpChanged++;

            float actual = e.ApplyDamage(30f);
            Check(Near(actual, 30f) && Near(e.CurrentHp, 70f), "扣血 30 → 70");
            Check(damaged == 1 && Near(lastDamage, 30f), "OnDamaged 触发并带实际伤害");
            Check(hpChanged >= 1, "OnHpChanged 已触发");

            float over = e.ApplyDamage(100f);
            Check(Near(over, 70f) && Near(e.CurrentHp, 0f) && e.IsDead, "溢出伤害被剩余血量截断并死亡");
            Check(died == 1, "OnDied 只触发一次");

            Check(Near(e.ApplyDamage(10f), 0f) && died == 1, "死亡后不再受伤、不再触发死亡");
            Check(Near(e.Heal(50f), 0f) && e.IsDead, "死亡后不可治疗");

            e.ResetHp();
            Check(Near(e.CurrentHp, 100f) && !e.IsDead, "ResetHp 复活回满");

            Check(Near(e.Heal(50f), 0f), "满血治疗量为 0");
            e.ApplyDamage(30f);
            Check(Near(e.Heal(1000f), 30f) && Near(e.CurrentHp, 100f), "治疗按最大生命截断");
        }

        private static void TestEntityBuffTick()
        {
            XCombatEntity attacker = NewEntity(0, 0, 100f, 100f, Vector3.zero);
            XCombatEntity defender = NewEntity(1, 1, 1000f, 0f, Vector3.zero);
            var system = new XCombatSystem(NewCalculator(() => 1f));

            attacker.Buffs.Apply(XBuffData.Create(1, "攻击+20%", 5f,
                AttributeType.PhysicalAttack, 0.2f, true));

            DamageResult result = system.Resolve(attacker, defender, 1f);
            Check(Near(result.RawDamage, 120f), "实体 Buff 百分比生效（攻击 100 → 120）");

            attacker.Tick(4.9f);
            result = system.Resolve(attacker, defender, 1f);
            Check(Near(result.RawDamage, 120f), "Buff 未到期仍生效");

            attacker.Tick(0.2f);
            result = system.Resolve(attacker, defender, 1f);
            Check(Near(result.RawDamage, 100f), "Buff 到期回滚属性");
        }

        // ============================================================
        //  命中判定
        // ============================================================

        private static void TestHitCircle()
        {
            XCombatEntity target = NewEntity(1, 1, 100f, 0f, new Vector3(0f, 0f, 2f));

            XHitQuery query = XHitQuery.Circle(Vector3.zero, 1.4f);
            Check(!XHitDetector.Contains(query, target), "圆形半径不足不命中（1.4 + 0.5 < 2）");

            query = XHitQuery.Circle(Vector3.zero, 1.6f);
            Check(XHitDetector.Contains(query, target), "圆形叠加受击半径后命中");

            Check(!XHitDetector.Contains(query, null), "空目标不命中");

            target.ApplyDamage(999f);
            Check(!XHitDetector.Contains(query, target), "死亡目标不命中");
        }

        private static void TestHitSector()
        {
            XHitQuery query = XHitQuery.Sector(Vector3.zero, Vector3.forward, 3f, 90f);

            Check(XHitDetector.Contains(query, NewEntity(1, 1, 100f, 0f, new Vector3(0f, 0f, 2f))),
                "扇形正前方命中");
            Check(XHitDetector.Contains(query, NewEntity(2, 1, 100f, 0f, new Vector3(1f, 0f, 2f))),
                "扇形侧前方（约 27°）命中");
            Check(!XHitDetector.Contains(query, NewEntity(3, 1, 100f, 0f, new Vector3(3f, 0f, 1f))),
                "扇形角度外（约 72°）不命中");
            Check(!XHitDetector.Contains(query, NewEntity(4, 1, 100f, 0f, new Vector3(0f, 0f, -2f))),
                "扇形背后不命中");
            Check(XHitDetector.Contains(query, NewEntity(5, 1, 100f, 0f, Vector3.zero)),
                "扇形原点上的目标命中");
        }

        private static void TestHitCapsule()
        {
            XHitQuery query = XHitQuery.Capsule(Vector3.zero, Vector3.forward, 0.5f, 4f);

            Check(XHitDetector.Contains(query, NewEntity(1, 1, 100f, 0f, new Vector3(0f, 0f, 2f))),
                "胶囊线段内命中");
            Check(XHitDetector.Contains(query, NewEntity(2, 1, 100f, 0f, new Vector3(0.9f, 0f, 2f))),
                "胶囊侧向 0.9m 命中（0.5 + 0.5）");
            Check(!XHitDetector.Contains(query, NewEntity(3, 1, 100f, 0f, new Vector3(1.2f, 0f, 2f))),
                "胶囊侧向 1.2m 不命中");
            Check(!XHitDetector.Contains(query, NewEntity(4, 1, 100f, 0f, new Vector3(0f, 0f, 5.2f))),
                "胶囊末端外侧不命中");
            Check(XHitDetector.Contains(query, NewEntity(5, 1, 100f, 0f, new Vector3(0f, 0f, 4.8f))),
                "胶囊末端覆盖范围内命中");
        }

        private static void TestOverlapList()
        {
            var targets = new List<XCombatEntity>
            {
                NewEntity(1, 1, 100f, 0f, new Vector3(0f, 0f, 2f)),
                NewEntity(2, 1, 100f, 0f, new Vector3(3f, 0f, 1f)),
                NewEntity(3, 1, 100f, 0f, new Vector3(0f, 0f, -2f)),
                NewEntity(4, 1, 100f, 0f, new Vector3(0f, 0f, 1.5f)),
            };
            targets[3].ApplyDamage(999f);

            var results = new List<XCombatEntity> { targets[1] };
            int count = XHitDetector.Overlap(
                XHitQuery.Sector(Vector3.zero, Vector3.forward, 3f, 90f), targets, results);

            Check(count == 1 && results.Count == 1 && results[0] == targets[0],
                "Overlap 先清空结果，只返回存活命中目标");
        }

        // ============================================================
        //  伤害管线
        // ============================================================

        private static void TestResolveDamage()
        {
            var system = new XCombatSystem(NewCalculator(() => 1f));
            XCombatEntity attacker = NewEntity(0, 0, 100f, 100f, Vector3.zero);
            XCombatEntity defender = NewEntity(1, 1, 1000f, 0f, Vector3.zero);
            defender.SetBaseAttribute(AttributeType.PhysicalDefense, 100f);

            int resolved = 0;
            system.OnDamageResolved += (a, d, r) => resolved++;

            DamageResult result = system.Resolve(attacker, defender, 1f);

            Check(Near(result.RawDamage, 100f), "伤害管线：原始伤害 = 攻击 × 倍率");
            Check(Near(result.DefenseReduction, 0.5f), "伤害管线：防御减伤 = 100 / (100 + 100)");
            Check(Near(result.Damage, 50f), "伤害管线：最终伤害 = 100 × (1 - 0.5)");
            Check(Near(defender.CurrentHp, 950f), "伤害管线：受击者实际扣血");
            Check(resolved == 1, "伤害管线：OnDamageResolved 触发");

            DamageResult zero = system.Resolve(attacker, null, 1f);
            Check(Near(zero.Damage, 0f), "空受击者返回零伤害");
        }

        private static void TestResolveKillOnce()
        {
            var system = new XCombatSystem(NewCalculator(() => 1f));
            XCombatEntity attacker = NewEntity(0, 0, 100f, 100f, Vector3.zero);
            XCombatEntity defender = NewEntity(1, 1, 60f, 0f, Vector3.zero);
            defender.SetBaseAttribute(AttributeType.PhysicalDefense, 100f);

            int deaths = 0;
            system.OnEntityDied += (a, d) => deaths++;

            system.Resolve(attacker, defender, 1f);
            Check(Near(defender.CurrentHp, 10f) && deaths == 0, "第一击未致死");

            system.Resolve(attacker, defender, 1f);
            Check(defender.IsDead && deaths == 1, "第二击致死且死亡只触发一次");

            DamageResult after = system.Resolve(attacker, defender, 1f);
            Check(Near(after.Damage, 0f) && deaths == 1, "死亡实体不再参与结算");
        }

        private static void TestResolveCritical()
        {
            var calc = new DamageCalculator { Random01 = () => 0f };
            calc.SetLevelParam(new CombatParamTable.RowData
            {
                PlayerLevel = 1,
                PhysicalDef = 100,
                CritDamageBase = 5000,
            });
            var system = new XCombatSystem(calc);

            XCombatEntity attacker = NewEntity(0, 0, 100f, 100f, Vector3.zero);
            attacker.SetBaseAttribute(AttributeType.Critical, 100f);
            XCombatEntity defender = NewEntity(1, 1, 1000f, 0f, Vector3.zero);
            defender.SetBaseAttribute(AttributeType.PhysicalDefense, 100f);

            DamageResult result = system.Resolve(attacker, defender, 1f);
            Check(Near(result.CriticalChance, 0.5f), "暴击率 = 100 / (100 + 100)");
            Check(result.IsCritical, "随机源 0 → 必定暴击");
            Check(Near(result.CriticalMultiplier, 1.5f), "暴击倍率 = 1 + 5000 × 0.0001");
            Check(Near(result.Damage, 75f), "暴击伤害 = 100 × 0.5 × 1.5");

            calc.Random01 = () => 0.9f;
            XCombatEntity defender2 = NewEntity(2, 1, 1000f, 0f, Vector3.zero);
            defender2.SetBaseAttribute(AttributeType.PhysicalDefense, 100f);
            DamageResult normal = system.Resolve(attacker, defender2, 1f);
            Check(!normal.IsCritical && Near(normal.Damage, 50f), "随机源 0.9 → 不暴击");
        }

        private static void TestResolveSkillRateAndElement()
        {
            var system = new XCombatSystem(NewCalculator(() => 1f));
            XCombatEntity attacker = NewEntity(0, 0, 100f, 100f, Vector3.zero);
            XCombatEntity defender = NewEntity(1, 1, 1000f, 0f, Vector3.zero);

            DamageResult result = system.Resolve(attacker, defender, 1.5f);
            Check(Near(result.Damage, 150f), "技能倍率 1.5 → 伤害 150");

            attacker.SetBaseAttribute(AttributeType.ElementAttack, 100f);
            result = system.Resolve(attacker, defender, 1f);
            Check(Near(result.ElementMultiplier, 1.1f), "元素系数 = 1 + 100 × 0.001");
            Check(Near(result.Damage, 110f), "元素加成计入最终伤害");
        }

        private static void TestResolveAreaTeamFilter()
        {
            var system = new XCombatSystem(NewCalculator(() => 1f));
            XCombatEntity attacker = NewEntity(0, 0, 100f, 100f, Vector3.zero);

            XCombatEntity enemy = NewEntity(1, 1, 1000f, 0f, new Vector3(0f, 0f, 2f));
            XCombatEntity ally = NewEntity(2, 0, 1000f, 0f, new Vector3(0f, 0f, 2.2f));
            XCombatEntity behind = NewEntity(3, 1, 1000f, 0f, new Vector3(0f, 0f, -2f));
            XCombatEntity side = NewEntity(4, 1, 1000f, 0f, new Vector3(2f, 0f, 2f));
            var targets = new List<XCombatEntity> { enemy, ally, behind, side };

            int count = system.ResolveArea(attacker,
                XHitQuery.Sector(Vector3.zero, Vector3.forward, 3f, 60f), targets, 1f);

            Check(count == 1, "范围结算：只结算 1 个符合几何与阵营的目标");
            Check(Near(enemy.CurrentHp, 900f), "范围结算：敌人实际扣血");
            Check(Near(ally.CurrentHp, 1000f), "范围结算：同阵营不受伤害");
            Check(Near(behind.CurrentHp, 1000f) && Near(side.CurrentHp, 1000f),
                "范围结算：几何外目标不受伤害");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XCombatEntity NewEntity(int id, int team, float maxHp, float attack, Vector3 position)
        {
            var entity = new XCombatEntity(id, "E" + id, team)
            {
                Position = position,
                Radius = 0.5f,
            };
            entity.SetBaseAttribute(AttributeType.MaxHP, maxHp);
            entity.SetBaseAttribute(AttributeType.PhysicalAttack, attack);
            entity.ResetHp();
            return entity;
        }

        private static DamageCalculator NewCalculator(Func<float> random01)
        {
            var calc = new DamageCalculator { Random01 = random01 };
            calc.SetLevelParam(new CombatParamTable.RowData
            {
                PlayerLevel = 1,
                PhysicalDef = 100,
                MagicDef = 100,
            });
            return calc;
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
                XDebug.singleton.AddLog("[P9-4.5] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.5] FAIL " + label);
            }
        }
    }
}
