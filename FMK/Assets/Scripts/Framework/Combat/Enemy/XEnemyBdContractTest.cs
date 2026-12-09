using System.Collections.Generic;
using System.Text;
using NewFramework.AI;
using NewFramework.Core;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// P1/P5：BD 适配层契约自测（编辑态即可跑，不依赖 BehaviorManager）。
    /// 用与默认行为树等价的决策序列驱动 XDungeonEnemyAgent，验证执行层语义与旧 XEnemyBrain 一致。
    /// 调用：NewFramework.Combat.XEnemyBdContractTest.RunAll()
    /// </summary>
    public static class XEnemyBdContractTest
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

            TestAlertChase();
            TestMoveToSlot();
            TestMoveArrivalNoOvershoot();
            TestSpawnEngage();
            TestCloseBeforeCast();
            TestCastAndCooldown();
            TestStaggerInterrupts();
            TestDeadAndRespawn();
            TestRangedRetreat();
            TestCastRangeUpperAndScope();
            TestHitForwarded();
            TestGroupDirector();

            string result = "[S8-AI] BD 适配层测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  等价决策（与 XEnemyBehaviorFactory.BuildDefault 同序）
        // ============================================================

        private static void Decide(XDungeonEnemyAgent a)
        {
            if (a.IsDead) { a.Stop(); return; }
            if (a.IsStaggered) { a.ReleaseToken(); a.Stop(); return; }
            if (a.ExternalBusy) { a.Stop(); return; }
            if (a.IsCasting) { a.Stop(); return; }
            if (!a.HasTarget) { a.Stop(); return; }
            if (a.CanDetect) { a.EnterAlert(); return; }
            if (a.AlertReady) { a.EnterChase(); return; }
            if (a.LosingTarget) { a.Stop(); return; }
            if (a.State != XAIBrainState.Chase) { a.Stop(); return; }

            // 与默认树一致：先后撤/接近到交战距离，再考虑出手
            if (a.NeedsRetreat) { a.Retreat(); return; }
            if (a.ShouldMove) { a.MoveToSlot(); return; }
            if (a.HasToken && a.GapReady && a.HasUsableSkill) { if (a.TryCastBest()) return; }
            if (!a.HasToken && a.GapReady && a.HasUsableSkill) { a.RequestToken(); return; }
            a.Stop();
        }

        private static void Step(XDungeonEnemyAgent a, float dt, XCombatEntity target,
                                 bool staggered = false, bool busy = false)
        {
            a.PreTick(dt, target, staggered, busy);
            Decide(a);
        }

        // ============================================================
        //  用例
        // ============================================================

        private static void TestAlertChase()
        {
            var env = NewEnv(2.5f, 1f, new Vector3(0f, 0f, 3f));
            try
            {
                Step(env.Agent, 0.1f, env.Target);
                Check(env.Agent.State == XAIBrainState.Alert, "初始发现 → Alert");
                Step(env.Agent, 0.2f, env.Target);
                Check(env.Agent.State == XAIBrainState.Alert, "AlertDelay 未到保持 Alert");
                Step(env.Agent, 0.2f, env.Target);
                Check(env.Agent.State == XAIBrainState.Chase, "AlertDelay 到 → Chase");
            }
            finally { env.Dispose(); }
        }

        private static void TestMoveToSlot()
        {
            var env = NewEnv(2.5f, 1f, new Vector3(0f, 0f, 4f));
            try
            {
                Step(env.Agent, 0.1f, env.Target);
                Step(env.Agent, 0.4f, env.Target);
                Check(env.Agent.State == XAIBrainState.Chase, "远距离进入 Chase");
                Step(env.Agent, 0.05f, env.Target); // 进入 Chase 后的下一帧才做追击决策
                Check(env.Agent.MoveRequested, "超出停走半径 → 移动");
                Check(env.Agent.MoveDir.z > 0.9f, "移动方向朝目标 +Z");
                Check(env.Agent.FaceRequested, "面向目标");
            }
            finally { env.Dispose(); }
        }

        /// <summary>追击收敛：走向玩家并停在期望交战距离，且不会越过目标点来回抖动。</summary>
        private static void TestMoveArrivalNoOvershoot()
        {
            // 技能射程设很小 → 不会因"可用技能"提前请求令牌停住，专测移动收敛
            var env = NewEnv(0.1f, 1f, new Vector3(0f, 0f, 5f));
            try
            {
                float dt = 1f / 60f;
                for (int i = 0; i < 300; i++)
                {
                    Step(env.Agent, dt, env.Target);
                    if (env.Agent.MoveRequested)
                        env.Self.Position = env.Self.Position + env.Agent.MoveDir * (env.Agent.MoveSpeed * dt);
                }

                float d = Vector3.Distance(env.Self.Position, env.Target.Position);
                Check(d > 2.3f && d < 2.8f, "收敛到期望交战距离(≈2.5m)，实际=" + d.ToString("F2"));
                Check(!env.Agent.MoveRequested, "抵达后停止移动，无到点抖动");
            }
            finally { env.Dispose(); }
        }

        /// <summary>刷出即交战：初始距离在警戒半径外也能直接进入追击。</summary>
        private static void TestSpawnEngage()
        {
            // 10m > DetectRadius(8m)：旧逻辑在 Idle 下永远不会发现玩家
            var env = NewEnv(2.5f, 1f, new Vector3(0f, 0f, 10f));
            try
            {
                env.Agent.Respawn();
                Check(env.Agent.State == XAIBrainState.Idle, "Respawn 回 Idle");
                env.Agent.Engage();
                Check(env.Agent.State == XAIBrainState.Chase, "Engage 直接进入 Chase");
                Step(env.Agent, 0.05f, env.Target);
                Check(env.Agent.MoveRequested, "警戒圈外也会追击玩家");
            }
            finally { env.Dispose(); }
        }

        /// <summary>先接近再出手：远处即使"长射程技能可用"也应先走位，而不是站着申请令牌/施法。</summary>
        private static void TestCloseBeforeCast()
        {
            // 判定距离 1m、CastRangeUpper 50m → 12m 外 HasUsableSkill 仍为真
            var env = NewEnv(new Vector3(0f, 0f, 12f), EnemyBrainConfig.Default,
                             XEnemySkillKind.Melee, 1f, 1f, 50f, 0f);
            try
            {
                // 12m > DetectRadius(8m)：模拟刷出即交战
                env.Agent.Engage();
                Step(env.Agent, 0.1f, env.Target);
                Check(env.Agent.State == XAIBrainState.Chase, "远距离进入 Chase");
                Check(env.Agent.HasUsableSkill, "长射程技能在远处即可用");
                Check(env.Agent.ShouldMove, "超出交战距离应先接近");
                Step(env.Agent, 0.05f, env.Target);
                Check(env.Agent.MoveRequested, "优先产生移动意图");
                Check(!env.Agent.AttackRequested, "不会在远处申请出手令牌");
                Check(env.Agent.State == XAIBrainState.Chase, "不会在远处进入施法");
            }
            finally { env.Dispose(); }
        }

        private static void TestCastAndCooldown()
        {
            var cfg = EnemyBrainConfig.Default;
            cfg.MinAttackGap = 1f; // 拉大出手间隔，便于区分"施法刚结束"和"间隔已就绪"
            var env = NewEnv(new Vector3(0f, 0f, 2f), cfg, XEnemySkillKind.Melee, 2.5f, 1f);
            try
            {
                Step(env.Agent, 0.1f, env.Target);
                Step(env.Agent, 0.4f, env.Target);
                Check(env.Agent.State == XAIBrainState.Chase, "进入 Chase");

                Step(env.Agent, 0.05f, env.Target);
                Check(env.Agent.AttackRequested, "无令牌时申请出手");

                env.Agent.SetAttackToken(true);
                int castCount = 0;
                env.Agent.OnCastStarted += (a, e) => castCount++;
                Step(env.Agent, 0.05f, env.Target);
                Check(env.Agent.State == XAIBrainState.Cast, "有令牌+可用技能 → Cast");
                Check(env.Agent.CurrentSkill != null, "记录当前技能");
                Check(castCount == 1, "OnCastStarted 一次");

                // 施法自然结束 → Chase（只 PreTick，模拟群体层在下一帧回收令牌）
                for (int i = 0; i < 30 && env.Agent.State == XAIBrainState.Cast; i++)
                    env.Agent.PreTick(0.05f, env.Target, false, false);
                Check(env.Agent.State == XAIBrainState.Chase, "施法结束回 Chase");
                env.Agent.ReleaseToken(); // 模拟群体层回收
                Check(!env.Agent.GapReady, "刚出手后间隔未就绪");

                // 间隔与冷却都就绪后重新申请令牌
                for (int i = 0; i < 60 && !(env.Agent.GapReady && env.Agent.HasUsableSkill); i++)
                    env.Agent.PreTick(0.05f, env.Target, false, false);
                Step(env.Agent, 0.01f, env.Target);
                Check(env.Agent.AttackRequested, "间隔/冷却就绪后重新申请令牌");
            }
            finally { env.Dispose(); }
        }

        private static void TestStaggerInterrupts()
        {
            var env = NewEnv(2.5f, 1f, new Vector3(0f, 0f, 2f));
            try
            {
                Step(env.Agent, 0.1f, env.Target);
                Step(env.Agent, 0.4f, env.Target);
                env.Agent.SetAttackToken(true);
                Step(env.Agent, 0.05f, env.Target);
                Check(env.Agent.State == XAIBrainState.Cast, "先进入 Cast");

                Step(env.Agent, 0.05f, env.Target, staggered: true);
                Check(env.Agent.State == XAIBrainState.Stagger, "硬直 → Stagger");
                Check(!env.Agent.HasToken, "硬直释放令牌");

                Step(env.Agent, 0.05f, env.Target);
                Check(env.Agent.State == XAIBrainState.Chase, "硬直结束回 Chase");
            }
            finally { env.Dispose(); }
        }

        private static void TestDeadAndRespawn()
        {
            var env = NewEnv(2.5f, 1f, new Vector3(0f, 0f, 2f));
            try
            {
                Step(env.Agent, 0.1f, env.Target);
                env.Self.ApplyDamage(99999f);
                Step(env.Agent, 0.1f, env.Target);
                Check(env.Agent.State == XAIBrainState.Dead, "实体死亡 → Dead");
                Check(!env.Agent.MoveRequested && !env.Agent.FaceRequested, "Dead 后无意图");

                env.Self.ResetHp();
                env.Agent.Respawn();
                Check(env.Agent.State == XAIBrainState.Idle, "Respawn → Idle");
                Step(env.Agent, 0.1f, env.Target);
                Step(env.Agent, 0.4f, env.Target);
                Check(env.Agent.State == XAIBrainState.Chase, "复活后可重新追击");
            }
            finally { env.Dispose(); }
        }

        private static void TestRangedRetreat()
        {
            var cfg = EnemyBrainConfig.Default;
            cfg.MinCastRange = 3f;
            cfg.PreferredRange = 7f;
            var env = NewEnv(new Vector3(0f, 0f, 2f), cfg, XEnemySkillKind.Ranged);
            try
            {
                Step(env.Agent, 0.1f, env.Target);
                Step(env.Agent, 0.4f, env.Target);
                Step(env.Agent, 0.05f, env.Target); // 进入 Chase 后的下一帧才做追击决策
                Check(env.Agent.NeedsRetreat, "远程近身需要后撤");
                Check(env.Agent.MoveRequested, "产生后撤移动意图");
                Check(env.Agent.MoveDir.z < -0.9f, "后撤方向背离目标");
            }
            finally { env.Dispose(); }
        }

        private static void TestCastRangeUpperAndScope()
        {
            // Cast_Range_Upper 优先：判定距离 1m，但出手上限 5m → 2m 可起手（已在交战距离内）
            var env = NewEnv(new Vector3(0f, 0f, 2f), EnemyBrainConfig.Default,
                             XEnemySkillKind.Melee, 1f, 1f, 5f, 0f);
            try
            {
                Step(env.Agent, 0.1f, env.Target);
                Step(env.Agent, 0.4f, env.Target);
                Step(env.Agent, 0.05f, env.Target);
                Check(!env.Agent.ShouldMove, "CastRangeUpper：已进入交战距离无需走位");
                Check(env.Agent.HasUsableSkill, "CastRangeUpper：远于判定距离仍可起手");
                env.Agent.SetAttackToken(true);
                Step(env.Agent, 0.05f, env.Target);
                Check(env.Agent.State == XAIBrainState.Cast, "CastRangeUpper：成功进入施法");
            }
            finally { env.Dispose(); }

            // Cast_Scope=90：目标在侧面 → 不在扇区，不可起手（2m 已在交战距离内）
            var env2 = NewEnv(new Vector3(2f, 0f, 0f), EnemyBrainConfig.Default,
                              XEnemySkillKind.Melee, 3f, 1f, 0f, 90f);
            try
            {
                Step(env2.Agent, 0.1f, env2.Target);
                Step(env2.Agent, 0.4f, env2.Target);
                Step(env2.Agent, 0.05f, env2.Target);
                Check(!env2.Agent.HasUsableSkill, "CastScope：背面/侧面不出手");
            }
            finally { env2.Dispose(); }
        }

        private static void TestHitForwarded()
        {
            var cfg = EnemyBrainConfig.Default;
            cfg.MinAttackGap = 1f;
            var env = NewEnv(new Vector3(0f, 0f, 2f), cfg, XEnemySkillKind.Melee, 2.5f, 1f);
            try
            {
                Step(env.Agent, 0.1f, env.Target);
                Step(env.Agent, 0.4f, env.Target);
                Step(env.Agent, 0.05f, env.Target);
                env.Agent.SetAttackToken(true);

                int hitCount = 0;
                string hitSkill = null;
                env.Agent.OnHit += (a, e, seg) => { hitCount++; hitSkill = e != null ? e.SkillId : null; };

                Step(env.Agent, 0.05f, env.Target);
                Check(env.Agent.State == XAIBrainState.Cast, "命中转发：先进入 Cast");
                for (int i = 0; i < 30 && env.Agent.State == XAIBrainState.Cast; i++)
                    env.Agent.PreTick(0.05f, env.Target, false, false);

                Check(hitCount > 0, "命中转发：OnHit 至少一次");
                Check(hitSkill == "t_skill", "命中转发：携带技能标识");
            }
            finally { env.Dispose(); }
        }

        private static void TestGroupDirector()
        {
            var director = new XEnemyGroupDirector { MaxConcurrentAttackers = 2, MinStartGap = 0.3f };
            var m1 = new FakeMember(1f);
            var m2 = new FakeMember(2f);
            var m3 = new FakeMember(3f);
            director.Register(m1);
            director.Register(m2);
            director.Register(m3);

            m1.AttackRequested = true;
            m2.AttackRequested = true;
            m3.AttackRequested = true;

            // 首帧只发 1 个（MinStartGap 约束）
            director.Tick(0.5f);
            Check(CountTokens(m1, m2, m3) == 1, "首帧按错峰只发 1 个");

            // 错峰：立即释放并继续申请，未到 MinStartGap 不补发
            if (m1.HasToken) m1.SetAttackToken(false);
            else if (m2.HasToken) m2.SetAttackToken(false);
            else m3.SetAttackToken(false);
            director.Tick(0.1f);
            Check(CountTokens(m1, m2, m3) == 0, "错峰间隔内不补发");

            director.Tick(0.3f);
            Check(CountTokens(m1, m2, m3) == 1, "错峰后补发 1 个");

            // 并发上限：继续推进，最多 2 人持令牌
            director.Tick(0.5f);
            director.Tick(0.5f);
            Check(CountTokens(m1, m2, m3) == 2, "令牌并发上限 2");
            director.Tick(0.5f);
            Check(CountTokens(m1, m2, m3) == 2, "上限后不再多发");

            Vector3 s1 = director.GetSlotOffset(m1);
            Vector3 s2 = director.GetSlotOffset(m2);
            Vector3 s3 = director.GetSlotOffset(m3);
            Check(s1 != s2 && s2 != s3 && s1 != s3, "站位槽互异");

            director.Unregister(m2);
            Check(director.Brains.Count == 2, "注销后成员减少");
        }

        private static int CountTokens(params FakeMember[] members)
        {
            int n = 0;
            for (int i = 0; i < members.Length; i++) if (members[i].HasToken) n++;
            return n;
        }

        // ============================================================
        //  辅助
        // ============================================================

        private sealed class FakeMember : IXAIGroupMember
        {
            public FakeMember(float distance) { DistanceToTarget = distance; }
            public bool IsDead { get; set; }
            public bool IsDeadOrIdle { get; set; }
            public bool IsStaggered { get; set; }
            public bool IsCasting { get; set; }
            public bool HasToken { get; private set; }
            public bool AttackRequested { get; set; }
            public bool IsRanged { get; set; }
            public float PreferredRange { get; set; } = 2.5f;
            public float DistanceToTarget { get; set; }
            public Vector3 SlotOffset { get; set; }

            public void SetAttackToken(bool granted) { HasToken = granted; }
        }

        private sealed class Env
        {
            public GameObject Go;
            public XCombatEntity Self;
            public XCombatEntity Target;
            public XDungeonEnemyAgent Agent;

            public void Dispose()
            {
                if (Go != null) Object.DestroyImmediate(Go);
            }
        }

        private static Env NewEnv(float range, float cooldown, Vector3 targetPos)
        {
            return NewEnv(targetPos, EnemyBrainConfig.Default, XEnemySkillKind.Melee, range, cooldown);
        }

        private static Env NewEnv(Vector3 targetPos, EnemyBrainConfig cfg, XEnemySkillKind kind)
        {
            return NewEnv(targetPos, cfg, kind, 10f, 1f);
        }

        private static Env NewEnv(Vector3 targetPos, EnemyBrainConfig cfg, XEnemySkillKind kind,
                                  float range, float cooldown)
        {
            return NewEnv(targetPos, cfg, kind, range, cooldown, 0f, 0f);
        }

        private static Env NewEnv(Vector3 targetPos, EnemyBrainConfig cfg, XEnemySkillKind kind,
                                  float range, float cooldown, float castRangeUpper, float castScope)
        {
            var self = NewEntity(0, 1, Vector3.zero);
            var target = NewEntity(1, 0, targetPos);
            var go = new GameObject("BdAgentTest");
            var agent = go.AddComponent<XDungeonEnemyAgent>();

            var entry = NewEntry("t_skill", range, cooldown, kind);
            entry.CastRangeUpper = castRangeUpper;
            entry.CastScope = castScope;
            agent.Initialize(self, new[] { entry }, cfg, () => 0.5f);

            return new Env { Go = go, Self = self, Target = target, Agent = agent };
        }

        private static XCombatEntity NewEntity(int id, int team, Vector3 position)
        {
            var entity = new XCombatEntity(id, "Test" + id, team);
            entity.SetBaseAttribute(AttributeType.MaxHP, 1000f);
            entity.SetBaseAttribute(AttributeType.PhysicalAttack, 10f);
            entity.ResetHp();
            entity.Position = position;
            entity.Radius = 0.5f;
            return entity;
        }

        private static XEnemySkillEntry NewEntry(string id, float range, float cooldown, XEnemySkillKind kind)
        {
            var data = new XSkillData
            {
                Name = id,
                Type = XSkillType.Arts,
                Cooldown = cooldown,
            };
            data.Segments.Add(new XSkillSegment
            {
                Command = "ToSkill",
                WindUp = 0.1f,
                Active = 0.08f,
                Recovery = 0.2f,
                DamageRate = 1f,
                Range = range,
            });
            data.Logical = new XSkillLogicalData();

            return new XEnemySkillEntry
            {
                SkillId = id,
                FamilyKey = "test",
                Clip = id,
                Kind = kind,
                Range = range,
                CoolDown = cooldown,
                Weight = 1f,
                DamageRate = 1f,
                Data = data,
            };
        }
    }
}
