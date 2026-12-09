using System;
using System.Collections.Generic;
using NewFramework.Combat;
using NewFramework.Combat.Presentation;
using NewFramework.Content;
using NewFramework.Core;
using NewFramework.Effect;
using NewFramework.OriginalRes;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// 蓄力曲线位移任务（S3，P4-1 从 GameUIFlow 上提）：施法者沿原版 Charge 曲线在 At~End 窗口位移。
    /// 会话负责构造，宿主表现适配器负责逐帧推进。
    /// </summary>
    public sealed class EnemyChargeMove
    {
        public XCombatEntity Self;
        public XChargeData Data;
        public Vector3 StartPos;
        public Vector3 Forward;
        public Vector3 Right;
        public float Elapsed;
    }

    /// <summary>
    /// 副本战斗会话（P4-1 深模块）：输入编成/家族/玩家成长/表现适配器，
    /// 输出战斗实体/反应/上下文/敌人脑/施放表现器。
    ///
    /// 职责边界：
    ///   - 会话：战斗数值装配（玩家/敌人实体、Buff/超甲/仇恨上下文）、敌人脑构建
    ///     （家族技能池 → EnemyBrainConfig → BD 行为树绑定）、敌方施放表现桥接；
    ///   - 宿主（GameUIFlow）：订阅会话输出的战斗事件（死亡/伤害/受击/施放）、驱动每帧
    ///     Tick、副本流转与结算；宿主能力（子阶段动画/表现时间轴/召唤物收集）经适配器注入。
    /// 会话不感知 UI 与场景；战斗数值由输入携带（当前值来自 GameUIFlow 常量，P4-3 再外置）。
    /// </summary>
    public sealed class XBattleSession
    {
        /// <summary>会话输入（P4-1）：编成/家族/成长/数值/表现适配器，一次构建消费。</summary>
        public sealed class Input
        {
            // ---------- 编成 / 家族 ----------
            /// <summary>敌人槽位数量（= 副本目标数）。</summary>
            public int EnemyCount;

            /// <summary>家族表（按家族索引，含精英数值/技能池/行为树绑定）。</summary>
            public IReadOnlyList<XEnemyFamilyDef> Families;

            /// <summary>槽位 → 视图（FamilyIdx 决定家族、装配参照表现状态）。</summary>
            public Func<int, XBattleActorView> EnemySlot;

            /// <summary>槽位 → 场景目标节点（生成点校准 x/z、特效 Follow/位移参照）。</summary>
            public Func<int, Transform> EnemyTarget;

            // ---------- 玩家 ----------
            /// <summary>玩家等级（null = 1）。</summary>
            public Func<int> PlayerLevel;

            /// <summary>敌人数值随玩家等级的缩放系数（null = 1，10 级时为 1 保持原手感）。</summary>
            public Func<float> EnemyLevelRatio;

            /// <summary>玩家成长数值装配（属性/成长表由宿主裁决；null = 默认白板数值）。</summary>
            public Action<XCombatEntity> ConfigurePlayer;

            /// <summary>开局 Buff 表（null = 不挂 Buff）。</summary>
            public XBuffTableProvider BuffTable;

            /// <summary>开局 Buff id。</summary>
            public int PlayerBuffId;

            // ---------- 战斗数值（当前值来自 GameUIFlow 常量，P4-3 外置） ----------
            public int FallbackPlayerHp;
            public int FallbackPlayerAttack;
            public float StaggerDuration;
            public float KnockbackDistance;
            public int EnemyHpBase;
            public float EnemyHpMultiplier;
            public float EnemyAttackBase;
            public int EnemySuperArmor;
            public float EnemySuperArmorRecovery;
            public int BrokenBuffId;

            // ---------- 战场装配 ----------
            /// <summary>玩家出生点（面向决定敌人环形摆位）。</summary>
            public Vector3 PlayerSpawn;
            public Vector3 PlayerForward;

            // ---------- 表现适配器（宿主注入） ----------
            /// <summary>组合技子阶段动画切换（槽位索引，子脚本动画名）。</summary>
            public Action<int, string> EnemyPhaseAnim;

            /// <summary>表现时间轴登记（冲撞位移/操纵/召唤物存活，宿主持有 _fxTimelines）。</summary>
            public Action<int, XBattleFxKind, Func<float, bool>> TrackFx;

            /// <summary>蓄力位移逐帧推进（宿主 TickEnemyChargeMoveOne，返回 false 表示位移结束移除条目）。</summary>
            public Func<EnemyChargeMove, float, bool> TickEnemyChargeMove;

            /// <summary>召唤物占位视觉收集（宿主 _enemyMobs 列表）。</summary>
            public Action<int, GameObject> CollectEnemyMob;

            // ---------- 敌人脑事件（宿主路由） ----------
            public Action<int, XEnemySkillEntry> EnemyCastStarted;
            public Action<int, XEnemySkillEntry> EnemyBrainHit;
            public Action<int, XEnemySkillEntry> EnemyBrainWarning;
        }

        public XCombatSystem System { get; private set; }
        public XCombatEntity Player { get; private set; }
        public XBuffRuntime PlayerBuffs { get; private set; }
        public XHitReaction PlayerReaction { get; private set; }
        public XCombatEntity[] Enemies { get; private set; }
        public XHitReaction[] Reactions { get; private set; }
        public CombatContext[] EnemyContexts { get; private set; }
        public XDungeonEnemyAgent[] Brains { get; private set; }
        public XEnemyGroupDirector Director { get; private set; }
        public bool BrainEnabled { get; private set; }
        public XEnemyCastPresentation[] CastPresentations { get; private set; }

        public XBattleSession(Input input)
        {
            if (input == null) throw new ArgumentNullException("input");
            BuildEntities(input);
            BuildBrains(input);
        }

        // ============================================================
        //  实体装配（原 CreateCombatEntities）
        // ============================================================

        private void BuildEntities(Input input)
        {
            System = new XCombatSystem();

            Player = new XCombatEntity(0, "Player", 0);
            // 玩家站在竞技场中心雕像前、面向 +Z（原版场景中央有雕像，避开出生点）
            Player.Position = input.PlayerSpawn;
            Player.Forward = input.PlayerForward;
            if (input.ConfigurePlayer != null)
            {
                input.ConfigurePlayer(Player);
            }
            else
            {
                Player.SetBaseAttribute(AttributeType.MaxHP, input.FallbackPlayerHp);
                Player.SetBaseAttribute(AttributeType.PhysicalAttack, input.FallbackPlayerAttack);
            }

            // BuffTable → 战斗实体：开局挂载一条表驱动 Buff（当前为 +10% 最大生命 + 减伤）
            PlayerBuffs = input.BuffTable != null ? new XBuffRuntime(Player, input.BuffTable) : null;
            // P2-1：实体持有战斗上下文（与宿主运行时共享同一实例）
            Player.Context = new CombatContext(Player, PlayerBuffs);
            if (PlayerBuffs != null)
            {
                XBuffData buff = input.BuffTable.Create(input.PlayerBuffId, 1);
                if (buff != null && PlayerBuffs.Apply(buff, Player))
                {
                    XDebug.singleton.AddLog("[副本战斗] 表驱动 Buff 生效: ", buff.Name,
                                            "，时长 ", buff.Duration.ToString(), "s，减伤 ",
                                            buff.DamageReduce.ToString("P0"));
                }
            }

            // Buff 减伤在扣血前生效（P9-4.12）
            System.DamageFilter = (attacker, defender, damage) =>
                defender == Player && PlayerBuffs != null
                    ? PlayerBuffs.ModifyIncomingDamage(damage)
                    : damage;

            Player.ResetHp();
            PlayerReaction = new XHitReaction(Player, input.StaggerDuration, input.KnockbackDistance);

            int count = input.EnemyCount;
            Enemies = new XCombatEntity[count];
            Reactions = new XHitReaction[count];
            EnemyContexts = new CombatContext[count];

            // 敌人生成点：原版场景坐标散落在百米外，统一按玩家前方环形摆放（S4）。
            // 直接由公式决定，不依赖场景 Transform 的初始值/Gather 结果。
            Vector3 spawnOrigin = Player.Position;
            Vector3 spawnForward = Player.Forward;
            spawnForward.y = 0f;
            if (spawnForward.sqrMagnitude < 0.0001f) spawnForward = Vector3.forward;
            spawnForward.Normalize();
            Vector3 spawnRight = Vector3.Cross(Vector3.up, spawnForward).normalized;

            for (int i = 0; i < count; i++)
            {
                var enemy = new XCombatEntity(i, "DungeonTarget" + i, 1);
                GameUI.Battle.XBattleActorView slotView = input.EnemySlot != null ? input.EnemySlot(i) : null;
                int familyIdx = slotView != null ? slotView.FamilyIdx : -1;
                bool elite = familyIdx >= 0 && familyIdx < input.Families.Count
                             && input.Families[familyIdx].Elite;
                float eliteMul = elite ? 5f : 1f;
                // 精英血量单独收一档（S7）：攻击仍按 5 倍系数，避免一场出现两只精英时战斗过长
                float eliteHpMul = elite ? 3f : 1f;
                // 敌人数值随玩家等级同比缩放（S3）；10 级时系数为 1，保持原手感
                float levelRatio = input.EnemyLevelRatio != null ? input.EnemyLevelRatio() : 1f;
                enemy.Level = input.PlayerLevel != null ? input.PlayerLevel() : 1;
                enemy.SetBaseAttribute(AttributeType.MaxHP,
                                       input.EnemyHpBase * levelRatio * eliteHpMul * input.EnemyHpMultiplier);
                enemy.SetBaseAttribute(AttributeType.PhysicalAttack,
                                       input.EnemyAttackBase * levelRatio * (eliteMul > 1f ? 2.5f : 1f));
                enemy.ResetHp();

                int ring = i % 3;
                float spawnDist = 3.5f + ring * 1.2f;
                float spawnSide = (i % 2 == 0 ? -1f : 1f) * (0.4f + 0.25f * ring);
                Vector3 spawnPos = spawnOrigin + spawnForward * spawnDist + spawnRight * spawnSide * spawnDist;
                enemy.Position = spawnPos;
                // 场景占位/模型跟随实体位置，供表现层与射线/特效参照
                Transform target = input.EnemyTarget != null ? input.EnemyTarget(i) : null;
                if (target != null)
                {
                    Vector3 tp = target.position;
                    target.position = new Vector3(spawnPos.x, tp.y, spawnPos.z);
                }

                Enemies[i] = enemy;
                Reactions[i] = new XHitReaction(enemy, input.StaggerDuration, input.KnockbackDistance);

                // 超甲/仇恨（P9-4.12）：40 点超甲，1s 恢复 10 点，击破时挂 9002 破甲
                var enemyBuffs = input.BuffTable != null ? new XBuffRuntime(enemy, input.BuffTable) : null;
                var armor = new XSuperArmorRuntime();
                armor.Configure(new XEntityStatisticsEx
                {
                    Id = i,
                    MaxSuperArmor = input.EnemySuperArmor,
                    SuperArmorRecoveryValue = input.EnemySuperArmorRecovery,
                    SuperArmorRecoveryInterval = 1f,
                    SuperArmorBrokenBuffId = input.BrokenBuffId,
                    BrokenDuration = 1.5f,
                    InitEnmity = 10,
                    Fightgroup = 1,
                });
                var enmity = new XEnmityRuntime(10, 1);
                // P2-3：Context 成为唯一持有者
                EnemyContexts[i] = new CombatContext(enemy, enemyBuffs, armor, enmity);
                enemy.Context = EnemyContexts[i];
            }
        }

        // ============================================================
        //  敌人脑装配（原 CreateEnemyBrains）
        // ============================================================

        private void BuildBrains(Input input)
        {
            Brains = null;
            Director = null;
            BrainEnabled = false;
            CastPresentations = null;

            XEnemySkillLibrary.Init();
            if (XEnemySkillLibrary.TotalCount <= 0) return;

            int count = input.EnemyCount;
            var brains = new XDungeonEnemyAgent[count];
            CastPresentations = new XEnemyCastPresentation[count];
            var director = new XEnemyGroupDirector();
            var random = new System.Random(12345);
            int built = 0;

            for (int i = 0; i < count; i++)
            {
                XCombatEntity enemy = Enemies != null && i < Enemies.Length ? Enemies[i] : null;
                if (enemy == null) continue;
                GameUI.Battle.XBattleActorView slotView = input.EnemySlot != null ? input.EnemySlot(i) : null;
                if (slotView == null) continue;
                int famIdx = slotView.FamilyIdx;
                if (famIdx < 0 || famIdx >= input.Families.Count) continue;

                XEnemyFamilyDef fam = input.Families[famIdx];
                List<XEnemySkillEntry> skills = BuildEnemySkillSlots(fam);
                if (skills.Count == 0) continue;

                var config = new EnemyBrainConfig
                {
                    DetectRadius = fam.DetectRadius,
                    LoseRadius = fam.LoseRadius,
                    LoseDelay = 3f,
                    AlertDelay = 0.35f,
                    PreferredRange = fam.AttackRange,
                    MinCastRange = fam.Ranged ? fam.AttackRange * 0.6f : 0f,
                    MoveSpeed = fam.MoveSpeed,
                    MinAttackGap = 0.4f,
                    AllowWarningSkills = fam.Elite,
                };

                int idx = i;
                // BD 适配宿主：挂在副本目标占位节点上（纯 C# 实体由 agent 暴露给行为树）
                Transform target = input.EnemyTarget != null ? input.EnemyTarget(i) : null;
                if (target == null) continue;
                var brain = target.GetComponent<XDungeonEnemyAgent>();
                if (brain == null) brain = target.gameObject.AddComponent<XDungeonEnemyAgent>();
                brain.Initialize(enemy, skills, config, () => (float)random.NextDouble());
                // P3-4：家族绑定行为树（fam.BehaviorTree 空 = 默认树，Agent 内部再兜底代码树）
                brain.EnsureBehavior(fam.BehaviorTree);

                // S3 敌方施放表现：震屏/后处理/黑幕派发到镜头服务，不可选中谓词挂到实体
                var pres = new XEnemyCastPresentation();
                pres.CameraPlay = camData =>
                {
                    XCombatEntity caster = idx >= 0 && idx < Enemies.Length ? Enemies[idx] : null;
                    if (caster != null)
                        XCameraEffectService.singleton.Play(camData, caster.Position, caster.Forward);
                };
                pres.PostProcessPlay = postData =>
                    XCameraEffectService.singleton.PlayPostProcess(postData.Effect, postData.Duration, postData.Strength);
                pres.SolidCurtainPlay = duration => XCameraEffectService.singleton.PlaySolidCurtain(duration);
                // 原版 XCombinedData.Override_Presentation：子阶段窗口内切换子脚本动画（含回主段）
                pres.PhaseAnimPlay = clip =>
                {
                    if (input.EnemyPhaseAnim != null) input.EnemyPhaseAnim(idx, clip);
                };
                // 原版 XFxData：Follow 挂实体跟随，TargetBased 落玩家位置，StickToGround 贴地补偿
                pres.FxPlay = fx =>
                {
                    Transform caster = input.EnemyTarget != null ? input.EnemyTarget(idx) : null;
                    if (fx == null || string.IsNullOrEmpty(fx.Fx)) return;
                    if (fx.TargetBased)
                    {
                        Vector3 basePos = Player != null ? Player.Position : Vector3.zero;
                        Vector3 world = basePos + fx.Offset;
                        if (fx.StickToGround) world.y = basePos.y + 0.02f;
                        FxService.singleton.PlayAt(fx.Fx, world, fx.Duration, fx.Scale.x);
                        return;
                    }
                    if (caster == null) return;
                    if (fx.Follow)
                    {
                        FxService.singleton.Play(fx.Fx, caster, fx.Offset, fx.Scale, fx.Duration, null, false);
                        return;
                    }
                    Vector3 pos = caster.position + caster.TransformVector(fx.Offset);
                    if (fx.StickToGround) pos.y = caster.position.y + 0.02f;
                    FxService.singleton.PlayAt(fx.Fx, pos, fx.Duration, fx.Scale.x);
                };
                // 原版 Audio/XAudioData：技能音效在施放者位置 3D 播放（通道 SkillCombine 归 SFX，
                // 与玩家 sink ToCategory 同规则）
                pres.AudioPlay = clip =>
                {
                    if (string.IsNullOrEmpty(clip)) return;
                    string name = OriginalAudioClipLoader.SoundExists(clip) ? clip : OriginalAudioClipLoader.SoundPrefixMatch(clip);
                    if (string.IsNullOrEmpty(name)) return;
                    XCombatEntity caster = idx >= 0 && idx < Enemies.Length ? Enemies[idx] : null;
                    if (caster == null) return;
                    NewFramework.Audio.AudioService.singleton.PlayOneShot(
                        OriginalAudioClipLoader.KeyPrefix + name,
                        new NewFramework.Platform.Vector3(caster.Position.x, caster.Position.y, caster.Position.z));
                };
                // 原版 Charge：非冲撞技的蓄力曲线位移（冲撞技由 EnemyDash 结算不重复）
                pres.ChargePlay = charge =>
                {
                    XCombatEntity caster = idx >= 0 && idx < Enemies.Length ? Enemies[idx] : null;
                    if (caster == null || caster.IsDead || charge == null) return;
                    Vector3 fwd = caster.Forward;
                    fwd.y = 0f;
                    fwd = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
                    var move = new EnemyChargeMove
                    {
                        Self = caster,
                        Data = charge,
                        StartPos = caster.Position,
                        Forward = fwd,
                        Right = Vector3.Cross(Vector3.up, fwd),
                        Elapsed = 0f,
                    };
                    if (input.TrackFx != null)
                        input.TrackFx(idx, XBattleFxKind.EnemyChargeMove,
                            dt => input.TickEnemyChargeMove != null && input.TickEnemyChargeMove(move, dt));
                };
                // 原版 Mob：召唤物占位视觉（对齐玩家 sink CreateMobObject），随施法结束销毁
                pres.MobPlay = mob =>
                {
                    XCombatEntity caster = idx >= 0 && idx < Enemies.Length ? Enemies[idx] : null;
                    if (mob == null || caster == null) return;
                    Vector3 fwd = caster.Forward;
                    fwd.y = 0f;
                    fwd = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
                    Vector3 right = Vector3.Cross(Vector3.up, fwd);
                    Vector3 pos = caster.Position + right * mob.Offset_At_X + fwd * mob.Offset_At_Z
                                  + Vector3.up * mob.Offset_At_Y;
                    GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    go.name = "EnemyMob_" + mob.TemplateID;
                    go.transform.position = pos;
                    go.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                    go.transform.localScale = new Vector3(0.5f, 0.75f, 0.5f);
                    Collider collider = go.GetComponent<Collider>();
                    if (collider != null) UnityEngine.Object.Destroy(collider);
                    if (input.CollectEnemyMob != null) input.CollectEnemyMob(idx, go);
                };
                // 原版 Manipulation：把玩家沿施法者朝向平铺（复用 XManipulationRuntime，P9-4.11）
                pres.ManipulationPlay = man =>
                {
                    XCombatEntity caster = idx >= 0 && idx < Enemies.Length ? Enemies[idx] : null;
                    if (man == null || caster == null || Player == null || Player.IsDead) return;
                    var runtime = new XManipulationRuntime(Player, man, caster.Forward, null);
                    if (input.TrackFx != null)
                        input.TrackFx(idx, XBattleFxKind.EnemyManipulation,
                            dt =>
                            {
                                runtime.Tick(dt);
                                return runtime.IsActive;
                            });
                };
                CastPresentations[idx] = pres;

                brain.OnCastStarted += (b, entry) =>
                {
                    if (input.EnemyCastStarted != null) input.EnemyCastStarted(idx, entry);
                };
                brain.OnHit += (b, entry, segment) =>
                {
                    if (input.EnemyBrainHit != null) input.EnemyBrainHit(idx, entry);
                };
                brain.OnWarning += (b, entry, delay) =>
                {
                    if (input.EnemyBrainWarning != null) input.EnemyBrainWarning(idx, entry);
                };

                brains[i] = brain;
                director.Register(brain);
                brain.SetBrainActive(true);
                director.MaxConcurrentAttackers = Mathf.Max(director.MaxConcurrentAttackers, fam.MaxConcurrentAttackers);
                built++;
            }

            if (built == 0) return;

            Brains = brains;
            Director = director;
            BrainEnabled = true;

            // 战斗开始即建立初始仇恨，保证 CurrentTarget 第一帧可用（规格 7.3）
            for (int i = 0; i < count; i++)
            {
                CombatContext ctx = EnemyContexts != null && i < EnemyContexts.Length ? EnemyContexts[i] : null;
                if (ctx == null || ctx.Enmity == null) continue;
                ctx.Enmity.AddThreat(Player, 10f);
            }
        }

        /// <summary>按家族构建技能槽：AttackPool 优先（沿用段倍率）→ 高权重扩展补足 6 槽；精英仅 EliteSkill + 普攻。</summary>
        private static List<XEnemySkillEntry> BuildEnemySkillSlots(XEnemyFamilyDef fam)
        {
            var result = new List<XEnemySkillEntry>();
            var all = XEnemySkillLibrary.GetFamilySkills(fam.FamilyKey);
            if (all.Count == 0) return result;

            var used = new HashSet<string>();

            // 精英：仅预警技 + 普攻（规格 7.2）
            if (fam.Elite && !string.IsNullOrEmpty(fam.EliteSkill) &&
                XEnemySkillLibrary.TryGet(fam.EliteSkill, out XEnemySkillEntry elite))
            {
                result.Add(elite.Clone(2.5f));
                used.Add(elite.SkillId);
                XEnemySkillEntry atk = FindEntryByClip(all, fam.Attack);
                if (atk != null && used.Add(atk.SkillId)) result.Add(atk.Clone(1f));
                return result;
            }

            if (fam.AttackPool != null && fam.AttackPool.Length > 0)
            {
                for (int k = 0; k < fam.AttackPool.Length; k++)
                {
                    XEnemySkillEntry entry = FindEntryByClip(all, fam.AttackPool[k]);
                    if (entry == null || !used.Add(entry.SkillId)) continue;
                    float rate = fam.AttackRates != null && k < fam.AttackRates.Length ? fam.AttackRates[k] : 1f;
                    result.Add(entry.Clone(rate));
                }
            }
            else
            {
                XEnemySkillEntry entry = FindEntryByClip(all, fam.Attack);
                if (entry != null && used.Add(entry.SkillId)) result.Add(entry.Clone(1f));
            }

            // 扩展：权重最高（同权重按 SkillId）且未入选，补到 6 槽
            var extras = new List<XEnemySkillEntry>(all);
            extras.Sort((a, b) =>
            {
                int byWeight = b.Weight.CompareTo(a.Weight);
                return byWeight != 0 ? byWeight : string.CompareOrdinal(a.SkillId, b.SkillId);
            });
            for (int i = 0; i < extras.Count && result.Count < 6; i++)
            {
                XEnemySkillEntry entry = extras[i];
                if (!used.Add(entry.SkillId)) continue;
                result.Add(entry.Clone(1f));
            }
            return result;
        }

        private static XEnemySkillEntry FindEntryByClip(IReadOnlyList<XEnemySkillEntry> list, string clip)
        {
            if (string.IsNullOrEmpty(clip)) return null;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Clip, clip, StringComparison.OrdinalIgnoreCase)) return list[i];
            return null;
        }
    }
}
