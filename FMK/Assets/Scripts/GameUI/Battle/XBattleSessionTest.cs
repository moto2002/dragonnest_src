using System.Collections.Generic;
using System.Text;
using NewFramework.Content;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// P4-1：BattleSession 装配自测（编辑态可跑）。
    /// 验证会话输入（编成/家族/成长/数值）→ 输出（实体/反应/上下文/敌人脑/表现器）的装配语义，
    /// 含精英数值档位、生成摆位、初始仇恨与脑构建回退。
    /// 调用：GameUI.Battle.XBattleSessionTest.RunAll()
    /// </summary>
    public static class XBattleSessionTest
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

            var garbage = new List<GameObject>();
            try
            {
                RunAssembly(garbage);
                RunBrains(garbage);
            }
            finally
            {
                foreach (GameObject go in garbage)
                {
                    if (go != null) Object.DestroyImmediate(go);
                }
                NewFramework.AI.XBehaviorTreeScheduler.singleton.Shutdown();
                BehaviorDesigner.Runtime.BehaviorManager mgr = Object.FindObjectOfType<BehaviorDesigner.Runtime.BehaviorManager>();
                if (mgr != null) Object.DestroyImmediate(mgr.gameObject);
            }

            string result = "[P4-1] BattleSession 测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  场景 A：实体装配（假家族，无技能 → 不建脑）
        // ============================================================

        private static void RunAssembly(List<GameObject> garbage)
        {
            var famA = new XEnemyFamilyDef { FamilyKey = "sessfamA" };
            var famB = new XEnemyFamilyDef { FamilyKey = "sessfamB", Elite = true };
            var families = new List<XEnemyFamilyDef> { famA, famB };

            Transform t0 = NewTarget(garbage, "SessTarget0");
            Transform t1 = NewTarget(garbage, "SessTarget1");
            Transform[] targets = { t0, t1 };

            var input = new XBattleSession.Input
            {
                EnemyCount = 2,
                Families = families,
                EnemySlot = i => new XBattleActorView { SlotIndex = i, FamilyIdx = i },
                EnemyTarget = i => targets[i],
                PlayerLevel = null,
                EnemyLevelRatio = null,
                ConfigurePlayer = null,
                BuffTable = null,
                PlayerBuffId = 9001,
                FallbackPlayerHp = 1000,
                FallbackPlayerAttack = 34,
                StaggerDuration = 0.25f,
                KnockbackDistance = 0.2f,
                EnemyHpBase = 100,
                EnemyHpMultiplier = 6f,
                EnemyAttackBase = 10f,
                EnemySuperArmor = 40,
                EnemySuperArmorRecovery = 10f,
                BrokenBuffId = 9002,
                PlayerSpawn = new Vector3(0f, 0f, -6f),
                PlayerForward = Vector3.forward,
            };

            var session = new XBattleSession(input);

            // 玩家
            Check(session.Player != null, "玩家实体创建");
            Check(session.System != null, "战斗系统创建");
            Check(session.PlayerBuffs == null, "空 Buff 表不挂运行时");
            Check(session.Player.Context != null, "玩家上下文挂载");
            Check(Mathf.Approximately(session.Player.Attributes.GetFinal(NewFramework.Combat.AttributeType.MaxHP), 1000f),
                  "白板数值走 FallbackPlayerHp");

            // 敌人（槽位 1 为精英：血量 ×3）
            Check(session.Enemies != null && session.Enemies.Length == 2, "敌人实体数量=2");
            float hp0 = session.Enemies[0].Attributes.GetFinal(NewFramework.Combat.AttributeType.MaxHP);
            float hp1 = session.Enemies[1].Attributes.GetFinal(NewFramework.Combat.AttributeType.MaxHP);
            Check(Mathf.Approximately(hp0, 600f), "普通敌人血量=base×6");
            Check(Mathf.Approximately(hp1, 1800f), "精英敌人血量=base×6×3");
            Check(Mathf.Approximately(session.Enemies[1].Attributes.GetFinal(NewFramework.Combat.AttributeType.PhysicalAttack), 25f),
                  "精英敌人攻击=base×2.5");

            // 摆位：敌人生成在玩家前方（z 大于玩家）
            Check(session.Enemies[0].Position.z > session.Player.Position.z, "敌人生成在玩家前方");

            // 上下文/反应
            Check(session.EnemyContexts[0] != null && session.EnemyContexts[0].SuperArmor != null
                  && session.EnemyContexts[0].Enmity != null, "敌人上下文（超甲/仇恨）");
            Check(session.Reactions[0] != null && session.PlayerReaction != null, "受击反应装配");
            Check(session.EnemyContexts[1].SuperArmor.Current == 40f, "超甲上限输入生效");

            // 无技能家族 → 不建脑
            Check(session.Brains == null && !session.BrainEnabled, "无技能家族不建脑");

            // 场景目标 x/z 被校准到实体位置
            Check(Mathf.Approximately(t0.position.x, session.Enemies[0].Position.x), "目标节点 x 校准");
            Check(Mathf.Approximately(t0.position.z, session.Enemies[0].Position.z), "目标节点 z 校准");
        }

        // ============================================================
        //  场景 B：脑构建（真实家族 goblin → 默认树 + 初始仇恨）
        // ============================================================

        private static void RunBrains(List<GameObject> garbage)
        {
            Transform t0 = NewTarget(garbage, "SessBrainTarget0");
            Transform[] targets = { t0 };

            var input = new XBattleSession.Input
            {
                EnemyCount = 1,
                Families = XBattleDefLibrary.EnemyFamilies,
                EnemySlot = i => new XBattleActorView { SlotIndex = i, FamilyIdx = 0 },
                EnemyTarget = i => targets[i],
                FallbackPlayerHp = 1000,
                FallbackPlayerAttack = 34,
                StaggerDuration = 0.25f,
                KnockbackDistance = 0.2f,
                EnemyHpBase = 100,
                EnemyHpMultiplier = 6f,
                EnemyAttackBase = 10f,
                EnemySuperArmor = 40,
                EnemySuperArmorRecovery = 10f,
                BrokenBuffId = 9002,
                PlayerSpawn = new Vector3(0f, 0f, -6f),
                PlayerForward = Vector3.forward,
                EnemyPhaseAnim = (idx, clip) => { },
                TrackFx = (idx, kind, tick) => { },
                CollectEnemyMob = (idx, go) => { },
                EnemyCastStarted = (idx, entry) => { },
            };

            var session = new XBattleSession(input);

            Check(session.Brains != null && session.Brains.Length == 1 && session.Brains[0] != null, "真实家族构建敌人脑");
            Check(session.Director != null && session.BrainEnabled, "群体调度启用");
            Check(session.CastPresentations != null && session.CastPresentations[0] != null, "施放表现器装配");
            Check(session.EnemyContexts[0].Enmity.CurrentTarget == session.Player, "初始仇恨指向玩家");
            Check(session.Brains[0].Behavior != null, "敌人脑行为树就绪（默认树）");
        }

        private static Transform NewTarget(List<GameObject> garbage, string name)
        {
            var go = new GameObject(name);
            garbage.Add(go);
            return go.transform;
        }
    }
}
