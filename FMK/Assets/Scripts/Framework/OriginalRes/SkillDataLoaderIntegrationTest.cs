using System.Collections.Generic;
using UnityEngine;
using NewFramework.Combat;
using NewFramework.Combat.Presentation;
using NewFramework.Core;
using NewFramework.Table.Config;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P9-4.84 SkillDataLoader 集成测试（真实 skillpackage → 技能库编译 → 运行时 → 判定 sink / 技能控制器）。
    /// 与单元测试的区别：这里验证跨模块链路，而不是单点解析结果。
    /// 调用：NewFramework.OriginalRes.SkillDataLoaderIntegrationTest.RunAll()
    /// </summary>
    public static class SkillDataLoaderIntegrationTest
    {
        private const float Dt = 0.02f;

        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestCompiledPipeline();
            TestRuntimeResultPipeline();
            TestControllerCastRules();
            TestMobAndManipulationPipeline();
            TestQteChainController();
            TestForcedLoadPath();
            TestMoveTypeController();
            TestLogicalRemainingCompiled();
            TestCastRangeLowerAndCombinedOnly();
            TestNotSelectedUntargetable();

            bool ok = _pass == _total;
            string summary = "[P9-4.84] SkillDataLoader 集成测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.84] 失败: " + _failures[i]);
            return summary;
        }

        /// <summary>真实脚本 → SkillLibrary 编译结果：段事件/脚本钩子/蓄力曲线/组合阶段/投射物。</summary>
        private static void TestCompiledPipeline()
        {
            SkillLibrary.Init();

            SkillEntry shou;
            Check(SkillLibrary.TryGet("player_cleric_attack_chongjizhishou", out shou) && shou.Data != null,
                  "编译链路：冲击只手可编译");
            if (shou != null && shou.Data != null)
            {
                Check(shou.Data.Type == XSkillType.Arts, "编译链路：冲击之手类型 Arts");
                Check(shou.Data.Script != null && shou.Data.Script.ResultHook == "CallBomber",
                      "编译链路：脚本钩子 Result=CallBomber");

                XResultData result = FindResult(shou.Data);
                Check(result != null && Mathf.Abs(result.At - 0.9333f) < 0.01f
                      && Mathf.Abs(result.Range - 3f) < 0.01f
                      && Mathf.Abs(result.Scope - 360f) < 0.01f,
                      "编译链路：Result 事件 At≈0.933 / Range=3 / Scope=360");
                Check(shou.Data.Charge != null && shou.Data.Charge.Count == 1
                      && shou.Data.Charge[0].Using_Curve
                      && Mathf.Abs(shou.Data.Charge[0].End - 2.966f) < 0.05f,
                      "编译链路：Charge 按曲线时长换算 End≈2.966");
            }

            SkillEntry huoqiu;
            Check(SkillLibrary.TryGet("player_sorceress_attack_huoqiu", out huoqiu) && huoqiu.Data != null,
                  "编译链路：火球术可编译");
            if (huoqiu != null && huoqiu.Data != null)
            {
                Check(huoqiu.Data.Type == XSkillType.Combined, "编译链路：火球术为组合技");
                Check(huoqiu.Data.Combined != null && huoqiu.Data.Combined.Count == 3,
                      "编译链路：火球术 3 个阶段");
            }

            SkillEntry ball;
            Check(SkillLibrary.TryGet("player_academic_attack_aiqingbingdu", out ball) && ball.Data != null,
                  "编译链路：无敌球可编译");
            if (ball != null && ball.Data != null)
            {
                XResultData proj = FindResult(ball.Data);
                Check(proj != null && proj.LongAttackData != null
                      && !string.IsNullOrEmpty(proj.LongAttackData.Prefab),
                      "编译链路：无敌球 Result 带投射物 Prefab");
            }

            // 多方向攻击：弓手普攻链 MultipleAttackSupported 进入编译数据（运行时方向分支前置条件）
            SkillEntry archer;
            if (SkillLibrary.TryGet("player_archer_attack", out archer) && archer.Data != null)
            {
                Check(archer.Data.MultipleAttackSupported,
                      "编译链路：弓手普攻 Data.MultipleAttackSupported=true");
            }
            else
            {
                Check(false, "编译链路：弓手普攻未编译");
            }
        }

        /// <summary>真实技能 → 运行时 → XResultSkillSink → 战斗系统：命中并扣血。</summary>
        private static void TestRuntimeResultPipeline()
        {
            SkillEntry entry;
            if (!SkillLibrary.TryGet("player_cleric_attack_chongjizhishou", out entry) || entry.Data == null)
            {
                Check(false, "运行时链路：冲击之手未编译");
                return;
            }

            XCombatSystem system = NewSystem();
            XCombatEntity attacker = NewEntity(0, 0, 1000f, Vector3.zero);
            var target = NewEntity(1, 1, 1000f, new Vector3(0f, 0f, 2f));
            var targets = new List<XCombatEntity> { target };

            var sink = new XResultSkillSink(attacker, system,
                () => targets,
                () => attacker.Position,
                () => Vector3.forward);
            int hits = 0;
            sink.OnHit += h => hits++;

            var runtime = XSkillRuntimeFactory.Create(entry.Data);
            runtime.Flow.AddEventSink(sink);

            string reason;
            Check(runtime.TryCast(out reason), "运行时链路：真实技能起手成功");
            for (int i = 0; i < 60; i++)
            {
                runtime.Tick(Dt);
                sink.Tick(Dt);
            }

            Check(hits >= 1, "运行时链路：Result 事件经 sink 命中，实际 " + hits);
            Check(target.CurrentHp < 1000f, "运行时链路：目标真实扣血 " + (1000f - target.CurrentHp).ToString("F0"));
        }

        /// <summary>技能控制器：NeedTarget=false 超距可放，NeedTarget=true 超距被拒（真实脚本字段生效）。</summary>
        private static void TestControllerCastRules()
        {
            SkillEntry shou;
            TryGetEntry(out shou, "player_cleric_attack_chongjizhishou");
            if (shou == null)
            {
                Check(false, "控制器链路：冲击之手未编译");
                return;
            }

            var controller = new PlayerSkillController();
            int castEvents = 0;
            controller.OnCast += (slot, castEntry) => castEvents++;
            controller.TargetDistance = 100f;   // 远超射程，NeedTarget=false 不应被距离拦截

            XSkillCastReject reject;
            Check(controller.TryCastExtra(shou, false, out reject),
                  "控制器链路：NeedTarget=false 超距仍可起手，reject=" + reject);
            Check(castEvents == 1, "控制器链路：OnCast 事件已派发");
            Check(controller.ActiveFlow != null
                  && object.ReferenceEquals(controller.ActiveFlow.Data, shou.Data),
                  "控制器链路：活动流程绑定该技能");

            for (int i = 0; i < 160; i++) controller.Tick(Dt);
            Check(controller.ActiveFlow == null, "控制器链路：技能结束后 ActiveFlow 清空");

            XSkillCastReject again;
            Check(!controller.TryCastExtra(shou, false, out again)
                  && again == XSkillCastReject.CoolingDown,
                  "控制器链路：冷却中二次施放被拒，reject=" + again);

            SkillEntry banyue;
            TryGetEntry(out banyue, "player_warrior_attack_banyuezhan");
            if (banyue != null)
            {
                var needTargetController = new PlayerSkillController();
                needTargetController.TargetDistance = 100f;
                XSkillCastReject rejected;
                Check(!needTargetController.TryCastExtra(banyue, false, out rejected)
                      && rejected == XSkillCastReject.OutOfRange,
                      "控制器链路：NeedTarget=true 超距被拒，reject=" + rejected);
            }
            else
            {
                Check(false, "控制器链路：半月斩未编译");
            }
        }

        /// <summary>召唤/位移操控：编译事件 → 运行时 → 表现 sink → 实体与生命周期。</summary>
        private static void TestMobAndManipulationPipeline()
        {
            var attacker = NewEntity(0, 0, 1000f, Vector3.zero);

            // 召唤：学者连珠之塔 Mob At≈0.867 / TemplateID=252（LifewithinSkill=false）
            SkillEntry lianju;
            if (SkillLibrary.TryGet("player_academic_attack_lianjuzhita", out lianju) && lianju.Data != null)
            {
                // P1-5：表现后端注入（空后端=不播放，只统计 Mob/Manipulation 生命周期）
                var sink = new XSkillPresentationSink(attacker, () => null, null, null, null,
                                                      new XSkillPresentationBackends());
                sink.CreateMobVisual = false;

                var runtime = XSkillRuntimeFactory.Create(lianju.Data);
                runtime.Flow.AddEventSink(sink);
                string reason;
                Check(runtime.TryCast(out reason), "Mob 链路：连珠之塔起手");
                for (int i = 0; i < 60; i++)
                {
                    runtime.Tick(Dt);
                    sink.Tick(Dt);
                }

                Check(sink.MobsSpawned == 1 && sink.LastMobTemplate == 252,
                      "Mob 链路：运行时创建召唤物 TemplateID=252，实际 " + sink.LastMobTemplate);
                Check(sink.AliveMobCount == 1, "Mob 链路：召唤物存活");

                sink.OnSkillFinished();
                Check(sink.AliveMobCount == 1, "Mob 链路：LifewithinSkill=false 技能结束仍保留");
                sink.Dispose();
                Check(sink.AliveMobCount == 0, "Mob 链路：Dispose 清理召唤物");
            }
            else
            {
                Check(false, "Mob 链路：连珠之塔未编译");
            }

            // 位移操控：召唤黑洞（_hero 变体强制加载）At=0.5~2.433 推动目标
            SkillEntry hole;
            if (SkillLibrary.TryGetForced("player_sorceress_attack_zhaohuanheidong_hero", out hole)
                && hole.Data != null)
            {
                var target = NewEntity(1, 1, 1000f, new Vector3(0f, 0f, 2f));
                var sink = new XSkillPresentationSink(attacker, () => null, null, () => target, null,
                                                      new XSkillPresentationBackends());
                sink.CreateMobVisual = false;

                var runtime = XSkillRuntimeFactory.Create(hole.Data);
                runtime.Flow.AddEventSink(sink);
                string reason;
                Check(runtime.TryCast(out reason), "Manipulation 链路：黑洞起手");
                for (int i = 0; i < 150; i++)
                {
                    runtime.Tick(Dt);
                    sink.Tick(Dt);
                }

                Check(sink.ManipulationsStarted == 1, "Manipulation 链路：操控事件启动");
                Check(sink.LastManipulation != null
                      && Mathf.Abs(sink.LastManipulation.Data.OffsetZ - 7f) < 0.01f,
                      "Manipulation 链路：OffsetZ=7 已进入运行时");
                Check(target.Position.z > 2.5f,
                      "Manipulation 链路：目标被推动，实际 z=" + target.Position.z.ToString("F2"));
                Check(sink.ActiveManipulationCount == 0, "Manipulation 链路：End 后运行时结束");
            }
            else
            {
                Check(false, "Manipulation 链路：黑洞未编译");
            }
        }

        /// <summary>QTE 掩码接续：技能库查询 → 控制器接续施放。</summary>
        private static void TestQteChainController()
        {
            SkillEntry hanbing;
            if (!SkillLibrary.TryGet("player_academic_attack_hanbingchuoci", out hanbing) || hanbing.Data == null)
            {
                Check(false, "QTE 链路：冰锥刺未编译");
                return;
            }

            SkillEntry pick;
            bool found = SkillLibrary.TryGetCastableAtQTE(5, 1 << 13, out pick, null, hanbing.SkillId);
            Check(found && pick != null && pick.SkillId == "player_academic_attack_yanjiangchuoci",
                  "QTE 链路：冰锥刺 13 位 → 岩浆穿刺");

            var controller = new PlayerSkillController();
            int casts = 0;
            controller.OnCast += (slot, e) => casts++;
            controller.TargetDistance = 1f;

            XSkillCastReject reject;
            Check(controller.TryCastExtra(hanbing, false, out reject),
                  "QTE 链路：冰锥刺起手，reject=" + reject);
            controller.QTEStateMask = 1 << 13;

            if (pick != null)
            {
                Check(controller.TryCastExtra(pick, true, out reject),
                      "QTE 链路：掩码接续岩浆穿刺，reject=" + reject);
                Check(casts == 2, "QTE 链路：两次 OnCast");
                Check(controller.ActiveFlow != null
                      && object.ReferenceEquals(controller.ActiveFlow.Data, pick.Data),
                      "QTE 链路：活动流程切换到接续技能");
            }
        }

        /// <summary>强制加载路径：不在名册的位移脚本也能编译出完整数据。</summary>
        private static void TestForcedLoadPath()
        {
            SkillEntry charge;
            bool ok = SkillLibrary.TryGetForced("player_warrior_charge", out charge);
            Check(ok && charge != null && charge.Data != null,
                  "强制加载：战士冲锋（不在技能名册）可编译");
            Check(charge != null && charge.Data != null
                  && charge.Data.Charge != null && charge.Data.Charge.Count == 1,
                  "强制加载：Charge 数据保留");
        }

        /// <summary>
        /// 移动攻击（原版 Logical.MoveType）：*_run 普攻链施法期间不锁移动；
        /// 普通普攻（战士 A1，Not_Move_End=0.7）仍按 Not_Move 窗口锁移动。
        /// </summary>
        private static void TestMoveTypeController()
        {
            var archer = new PlayerSkillController(2);
            Check(archer.Slots[0] != null && archer.Slots[0].SkillId == "player_archer_attack",
                  "移动攻击：弓手槽 0 为普攻链");

            archer.TargetDistance = 1f;
            string reason;
            Check(archer.TryAttackInput(null, out reason), "移动攻击：弓手普攻起手");
            archer.Tick(0.2f);
            Check(!archer.IsMoveLocked, "移动攻击：弓手普攻 0.2s 不锁移动");

            var warrior = new PlayerSkillController(1);
            warrior.TargetDistance = 1f;
            Check(warrior.TryAttackInput(null, out reason), "移动攻击：战士普攻起手");
            warrior.Tick(0.2f);
            Check(warrior.IsMoveLocked, "移动攻击：战士普攻 0.2s 仍锁移动（Not_Move_End=0.7）");
        }

        /// <summary>剩余 Logical 字段编译链路：QTE_Key / Rotate_Server_Sync（玩家技能；怪物专属字段见单测）。</summary>
        private static void TestLogicalRemainingCompiled()
        {
            SkillLibrary.Init();

            SkillEntry bingjian;
            if (SkillLibrary.TryGet("player_sorceress_attack_bingjianzhu", out bingjian)
                && bingjian != null && bingjian.Data != null && bingjian.Data.Logical != null)
                Check(bingjian.Data.Logical.Rotate_Server_Sync, "编译链路：冰锥刺 Logical.Rotate_Server_Sync=true");
            else
                Check(false, "编译链路：冰锥刺未编译");

            SkillEntry yanjiang;
            if (SkillLibrary.TryGet("player_academic_attack_yanjiangchuoci", out yanjiang)
                && yanjiang != null && yanjiang.Data != null && yanjiang.Data.Logical != null)
                Check(yanjiang.Data.Logical.QTE_Key == 10, "编译链路：学者 yanjiangchuoci Logical.QTE_Key=10");
            else
                Check(false, "编译链路：学者 yanjiangchuoci 未编译");
        }

        /// <summary>
        /// Cast_Range_Lower（施法最小距离）与 ForCombinedOnly（槽位不可直接起手）运行时链路：
        /// 脑电波投射 lower=2 → 距离 1 拒绝 / 距离 3 放行；冲锋（ForCombinedOnly）槽位拒绝、
        /// TryCastExtra（QTE 接续/系统路径）放行；战士 6 槽不含 ForCombinedOnly 条目。
        /// </summary>
        private static void TestCastRangeLowerAndCombinedOnly()
        {
            SkillLibrary.Init();

            // Cast_Range_Lower：目标过近拒绝（区间 [2, 9.5]）
            SkillEntry naodian;
            if (!SkillLibrary.TryGet("player_academic_attack_naodianbotoushe", out naodian)
                && !SkillLibrary.TryGetForced("player_academic_attack_naodianbotoushe", out naodian))
            {
                Check(false, "施法下限：脑电波投射加载失败");
                return;
            }

            var nearCtrl = new PlayerSkillController(5);
            nearCtrl.TargetDistance = 1f;
            XSkillCastReject reject;
            bool nearOk = nearCtrl.TryCastExtra(naodian, false, out reject);
            Check(!nearOk && reject == XSkillCastReject.OutOfRange,
                  "施法下限：距离 1 < Lower=2 拒绝 OutOfRange，实际 " + reject);

            var farCtrl = new PlayerSkillController(5);
            farCtrl.TargetDistance = 3f;
            Check(farCtrl.TryCastExtra(naodian, false, out reject),
                  "施法下限：距离 3 在 [2, 9.5] 内放行");
            if (farCtrl.ActiveRuntime != null) farCtrl.ActiveRuntime.Cancel(false);

            // ForCombinedOnly：冲锋槽位拒绝、接续路径放行
            SkillEntry charge;
            if (!SkillLibrary.TryGetForced("player_warrior_charge", out charge) || charge.Data == null)
            {
                Check(false, "ForCombinedOnly：冲锋加载失败");
                return;
            }

            var slotCtrl = new PlayerSkillController(1);
            slotCtrl.Slots[5] = charge;
            slotCtrl.TargetDistance = 1f;
            bool slotOk = slotCtrl.TryCastSlot(5, out reject);
            Check(!slotOk && reject == XSkillCastReject.ForCombinedOnly,
                  "ForCombinedOnly：冲锋槽位起手拒绝，实际 " + reject);

            var extraCtrl = new PlayerSkillController(1);
            extraCtrl.TargetDistance = 1f;
            Check(extraCtrl.TryCastExtra(charge, false, out reject),
                  "ForCombinedOnly：冲锋经接续/系统路径放行");
            if (extraCtrl.ActiveRuntime != null) extraCtrl.ActiveRuntime.Cancel(false);

            // 槽位填充：战士 6 槽不含 ForCombinedOnly 条目
            var slots = SkillLibrary.GetSlots(1);
            bool anyCombined = false;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null && slots[i].Raw != null && slots[i].Raw.forCombinedOnly) anyCombined = true;
            Check(!anyCombined, "ForCombinedOnly：战士 6 槽不含组合链子段");
        }

        /// <summary>
        /// 原版 Not_Selected（潜地窗口）运行时链路：真实数据沙鲨（窗口 1.77~4.27s）→
        /// Logical.IsNotSelected 挂到 XCombatEntity.IsUntargetable → XHitDetector 判定过滤。
        /// </summary>
        private static void TestNotSelectedUntargetable()
        {
            var raw = SkillDataLoader.Load("monster_troll_sandshark");
            if (raw == null)
            {
                Check(false, "Not_Selected：沙鲨加载失败");
                return;
            }

            var logical = new XSkillLogicalData
            {
                Not_Selected_At = raw.notSelectedAt,
                Not_Selected_End = raw.notSelectedEnd,
            };
            float castTime = 0f;
            var burrow = NewEntity(101, 1, 1000f, new Vector3(0f, 0f, 2f));
            burrow.IsUntargetable = () => logical.IsNotSelected(castTime);

            var query = new XHitQuery
            {
                Origin = Vector3.zero,
                Forward = Vector3.forward,
                Radius = 5f,
                Shape = XHitShape.Circle,
            };
            var results = new List<XCombatEntity>();

            castTime = 2f;
            XHitDetector.Overlap(query, new List<XCombatEntity> { burrow }, results);
            Check(results.Count == 0, "Not_Selected：沙鲨施法 2s（窗口 1.77~4.27）判定过滤");

            castTime = 5f;
            XHitDetector.Overlap(query, new List<XCombatEntity> { burrow }, results);
            Check(results.Count == 1, "Not_Selected：施法 5s 出土恢复可选定");
        }

        private static void TryGetEntry(out SkillEntry entry, string skillId)
        {
            SkillLibrary.TryGet(skillId, out entry);
        }

        private static XResultData FindResult(XSkillData data)
        {
            if (data == null) return null;
            for (int s = 0; s < data.Segments.Count; s++)
            {
                var events = data.Segments[s].Events;
                for (int e = 0; e < events.Count; e++)
                {
                    if (events[e].Type != XSkillEventType.Result) continue;
                    var result = events[e].Payload as XResultData;
                    if (result != null) return result;
                }
            }
            return null;
        }

        private static XCombatEntity NewEntity(int id, int team, float maxHp, Vector3 position)
        {
            var entity = new XCombatEntity(id, "E" + id, team)
            {
                Position = position,
                Radius = 0.5f,
            };
            entity.SetBaseAttribute(AttributeType.MaxHP, maxHp);
            entity.SetBaseAttribute(AttributeType.PhysicalAttack, 100f);
            entity.ResetHp();
            return entity;
        }

        private static XCombatSystem NewSystem()
        {
            var calc = new DamageCalculator { Random01 = () => 1f };
            calc.SetLevelParam(new CombatParamTable.RowData
            {
                PlayerLevel = 1,
                PhysicalDef = 100,
                MagicDef = 100,
            });
            return new XCombatSystem(calc);
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.84] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.84] FAIL " + label);
            }
        }
    }
}
