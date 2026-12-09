using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Table.Config;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.10 判定 / 投射物 / 受击状态机自测（纯 C#、固定步长、随机源注入）。
    ///
    /// 调用：Editor Play 中 execute_code 调 NewFramework.Combat.XResultHitTest.RunAll()。
    /// 覆盖：8 方向映射、Result 多段/分组/方向/去重、矩形判定、投射物直飞/穿透/爆炸/
    ///       追踪/连发/贴地、受击 5 状态 4 相位 3 方向、冻结/追加击/随机范围、技能事件接入。
    /// </summary>
    public static class XResultHitTest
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

            TestDirectionMapping();
            TestResultBasics();
            TestResultMulti();
            TestClockwiseAndSectorShift();
            TestRectDetector();
            TestProjectile();
            TestLongAttackParse();
            TestBeHit();
            TestSkillSink();

            bool ok = _pass == _total;
            string summary = "[P9-4.10] 判定/投射物/受击测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.10] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  方向映射
        // ============================================================

        private static void TestDirectionMapping()
        {
            Vector3 f = Vector3.forward;
            Check(XAttackDirection.ToKey(f, f) == "Forward", "方向：正前 → Forward");
            Check(XAttackDirection.ToKey(f, new Vector3(1f, 0f, 1f)) == "RightForward", "方向：右前 → RightForward");
            Check(XAttackDirection.ToKey(f, Vector3.right) == "Right", "方向：右 → Right");
            Check(XAttackDirection.ToKey(f, new Vector3(1f, 0f, -1f)) == "RightBack", "方向：右后 → RightBack");
            Check(XAttackDirection.ToKey(f, new Vector3(-1f, 0f, 1f)) == "LeftForward", "方向：左前 → LeftForward");
            Check(XAttackDirection.ToKey(f, Vector3.left) == "Left", "方向：左 → Left");
            Check(XAttackDirection.ToKey(f, new Vector3(-1f, 0f, -1f)) == "LeftBack", "方向：左后 → LeftBack");
            Check(XAttackDirection.ToKey(f, Vector3.back) == "Back", "方向：后 → Back");

            XResultData charge = NewResult(3f, 90f);
            charge.Affect_Direction = XResultAffectDirection.ChargeDir;

            var targets = new List<XCombatEntity> { NewEntity(1, 1, 1000f, new Vector3(0f, 0f, -2f)) };
            var attackRuntime = new XResultRuntime(charge, NewEntity(0, 0, 1000f, Vector3.zero), targets,
                NewSystem(), Vector3.zero, Vector3.forward);
            attackRuntime.Tick(0f);
            Check(attackRuntime.HitCount == 0, "方向：AttackDir 不命中身后目标");

            var chargeRuntime = new XResultRuntime(charge, NewEntity(0, 0, 1000f, Vector3.zero), targets,
                NewSystem(), Vector3.zero, Vector3.forward, Vector3.back);
            chargeRuntime.Tick(0f);
            Check(chargeRuntime.HitCount == 1, "方向：ChargeDir 取冲锋方向命中");
        }

        // ============================================================
        //  Result 基础
        // ============================================================

        private static void TestResultBasics()
        {
            XCombatSystem system = NewSystem();
            XCombatEntity attacker = NewEntity(0, 0, 1000f, Vector3.zero);

            var target = NewEntity(1, 1, 1000f, new Vector3(0f, 0f, 2f));
            int hits = 0;
            var runtime = new XResultRuntime(NewResult(3f, 360f), attacker,
                new List<XCombatEntity> { target }, system, Vector3.zero, Vector3.forward);
            runtime.OnHit += h => hits++;
            runtime.Tick(0f);

            Check(runtime.HitCount == 1 && hits == 1, "Result：单目标命中一次");
            Check(Near(target.CurrentHp, 900f), "Result：伤害倍率 1 → 扣 100");

            // 同一判定内重复目标去重
            var duplicate = new List<XCombatEntity> { target, target };
            XCombatEntity target2 = NewEntity(2, 1, 1000f, new Vector3(0f, 0f, 2f));
            var dedupeRuntime = RunResult(NewResult(3f, 360f), system, attacker, duplicate);
            Check(dedupeRuntime.HitCount == 1, "Result：同一判定对同一目标去重");

            // Attack_All
            XResultData all = NewResult(3f, 360f);
            all.Attack_All = true;
            var allRuntime = RunResult(all, system, attacker, new List<XCombatEntity>
            {
                NewEntity(3, 1, 1000f, new Vector3(0f, 0f, 2f)),
                NewEntity(4, 1, 1000f, new Vector3(1f, 0f, 2f)),
            });
            Check(allRuntime.HitCount == 2, "Result：Attack_All 命中范围内全部目标");

            // Attack_All=false 只打最近
            XCombatEntity near = NewEntity(5, 1, 1000f, new Vector3(0f, 0f, 1f));
            XCombatEntity far = NewEntity(6, 1, 1000f, new Vector3(0f, 0f, 2.5f));
            var nearestRuntime = RunResult(NewResult(3f, 360f), system, attacker, new List<XCombatEntity> { far, near });
            Check(nearestRuntime.HitCount == 1 && Near(near.CurrentHp, 900f) && Near(far.CurrentHp, 1000f),
                "Result：Attack_All=false 只命中最近目标");

            // 原版 Not_Selected（潜地/隐身窗口）：不可选中目标不命中，恢复后可选定
            XCombatEntity burrow = NewEntity(9, 1, 1000f, new Vector3(0f, 0f, 2f));
            bool untarg = true;
            burrow.IsUntargetable = () => untarg;
            var filterRuntime = RunResult(NewResult(3f, 360f), system, attacker, new List<XCombatEntity> { burrow });
            Check(filterRuntime.HitCount == 0 && Near(burrow.CurrentHp, 1000f),
                "Not_Selected：不可选中目标判定跳过");
            untarg = false;
            var afterRuntime = RunResult(NewResult(3f, 360f), system, attacker, new List<XCombatEntity> { burrow });
            Check(afterRuntime.HitCount == 1, "Not_Selected：窗口结束恢复可选定");

            // Attack_Only_Target
            XCombatEntity other = NewEntity(7, 1, 1000f, new Vector3(0f, 0f, 1.5f));
            XCombatEntity primary = NewEntity(8, 1, 1000f, new Vector3(0f, 0f, 2f));
            XResultData only = NewResult(3f, 360f);
            only.Attack_All = true;
            only.Attack_Only_Target = true;
            var onlyRuntime = new XResultRuntime(only, attacker, new List<XCombatEntity> { other, primary },
                system, Vector3.zero, Vector3.forward, null, primary);
            onlyRuntime.Tick(0f);
            Check(onlyRuntime.HitCount == 1 && Near(primary.CurrentHp, 900f) && Near(other.CurrentHp, 1000f),
                "Result：Attack_Only_Target 只命中主目标");

            // Low_Range
            XCombatEntity inner = NewEntity(9, 1, 1000f, new Vector3(0f, 0f, 1f));
            XCombatEntity outer = NewEntity(10, 1, 1000f, new Vector3(0f, 0f, 2.5f));
            XResultData low = NewResult(3f, 360f);
            low.Attack_All = true;
            low.Low_Range = 1.5f;
            var lowRuntime = RunResult(low, system, attacker, new List<XCombatEntity> { inner, outer });
            Check(lowRuntime.HitCount == 1 && Near(inner.CurrentHp, 1000f) && Near(outer.CurrentHp, 900f),
                "Result：Low_Range 排除近身目标");

            // Range
            XCombatEntity farTarget = NewEntity(11, 1, 1000f, new Vector3(0f, 0f, 3f));
            var rangeRuntime = RunResult(NewResult(2f, 360f), system, attacker, new List<XCombatEntity> { farTarget });
            Check(rangeRuntime.HitCount == 0, "Result：Range 外不命中");

            // 扇形角度
            XCombatEntity inCone = NewEntity(12, 1, 1000f, new Vector3(1f, 0f, 2f));
            XCombatEntity outCone = NewEntity(13, 1, 1000f, new Vector3(2f, 0f, 0f));
            var coneRuntime = RunResult(NewResult(3f, 60f), system, attacker, new List<XCombatEntity> { inCone, outCone });
            Check(coneRuntime.HitCount == 1 && Near(inCone.CurrentHp, 900f) && Near(outCone.CurrentHp, 1000f),
                "Result：扇形张角过滤");

            // 原点前向偏移
            XCombatEntity offsetTarget = NewEntity(14, 1, 1000f, new Vector3(0f, 0f, 4f));
            XResultData offset = NewResult(1.5f, 360f);
            offset.Offset_Z = 2f;
            var offsetRuntime = RunResult(offset, system, attacker, new List<XCombatEntity> { offsetTarget });
            Check(offsetRuntime.HitCount == 1, "Result：Offset_Z 前移判定原点");

            XResultData noOffset = NewResult(1.5f, 360f);
            var noOffsetRuntime = RunResult(noOffset, system, NewEntity(90, 0, 1000f, Vector3.zero),
                new List<XCombatEntity> { NewEntity(15, 1, 1000f, new Vector3(0f, 0f, 4f)) });
            Check(noOffsetRuntime.HitCount == 0, "Result：无偏移时距离不足不命中");
        }

        // ============================================================
        //  Result 多段/分组
        // ============================================================

        private static void TestResultMulti()
        {
            XCombatSystem system = NewSystem();
            XCombatEntity attacker = NewEntity(0, 0, 1000f, Vector3.zero);

            // Loop 两段
            XCombatEntity loopTarget = NewEntity(1, 1, 1000f, new Vector3(0f, 0f, 2f));
            XResultData loop = NewResult(3f, 360f);
            loop.Loop = true;
            loop.Loop_Count = 2;
            loop.Cycle = 0.1f;
            var loopRuntime = new XResultRuntime(loop, attacker, new List<XCombatEntity> { loopTarget },
                system, Vector3.zero, Vector3.forward);
            loopRuntime.Tick(0f);
            Check(loopRuntime.HitCount == 1, "Loop：首段立即命中");
            loopRuntime.Tick(0.09f);
            Check(loopRuntime.HitCount == 1, "Loop：未到 Cycle 不重复");
            loopRuntime.Tick(0.02f);
            Check(loopRuntime.HitCount == 2, "Loop：Cycle 到达后第二段命中");
            Check(Near(loopTarget.CurrentHp, 800f), "Loop：两段伤害累计");
            Check(loopRuntime.IsFinished, "Loop：全部段结束后完成");

            // Group 三方向
            XCombatEntity left = NewEntity(2, 1, 1000f, AnglePosition(-30f, 2.5f));
            XCombatEntity front = NewEntity(3, 1, 1000f, AnglePosition(0f, 2.5f));
            XCombatEntity right = NewEntity(4, 1, 1000f, AnglePosition(30f, 2.5f));
            XResultData group = NewResult(3f, 20f);
            group.Group = true;
            group.Group_Count = 3;
            group.Deviation_Angle = -30;
            group.Angle_Step = 30;
            group.Time_Step = 0.05f;
            group.Attack_All = true;
            var groupRuntime = new XResultRuntime(group, attacker,
                new List<XCombatEntity> { left, front, right }, system, Vector3.zero, Vector3.forward);
            groupRuntime.Tick(0f);
            Check(groupRuntime.HitCount == 1, "Group：第一组立即命中");
            groupRuntime.Tick(0.06f);
            Check(groupRuntime.HitCount == 2, "Group：Time_Step 后第二组命中");
            groupRuntime.Tick(0.06f);
            Check(groupRuntime.HitCount == 3 && Near(left.CurrentHp, 900f)
                && Near(front.CurrentHp, 900f) && Near(right.CurrentHp, 900f),
                "Group：三方向分别命中各自目标");
        }

        // ============================================================
        //  多方向步进 / 矩形角度偏移
        // ============================================================

        /// <summary>Clockwise 决定 Group 步进方向；None_Sector_Angle_Shift 旋转矩形判定朝向。</summary>
        private static void TestClockwiseAndSectorShift()
        {
            var attacker = NewEntity(0, 0, 1000f, Vector3.zero);

            // Clockwise=true：第二组转到 -30°，命中左侧目标，右侧不命中
            XCombatEntity left = NewEntity(1, 1, 1000f, AnglePosition(-30f, 2f));
            XCombatEntity right = NewEntity(2, 1, 1000f, AnglePosition(30f, 2f));
            var clock = NewResult(3f, 20f);
            clock.Group = true;
            clock.Group_Count = 2;
            clock.Angle_Step = 30;
            clock.Time_Step = 0.05f;
            clock.Clockwise = true;
            var clockRuntime = new XResultRuntime(clock, attacker,
                new List<XCombatEntity> { left, right }, NewSystem(), Vector3.zero, Vector3.forward);
            clockRuntime.Tick(0.1f);
            Check(Near(left.CurrentHp, 900f) && Near(right.CurrentHp, 1000f),
                  "Clockwise：第二方向步进为 -30°，命中左侧目标");

            // 对照：Clockwise=false → +30°，命中右侧
            XCombatEntity left2 = NewEntity(3, 1, 1000f, AnglePosition(-30f, 2f));
            XCombatEntity right2 = NewEntity(4, 1, 1000f, AnglePosition(30f, 2f));
            var normal = NewResult(3f, 20f);
            normal.Group = true;
            normal.Group_Count = 2;
            normal.Angle_Step = 30;
            normal.Time_Step = 0.05f;
            var normalRuntime = new XResultRuntime(normal, attacker,
                new List<XCombatEntity> { left2, right2 }, NewSystem(), Vector3.zero, Vector3.forward);
            normalRuntime.Tick(0.1f);
            Check(Near(right2.CurrentHp, 900f) && Near(left2.CurrentHp, 1000f),
                  "Clockwise=false：第二方向步进 +30°，命中右侧目标");

            // 矩形 + None_Sector_Angle_Shift=90：朝前矩形转向 +X 命中侧向目标
            XCombatEntity side = NewEntity(5, 1, 1000f, new Vector3(3f, 0f, 0f));
            var rect = NewResult(5f, 2f);
            rect.Sector_Type = false;
            rect.None_Sector_Angle_Shift = 90;
            var rectRuntime = new XResultRuntime(rect, attacker,
                new List<XCombatEntity> { side }, NewSystem(), Vector3.zero, Vector3.forward);
            rectRuntime.Tick(0.02f);
            Check(Near(side.CurrentHp, 900f), "None_Sector_Angle_Shift=90：矩形转向 +X 命中");

            // 对照：无偏移时朝前矩形不命中侧向目标
            XCombatEntity side2 = NewEntity(6, 1, 1000f, new Vector3(3f, 0f, 0f));
            var rect2 = NewResult(5f, 2f);
            rect2.Sector_Type = false;
            var rectRuntime2 = new XResultRuntime(rect2, attacker,
                new List<XCombatEntity> { side2 }, NewSystem(), Vector3.zero, Vector3.forward);
            rectRuntime2.Tick(0.02f);
            Check(Near(side2.CurrentHp, 1000f), "None_Sector_Angle_Shift=0：朝前矩形不命中侧向目标");
        }

        // ============================================================
        //  矩形判定
        // ============================================================

        private static void TestRectDetector()
        {
            XHitQuery rect = XHitQuery.Rect(Vector3.zero, Vector3.forward, 1f, 4f);

            Check(XHitDetector.Contains(rect, NewEntity(1, 1, 100f, new Vector3(0.8f, 0f, 2f))),
                "矩形：半宽内命中");
            Check(!XHitDetector.Contains(rect, NewEntity(2, 1, 100f, new Vector3(2f, 0f, 2f))),
                "矩形：宽度外不命中");
            Check(XHitDetector.Contains(rect, NewEntity(3, 1, 100f, new Vector3(0f, 0f, 3.8f))),
                "矩形：末端叠加受击半径命中");

            XCombatEntity attacker = NewEntity(0, 0, 1000f, Vector3.zero);
            XCombatEntity inside = NewEntity(4, 1, 1000f, new Vector3(0.8f, 0f, 2f));
            XCombatEntity outside = NewEntity(5, 1, 1000f, new Vector3(2f, 0f, 2f));
            XResultData data = NewResult(4f, 2f);
            data.Sector_Type = false;
            data.Attack_All = true;
            var runtime = RunResult(data, NewSystem(), attacker, new List<XCombatEntity> { inside, outside });
            Check(runtime.HitCount == 1 && Near(inside.CurrentHp, 900f) && Near(outside.CurrentHp, 1000f),
                "矩形：Result 矩形判定只命中框内目标");
        }

        // ============================================================
        //  投射物
        // ============================================================

        private static void TestProjectile()
        {
            XCombatSystem system = NewSystem();
            XCombatEntity owner = NewEntity(0, 0, 1000f, Vector3.zero);

            XCombatEntity target = NewEntity(1, 1, 1000f, new Vector3(0f, 0f, 1.5f));
            XProjectileRuntime single = NewProjectile(owner, new List<XCombatEntity> { target }, NewBullet());
            single.Tick(0.1f);
            Check(single.HitCount == 1 && Near(target.CurrentHp, 900f), "投射物：直飞命中扣血");
            Check(!single.IsActive && !single.IsShotActive, "投射物：TriggerOnce 命中后结束");

            XCombatEntity first = NewEntity(2, 1, 1000f, new Vector3(0f, 0f, 1.5f));
            XCombatEntity second = NewEntity(3, 1, 1000f, new Vector3(0f, 0f, 3.5f));
            XProjectileRuntime once = NewProjectile(owner, new List<XCombatEntity> { first, second }, NewBullet());
            once.Tick(0.1f);
            once.Tick(0.3f);
            Check(once.HitCount == 1 && Near(second.CurrentHp, 1000f), "投射物：TriggerOnce 不穿透后续目标");

            XLongAttackResultData pierceData = NewBullet();
            pierceData.TriggerOnce = false;
            pierceData.Lifetime = 1f;
            XProjectileRuntime pierce = NewProjectile(owner, new List<XCombatEntity> { first, second }, pierceData);
            pierce.Tick(0.1f);
            pierce.Tick(0.3f);
            Check(pierce.HitCount == 2 && Near(second.CurrentHp, 900f), "投射物：穿透命中多个目标");

            XCombatEntity endTarget = NewEntity(4, 1, 1000f, new Vector3(0f, 0f, 2f));
            XLongAttackResultData endData = NewBullet();
            endData.TriggerAtEnd = true;
            endData.Lifetime = 0.2f;
            endData.Radius = 1f;
            XProjectileRuntime atEnd = NewProjectile(owner, new List<XCombatEntity> { endTarget }, endData);
            atEnd.Tick(0.1f);
            Check(atEnd.HitCount == 0, "投射物：TriggerAtEnd 飞行途中不判定");
            atEnd.Tick(0.11f);
            Check(atEnd.HitCount == 1 && Near(endTarget.CurrentHp, 900f), "投射物：TriggerAtEnd 结束时爆炸命中");

            XProjectileRuntime expire = NewProjectile(owner, new List<XCombatEntity>(), NewBullet());
            expire.Tick(5f);
            Check(!expire.IsActive, "投射物：Lifetime 到期结束");

            XCombatEntity homingTarget = NewEntity(5, 1, 1000f, new Vector3(3f, 0f, 3f));
            XLongAttackResultData homingData = NewBullet();
            homingData.Velocity = 5f;
            homingData.Follow = true;
            homingData.Turn_Speed = 720f;
            homingData.Lifetime = 2f;
            XProjectileRuntime homing = NewProjectile(owner, new List<XCombatEntity> { homingTarget }, homingData);
            for (int i = 0; i < 120 && homing.IsActive; i++) homing.Tick(Dt);
            Check(homing.HitCount == 1 && !homing.IsActive, "投射物：追踪目标并命中");

            XLongAttackResultData angleData = NewBullet();
            angleData.FireAngle = 90;
            angleData.Velocity = 1f;
            angleData.Lifetime = 0.1f;
            XProjectileRuntime angle = NewProjectile(owner, new List<XCombatEntity>(), angleData);
            angle.Tick(0.1f);
            Check(angle.Position.x > 0.08f && Mathf.Abs(angle.Position.z) < 0.01f, "投射物：FireAngle 改变发射方向");

            XLongAttackResultData terrainData = NewBullet();
            terrainData.Velocity = 1f;
            terrainData.Lifetime = 0.1f;
            XProjectileRuntime terrain = new XProjectileRuntime(terrainData, owner, system,
                new List<XCombatEntity>(), Vector3.zero, Vector3.forward, null, p => 5f);
            terrain.Tick(0.1f);
            Check(Near(terrain.Position.y, 5f), "投射物：FlyWithTerrain 贴合地形高度");

            XCombatEntity refineTarget = NewEntity(6, 1, 1000f, new Vector3(0f, 0f, 1f));
            XLongAttackResultData refineData = NewBullet();
            refineData.Velocity = 10f;
            refineData.Lifetime = 0.1f;
            refineData.Refine_Count = 2;
            refineData.Refine_Cycle = 0.1f;
            int refineEvents = 0;
            XProjectileRuntime refine = NewProjectile(owner, new List<XCombatEntity> { refineTarget }, refineData);
            refine.OnRefine += i => refineEvents++;
            refine.Tick(0.1f);
            refine.Tick(0.1f);
            refine.Tick(0.1f);
            Check(refine.HitCount == 3 && refine.RefineFired == 2 && refineEvents == 2,
                "投射物：Refine 连发 3 发命中");
            Check(!refine.IsActive, "投射物：连发完毕结束");

            XLongAttackResultData ghostData = NewBullet();
            ghostData.WithCollision = false;
            XCombatEntity ghostTarget = NewEntity(7, 1, 1000f, new Vector3(0f, 0f, 1f));
            XProjectileRuntime ghost = NewProjectile(owner, new List<XCombatEntity> { ghostTarget }, ghostData);
            ghost.Tick(0.1f);
            Check(ghost.HitCount == 0 && Near(ghostTarget.CurrentHp, 1000f), "投射物：WithCollision=false 不结算");

            // 原版 55 条 WithCollision=false 中 51 条同时 TriggerAtEnd=true：到点仍要爆炸判定
            XCombatEntity blastTarget = NewEntity(8, 1, 1000f, new Vector3(0f, 0f, 2f));
            XLongAttackResultData blastData = NewBullet();
            blastData.WithCollision = false;
            blastData.TriggerAtEnd = true;
            blastData.Lifetime = 0.2f;
            blastData.Radius = 1f;
            XProjectileRuntime blast = NewProjectile(owner, new List<XCombatEntity> { blastTarget }, blastData);
            blast.Tick(0.1f);
            Check(blast.HitCount == 0 && Near(blastTarget.CurrentHp, 1000f), "投射物：无碰撞 AOE 飞行途中不判定");
            blast.Tick(0.11f);
            Check(blast.HitCount == 1 && Near(blastTarget.CurrentHp, 900f), "投射物：无碰撞 AOE 到点仍爆炸");
        }

        // ============================================================
        //  LongAttack 数据解析（原版字段接入）
        // ============================================================

        /// <summary>取技能里第一条带投射物数据的 Result。</summary>
        private static XLongAttackResultData FirstLongAttack(NewFramework.OriginalRes.SkillDataLoader.XSkillData raw)
        {
            if (raw == null || raw.results == null) return null;
            for (int i = 0; i < raw.results.Count; i++)
                if (raw.results[i] != null && raw.results[i].LongAttackData != null)
                    return raw.results[i].LongAttackData;
            return null;
        }

        /// <summary>原版 LongAttackData 字段接入：穿透/碰撞/贴地/发射偏移/连发/命中地面 FX。</summary>
        private static void TestLongAttackParse()
        {
            var pierceRaw = NewFramework.OriginalRes.SkillDataLoader.Load("player_academic_attack_aiqingbingdu");
            XLongAttackResultData pierce = FirstLongAttack(pierceRaw);
            Check(pierce != null, "解析：无敌球 LongAttackData");
            if (pierce != null)
            {
                Check(!pierce.TriggerOnce, "解析：无敌球 TriggerOnce=false（穿透）");
                Check(pierce.WithCollision, "解析：缺省 WithCollision=true");
                Check(pierce.FlyWithTerrain, "解析：缺省 FlyWithTerrain=true");
                Check(pierce.End_Fx == "Player_academic_attack_aiqingbingdu_Clip03",
                      "解析：End_Fx 末段 " + pierce.End_Fx);
            }

            var refineRaw = NewFramework.OriginalRes.SkillDataLoader.Load("player_academic_attack_bingxueliantian");
            XLongAttackResultData refine = FirstLongAttack(refineRaw);
            Check(refine != null, "解析：冰吸血连天 LongAttackData");
            if (refine != null)
            {
                Check(refine.Refine_Count == 6 && Mathf.Abs(refine.Refine_Cycle - 0.8f) < 0.01f,
                      "解析：连发 6 次 / 0.8s，实际 " + refine.Refine_Count + " / " + refine.Refine_Cycle.ToString("F2"));
                Check(Mathf.Abs(refine.At_Y + 0.43f) < 0.01f && Mathf.Abs(refine.At_Z - 5f) < 0.01f,
                      "解析：发射点偏移 At_Y=" + refine.At_Y.ToString("F2") + " At_Z=" + refine.At_Z.ToString("F2"));
                Check(!refine.TriggerOnce, "解析：冰吸血连天穿透");
            }

            var arrowRaw = NewFramework.OriginalRes.SkillDataLoader.Load("player_archer_attack_baozhajianshi");
            Check(arrowRaw != null && arrowRaw.results != null && arrowRaw.results.Count >= 2,
                  "解析：爆裂箭矢两段判定");
            if (arrowRaw != null && arrowRaw.results != null && arrowRaw.results.Count >= 2)
            {
                XLongAttackResultData first = arrowRaw.results[0].LongAttackData;
                XLongAttackResultData second = arrowRaw.results[1].LongAttackData;
                Check(first != null && Mathf.Abs(first.At_Y + 0.5f) < 0.01f && !first.TriggerOnce,
                      "解析：第一段 At_Y=-0.5 且穿透");
                Check(second != null && !second.WithCollision && second.TriggerAtEnd && !second.FlyWithTerrain,
                      "解析：第二段 无碰撞 / 结束爆炸 / 不贴地");
                Check(second != null && second.HitGround_Fx == "Player_archer_attack_baozhajianshi_Clip02"
                      && Mathf.Abs(second.HitGroundFx_LifeTime - 4f) < 0.01f,
                      "解析：命中地面 FX 与时长");
                // 原版音效通道：飞行 Motion（世界空间）/ 第二段结束音也是 Motion
                Check(first != null && first.Audio_Channel == NewFramework.Platform.AudioChannel.Motion,
                      "解析：爆裂箭矢飞行音效通道 Motion");
                Check(second != null && second.End_Audio_Channel == NewFramework.Platform.AudioChannel.Motion,
                      "解析：爆裂箭矢结束音效通道 Motion");
            }

            var penshe = NewFramework.OriginalRes.SkillDataLoader.Load("player_academic_attack_penshe");
            bool axisOk = false;
            if (penshe != null && penshe.cameraEffects != null)
            {
                for (int i = 0; i < penshe.cameraEffects.Count; i++)
                {
                    var cam = penshe.cameraEffects[i];
                    if (cam == null || cam.Time < 0.49f || cam.Time > 0.51f) continue;
                    axisOk = !cam.ShakeX && !cam.ShakeY && !cam.ShakeZ && Mathf.Abs(cam.FovAmp - 2f) < 0.01f;
                }
            }
            Check(axisOk, "解析：震屏轴开关（喷沙仅 FOV，三轴 false）");

            // 编译链路：投射物走 LongAttackData 结算，段倍率/受击参数必须带进弹丸数据
            SkillEntry aiqing;
            Check(SkillLibrary.TryGet("player_academic_attack_aiqingbingdu", out aiqing)
                  && aiqing.Data != null, "解析：无敌球技能编译");
            XResultData projectileResult = null;
            if (aiqing != null && aiqing.Data != null)
            {
                for (int s = 0; s < aiqing.Data.Segments.Count; s++)
                {
                    var events = aiqing.Data.Segments[s].Events;
                    for (int e = 0; e < events.Count; e++)
                    {
                        var payload = events[e].Payload as XResultData;
                        if (payload != null && payload.LongAttackData != null) projectileResult = payload;
                    }
                }
            }
            Check(projectileResult != null, "编译：无敌球 Result 带投射物数据");
            if (projectileResult != null)
            {
                Check(projectileResult.LongAttackData.DamageRate > 0f
                      && Mathf.Abs(projectileResult.LongAttackData.DamageRate - projectileResult.DamageRate) < 0.001f,
                      "编译：弹丸倍率随段倍率");
                Check(projectileResult.LongAttackData.Hit != null
                      && projectileResult.LongAttackData.Hit.Time_Present_Straight > 0f,
                      "编译：弹丸受击参数带入");
            }
        }

        // ============================================================
        //  受击状态机
        // ============================================================

        private static void TestBeHit()
        {
            // Hit_Back：Present → Hard → GetUp
            XCombatEntity back = NewEntity(1, 1, 1000f, Vector3.zero);
            XHitData backHit = new XHitData
            {
                Offset = 2f,
                Time_Present_Straight = 0.1f,
                Time_Hard_Straight = 0.2f,
                Time_GetUp_Straight = 0.1f,
            };
            var backMachine = new XBeHitStateMachine(back, backHit, Vector3.forward);
            Check(backMachine.State == XBeHitState.Hit_Back && backMachine.Phase == XBeHitPhase.Hit_Present,
                "受击：后仰起始相位 Present");
            backMachine.Tick(0.05f);
            Check(Near(back.Position.z, 1f), "受击：Present 期间水平位移推进");
            backMachine.Tick(0.05f);
            Check(backMachine.Phase == XBeHitPhase.Hit_Hard && Near(back.Position.z, 2f),
                "受击：Present → Hard 且位移到位");
            backMachine.Tick(0.2f);
            Check(backMachine.Phase == XBeHitPhase.Hit_GetUp, "受击：Hard → GetUp");
            backMachine.Tick(0.1f);
            Check(!backMachine.IsActive && Near(back.Position.y, 0f), "受击：GetUp 结束回到地面");

            // Hit_Fly：Present → Landing，上抛后落地
            XCombatEntity fly = NewEntity(2, 1, 1000f, Vector3.zero);
            XHitData flyHit = new XHitData
            {
                Height = 2f,
                Offset = 2f,
                Time_Present_Straight = 0.1f,
                Time_Landing_Straight = 0.2f,
                Time_Hard_Straight = 0.1f,
                Time_GetUp_Straight = 0.1f,
            };
            var flyMachine = new XBeHitStateMachine(fly, flyHit, Vector3.forward);
            Check(flyMachine.State == XBeHitState.Hit_Fly, "受击：Height>0 → Hit_Fly");
            flyMachine.Tick(0.15f);
            Check(flyMachine.Phase == XBeHitPhase.Hit_Landing && flyMachine.VerticalOffset > 1.9f,
                "受击：击飞上抛峰值");
            flyMachine.Tick(0.15f);
            Check(flyMachine.Phase == XBeHitPhase.Hit_Hard && Near(flyMachine.VerticalOffset, 0f)
                && Near(fly.Position.z, 2f), "受击：落地后进入 Hard 且高度归零");
            flyMachine.Tick(0.3f);
            Check(!flyMachine.IsActive && Near(fly.Position.y, 0f), "受击：击飞流程结束回到地面");

            // Hit_Roll
            XCombatEntity roll = NewEntity(3, 1, 1000f, Vector3.zero);
            XHitData rollHit = new XHitData
            {
                State = XBeHitState.Hit_Roll,
                Offset = 2f,
                Time_Present_Straight = 0.1f,
                Time_Landing_Straight = 0.2f,
                Time_Hard_Straight = 0.1f,
                Time_GetUp_Straight = 0.1f,
            };
            var rollMachine = new XBeHitStateMachine(roll, rollHit, Vector3.forward);
            Check(rollMachine.State == XBeHitState.Hit_Roll, "受击：State=Hit_Roll 生效");
            rollMachine.Tick(0.15f);
            Check(rollMachine.Phase == XBeHitPhase.Hit_Landing, "受击：翻滚经过 Landing 相位");

            // Hit_Freezed（原版缺省 FreezePresent=false → 冻结落在硬直相位）
            XCombatEntity freezed = NewEntity(4, 1, 1000f, Vector3.zero);
            XHitData freezeHit = new XHitData
            {
                FreezeDuration = 0.5f,
                Time_Present_Straight = 0.1f,
                Time_Hard_Straight = 0.2f,
                Time_GetUp_Straight = 0.1f,
            };
            var freezeMachine = new XBeHitStateMachine(freezed, freezeHit, Vector3.forward);
            Check(freezeMachine.State == XBeHitState.Hit_Freezed, "受击：FreezeDuration → Hit_Freezed");
            Check(Near(freezeMachine.TotalDuration, 0.9f), "受击：冻结延长总时长");
            freezeMachine.Tick(0.15f);
            Check(freezeMachine.Phase == XBeHitPhase.Hit_Hard,
                "受击：FreezePresent=false 冻结发生在 Hard 相位");
            freezeMachine.Tick(0.5f);
            Check(freezeMachine.Phase == XBeHitPhase.Hit_Hard, "受击：冻结期间停留 Hard");
            freezeMachine.Tick(0.2f);
            Check(freezeMachine.Phase == XBeHitPhase.Hit_GetUp, "受击：冻结结束进入 GetUp");

            // FreezePresent=true：冻结落在 Present 相位（实测 8 条显式 true）
            XCombatEntity freezePresent = NewEntity(7, 1, 1000f, Vector3.zero);
            XHitData presentHit = new XHitData
            {
                FreezeDuration = 0.5f,
                FreezePresent = true,
                Time_Present_Straight = 0.1f,
                Time_Hard_Straight = 0.2f,
                Time_GetUp_Straight = 0.1f,
            };
            var presentMachine = new XBeHitStateMachine(freezePresent, presentHit, Vector3.forward);
            Check(Near(presentMachine.TotalDuration, 0.9f), "受击：Present 冻结总时长一致");
            presentMachine.Tick(0.3f);
            Check(presentMachine.Phase == XBeHitPhase.Hit_Present,
                "受击：FreezePresent=true 冻结停留在 Present");

            // Hit_Free
            XCombatEntity free = NewEntity(5, 1, 1000f, Vector3.zero);
            XHitData freeHit = new XHitData { State = XBeHitState.Hit_Free, Time_Present_Straight = 0.1f };
            var freeMachine = new XBeHitStateMachine(free, freeHit, Vector3.forward);
            freeMachine.Tick(0.05f);
            Check(freeMachine.Phase == XBeHitPhase.Hit_Present, "受击：Hit_Free 仅 Present");
            freeMachine.Tick(0.05f);
            Check(!freeMachine.IsActive, "受击：Hit_Free 结束");

            // 三方向动画
            XCombatEntity dirEntity = NewEntity(6, 1, 1000f, Vector3.zero);
            dirEntity.Forward = Vector3.forward;
            Check(NewMachine(dirEntity, Vector3.forward).Animation == XBeHitState_Animation.Hit_Back_Front,
                "受击：正面受击 → Front");
            Check(NewMachine(dirEntity, Vector3.right).Animation == XBeHitState_Animation.Hit_Back_Right,
                "受击：右侧受击 → Right");
            Check(NewMachine(dirEntity, Vector3.left).Animation == XBeHitState_Animation.Hit_Back_Left,
                "受击：左侧受击 → Left");

            // 随机范围
            XHitData randomHit = new XHitData { Random_Range = 20f };
            Vector3 baseDir = XAttackDirection.Rotate(Vector3.forward, 30f);
            Check(new XBeHitStateMachine(dirEntity, randomHit, baseDir, () => 1f).Animation
                == XBeHitState_Animation.Hit_Back_Right, "受击：随机 +20° 仍为 Right");
            Check(new XBeHitStateMachine(dirEntity, randomHit, baseDir, () => 0f).Animation
                == XBeHitState_Animation.Hit_Back_Front, "受击：随机 -20° 收回到 Front");

            // 追加击
            XCombatEntity extra = NewEntity(7, 1, 1000f, Vector3.zero);
            XHitData extraHit = new XHitData
            {
                Time_Present_Straight = 0.1f,
                Time_Hard_Straight = 0.5f,
                Additional_Hit_Count = 2,
                Additional_Hit_Interval = 0.1f,
                Additional_Hit_Offset = 0.5f,
            };
            int extraEvents = 0;
            var extraMachine = new XBeHitStateMachine(extra, extraHit, Vector3.forward);
            extraMachine.OnAdditionalHit += i => extraEvents++;
            extraMachine.Tick(0.1f);
            Check(extraMachine.Phase == XBeHitPhase.Hit_Hard, "受击：进入 Hard 准备追加击");
            extraMachine.Tick(0.05f);
            Check(extraMachine.ExtraHitsFired == 1 && Near(extra.Position.z, 0.5f), "受击：首次追加击位移");
            extraMachine.Tick(0.1f);
            Check(extraMachine.ExtraHitsFired == 2 && extraEvents == 2 && Near(extra.Position.z, 1f),
                "受击：追加击按间隔触发");

            // 受击 Fx 挂点
            XHitData fxHit = new XHitData { Fx = "hit_fx", Fx_Follow = true };
            var fxMachine = new XBeHitStateMachine(NewEntity(8, 1, 1000f, Vector3.zero), fxHit, Vector3.forward);
            Check(fxMachine.FxKey == "hit_fx" && fxMachine.FxFollow, "受击：Fx 挂点数据可读");
        }

        // ============================================================
        //  技能事件接入
        // ============================================================

        private static void TestSkillSink()
        {
            XCombatSystem system = NewSystem();
            XCombatEntity attacker = NewEntity(0, 0, 1000f, Vector3.zero);
            var target = NewEntity(1, 1, 1000f, new Vector3(0f, 0f, 2f));

            XResultData result = NewResult(3f, 360f);
            var data = new XSkillData { Id = 1, Name = "P9-4.10", Type = XSkillType.Arts, Cooldown = 0f };
            var segment = new XSkillSegment { WindUp = 0f, Active = 0.05f, Recovery = 0.05f };
            segment.Events.Add(new XSkillTimelineEvent(XSkillEventType.Result, 0f, "hit", result));
            data.Segments.Add(segment);

            var sink = new XResultSkillSink(attacker, system,
                () => new List<XCombatEntity> { target },
                () => Vector3.zero,
                () => Vector3.forward);
            int resultStarted = 0;
            int beHitStarted = 0;
            int beHitPhases = 0;
            sink.OnResultStarted += r => resultStarted++;
            sink.OnBeHitStarted += (e, m) => beHitStarted++;
            sink.OnBeHitPhaseChanged += (e, p) => beHitPhases++;

            var machine = new XSkillStateMachine(data);
            machine.AddEventSink(sink);
            string reason;
            Check(machine.TryCast(out reason), "接入：技能起手成功");
            machine.Tick(0.02f);
            sink.Tick(0.02f);

            Check(resultStarted == 1, "接入：时间轴 Result 事件启动判定");
            Check(Near(target.CurrentHp, 900f), "接入：判定命中真实扣血");
            Check(beHitStarted == 1 && sink.BeHits.Count == 1, "接入：命中后自动创建受击状态机");

            sink.Tick(0.05f);
            Check(beHitPhases >= 1, "接入：受击状态机相位事件已派发");

            // 投射物事件
            var projectile = new XLongAttackResultData
            {
                Velocity = 10f,
                Lifetime = 0.2f,
                Radius = 0.5f,
                TriggerOnce = true,
            };
            int projectileStarted = 0;
            sink.OnProjectileStarted += p => projectileStarted++;
            sink.OnResult(new XSkillTimelineEvent(XSkillEventType.Result, 0f, "bullet", projectile), false);
            Check(projectileStarted == 1 && sink.Projectiles.Count == 1, "接入：Result 事件可发射投射物");
            sink.Tick(0.1f);
            Check(sink.Projectiles.Count == 0 && Near(target.CurrentHp, 800f), "接入：投射物命中后扣血并清理");

            // 旧受击反馈不回归
            XCombatEntity legacy = NewEntity(2, 1, 1000f, new Vector3(0f, 0f, 1f));
            var reaction = new XHitReaction(legacy, 0.25f, 0.5f);
            reaction.Apply(Vector3.zero);
            Check(reaction.IsStaggered && Near(legacy.Position.z, 1.5f), "回归：XHitReaction 击退仍生效");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XResultData NewResult(float range, float scope)
        {
            return new XResultData
            {
                Range = range,
                Scope = scope,
                DamageRate = 1f,
                Hit = new XHitData(),
            };
        }

        private static XResultRuntime RunResult(XResultData data, XCombatSystem system, XCombatEntity attacker,
                                                List<XCombatEntity> targets)
        {
            var runtime = new XResultRuntime(data, attacker, targets, system, Vector3.zero, Vector3.forward);
            runtime.Tick(0f);
            return runtime;
        }

        private static XLongAttackResultData NewBullet()
        {
            return new XLongAttackResultData
            {
                Velocity = 10f,
                Lifetime = 0.5f,
                Radius = 0.5f,
                TriggerOnce = true,
                DamageRate = 1f,
                Hit = new XHitData(),
            };
        }

        private static XProjectileRuntime NewProjectile(XCombatEntity owner, List<XCombatEntity> targets,
                                                        XLongAttackResultData data)
        {
            XCombatEntity primary = targets != null && targets.Count > 0 ? targets[0] : null;
            return new XProjectileRuntime(data, owner, NewSystem(), targets, Vector3.zero, Vector3.forward, primary);
        }

        private static XBeHitStateMachine NewMachine(XCombatEntity entity, Vector3 direction)
        {
            return new XBeHitStateMachine(entity, new XHitData(), direction);
        }

        private static Vector3 AnglePosition(float degrees, float radius)
        {
            return XAttackDirection.Rotate(Vector3.forward, degrees) * radius;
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

        private static bool Near(float a, float b)
        {
            return Mathf.Abs(a - b) < 0.01f;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.10] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.10] FAIL " + label);
            }
        }
    }
}
