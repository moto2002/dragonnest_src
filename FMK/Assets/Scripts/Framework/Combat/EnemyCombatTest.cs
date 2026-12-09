using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.OriginalRes;
using NewFramework.Table.Config;
using NewFramework.Combat.Presentation;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.6 敌方攻击与受击反馈自测（纯 C#、固定步长、随机源注入）。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Combat.EnemyCombatTest.RunAll()
    /// 覆盖：硬直计时、击退方向、同点多层取长、死亡实体不反馈、伤害→受击联动、
    ///       敌人技能施放表现（P3-1：旧 XEnemyAttackDriver 已删除，攻击门控由 BD 脑路径承担）。
    /// </summary>
    public static class EnemyCombatTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestReactionApplyAndTick();
            TestReactionOverlapFallback();
            TestReactionTakesLongerStagger();
            TestReactionIgnoresDead();
            TestReactionHitDataOffset();
            TestDamageDrivesReaction();
            TestEnemySkillPackageLazyGet();
            TestEnemyCastPresentation();
            TestEnemyCombinedPhasePresentation();
            TestEnemyCastFxPipeline();
            TestEnemyCastAudio();
            TestEnemyCastChargeMobManipulation();

            bool ok = _pass == _total;
            string summary = "[P9-4.6] 敌方攻击/受击测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.6] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  受击反馈
        // ============================================================

        private static void TestReactionApplyAndTick()
        {
            XCombatEntity entity = NewEntity(0, 1, 100f, 0f, Vector3.zero);
            var reaction = new XHitReaction(entity, 0.25f, 0.2f);

            int staggered = 0;
            Vector3 direction = Vector3.zero;
            reaction.OnStaggered += (target, dir) => { staggered++; direction = dir; };

            reaction.Apply(new Vector3(0f, 0f, -2f));

            Check(reaction.IsStaggered, "受击后进入硬直");
            Check(Near(reaction.Remaining, 0.25f), "硬直剩余 = 配置时长");
            Check(Near(entity.Position.z, 0.2f), "沿远离攻击者方向击退 0.2m");
            Check(staggered == 1 && Near(direction.z, 1f), "OnStaggered 事件带方向");

            reaction.Tick(0.2f);
            Check(reaction.IsStaggered, "0.2s 后仍在硬直（剩 0.05s）");
            reaction.Tick(0.1f);
            Check(!reaction.IsStaggered && Near(reaction.Remaining, 0f), "硬直结束");
        }

        /// <summary>原版 Hit 数据位移：距离/时长/硬直取 XHitData，位移按 Present 段平滑推进。</summary>
        private static void TestReactionHitDataOffset()
        {
            XCombatEntity entity = NewEntity(0, 1, 100f, 0f, Vector3.zero);
            var reaction = new XHitReaction(entity, 0.25f, 0.2f);
            var hit = new XHitData
            {
                State = XBeHitState.Hit_Back,
                Offset = 1.5f,
                Height = 1f,
                Time_Present_Straight = 0.7f,
                Time_Hard_Straight = 0.1f,
            };

            reaction.ApplyHit(new Vector3(0f, 0f, -2f), hit, 1f);
            Check(reaction.IsSliding, "Hit 位移进入推后阶段");
            Check(Near(reaction.Remaining, 0.8f), "硬直 = Present + Hard（0.8s）");

            reaction.Tick(0.35f);
            Check(entity.Position.z > 0.5f && entity.Position.z < 1.5f, "推后中段位移介于 0~1.5m");
            Check(Near(entity.Position.y, 0f), "水平位移不改 y（上抛交给表现层）");

            reaction.Tick(0.4f);
            Check(Near(entity.Position.z, 1.5f), "推后结束位移 = Hit.Offset 1.5m");
            Check(!reaction.IsSliding && reaction.IsStaggered, "位移结束但仍处于硬直");
        }

        private static void TestReactionOverlapFallback()
        {
            XCombatEntity entity = NewEntity(0, 1, 100f, 0f, Vector3.zero);
            entity.Forward = Vector3.right;
            var reaction = new XHitReaction(entity, 0.25f, 0.2f);

            reaction.Apply(Vector3.zero);
            Check(Near(entity.Position.x, 0.2f) && Near(entity.Position.z, 0f),
                "攻击者与受击者重合时沿朝向击退");
        }

        private static void TestReactionTakesLongerStagger()
        {
            XCombatEntity entity = NewEntity(0, 1, 100f, 0f, Vector3.zero);
            var reaction = new XHitReaction(entity, 0.25f, 0.2f);

            reaction.Apply(new Vector3(0f, 0f, -2f));
            reaction.Tick(0.2f);
            Check(Near(reaction.Remaining, 0.05f), "第一次硬直剩余 0.05s");

            reaction.Apply(new Vector3(0f, 0f, -2f));
            Check(Near(reaction.Remaining, 0.25f), "再次受击取较长硬直，不叠加计时");
        }

        private static void TestReactionIgnoresDead()
        {
            XCombatEntity entity = NewEntity(0, 1, 100f, 0f, Vector3.zero);
            var reaction = new XHitReaction(entity, 0.25f, 0.2f);
            int staggered = 0;
            reaction.OnStaggered += (target, dir) => staggered++;

            entity.ApplyDamage(999f);
            reaction.Apply(new Vector3(0f, 0f, -2f));

            Check(!reaction.IsStaggered && staggered == 0, "死亡实体不再触发硬直");
            Check(Near(entity.Position.z, 0f), "死亡实体不位移");
        }

        // ============================================================
        //  伤害 → 受击联动
        // ============================================================

        private static void TestDamageDrivesReaction()
        {
            var system = new XCombatSystem(NewCalculator(() => 1f));
            XCombatEntity enemy = NewEntity(0, 1, 100f, 100f, Vector3.zero);
            XCombatEntity player = NewEntity(1, 0, 1000f, 0f, new Vector3(0f, 0f, 2f));
            var playerReaction = new XHitReaction(player, 0.3f, 0.5f);

            system.OnDamageResolved += (attacker, defender, result) =>
            {
                if (defender == player && attacker != null) playerReaction.Apply(attacker.Position);
            };

            DamageResult result = system.Resolve(enemy, player, 1f);

            Check(Near(result.Damage, 100f), "敌人伤害结算正确");
            Check(playerReaction.IsStaggered, "伤害事件驱动玩家进入硬直");
            Check(Near(player.Position.z, 2.5f), "玩家被击退 0.5m（远离敌人）");
        }

        // ============================================================
        //  S3：敌方技能管线接 skillpackage（懒查询 + 施放表现桥接）
        // ============================================================

        /// <summary>真实脚本懒查询：白名单外的 BOSS 脚本（asaiworrior/karahan/troll）可经 TryGet 取得。</summary>
        private static void TestEnemySkillPackageLazyGet()
        {
            // 蓄力震屏（Combined）：monster_asaiworrior_roar，TypeToken=3 + Combined=true 震屏
            XEnemySkillLibrary.TryGet("monster_asaiworrior_roar", out XEnemySkillEntry roar);
            Check(roar != null, "S3 懒查询：白名单外 BOSS 脚本可取 monster_asaiworrior_roar");
            if (roar != null)
            {
                Check(roar.Data != null && roar.Data.Type == XSkillType.Combined,
                      "S3 roar 编译为 Combined 技能（TypeToken=3）");
                Check(Near(roar.CoolDown, 15f), "S3 roar 冷却取原版 CoolDown=15");
                Check(roar.Raw.cameraEffects != null && roar.Raw.cameraEffects.Count == 1 &&
                      roar.Raw.cameraEffects[0].Combined &&
                      Mathf.Abs(roar.Raw.cameraEffects[0].At - 1.4667f) < 0.01f,
                      "S3 roar 蓄力震屏 Combined=true At≈1.467");
                Check(Near(roar.Range, 0f), "S3 roar 无 Result 段 Range=0（表现技不进 AI 攻击池）");
                Check(roar.Data.Logical != null && roar.Data.Logical.StrickenMask == XStrickenResponse.Cease,
                      "S3 roar StrickenMask=Cease");
            }
            Check(XEnemySkillLibrary.TryGet("monster_asaiworrior_roar", out XEnemySkillEntry roar2) &&
                  ReferenceEquals(roar, roar2), "S3 懒条目缓存复用同一引用");

            // 组合技子阶段：roar 的 Combined 引用 crazyattack_start / roar_end（均 Override_Presentation）
            if (roar != null)
            {
                Check(roar.Data.Combined != null && roar.Data.Combined.Count == 2 &&
                      roar.Data.Combined[0].Name == "Monster_asaiworrior_crazyattack_start" &&
                      Mathf.Abs(roar.Data.Combined[0].End - 0.9333f) < 0.01f &&
                      roar.Data.Combined[1].Name == "Monster_asaiworrior_roar_end" &&
                      Mathf.Abs(roar.Data.Combined[1].End - 2.4667f) < 0.01f &&
                      roar.Data.Combined[0].Override_Presentation &&
                      roar.Data.Combined[1].Override_Presentation,
                      "S3 roar 组合子阶段按 Index 编译（start End=0.933 → end End=2.467，均覆盖表现）");
            }

            // 潜地（Not_Selected）：monster_troll_sandshark 1.767~4.267 不可选中
            Check(XEnemySkillLibrary.TryGet("monster_troll_sandshark", out XEnemySkillEntry shark) &&
                  shark.Data != null && shark.Data.Logical != null &&
                  Mathf.Abs(shark.Data.Logical.Not_Selected_At - 1.7667f) < 0.01f &&
                  Mathf.Abs(shark.Data.Logical.Not_Selected_End - 4.2667f) < 0.01f,
                  "S3 sandshark Not_Selected 窗口 1.767~4.267 编译进 Logical");

            // 有判定段的 BOSS 技：monster_karahan_firebird（Result At=1.2 Range=0.75，CoolDown=20）
            Check(XEnemySkillLibrary.TryGet("monster_karahan_firebird", out XEnemySkillEntry bird) &&
                  Near(bird.Range, 0.75f) && Near(bird.CoolDown, 20f) && Near(bird.Raw.resultAt, 1.2f),
                  "S3 firebird 判定段/冷却取原版数据");

            // 排除名单与非 monster 脚本不可懒查询
            Check(!XEnemySkillLibrary.TryGet("monster_asaiworrior_roar_end", out _),
                  "S3 排除名单脚本（_end 分部）懒查询拒绝");
            Check(!XEnemySkillLibrary.TryGet("player_warrior_attack_slash", out _),
                  "S3 非 monster 脚本懒查询拒绝");
        }

        /// <summary>施放表现桥接：震屏 At 延迟派发 + Combined 门控 + 黑幕 + 不可选中窗口。</summary>
        private static void TestEnemyCastPresentation()
        {
            var raw = new SkillDataLoader.XSkillData
            {
                cameraEffects = new List<XCameraEffectData>
                {
                    new XCameraEffectData { At = 1.5f, Time = 0.4f },        // 普通震屏
                    new XCameraEffectData { At = 0.3f, Combined = true },    // 蓄力震屏
                },
                postEffects = new List<XCameraPostEffectData>
                {
                    new XCameraPostEffectData { At = 0.5f, End = 1.5f, Effect = "RadialBlur" },
                    new XCameraPostEffectData { Solid_At = 0f, Solid_End = 2f },  // 大招黑幕
                },
            };

            int cameras = 0, posts = 0, curtains = 0;
            float curtainDuration = 0f;

            var pres = new XEnemyCastPresentation
            {
                CameraPlay = _ => cameras++,
                PostProcessPlay = _ => posts++,
                SolidCurtainPlay = d => { curtains++; curtainDuration = d; },
            };

            var logical = new XSkillLogicalData { Not_Selected_At = 1f, Not_Selected_End = 2f };
            var combinedEntry = new XEnemySkillEntry
            {
                SkillId = "t_pres_combined",
                Data = new XSkillData { Type = XSkillType.Combined, Logical = logical },
                Raw = raw,
            };

            pres.BeginCast(combinedEntry);
            Check(pres.IsCasting && pres.CurrentEntry == combinedEntry, "S3 表现：BeginCast 进入施放窗口");
            Check(curtains == 1 && Near(curtainDuration, 2f), "S3 表现：黑幕施放即派发，时长 Solid_End-Solid_At=2");
            Check(cameras == 0 && posts == 0, "S3 表现：震屏/后处理按 At 延迟未派发");

            pres.Tick(0.25f);
            Check(cameras == 0 && posts == 0 && Near(pres.CastTime, 0.25f), "S3 表现：At 未到不派发");
            Check(!pres.IsUntargetableNow, "S3 表现：Not_Selected 窗口前可选定");

            pres.Tick(0.24f);  // CastTime=0.49，蓄力震屏 At=0.3 到期、后处理 At=0.5 未到
            Check(cameras == 1 && posts == 0,
                  "S3 表现：Combined 技能蓄力震屏 At=0.3 到期派发（不跳过）");
            Check(pres.SkippedCombinedCameraCount == 0, "S3 表现：Combined 技能蓄力震屏不计数跳过");
            Check(!pres.IsUntargetableNow, "S3 表现：CastTime=0.49 仍在 Not_Selected 窗口前");

            pres.Tick(0.6f);   // CastTime=1.09，后处理 At=0.5 到期
            Check(pres.IsUntargetableNow, "S3 表现：Not_Selected 窗口内不可选定");
            Check(posts == 1, "S3 表现：RadialBlur 后处理 At=0.5 到期派发");

            pres.Tick(1.5f);   // CastTime=2.59，普通震屏 At=1.5 到期
            Check(cameras == 2, "S3 表现：普通震屏 At=1.5 到期派发");
            Check(!pres.IsUntargetableNow, "S3 表现：Not_Selected 窗口结束恢复可选定");

            // 非 Combined 技能：蓄力震屏按原版门控跳过
            var artsEntry = new XEnemySkillEntry
            {
                SkillId = "t_pres_arts",
                Data = new XSkillData { Type = XSkillType.Arts, Logical = logical },
                Raw = raw,
            };
            pres.BeginCast(artsEntry);
            Check(pres.SkippedCombinedCameraCount == 1, "S3 表现：非 Combined 技能蓄力震屏跳过并计数");
            pres.Tick(2f);
            Check(cameras == 3 && posts == 2 && curtains == 2,
                  "S3 表现：非 Combined 施放只派发普通震屏/后处理（黑幕随施放再派发一次）");

            // 打断/结束：清空时间轴，后续 Tick 不再派发
            var artsEntry2 = new XEnemySkillEntry
            {
                SkillId = "t_pres_cancel",
                Data = new XSkillData { Type = XSkillType.Arts, Logical = logical },
                Raw = raw,
            };
            pres.BeginCast(artsEntry2);
            pres.EndCast();
            int camerasBefore = cameras;
            pres.Tick(2f);
            Check(!pres.IsCasting && cameras == camerasBefore && !pres.IsUntargetableNow,
                  "S3 表现：EndCast 清空时间轴与不可选中状态");
        }

        /// <summary>组合技子阶段表现：真实 roar 数据，Override_Presentation 窗口串接切换动画。</summary>
        private static void TestEnemyCombinedPhasePresentation()
        {
            Check(XEnemySkillLibrary.TryGet("monster_asaiworrior_roar", out XEnemySkillEntry roar) &&
                  roar.Data != null, "S3 组合阶段：roar 条目可用");
            if (roar == null || roar.Data == null) return;

            var played = new List<string>();
            var pres = new XEnemyCastPresentation { PhaseAnimPlay = clip => played.Add(clip) };
            pres.BeginCast(roar);
            Check(pres.ActivePhaseClip == null && pres.PhaseSwitchCount == 0,
                  "S3 组合阶段：BeginCast 后未 Tick 不切换");

            pres.Tick(0.5f);   // [0, 0.933) → crazyattack_start
            var startClip = SkillDataLoader.Load("monster_asaiworrior_crazyattack_start").clip;
            var endClip = SkillDataLoader.Load("monster_asaiworrior_roar_end").clip;
            Check(pres.ActivePhaseClip == startClip && played.Count == 1 && played[0] == startClip,
                  "S3 组合阶段：0~0.933 切换到 crazyattack_start 动画");

            pres.Tick(0.6f);   // CastTime=1.1 ∈ [0.933, 2.467) → roar_end
            Check(pres.ActivePhaseClip == endClip && played.Count == 2 && played[1] == endClip,
                  "S3 组合阶段：0.933~2.467 切换到 roar_end 动画");

            pres.Tick(1.5f);   // CastTime=2.6 超出 roar_end End → 回主脚本段
            Check(pres.ActivePhaseClip == null && pres.PhaseSwitchCount == 3,
                  "S3 组合阶段：End 后回主脚本段（roar 主段无动画，不回调）");

            // 施法中断：阶段时间轴清空（切换计数为累计统计，不随施法重置）
            int switchesBefore = pres.PhaseSwitchCount;
            pres.BeginCast(roar);
            pres.EndCast();
            Check(pres.ActivePhaseClip == null && pres.PhaseSwitchCount == switchesBefore,
                  "S3 组合阶段：EndCast 清空阶段状态");
            pres.Tick(1f);
            Check(pres.ActivePhaseClip == null && played.Count == 2,
                  "S3 组合阶段：EndCast 后 Tick 不再切换");
        }

        /// <summary>敌方 FX 通道：XFxData 平行数组按 At 派发，Combined 阶段 FX 门控，字段透传。</summary>
        private static void TestEnemyCastFxPipeline()
        {
            var raw = new SkillDataLoader.XSkillData
            {
                fxs = new List<string> { "FX_A", "FX_B", "FX_Combined", "" },
                fxAts = new List<float> { 0.2f, 0.5f, 0.3f, 0f },
                fxEnds = new List<float> { 1.2f, 2f, 3f, 0f },
                fxBones = new List<string> { null, "Bip01", null, null },
                fxFollows = new List<bool> { true, false, true, true },
                fxOffsets = new List<Vector3> { new Vector3(0f, 1f, 0.3f), Vector3.zero, new Vector3(0f, 0.05f, 0f), Vector3.zero },
                fxScales = new List<Vector3> { Vector3.one, new Vector3(1.7f, 1f, 1.7f), Vector3.one, Vector3.one },
                fxTargetBased = new List<bool> { false, true, false, false },
                fxStickToGround = new List<bool> { false, false, true, false },
                fxCombined = new List<bool> { false, false, true, false },
            };
            var logical = new XSkillLogicalData();

            var fired = new List<XEnemyFxEvent>();
            var pres = new XEnemyCastPresentation { FxPlay = fx => fired.Add(fx) };

            // Combined 技能：阶段 FX 照常排队派发；空 Fx 键不入队
            var combinedEntry = new XEnemySkillEntry
            {
                SkillId = "t_fx_combined",
                Data = new XSkillData { Type = XSkillType.Combined, Logical = logical },
                Raw = raw,
            };
            pres.BeginCast(combinedEntry);
            Check(pres.SkippedCombinedFxCount == 0, "S3 FX：Combined 技能阶段 FX 不跳过");
            pres.Tick(0.35f);
            Check(fired.Count == 2 && fired[0].Fx == "FX_Combined" && fired[1].Fx == "FX_A",
                  "S3 FX：At=0.2/0.3 到期派发（同帧到期按管线倒序，At=0.5 未到）");
            Check(Near(fired[1].Duration, 1f) && fired[1].Follow && fired[1].Offset == new Vector3(0f, 1f, 0.3f),
                  "S3 FX：Duration=End-At、Follow 缺省 true、Offset 透传");
            Check(fired[0].StickToGround && fired[0].Bone == null,
                  "S3 FX：StickToGround/Bone 透传");
            pres.Tick(0.2f);
            Check(fired.Count == 3 && fired[2].Fx == "FX_B" && !fired[2].Follow &&
                  fired[2].TargetBased && Near(fired[2].Duration, 1.5f) &&
                  fired[2].Scale == new Vector3(1.7f, 1f, 1.7f),
                  "S3 FX：TargetBased/Follow=false/Scale 透传");
            Check(pres.FxPlayCount == 3, "S3 FX：派发计数 3（空键未入队）");

            // 非 Combined 技能：阶段 FX 按原版门控跳过并计数
            fired.Clear();
            var artsEntry = new XEnemySkillEntry
            {
                SkillId = "t_fx_arts",
                Data = new XSkillData { Type = XSkillType.Arts, Logical = logical },
                Raw = raw,
            };
            pres.BeginCast(artsEntry);
            Check(pres.SkippedCombinedFxCount == 1, "S3 FX：非 Combined 技能阶段 FX 跳过并计数");
            pres.Tick(2f);
            Check(fired.Count == 2 && fired[0].Fx == "FX_B" && fired[1].Fx == "FX_A",
                  "S3 FX：非 Combined 施放只派发普通 FX");

            // 施法中断：未到期 FX 随 EndCast 清空（阶段 FX 不补播，对齐玩家管线）
            int countBefore = pres.FxPlayCount;
            pres.BeginCast(combinedEntry);
            pres.EndCast();
            pres.Tick(3f);
            Check(pres.FxPlayCount == countBefore && !pres.IsCasting,
                  "S3 FX：EndCast 清空未到期 FX（中断不补播）");
        }

        /// <summary>技能音效通道：原版 Audio/XAudioData 施放即派发，空键不派发。</summary>
        private static void TestEnemyCastAudio()
        {
            var raw = new SkillDataLoader.XSkillData
            {
                audioClip = "Monster_asaiworrior_roar",
                audioChannel = "SkillCombine",
            };
            var clips = new List<string>();
            var pres = new XEnemyCastPresentation { AudioPlay = clip => clips.Add(clip) };

            var entry = new XEnemySkillEntry
            {
                SkillId = "t_audio",
                Data = new XSkillData { Type = XSkillType.Combined },
                Raw = raw,
            };
            pres.BeginCast(entry);
            Check(pres.AudioPlayCount == 1 && pres.LastAudioClip == "Monster_asaiworrior_roar" &&
                  clips.Count == 1 && clips[0] == "Monster_asaiworrior_roar",
                  "S3 音效：施放即派发原版 Audio Clip");

            // 无音效脚本不派发
            var silent = new XEnemySkillEntry
            {
                SkillId = "t_audio_silent",
                Data = new XSkillData { Type = XSkillType.Arts },
                Raw = new SkillDataLoader.XSkillData(),
            };
            pres.BeginCast(silent);
            Check(pres.AudioPlayCount == 1 && clips.Count == 1,
                  "S3 音效：无 Audio 段脚本不派发");

            // 再施放各自派发一次（统计累计）
            pres.BeginCast(entry);
            Check(pres.AudioPlayCount == 2 && clips.Count == 2,
                  "S3 音效：再次施放重新派发（计数累计）");
        }

        /// <summary>蓄力/召唤/操控三通道：At 派发、Dash 冲撞防双位移、真实脚本 Charge 数据。</summary>
        private static void TestEnemyCastChargeMobManipulation()
        {
            // 真实脚本：crazyattack_start（roar 组合子阶段）带 Charge 曲线（前向+侧向，Using_Curve）
            Check(SkillDataLoader.Load("monster_asaiworrior_crazyattack_start") is SkillDataLoader.XSkillData startRaw &&
                  startRaw.charges != null && startRaw.charges.Count == 1 &&
                  startRaw.charges[0].Using_Curve &&
                  startRaw.charges[0].Curve_Forward != null &&
                  startRaw.charges[0].Curve_Forward.Contains("crazyattack_start_forward"),
                  "S3 蓄力：crazyattack_start 原版 Charge 曲线数据解析完整");

            var raw = new SkillDataLoader.XSkillData
            {
                charges = new List<XChargeData>
                {
                    new XChargeData { At = 0.4f, End = 1.4f, Offset = 3f, Curve_Forward = "Curve/A" },
                    new XChargeData { At = 0.8f, End = 1.8f, Offset = 1f },
                },
                mobs = new List<XMobUnitData>
                {
                    new XMobUnitData { At = 0.3f, TemplateID = 7001, Offset_At_X = 1f, Offset_At_Z = 0.5f },
                    new XMobUnitData { At = 0.7f, TemplateID = 7002, LifewithinSkill = true },
                },
                manipulations = new List<XManipulationData>
                {
                    new XManipulationData { At = 0.5f, End = 1.5f, OffsetZ = 2f, OffsetX = 0.5f, Force = 1.5f },
                },
            };
            var logical = new XSkillLogicalData();

            var charges = new List<XChargeData>();
            var mobs = new List<XMobUnitData>();
            var mans = new List<XManipulationData>();
            var pres = new XEnemyCastPresentation
            {
                ChargePlay = c => charges.Add(c),
                MobPlay = m => mobs.Add(m),
                ManipulationPlay = d => mans.Add(d),
            };

            var entry = new XEnemySkillEntry
            {
                SkillId = "t_3ch",
                Kind = XEnemySkillKind.Melee,
                Data = new XSkillData { Type = XSkillType.Arts, Logical = logical },
                Raw = raw,
            };
            pres.BeginCast(entry);
            pres.Tick(0.55f);
            Check(charges.Count == 1 && charges[0].Offset == 3f && mobs.Count == 1 && mobs[0].TemplateID == 7001 &&
                  mans.Count == 1 && mans[0].OffsetZ == 2f,
                  "S3 三通道：At=0.3/0.4/0.5 到期各派发一次（0.7/0.8 未到）");
            Check(pres.ChargePlayCount == 1 && pres.MobsSpawned == 1 && pres.ManipulationsStarted == 1,
                  "S3 三通道：派发计数正确");

            pres.Tick(0.5f);   // CastTime=1.05，Mob 0.7 / Charge 0.8 到期
            Check(charges.Count == 2 && mobs.Count == 2 && mobs[1].TemplateID == 7002 &&
                  mobs[1].LifewithinSkill && mans.Count == 1,
                  "S3 三通道：剩余项到期派发，Manipulation 不重复");

            // 冲撞技：蓄力位移由宿主 EnemyDash 结算，presentation 跳过防双位移
            var dashEntry = new XEnemySkillEntry
            {
                SkillId = "t_3ch_dash",
                Kind = XEnemySkillKind.Dash,
                Data = new XSkillData { Type = XSkillType.Arts, Logical = logical },
                Raw = raw,
            };
            int chargeCountBefore = pres.ChargePlayCount;
            pres.BeginCast(dashEntry);
            Check(pres.SkippedChargeDashCount == 2, "S3 蓄力：冲撞技两条 Charge 跳过并计数");
            pres.Tick(2f);
            Check(pres.ChargePlayCount == chargeCountBefore && mobs.Count == 4 && mans.Count == 2,
                  "S3 蓄力：冲撞技不派发位移，召唤/操控照常");

            // 打断：未到期项清空（不再派发）
            pres.BeginCast(entry);
            pres.EndCast();
            int mobBefore = mobs.Count;
            pres.Tick(3f);
            Check(mobs.Count == mobBefore && !pres.IsCasting,
                  "S3 三通道：EndCast 清空未到期项");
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
                XDebug.singleton.AddLog("[P9-4.6] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.6] FAIL " + label);
            }
        }
    }
}
