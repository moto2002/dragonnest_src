using System.Collections.Generic;
using UnityEngine;
using NewFramework.Combat;
using NewFramework.Core;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P9-4.82 SkillDataLoader 自测（真实 skillpackage 脚本，只读、完全确定）。
    /// 覆盖：索引/缺省值/显式字段/FX 平行列表/组合阶段/LongAttack/别名/缓存/QTE 掩码。
    /// 调用：NewFramework.OriginalRes.SkillDataLoaderTest.RunAll()
    /// </summary>
    public static class SkillDataLoaderTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestIndexAndMissing();
            TestDefaultsAndFx();
            TestExplicitFields();
            TestAliasesAndCache();
            TestPeekMask();
            TestLogicalAndWarning();
            TestExtraTopLevelFields();
            TestChargeHitAndWarningExtras();
            TestResultRotationAndMultiAttack();
            TestFxDetails();

            bool ok = _pass == _total;
            string summary = "[P9-4.82] SkillDataLoader 测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.82] 失败: " + _failures[i]);
            return summary;
        }

        /// <summary>索引建立、缺失技能与空参数的安全返回。</summary>
        private static void TestIndexAndMissing()
        {
            int count = SkillDataLoader.Init();
            Check(count > 100, "索引：skillpackage 条目数 > 100，实际 " + count);
            Check(SkillDataLoader.Exists("monster_koboldwarrior_attack"), "Exists：已知脚本存在");
            Check(SkillDataLoader.Exists("PLAYER_WARRIOR_ATTACK_A1"), "Exists：大小写不敏感");
            Check(!SkillDataLoader.Exists(null), "Exists：null 返回 false");
            Check(!SkillDataLoader.Exists("no_such_skill_xyz"), "Exists：不存在返回 false");
            Check(SkillDataLoader.Load(null) == null, "Load：null 返回 null");
            Check(SkillDataLoader.Load(string.Empty) == null, "Load：空名返回 null");
            Check(SkillDataLoader.Load("no_such_skill_xyz") == null, "Load：不存在返回 null");
        }

        /// <summary>缺省值：NeedTarget=true / CameraTurnBack=1 / Follow=true / Scale=1。</summary>
        private static void TestDefaultsAndFx()
        {
            var bomb = SkillDataLoader.Load("monster_duck_bomb");
            Check(bomb != null, "缺省：monster_duck_bomb 可加载");
            if (bomb == null) return;

            Check(bomb.typeToken == 3, "缺省：TypeToken=3，实际 " + bomb.typeToken);
            Check(bomb.needTarget, "缺省：未写 NeedTarget 时为 true");
            Check(Mathf.Abs(bomb.cameraTurnBack - 1f) < 0.001f, "缺省：CameraTurnBack=1");
            Check(Mathf.Abs(bomb.time - 3f) < 0.01f, "Time=3，实际 " + bomb.time.ToString("F2"));
            Check(Mathf.Abs(bomb.castRangeUpper - 6f) < 0.01f && Mathf.Abs(bomb.castScope - 360f) < 0.01f,
                  "Cast_Range_Upper=6 / Cast_Scope=360");

            Check(bomb.fxs != null && bomb.fxs.Count == 2, "FX：2 条");
            Check(bomb.fxScales != null && bomb.fxScales.Count == 2
                  && Mathf.Abs(bomb.fxScales[0].x - 1f) < 0.001f
                  && Mathf.Abs(bomb.fxScales[0].y - 1f) < 0.001f
                  && Mathf.Abs(bomb.fxScales[0].z - 1f) < 0.001f,
                  "FX：ScaleX/Y/Z 缺省 1");
            Check(bomb.fxFollows != null && bomb.fxFollows.Count == 2 && bomb.fxFollows[0] && bomb.fxFollows[1],
                  "FX：Follow 缺省 true");
            Check(bomb.fxCombined != null && bomb.fxCombined.Count == 2 && bomb.fxCombined[0] && bomb.fxCombined[1],
                  "FX：Combined 两条均为 true");
            Check(bomb.fxDestroyDelays != null && Mathf.Abs(bomb.fxDestroyDelays[0] - 1f) < 0.01f,
                  "FX：Destroy_Delay=1");
            Check(bomb.audioClip == "Monster_duck_bomb", "Audio：Clip 末段，实际 " + bomb.audioClip);
            Check(bomb.audioChannel == "SkillCombine", "Audio：Channel=SkillCombine，实际 " + bomb.audioChannel);

            Check(bomb.combined != null && bomb.combined.Count == 3, "组合：3 个阶段");
            if (bomb.combined != null && bomb.combined.Count == 3)
            {
                Check(bomb.combined[0].Index == 0 && bomb.combined[1].Index == 1 && bomb.combined[2].Index == 2,
                      "组合：Index 0/1/2");
                Check(bomb.combined[1].Name != null
                      && bomb.combined[1].Name.EndsWith("_loop", System.StringComparison.Ordinal),
                      "组合：第 2 阶段 loop");
                Check(bomb.combined[0].Override_Presentation, "组合：Override_Presentation=true");
            }

            Check(bomb.results != null && bomb.results.Count == 0, "Result：无判定数据");
            Check(bomb.hits != null && bomb.hits.Count == 0, "Hit：无受击数据");
            Check(bomb.mobs != null && bomb.mobs.Count == 0, "Mob：空列表");
            Check(bomb.manipulations != null && bomb.manipulations.Count == 0, "Manipulation：空列表");
        }

        /// <summary>显式字段：NeedTarget=false / Result / Charge / Hit / Camera / Script。</summary>
        private static void TestExplicitFields()
        {
            var shou = SkillDataLoader.Load("player_cleric_attack_chongjizhishou");
            Check(shou != null, "显式：冲击之手可加载");
            if (shou == null) return;

            Check(!shou.needTarget, "显式：NeedTarget=false");
            Check(Mathf.Abs(shou.time - 3f) < 0.02f, "显式：Time≈3");
            Check(Mathf.Abs(shou.resultAt - 0.9333f) < 0.01f
                  && Mathf.Abs(shou.resultRange - 3f) < 0.01f
                  && Mathf.Abs(shou.resultScope - 360f) < 0.01f,
                  "显式：Result At≈0.933 / Range=3 / Scope=360");

            Check(shou.charges != null && shou.charges.Count == 1, "显式：Charge 1 条");
            if (shou.charges != null && shou.charges.Count == 1)
            {
                Check(shou.charges[0].Using_Curve, "显式：Charge Using_Curve=true");
                Check(shou.charges[0].Curve_Forward != null
                      && shou.charges[0].Curve_Forward.Contains("shockofrelic_forward"),
                      "显式：Charge 前向曲线");
            }

            Check(shou.hits != null && shou.hits.Count == 1, "显式：Hit 1 条");
            if (shou.hits != null && shou.hits.Count == 1)
            {
                Check(shou.hits[0].State == XBeHitState.Hit_Back, "显式：Hit State=Hit_Back");
                Check(shou.hitFx == "lw_throwing_hit", "显式：受击 FX 末段，实际 " + shou.hitFx);
            }

            Check(shou.cameraEffects != null && shou.cameraEffects.Count == 2, "显式：CameraEffect 2 条");
            if (shou.cameraEffects != null && shou.cameraEffects.Count == 2)
            {
                Check(Mathf.Abs(shou.cameraEffects[1].At - 0.9667f) < 0.01f
                      && Mathf.Abs(shou.cameraEffects[1].FovAmp - 5f) < 0.01f,
                      "显式：第二条震屏 At≈0.967 / FovAmp=5");
                // 原版 XCameraEffectData.Combined：冲击之手未声明 → 缺省 false
                Check(!shou.cameraEffects[0].Combined && !shou.cameraEffects[1].Combined,
                      "显式：震屏 Combined 缺省 false");
            }

            // 原版 XCameraEffectData.Combined（蓄力阶段震屏）：旋风斩两条均显式 true
            var xuanfeng = SkillDataLoader.Load("player_warrior_attack_xuanfeng");
            Check(xuanfeng != null && xuanfeng.cameraEffects != null && xuanfeng.cameraEffects.Count == 2,
                  "震屏Combined：旋风斩 CameraEffect 2 条");
            if (xuanfeng != null && xuanfeng.cameraEffects != null && xuanfeng.cameraEffects.Count == 2)
            {
                Check(xuanfeng.cameraEffects[0].Combined && xuanfeng.cameraEffects[1].Combined,
                      "震屏Combined：旋风斩两条均 Combined=true");
                Check(Mathf.Abs(xuanfeng.cameraEffects[1].At - 0.0667f) < 0.01f
                      && Mathf.Abs(xuanfeng.cameraEffects[1].FovAmp - 8f) < 0.01f,
                      "震屏Combined：第二条 At≈0.067 / FovAmp=8");
            }

            Check(shou.postEffects != null && shou.postEffects.Count >= 1
                  && shou.postEffects[0].Effect == "RadialBlur",
                  "显式：CameraPostEffect=RadialBlur");

            // 大招黑幕（原版 Solid_At/Solid_End/SolidBlack）：情侣大招显式 SolidBlack=true
            var couple = SkillDataLoader.Load("player_cleric_attack_coupleultra");
            Check(couple != null && couple.postEffects != null && couple.postEffects.Count >= 1,
                  "黑幕：情侣大招 PostEffect 可解析");
            if (couple != null && couple.postEffects != null && couple.postEffects.Count >= 1)
            {
                Check(couple.postEffects[0].SolidBlack
                      && Mathf.Abs(couple.postEffects[0].Solid_At) < 0.001f
                      && Mathf.Abs(couple.postEffects[0].Solid_End - 6.3333f) < 0.01f
                      && Mathf.Abs(couple.postEffects[0].SolidDuration - 6.3333f) < 0.01f,
                      "黑幕：SolidBlack=true / Solid_At=0 / Solid_End≈6.333");
            }

            // Effect 缺失但 Solid_End>0 的脚本（真空连爆）不丢弃
            var zhenkong = SkillDataLoader.Load("player_warrior_attack_zhenkonglianbao");
            Check(zhenkong != null && zhenkong.postEffects != null && zhenkong.postEffects.Count >= 1,
                  "黑幕：无 Effect 仅 Solid_End 的脚本保留");
            if (zhenkong != null && zhenkong.postEffects != null && zhenkong.postEffects.Count >= 1)
            {
                Check(string.IsNullOrEmpty(zhenkong.postEffects[0].Effect)
                      && !zhenkong.postEffects[0].SolidBlack
                      && Mathf.Abs(zhenkong.postEffects[0].Solid_End - 4.4667f) < 0.01f,
                      "黑幕：Effect 空 / SolidBlack 缺省 false / Solid_End≈4.467");
            }
            Check(shou.audioChannel == "Skill", "显式：技能音效通道 Skill");

            Check(shou.script != null && shou.script.Enabled && shou.script.ResultHook == "CallBomber",
                  "显式：Script Result=CallBomber");

            // LongAttack 嵌套解析（两段：飞行穿透 / 到点爆炸）
            var arrow = SkillDataLoader.Load("player_archer_attack_baozhajianshi");
            Check(arrow != null && arrow.results != null && arrow.results.Count >= 2, "LongAttack：两段判定");
            if (arrow != null && arrow.results != null && arrow.results.Count >= 2)
            {
                Check(arrow.results[0].LongAttackData != null
                      && Mathf.Abs(arrow.results[0].LongAttackData.At_Y + 0.5f) < 0.01f,
                      "LongAttack：第一段 At_Y=-0.5");
                Check(arrow.results[1].LongAttackData != null
                      && !arrow.results[1].LongAttackData.WithCollision
                      && arrow.results[1].LongAttackData.TriggerAtEnd,
                      "LongAttack：第二段无碰撞 / 到点爆炸");
            }
        }

        /// <summary>别名（orc 变体）与缓存（同一实例 / 大小写不敏感）。</summary>
        private static void TestAliasesAndCache()
        {
            Check(SkillDataLoader.Exists("monster_orc_attack"), "别名：monster_orc_attack 可查");
            var orc = SkillDataLoader.Load("monster_orc_attack");
            Check(orc != null && orc.name == "Monster_orc_green_attack",
                  "别名：解析到 green_attack，实际 " + (orc != null ? orc.name : "null"));

            var lower = SkillDataLoader.Load("player_warrior_attack_a1");
            var upper = SkillDataLoader.Load("PLAYER_WARRIOR_ATTACK_A1");
            Check(lower != null && object.ReferenceEquals(lower, upper), "缓存：大小写不敏感返回同一实例");

            var again = SkillDataLoader.Load("player_warrior_attack_a1");
            Check(object.ReferenceEquals(lower, again), "缓存：重复加载返回同一实例");

            // P8-2：缓存失效接口（实名键 / 别名键 / 全清）
            var cached = SkillDataLoader.Load("player_warrior_attack_a1");
            SkillDataLoader.ClearCache("player_warrior_attack_a1");
            var reparsed = SkillDataLoader.Load("player_warrior_attack_a1");
            Check(cached != null && reparsed != null && !object.ReferenceEquals(cached, reparsed),
                  "缓存失效：单键清除后应重新解析为新实例");

            var aliasBefore = SkillDataLoader.Load("monster_orc_attack");
            SkillDataLoader.ClearCache("monster_orc_attack");
            var aliasAfter = SkillDataLoader.Load("monster_orc_green_attack");
            Check(aliasBefore != null && aliasAfter != null && !object.ReferenceEquals(aliasBefore, aliasAfter),
                  "缓存失效：别名键清除应连实名条目一起清");

            SkillDataLoader.ClearCache();
            Check(SkillDataLoader.Load("player_warrior_attack_a1") != null,
                  "缓存失效：全清后仍可正常加载");
        }

        /// <summary>CanCastAt_QTE 轻量扫描与完整解析一致。</summary>
        private static void TestPeekMask()
        {
            int mask = SkillDataLoader.PeekCanCastAtQTE("player_academic_attack_hanbingchuoci");
            Check((mask & (1 << 14)) != 0, "QTE 掩码：冰锥刺含 14 阶段位，实际 0x" + mask.ToString("X"));
            Check(SkillDataLoader.PeekCanCastAtQTE(null) == 0, "QTE 掩码：null 返回 0");
            Check(SkillDataLoader.PeekCanCastAtQTE("no_such_skill_xyz") == 0, "QTE 掩码：不存在返回 0");
        }

        /// <summary>Logical：QTE 窗口 / 禁止移动结束 / 可取消时刻 / CanCastAt_QTE 掩码。</summary>
        private static void TestLogicalAndWarning()
        {
            var dk = SkillDataLoader.Load("monster_deathknight_a1");
            Check(dk != null && dk.qtes != null && dk.qtes.Count >= 1 && dk.qtes[0].QTE == 13,
                  "Logical：死骑 A1 QTE=13");
            Check(dk != null && Mathf.Abs(dk.notMoveEnd - 1f) < 0.01f
                  && Mathf.Abs(dk.canCancelAt - 1f) < 0.01f,
                  "Logical：Not_Move_End / CanCancelAt = 1");

            var hanbing = SkillDataLoader.Load("player_academic_attack_hanbingchuoci");
            Check(hanbing != null && (hanbing.canCastAtQTE & (1 << 14)) != 0,
                  "Logical：冰锥刺 CanCastAt_QTE 含 14 位，实际 0x"
                  + (hanbing != null ? hanbing.canCastAtQTE.ToString("X") : "null"));

            var archerAtk = SkillDataLoader.Load("player_archer_attack");
            Check(archerAtk != null && archerAtk.moveType, "Logical：弓手普攻 MoveType=true");
            var warriorA1 = SkillDataLoader.Load("player_warrior_attack_a1");
            Check(warriorA1 != null && !warriorA1.moveType, "Logical：战士 A1 MoveType=false");

            // 剩余 Logical 字段：Not_Selected / QTE_Key / Exstring / Rotate_Server_Sync
            var sandshark = SkillDataLoader.Load("monster_troll_sandshark");
            Check(sandshark != null && Mathf.Abs(sandshark.notSelectedAt - 1.76666677f) < 0.001f
                  && Mathf.Abs(sandshark.notSelectedEnd - 4.266667f) < 0.001f,
                  "Logical：沙鲨 Not_Selected≈1.767~4.267（潜地不可选中）");
            var golemNest = SkillDataLoader.Load("monster_golem_borrowdown_nest");
            Check(golemNest != null && golemNest.exstring == "callguys"
                  && Mathf.Abs(golemNest.notSelectedAt - 5.5666666f) < 0.001f,
                  "Logical：魔像 Exstring=callguys / Not_Selected 起点≈5.567");
            var hopBuff = SkillDataLoader.Load("monster_hopgoblin_buff");
            Check(hopBuff != null && hopBuff.exstring == "zhaohuan"
                  && Mathf.Abs(hopBuff.exstringAt - 1.2f) < 0.001f,
                  "Logical：小鬼强化 Exstring=zhaohuan @1.2");
            var yanjiang = SkillDataLoader.Load("player_academic_attack_yanjiangchuoci");
            Check(yanjiang != null && yanjiang.qteKey == 10, "Logical：学者 yanjiangchuoci QTE_Key=10");
            var bingjian = SkillDataLoader.Load("player_sorceress_attack_bingjianzhu");
            Check(bingjian != null && bingjian.rotateServerSync, "Logical：冰锥刺 Rotate_Server_Sync=true");
            Check(warriorA1 != null && !warriorA1.rotateServerSync, "Logical：RotSync 缺省 false");

            // 预警（P9-4.76）：多段 Warning 只取首条，供精英/BOSS 前摇使用
            var warn = SkillDataLoader.Load("monster_apocalypse_seriesbeam_loop");
            Check(warn != null && Mathf.Abs(warn.warningAt - 0.2333f) < 0.01f,
                  "Warning：首条 At≈0.233");
            Check(warn != null && Mathf.Abs(warn.warningDuration - 6f) < 0.01f,
                  "Warning：FxDuration=6");
            Check(warn != null && warn.warningFx == "Monster_apocalypse_seriesbeam_nest_Clip01",
                  "Warning：Fx 末段");
            Check(warn != null && warn.warningUnderFeet && Mathf.Abs(warn.warningScale - 1f) < 0.001f,
                  "Warning：UnderFeet=true / Scale 缺省 1");
        }

        /// <summary>其余顶层字段：IgnoreCollision / ForCombinedOnly / BackTowardsDecline / ScopeShift / SkillPosition。</summary>
        private static void TestExtraTopLevelFields()
        {
            var zhuifeng = SkillDataLoader.Load("player_archer_attack_zhuifengjian");
            Check(zhuifeng != null && zhuifeng.ignoreCollision, "顶层：追风箭 IgnoreCollision=true");

            var charge = SkillDataLoader.Load("player_warrior_charge");
            Check(charge != null && charge.forCombinedOnly && !charge.needTarget,
                  "顶层：战士冲锋 ForCombinedOnly=true / NeedTarget=false");

            // Cast_Range_Lower：玩家技能仅脑电波投射 2 条（lower=2, upper=9.5）
            var naodian = SkillDataLoader.Load("player_academic_attack_naodianbotoushe");
            Check(naodian != null && Mathf.Abs(naodian.castRangeLower - 2f) < 0.001f
                  && Mathf.Abs(naodian.castRangeUpper - 9.5f) < 0.001f,
                  "顶层：脑电波投射 Cast_Range 2~9.5");
            var naodianEx = SkillDataLoader.Load("player_academic_attack_naodianbotoushe_ex");
            Check(naodianEx != null && Mathf.Abs(naodianEx.castRangeLower - 2f) < 0.001f,
                  "顶层：脑电波投射EX Cast_Range_Lower=2");

            var a1run = SkillDataLoader.Load("player_academic_attack_a1_run");
            Check(a1run != null && Mathf.Abs(a1run.backTowardsDecline - 0.5f) < 0.001f
                  && a1run.skillPosition == 3,
                  "顶层：学者 A1_run BackTowardsDecline=0.5 / SkillPosition=3");

            var left = SkillDataLoader.Load("monster_basilisk_left");
            Check(left != null && Mathf.Abs(left.castScopeShift + 105f) < 0.01f
                  && Mathf.Abs(left.castScope - 150f) < 0.01f,
                  "顶层：石化蜥蜴 Cast_Scope=150 / Shift=-105");

            // Result 多段循环字段
            var loop = SkillDataLoader.Load("broken_snake_skill_loop_firebreath");
            Check(loop != null && loop.results != null && loop.results.Count >= 1,
                  "Result：火焰吐息含判定");
            if (loop != null && loop.results != null && loop.results.Count >= 1)
            {
                var r = loop.results[0];
                Check(r.Loop && r.Loop_Count == 6 && Mathf.Abs(r.Cycle - 0.2f) < 0.01f,
                      "Result：Loop=true / Cycle≈0.2 / Loop_Count=6");
                Check(loop.resultLoop && loop.resultLoopCount == 6 && Mathf.Abs(loop.resultCycle - 0.2f) < 0.01f,
                      "Result：首条循环字段同步到便捷属性");
                Check(Mathf.Abs(loop.resultAt - 0.0667f) < 0.01f && Mathf.Abs(loop.resultRange - 10f) < 0.01f,
                      "Result：At≈0.067 / Range=10");
            }
        }

        /// <summary>Charge StandOnAtEnd/AimTarget、Hit FreezePresent、Warning Offset/AttackAll。</summary>
        private static void TestChargeHitAndWarningExtras()
        {
            var cube = SkillDataLoader.Load("monster_cube_spinrush_end");
            Check(cube != null && cube.charges != null && cube.charges.Count >= 1
                  && !cube.charges[0].StandOnAtEnd,
                  "Charge：Cube 旋转冲锋 StandOnAtEnd=false");

            var alfredo = SkillDataLoader.Load("monster_alfredo_attack_xuanfeng_loop");
            Check(alfredo != null && alfredo.charges != null && alfredo.charges.Count >= 1
                  && alfredo.charges[0].AimTarget,
                  "Charge：Alfredo 旋风 AimTarget=true");

            var a1 = SkillDataLoader.Load("player_warrior_attack_a1");
            Check(a1 != null && a1.charges != null && a1.charges.Count >= 1
                  && a1.charges[0].StandOnAtEnd && !a1.charges[0].AimTarget,
                  "Charge：缺省 StandOnAtEnd=true / AimTarget=false");

            var ice = SkillDataLoader.Load("monster_greendragon_lefticewave");
            bool iceOk = false;
            if (ice != null && ice.hits != null)
                for (int i = 0; i < ice.hits.Count; i++)
                    iceOk |= ice.hits[i].FreezePresent
                             && Mathf.Abs(ice.hits[i].FreezeDuration - 3f) < 0.01f;
            Check(iceOk, "Hit：绿龙左冰波 FreezePresent=true / FreezeDuration=3");

            var blue = SkillDataLoader.Load("monster_broo_attack_blue");
            bool blueOk = false;
            if (blue != null && blue.hits != null)
                for (int i = 0; i < blue.hits.Count; i++)
                    if (blue.hits[i].FreezeDuration > 0f) blueOk |= !blue.hits[i].FreezePresent;
            Check(blueOk, "Hit：未写 FreezePresent 时缺省 false（硬直相位冻结）");

            var cerb = SkillDataLoader.Load("monster_cerberos_eyeoflce");
            Check(cerb != null && cerb.warningAttackAll, "Warning：地狱犬 AttackAll=true");
            Check(cerb != null && Mathf.Abs(cerb.warningOffset.z - 8f) < 0.01f,
                  "Warning：OffsetZ=8");
            Check(cerb != null && Mathf.Abs(cerb.warningAt - 1f) < 0.01f
                  && Mathf.Abs(cerb.warningDuration - 1.8f) < 0.01f,
                  "Warning：At=1.0 / FxDuration=1.8");

            var darktouch = SkillDataLoader.Load("monster_broo_darktouch");
            Check(darktouch != null && !darktouch.warningAttackAll,
                  "Warning：未写 AttackAll 时缺省 false（精英 broo 预警）");
        }

        /// <summary>Result 多方向旋转/矩形角度偏移、MultipleAttackSupported、Ja.Point、PVP 脚本名。</summary>
        private static void TestResultRotationAndMultiAttack()
        {
            var golem = SkillDataLoader.Load("monster_halfgolem_attack");
            Check(golem != null && golem.results != null && golem.results.Count >= 1,
                  "Result 旋转：半石人含判定");
            if (golem != null && golem.results != null && golem.results.Count >= 1)
            {
                var r = golem.results[0];
                Check(r.Group && r.Clockwise && r.Group_Count == 3 && r.Angle_Step == 60,
                      "Result 旋转：Group/Clockwise/Step=60/GroupCount=3");
            }

            var lotus = SkillDataLoader.Load("monster_golem_lotus_centerlaser_nest");
            Check(lotus != null && lotus.results != null && lotus.results.Count >= 6,
                  "Result 偏移：多向激光 6 条");
            if (lotus != null && lotus.results != null && lotus.results.Count >= 6)
            {
                Check(!lotus.results[0].Sector_Type
                      && lotus.results[0].None_Sector_Angle_Shift == 14
                      && lotus.results[3].None_Sector_Angle_Shift == -50,
                      "Result 偏移：矩形 14° / -50° 已解析");
            }

            var archer = SkillDataLoader.Load("player_archer_attack");
            Check(archer != null && archer.multipleAttackSupported,
                  "MultipleAttackSupported：弓手普攻=true");
            Check(archer != null && Mathf.Abs(archer.jaPoint - 0.4667f) < 0.01f,
                  "Ja.Point：弓手普攻 0.467");
            var sorc = SkillDataLoader.Load("player_sorceress_attack");
            Check(sorc != null && sorc.multipleAttackSupported,
                  "MultipleAttackSupported：法师普攻=true");
            var warrior = SkillDataLoader.Load("player_warrior_attack_a1");
            Check(warrior != null && !warrior.multipleAttackSupported,
                  "MultipleAttackSupported：战士 A1=false");

            var charge = SkillDataLoader.Load("player_warrior_charge");
            Check(charge != null && charge.pvpScriptName == "Player_warrior_charge_pvp",
                  "PVP_Script_Name：战士冲锋");
        }

        /// <summary>FX 平行列表：At/End/Bone/Offset/Scale 一一对应。</summary>
        private static void TestFxDetails()
        {
            var duchi = SkillDataLoader.Load("player_academic_attack_duchi");
            Check(duchi != null && duchi.fxs != null, "FX：毒刺可加载");
            if (duchi != null && duchi.fxs != null)
            {
                int n = duchi.fxs.Count;
                Check(duchi.fxAts != null && duchi.fxAts.Count == n
                      && duchi.fxEnds != null && duchi.fxEnds.Count == n
                      && duchi.fxBones != null && duchi.fxBones.Count == n
                      && duchi.fxOffsets != null && duchi.fxOffsets.Count == n
                      && duchi.fxScales != null && duchi.fxScales.Count == n,
                      "FX：At/End/Bone/Offset/Scale 列表与 fxs 平行（" + n + " 条）");
                if (n > 1)
                {
                    Check(duchi.fxAts[1] > 0f, "FX：第 2 条 At>0，实际 " + duchi.fxAts[1].ToString("F2"));
                    Check(Mathf.Abs(duchi.fxScales[1].x - 1.1f) < 0.01f
                          && Mathf.Abs(duchi.fxOffsets[1].z - 4f) < 0.01f,
                          "FX：第 2 条 ScaleX=1.1 / OffsetZ=4");
                }
            }

            var shou = SkillDataLoader.Load("player_cleric_attack_chongjizhishou");
            Check(shou != null && shou.fxBones != null && shou.fxBones.Count > 0
                  && shou.fxBones[0] != null && shou.fxBones[0].Contains("Bip01 R Hand"),
                  "FX：冲击之手骨骼挂点 Bip01 R Hand");
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.82] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.82] FAIL " + label);
            }
        }
    }
}
