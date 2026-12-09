using System;
using System.Collections.Generic;
using NewFramework.Combat.Presentation;
using NewFramework.Core;
using NewFramework.Table;
using NewFramework.Table.Config;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.12 自检（Play 模式执行）：
    /// Buff 深化（DoT/触发/驱散/减伤/反射/吸血/减 CD/状态分离）、超甲与受击联动、
    /// 仇恨切换、表驱动映射、脚本钩子、资源预加载、Buff 图标。
    /// </summary>
    public static class XBuffDeepTest
    {
        private static int _passed;
        private static int _failed;

        public static string RunAll()
        {
            _passed = 0;
            _failed = 0;

            TestDot();
            TestTrigger();
            TestDispel();
            TestReflectionLifeStealAndReduce();
            TestReduceSkillCd();
            TestBuffStateSeparation();
            TestSuperArmorAndHitReaction();
            TestEnmitySwitch();
            TestTableMapping();
            TestScriptHooks();
            TestResourcePreload();
            TestBuffIcons();

            string summary = "[P9-4.12] Buff 深化与数据管线测试 " +
                             (_failed == 0 ? "PASS " : "FAIL ") + _passed + "/" + (_passed + _failed);
            XDebug.singleton.AddLog(summary);
            return summary;
        }

        // ============================================================
        //  Buff 机制
        // ============================================================

        private static void TestDot()
        {
            XCombatEntity entity = NewEntity(0, 100f);
            var runtime = new XBuffRuntime(entity);
            var buff = new XBuffData
            {
                Id = 101,
                Name = "DoT",
                Duration = 10f,
                Dots =
                {
                    new XBuffDot { Value = 10f, Interval = 1f, Ticks = 3 },
                },
            };

            Check("DoT 施加", runtime.Apply(buff));
            runtime.Tick(1.0f);
            Check("DoT 第 1 跳", Mathf.Approximately(entity.CurrentHp, 90f), entity.CurrentHp.ToString("F1"));
            runtime.Tick(1.0f);
            runtime.Tick(1.0f);
            Check("DoT 第 3 跳", Mathf.Approximately(entity.CurrentHp, 70f), entity.CurrentHp.ToString("F1"));
            runtime.Tick(1.0f);
            Check("DoT 次数上限", Mathf.Approximately(entity.CurrentHp, 70f), entity.CurrentHp.ToString("F1"));
            Check("DoT 计数", runtime.DotTickCount == 3, runtime.DotTickCount.ToString());
            Check("DoT 累计伤害", Mathf.Approximately(runtime.DotDamageTotal, 30f), runtime.DotDamageTotal.ToString("F1"));
        }

        private static void TestTrigger()
        {
            XCombatEntity entity = NewEntity(1, 200f);
            var runtime = new XBuffRuntime(entity);
            runtime.BuffResolver = (id, level) => new XBuffData
            {
                Id = id,
                Name = "触发产物",
                Duration = 5f,
                MaxStack = 1,
            };

            var buff = new XBuffData
            {
                Id = 201,
                Name = "受击触发",
                Duration = 10f,
                TriggerCondition = (int)XBuffTriggerCondition.OnDamageDealt,
                TriggerBuffId = 202,
                TriggerRate = 1f,
                TriggerMaxCount = 2,
            };

            runtime.Apply(buff);
            runtime.NotifyDamageDealt(null, 10f);
            Check("触发物已施加", runtime.HasBuff(202));
            runtime.NotifyDamageDealt(null, 10f);
            runtime.NotifyDamageDealt(null, 10f);
            Check("触发次数上限", runtime.TriggerCount == 2, runtime.TriggerCount.ToString());

            // 深度保护：事件回调内再次触发，不应无限递归
            XCombatEntity entity2 = NewEntity(2, 200f);
            var recursive = new XBuffRuntime(entity2);
            recursive.MaxTriggerDepth = 3;
            recursive.BuffResolver = (id, level) => new XBuffData { Id = id, Name = "循环", Duration = 5f };
            recursive.Apply(new XBuffData
            {
                Id = 203,
                Duration = 10f,
                TriggerCondition = (int)XBuffTriggerCondition.OnDamageDealt,
                TriggerRate = 1f,
            });
            recursive.OnTriggered += (data, count) => recursive.NotifyDamageDealt(null, 1f);
            recursive.NotifyDamageDealt(null, 1f);
            Check("触发深度保护", recursive.TriggerDepthBlockedCount > 0, recursive.TriggerDepthBlockedCount.ToString());
        }

        private static void TestDispel()
        {
            XCombatEntity entity = NewEntity(3, 100f);
            entity.SetBaseAttribute(AttributeType.PhysicalAttack, 100f);
            entity.ResetHp();

            var runtime = new XBuffRuntime(entity);
            var debuff = new XBuffData
            {
                Id = 301,
                Name = "中毒",
                Duration = 10f,
                IsDebuff = true,
                ClearType = 1,
                Modifiers = { new XBuffModifier(AttributeType.PhysicalAttack, 10f, false) },
            };
            var buff = new XBuffData
            {
                Id = 302,
                Name = "增益",
                Duration = 10f,
                ClearType = 0,
                Modifiers = { new XBuffModifier(AttributeType.PhysicalAttack, 5f, false) },
            };

            runtime.Apply(debuff);
            runtime.Apply(buff);
            Check("驱散前攻击", Mathf.Approximately(entity.Attributes.GetFinal(AttributeType.PhysicalAttack), 115f),
                entity.Attributes.GetFinal(AttributeType.PhysicalAttack).ToString("F1"));

            Check("按类型驱散", runtime.Dispel(1) == 1);
            Check("驱散后攻击", Mathf.Approximately(entity.Attributes.GetFinal(AttributeType.PhysicalAttack), 105f),
                entity.Attributes.GetFinal(AttributeType.PhysicalAttack).ToString("F1"));
            Check("增益未被误驱散", runtime.HasBuff(302));

            runtime.Apply(new XBuffData { Id = 303, Name = "减速", Duration = 10f, IsDebuff = true });
            Check("驱散全部减益", runtime.DispelDebuffs() == 1);
            Check("增益仍在", runtime.HasBuff(302));
        }

        private static void TestReflectionLifeStealAndReduce()
        {
            XCombatEntity attacker = NewEntity(4, 100f);
            attacker.SetBaseAttribute(AttributeType.MaxHP, 200f);
            attacker.ResetHp();
            attacker.ApplyDamage(100f); // 当前 100/200

            XCombatEntity defender = NewEntity(5, 100f);
            var attackerRuntime = new XBuffRuntime(attacker);
            var defenderRuntime = new XBuffRuntime(defender);

            attackerRuntime.Apply(new XBuffData { Id = 401, Name = "吸血", Duration = 10f, LifeSteal = 0.5f });
            defenderRuntime.Apply(new XBuffData
            {
                Id = 402,
                Name = "荆棘",
                Duration = 10f,
                DamageReduce = 0.2f,
                DamageReflection = 0.5f,
            });

            float reduced = defenderRuntime.ModifyIncomingDamage(40f);
            Check("减伤 20%", Mathf.Approximately(reduced, 32f), reduced.ToString("F1"));

            var result = new DamageResult { Damage = 40f };
            defenderRuntime.HandleResolved(attacker, defender, result);
            Check("反射伤害 20", Mathf.Approximately(attacker.CurrentHp, 80f), attacker.CurrentHp.ToString("F1"));
            Check("反射计数", Mathf.Approximately(defenderRuntime.ReflectedDamageTotal, 20f));

            attackerRuntime.HandleResolved(attacker, defender, result);
            Check("吸血回复 20", Mathf.Approximately(attacker.CurrentHp, 100f), attacker.CurrentHp.ToString("F1"));
            Check("吸血计数", Mathf.Approximately(attackerRuntime.LifeStealHealedTotal, 20f));
        }

        private static void TestReduceSkillCd()
        {
            XSkillData data = XSkillData.CreateThreeStageCombo(1001, "连招", 1.2f);
            var machine = new XSkillStateMachine(data);
            machine.Cancel(true);

            float before = machine.CooldownRemaining;
            machine.ReduceCooldown(0.4f);
            float after = machine.CooldownRemaining;
            Check("减 CD", after < before && Mathf.Approximately(before - after, 0.4f),
                before.ToString("F2") + " -> " + after.ToString("F2"));

            XCombatEntity entity = NewEntity(6, 100f);
            var runtime = new XBuffRuntime(entity);
            runtime.Apply(new XBuffData
            {
                Id = 403,
                Duration = 10f,
                ReduceSkillCdSeconds = 0.25f,
                ReduceSkillCdId = 1001,
            });
            Check("Buff 减 CD 查询", Mathf.Approximately(runtime.GetReduceSkillCdSeconds(1001), 0.25f));
            Check("Buff 减 CD 技能过滤", Mathf.Approximately(runtime.GetReduceSkillCdSeconds(2002), 0f));
        }

        private static void TestBuffStateSeparation()
        {
            XCombatEntity entity = NewEntity(7, 100f);
            entity.SetBaseAttribute(AttributeType.PhysicalAttack, 100f);
            entity.ResetHp();

            var runtime = new XBuffRuntime(entity);
            var stunBuff = new XBuffData
            {
                Id = 501,
                Duration = 5f,
                States = new[] { (int)XBuffStateFlags.Stun },
                Modifiers = { new XBuffModifier(AttributeType.PhysicalAttack, 20f, false) },
            };

            runtime.Apply(stunBuff);
            Check("状态位眩晕", runtime.State.IsStunned);
            Check("状态与属性分离", Mathf.Approximately(entity.Attributes.GetFinal(AttributeType.PhysicalAttack), 120f),
                entity.Attributes.GetFinal(AttributeType.PhysicalAttack).ToString("F1"));

            runtime.Remove(501);
            Check("移除后眩晕清除", !runtime.State.IsStunned);
            Check("移除后属性回滚", Mathf.Approximately(entity.Attributes.GetFinal(AttributeType.PhysicalAttack), 100f),
                entity.Attributes.GetFinal(AttributeType.PhysicalAttack).ToString("F1"));
        }

        // ============================================================
        //  超甲 / 仇恨
        // ============================================================

        private static void TestSuperArmorAndHitReaction()
        {
            XCombatEntity entity = NewEntity(8, 1000f);
            var armor = new XSuperArmorRuntime();
            armor.Configure(new XEntityStatisticsEx
            {
                MaxSuperArmor = 50,
                SuperArmorRecoveryValue = 10f,
                SuperArmorRecoveryInterval = 1f,
                SuperArmorBrokenBuffId = 9002,
                BrokenDuration = 0.5f,
            });

            var hit = new XHitData
            {
                State = XBeHitState.Hit_Fly,
                Height = 2f,
                Offset = 0.5f,
                FreezeDuration = 0.5f,
            };

            XSuperArmorHitResult first = armor.Absorb(30f);
            Check("超甲吸收", !first.Broken && Mathf.Approximately(armor.Current, 20f), armor.Current.ToString("F1"));

            XHitData downgraded = armor.FilterHit(hit, first);
            Check("未破甲降级为后仰", downgraded.State == XBeHitState.Hit_Back &&
                                     Mathf.Approximately(downgraded.Height, 0f) &&
                                     Mathf.Approximately(downgraded.Offset, 0f),
                downgraded.State + "/" + downgraded.Height.ToString("F1"));

            var machineBack = new XBeHitStateMachine(entity, downgraded, Vector3.forward);
            Check("受击状态机走 Hit_Back", machineBack.State == XBeHitState.Hit_Back, machineBack.State.ToString());

            XSuperArmorHitResult second = armor.Absorb(30f);
            Check("超甲击破", second.Broken && second.JustBroken && armor.IsBroken);
            Check("击破次数", armor.BrokenCount == 1);

            XHitData full = armor.FilterHit(hit, second);
            var machineFly = new XBeHitStateMachine(entity, full, Vector3.forward);
            Check("破甲后完整受击", machineFly.State == XBeHitState.Hit_Freezed, machineFly.State.ToString());
            Check("降级清除冻结", Mathf.Approximately(downgraded.FreezeDuration, 0f),
                downgraded.FreezeDuration.ToString("F1"));

            int brokenEvent = 0;
            armor.OnBroken += runtime => brokenEvent++;
            armor.Reset();
            armor.Absorb(100f);
            Check("击破事件", brokenEvent == 1, brokenEvent.ToString());

            armor.Tick(0.6f); // 破甲窗口结束
            Check("破甲恢复窗口", !armor.IsBroken && armor.RecoveredCount == 1);
            armor.Tick(1.0f); // 恢复第一跳
            Check("超甲恢复", armor.Current > 0f, armor.Current.ToString("F1"));
        }

        private static void TestEnmitySwitch()
        {
            XCombatEntity a = NewEntity(10, 100f);
            XCombatEntity b = NewEntity(11, 100f);
            var enmity = new XEnmityRuntime(10, 1);

            XCombatEntity previous = null;
            int switches = 0;
            enmity.OnTargetChanged += (oldTarget, newTarget) =>
            {
                previous = oldTarget;
                switches++;
            };

            enmity.AddThreat(a, 30f);
            Check("初始仇恨目标", enmity.CurrentTarget == a);
            Check("初始仇恨值含 InitEnmity", Mathf.Approximately(enmity.GetThreat(a), 40f), enmity.GetThreat(a).ToString("F1"));

            enmity.AddThreat(b, 100f);
            Check("仇恨切换", enmity.CurrentTarget == b);
            Check("切换事件", switches == 2 && previous == a, switches.ToString());

            b.ApplyDamage(1000f);
            enmity.Tick(0.1f);
            Check("死亡目标回退", enmity.CurrentTarget == a, enmity.CurrentTarget != null ? enmity.CurrentTarget.Name : "null");
        }

        // ============================================================
        //  数据管线
        // ============================================================

        private static void TestTableMapping()
        {
            var provider = new XBuffTableProvider();
            provider.SetRow(new BuffTable.RowData
            {
                BuffID = 600,
                BuffLevel = 1,
                BuffName = "映射测试",
                BuffDuration = 5f,
                StackMaxCount = 2,
                BuffMergeType = 0,
                BuffSubType = 2,
                BuffState = new[] { (int)XBuffStateFlags.Stun, (int)XBuffStateFlags.Silence },
                BuffChangeAttribute = new CVSReader.Seq3ListRef<float>
                {
                    Items = new[] { (float)AttributeType.PhysicalAttack, 15f, 1f },
                },
                BuffDOT = new CVSReader.Seq3ListRef<int> { Items = new[] { 8, 2, 2 } },
                BuffTriggerCond = (int)XBuffTriggerCondition.OnDamageTaken,
                BuffTriggerRate = 0.5f,
                BuffTriggerParam = new[] { "0.3" },
                BuffTriggerBuff = new CVSReader.Seq2ListRef<int> { Items = new[] { 9002, 1 } },
                BuffTriggerSkill = "1001",
                BuffTriggerCD = 1.5,
                BuffTriggerCount = 3,
                AuraAddBuffID = new CVSReader.Seq2ListRef<int> { Items = new[] { 9001, 1 } },
                AuraParams = new[] { 8f, 2f },
                DamageReduce = new CVSReader.Seq2ListRef<double> { Items = new[] { 0d, 0.2d } },
                BuffClearType = 1,
                ClearTypes = new[] { 2 },
                DamageReflection = 0.25f,
                LifeSteal = 0.3,
                ReduceSkillCD = new CVSReader.Seq3ListRef<string> { Items = new[] { "1001", "0.5", string.Empty } },
                Tags = new uint[] { 7 },
                BuffIcon = "图标",
                BuffFx = "Fx/X",
                TargetType = 2,
            });

            XBuffData data = provider.Create(600, 1);
            Check("表行解析", data != null);
            if (data == null) return;

            Check("映射 SubType/减益", data.SubType == 2 && data.IsDebuff);
            Check("映射 状态位", data.StateFlags == (XBuffStateFlags.Stun | XBuffStateFlags.Silence),
                data.StateFlags.ToString());
            Check("映射 DoT", data.Dots.Count == 1 && Mathf.Approximately(data.Dots[0].Value, 8f) &&
                             Mathf.Approximately(data.Dots[0].Interval, 2f) && data.Dots[0].Ticks == 2);
            Check("映射 触发", data.TriggerCondition == (int)XBuffTriggerCondition.OnDamageTaken &&
                               Mathf.Approximately(data.TriggerRate, 0.5f) &&
                               data.TriggerBuffId == 9002 && data.TriggerSkillId == 1001 &&
                               Mathf.Approximately(data.TriggerCooldown, 1.5f) && data.TriggerMaxCount == 3);
            Check("映射 光环", data.AuraBuffId == 9001 && Mathf.Approximately(data.AuraRange, 8f) &&
                               Mathf.Approximately(data.AuraInterval, 2f));
            Check("映射 减伤/驱散/反射/吸血", Mathf.Approximately(data.DamageReduce, 0.2f) &&
                                             data.ClearType == 1 && data.IsDispellableBy(2) &&
                                             Mathf.Approximately(data.DamageReflection, 0.25f) &&
                                             Mathf.Approximately(data.LifeSteal, 0.3f));
            Check("映射 减 CD", Mathf.Approximately(data.ReduceSkillCdSeconds, 0.5f) && data.ReduceSkillCdId == 1001);
            Check("映射 标签/图标/特效/目标", data.HasTag(7) && data.Icon == "图标" && data.Fx == "Fx/X" &&
                                              data.TargetType == 2);

            Check("空表安全回退", new XBuffTableProvider().Create(999, 1) == null);
        }

        private static void TestScriptHooks()
        {
            var calls = new List<string>();
            var skill = new XSkillData
            {
                Id = 700,
                Script = new XScriptData
                {
                    StartHook = "s",
                    UpdateHook = "u",
                    ResultHook = "r",
                    StopHook = "e",
                    TimeoutMilliseconds = 100f,
                },
            };

            var hooks = new XSkillScriptHooks(skill, (name, args) =>
            {
                calls.Add(name);
                return null;
            });

            hooks.Begin();
            hooks.Update(0.1f);
            hooks.Result(0, 10f);
            hooks.End();

            Check("脚本钩子顺序", calls.Count == 4 && calls[0] == "s" && calls[1] == "u" &&
                                   calls[2] == "r" && calls[3] == "e", string.Join(",", calls.ToArray()));
            Check("脚本计数", hooks.StartCount == 1 && hooks.UpdateCount == 1 &&
                             hooks.ResultCount == 1 && hooks.StopCount == 1);

            hooks.Update(0.1f);
            Check("End 后不再回调", hooks.UpdateCount == 1);

            var broken = new XSkillScriptHooks(skill, (name, args) => { throw new Exception("脚本异常"); });
            broken.Begin();
            Check("脚本异常降级", broken.Errors == 1);

            var slowSkill = new XSkillData
            {
                Id = 701,
                Script = new XScriptData { TimeoutMilliseconds = 1f },
            };
            var slow = new XSkillScriptHooks(slowSkill, (name, args) =>
            {
                System.Threading.Thread.Sleep(10);
                return null;
            });
            slow.Begin();
            Check("脚本超时告警", slow.TimeoutCount == 1, slow.TimeoutCount.ToString());
        }

        private static void TestResourcePreload()
        {
            var skill = new XSkillData { Id = 800 };
            var segment = new XSkillSegment();
            segment.Events.Add(new XSkillTimelineEvent
            {
                Type = XSkillEventType.Fx,
                Payload = new XFxData { Fx = "Fx/A" },
            });
            segment.Events.Add(new XSkillTimelineEvent
            {
                Type = XSkillEventType.Warning,
                Payload = new XWarningData { Fx = "Fx/W" },
            });
            segment.Events.Add(new XSkillTimelineEvent
            {
                Type = XSkillEventType.Result,
                Payload = new XResultData
                {
                    LongAttackData = new XLongAttackResultData
                    {
                        Prefab = "Bullet/P",
                        HitGround_Fx = "Fx/H",
                        End_Fx = "Fx/E",
                    },
                },
            });
            skill.Segments.Add(segment);
            skill.PreLoadSkillRes.Add("Extra/X");
            skill.PreLoadSkillRes.Add("Fx/A"); // 去重

            List<string> keys = XSkillResourcePreloader.CollectKeys(skill);
            Check("资源键收集去重", keys.Count == 6, keys.Count + ":" + string.Join(",", keys.ToArray()));

            XSkillResourceReport report = XSkillResourcePreloader.Preload(skill, key => key != "Fx/W");
            Check("预加载请求数", report.RequestedCount == 6, report.RequestedCount.ToString());
            Check("预加载命中", report.LoadedCount == 5, report.LoadedCount.ToString());
            Check("预加载缺失", report.MissingCount == 1 && report.Missing[0] == "Fx/W");
            Check("缺失不阻塞", !report.Blocking);

            string script = XSkillScriptGenerator.Generate(skill);
            Check("脚本生成器", script.Contains("XSkillScript_800") && script.Contains("Start(") &&
                               script.Contains("Stop("));
        }

        private static void TestBuffIcons()
        {
            if (!Application.isPlaying)
            {
                Check("Buff 图标（需 Play 模式）", true);
                return;
            }

            XBattleFeedbackUI ui = XBattleFeedbackUI.Create();
            try
            {
                var buffs = new List<XBuffData>
                {
                    new XBuffData { Id = 900, Name = "强化", Icon = "强化", Duration = 5f },
                    new XBuffData { Id = 901, Name = "破甲", Icon = "破甲", Duration = 5f, IsDebuff = true },
                };
                ui.SetBuffs(buffs, new List<int> { 2, 1 });
                Check("Buff 图标数量", ui.BuffIconCount == 2, ui.BuffIconCount.ToString());
                Check("Buff 图标文案", ui.LastBuffLabel == "破甲", ui.LastBuffLabel);

                ui.SetBuffs(new List<XBuffData>());
                Check("Buff 图标清理", ui.BuffIconCount == 0, ui.BuffIconCount.ToString());
            }
            finally
            {
                ui.Dispose();
            }
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XCombatEntity NewEntity(int id, float hp)
        {
            var entity = new XCombatEntity(id, "Test" + id, id % 2 == 0 ? 1 : 2);
            entity.SetBaseAttribute(AttributeType.MaxHP, hp);
            entity.SetBaseAttribute(AttributeType.PhysicalAttack, 10f);
            entity.ResetHp();
            return entity;
        }

        private static void Check(string name, bool condition, string detail = null)
        {
            if (condition)
            {
                _passed++;
                return;
            }

            _failed++;
            XDebug.singleton.AddWarningLog("[P9-4.12] FAIL: " + name + (detail != null ? " (" + detail + ")" : string.Empty));
        }
    }
}
