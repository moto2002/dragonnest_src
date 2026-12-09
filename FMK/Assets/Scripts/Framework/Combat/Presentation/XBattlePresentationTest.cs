using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Effect;

namespace NewFramework.Combat.Presentation
{
    /// <summary>
    /// P9-4.11 表现层自测（Editor Play 中调用 RunAll）。
    /// 覆盖：动画对齐/攻速、动画状态切换、Animator 缺失降级、Fx 骨骼/偏移/缩放/跟随/贴地/
    ///       Combined 阶段化、Audio、Camera 震动/FOV、Warning 圈/矩形/全屏、Mob 生命周期、
    ///       Manipulation 位移同步、伤害飘字/血条/受击提示/技能冷却。
    /// </summary>
    public static class XBattlePresentationTest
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

            TestAnimationAlignment();
            TestAnimationStateController();
            TestAnimatorDegrade();
            TestFxProceduralFallback();
            TestFxSink();
            TestAudioAndCameraWarningSink();
            TestCombinedGating();
            TestMobLifecycle();
            TestManipulation();
            TestCameraRuntime();
            TestWarningLifecycle();
            TestFeedbackUI();

            bool ok = _pass == _total;
            string summary = "[P9-4.11] 动画与战斗表现层测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.11] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  动画
        // ============================================================

        private static void TestAnimationAlignment()
        {
            Check(Near(XAnimationAlignment.MatchSpeed(0.4f, 0.4f, 1f), 1f), "动画：剪辑与段等长 → 1x");
            Check(Near(XAnimationAlignment.MatchSpeed(1f, 0.5f, 1f), 2f), "动画：剪辑 1s / 段 0.5s → 2x");
            Check(Near(XAnimationAlignment.MatchSpeed(1f, 0.5f, 1.5f), 3f), "动画：AttackSpeed 1.5 → 速度 ×1.5");
            Check(Near(XAnimationAlignment.MatchSpeed(0f, 0.5f, 1.2f), 1.2f), "动画：剪辑时长缺失 → 退化为 AttackSpeed");
            Check(Near(XAnimationAlignment.NormalizedTime(0.2f, 0.4f), 0.5f), "动画：时间对齐归一化 0.5");
            Check(Near(XAnimationAlignment.NormalizedTime(0.8f, 0.4f), 1f), "动画：超时钳制到 1");

            var clip = new XAnimationClip { length = 0.5f };
            Check(Near(clip.ResolveLength(), 0.5f), "动画：XAnimationClip.length 优先");
        }

        private static void TestAnimationStateController()
        {
            var player = new FakeAnimationPlayer();
            var controller = new XAnimationStateController(player);

            bool ok = controller.PlaySkill("ToJA_2_0", 0.4f, 0.2f, 0.4f, 1.2f);
            Check(ok, "动画：技能动作播放成功");
            Check(controller.State == XAnimationState.Skill, "动画：状态 = Skill");
            Check(player.LastClip == "ToJA_2_0", "动画：技能剪辑名透传");
            Check(Near(controller.LastNormalizedTime, 0.5f), "动画：技能相位 0.5");
            Check(Near(controller.LastSpeed, 1.2f), "动画：技能速度受 AttackSpeed 影响");

            controller.PlayBeHit(XBeHitState_Animation.Hit_Back_Left);
            Check(controller.State == XAnimationState.BeHit && player.LastClip == "Hit_Back_Left",
                  "动画：受击 → 左受击剪辑");

            controller.PlayLocomotion(true);
            Check(controller.State == XAnimationState.Move && player.LastClip == "Move", "动画：待机 → 移动");
            controller.PlayLocomotion(false);
            Check(controller.State == XAnimationState.Idle && player.LastClip == "Idle", "动画：移动 → 待机");
        }

        private static void TestAnimatorDegrade()
        {
            var go = new GameObject("AnimatorDegradeTest");
            var player = go.AddComponent<AnimatorAnimationPlayer>();

            Check(player.HasProceduralVisual && player.UsingProcedural,
                  "动画：缺 Animator 时创建程序化角色并待机");
            Check(go.GetComponentsInChildren<Renderer>().Length >= 3,
                  "动画：程序化角色含身体/头/武器可见网格");
            Check(player.IsPlaying, "动画：程序化待机视为播放中");

            Check(player.Play("ToJA_2_0"), "动画：缺 Animator 时程序化技能动画播放成功");
            float before = player.ProceduralSwordAngle;
            player.TickProcedural(0.1f);
            Check(player.UsingProcedural && Mathf.Abs(player.ProceduralSwordAngle - before) > 1f,
                  "动画：程序化挥砍角度随时间变化");

            player.Play("Hit_Back_Left");
            player.TickProcedural(0.1f);
            Check(player.HasProceduralVisual && player.ProceduralLocalPosition.z < 0f,
                  "动画：受击后仰位移可见");

            player.Stop();
            Check(!player.IsPlaying, "动画：Stop 后不再播放");

            var noFallback = new GameObject("AnimatorNoFallbackTest").AddComponent<AnimatorAnimationPlayer>();
            noFallback.Stop();
            noFallback.ProceduralFallback = false;
            Check(!noFallback.Play("Any"), "动画：关闭降级时无 Animator 返回 false 不抛异常");

            UnityEngine.Object.Destroy(noFallback.gameObject);
            UnityEngine.Object.Destroy(go);
        }

        private static void TestFxProceduralFallback()
        {
            FxService svc = FxService.singleton;
            // 空 key 直接走程序化分支，避免测试触发不存在的资源包加载
            FxHandle handle = svc.Play(string.Empty, null, new Vector3(0f, 1f, 0f), 1f, 0.2f);

            Check(handle != null && handle.Instance != null && handle.Procedural,
                  "Fx：缺失资源时程序化特效可见降级");
            Check(handle != null && handle.Instance != null
                  && handle.Instance.GetComponentInChildren<Renderer>() != null,
                  "Fx：程序化特效含可见网格");

            Vector3 before = handle != null && handle.Instance != null
                ? handle.Instance.transform.localScale
                : Vector3.zero;
            svc.Update(0.05f);
            Check(handle != null && handle.Instance != null
                  && handle.Instance.transform.localScale != before,
                  "Fx：程序化特效缩放脉冲");

            svc.Update(0.25f);
            Check(handle == null || handle.Instance == null, "Fx：程序化特效到期回收");
        }

        // ============================================================
        //  Fx / Audio / Camera / Warning
        // ============================================================

        private static void TestFxSink()
        {
            XCombatEntity attacker = NewEntity(0, 0);
            XCombatEntity target = NewEntity(1, 1);
            GameObject root = new GameObject("AttackerRoot");
            GameObject hand = new GameObject("hand");
            hand.transform.SetParent(root.transform, false);
            GameObject targetRoot = new GameObject("TargetRoot");

            var sink = NewSink(attacker, root, target, targetRoot);
            var record = new FxRecord();
            sink.FxPlay = record.Play;

            var data = new XFxData
            {
                Fx = "Fx/Test", Bone = "hand", OffsetX = 0.2f, OffsetY = 1f,
                ScaleX = 1.2f, ScaleY = 0.8f, ScaleZ = 1.2f,
                Destroy_Delay = 0.5f, Follow = true, StickToGround = true,
                At = 0f, End = 0.4f,
            };
            sink.OnFx(new XSkillTimelineEvent(XSkillEventType.Fx, 0f, "Fx/Test", data).WithEnd(0.4f), false);

            Check(sink.FxPlayCount == 1 && record.Count == 1, "Fx：事件触发一次播放");
            Check(record.Parent == hand.transform, "Fx：骨骼挂点生效");
            Check(Near(record.Offset.x, 0.2f) && Near(record.Offset.y, 1f), "Fx：本地偏移透传");
            Check(Near(record.Scale.x, 1.2f) && Near(record.Scale.y, 0.8f), "Fx：非等比缩放透传");
            Check(Near(record.Duration, 0.5f), "Fx：延迟销毁时长生效");
            Check(record.Follow == hand.transform, "Fx：跟随骨骼");
            Check(sink.LastFxStickToGround, "Fx：贴地标记生效");

            var targetData = new XFxData
            {
                Type = XSkillFxType.TargetBased, Fx = "Fx/Test", Target_OffsetX = 0.5f,
                ScaleX = 0f, ScaleY = 0f, ScaleZ = 0f,
            };
            sink.OnFx(new XSkillTimelineEvent(XSkillEventType.Fx, 0f, "Fx/Test", targetData), false);
            Check(record.Parent == targetRoot.transform, "Fx：TargetBased 挂目标");
            Check(Near(record.Offset.x, 0.5f), "Fx：目标偏移生效");
            Check(Near(record.Scale.x, 1f) && Near(record.Scale.y, 1f), "Fx：缩放缺省回退 1");

            sink.Dispose();
            UnityEngine.Object.Destroy(root);
            UnityEngine.Object.Destroy(targetRoot);
        }

        private static void TestAudioAndCameraWarningSink()
        {
            XCombatEntity attacker = NewEntity(0, 0);
            GameObject root = new GameObject("AudioTestRoot");
            var sink = NewSink(attacker, root, null, null);

            string audioKey = null;
            NewFramework.Platform.AudioChannel channel = NewFramework.Platform.AudioChannel.Motion;
            Vector3 audioPos = Vector3.zero;
            sink.AudioPlay = (key, ch, pos, spatial) => { audioKey = key; channel = ch; audioPos = pos; };

            sink.OnAudio(new XSkillTimelineEvent(XSkillEventType.Audio, 0f, "SFX/Test",
                new XAudioData { At = 0f, Clip = "SFX/Test", Channel = NewFramework.Platform.AudioChannel.Skill }), false);

            Check(sink.AudioPlayCount == 1 && audioKey == "SFX/Test", "Audio：时间点音效透传");
            Check(channel == NewFramework.Platform.AudioChannel.Skill, "Audio：通道透传");
            Check(Near(audioPos.z, 0f), "Audio：3D 位置取自施法者");

            XWarningData warning = null;
            sink.WarningPlay = (data, origin, forward) => warning = data;
            var warningData = new XWarningData { FxDuration = 0.5f, Shape = XWarningShape.Rect, Scale = 2f };
            sink.OnWarning(new XSkillTimelineEvent(XSkillEventType.Warning, 0f, null, warningData), false);
            Check(sink.WarningPlayCount == 1 && ReferenceEquals(warning, warningData), "Warning：预警数据透传");

            XCameraEffectData camera = null;
            sink.CameraPlay = (data, origin, forward) => camera = data;
            var cameraData = new XCameraEffectData { Time = 0.2f, FovAmp = 2f };
            sink.OnCameraEffect(new XSkillTimelineEvent(XSkillEventType.CameraEffect, 0f, null, cameraData), false);
            Check(sink.CameraPlayCount == 1 && ReferenceEquals(camera, cameraData), "Camera：镜头效果透传");

            XCameraPostEffectData postEffect = null;
            sink.PostProcessPlay = data => postEffect = data;
            var postData = new XCameraPostEffectData { At = 0.27f, End = 0.6f, Effect = "RadialBlur" };
            sink.OnCameraPostEffect(new XSkillTimelineEvent(XSkillEventType.CameraPostEffect, 0.27f, "RadialBlur", postData).WithEnd(0.6f), false);
            Check(sink.PostProcessPlayCount == 1 && ReferenceEquals(postEffect, postData), "CameraPostEffect：径向模糊透传");
            Check(Near(postData.Duration, 0.33f), "CameraPostEffect：窗口时长 = End - At");

            // 大招黑幕（原版 SolidBlack/Solid_End）：Solid_End>0 派发时长，普通后处理不派发
            float curtainDuration = 0f;
            sink.SolidCurtainPlay = d => curtainDuration = d;
            var solidData = new XCameraPostEffectData { At = 0f, End = 1f, Effect = "RadialBlur", Solid_End = 6.3333f };
            sink.OnCameraPostEffect(new XSkillTimelineEvent(XSkillEventType.CameraPostEffect, 0f, "RadialBlur", solidData).WithEnd(1f), false);
            Check(sink.SolidCurtainPlayCount == 1 && Mathf.Abs(curtainDuration - 6.3333f) < 0.01f,
                  "黑幕：Sink 派发黑幕时长 SolidDuration");
            var noSolid = new XCameraPostEffectData { At = 0f, End = 0.5f, Effect = "RadialBlur" };
            sink.OnCameraPostEffect(new XSkillTimelineEvent(XSkillEventType.CameraPostEffect, 0f, "RadialBlur", noSolid).WithEnd(0.5f), false);
            Check(sink.SolidCurtainPlayCount == 1 && Mathf.Abs(curtainDuration - 6.3333f) < 0.01f,
                  "黑幕：无 Solid_End 不派发");
            var solidOnly = new XCameraPostEffectData { At = 0f, End = 0.3f, Solid_End = 4.4667f };
            sink.OnCameraPostEffect(new XSkillTimelineEvent(XSkillEventType.CameraPostEffect, 0f, null, solidOnly).WithEnd(0.3f), false);
            Check(sink.SolidCurtainPlayCount == 2 && Mathf.Abs(curtainDuration - 4.4667f) < 0.01f
                  && sink.PostProcessPlayCount == 3,
                  "黑幕：无 Effect 仅黑幕仍派发且后处理不计数");

            sink.Dispose();
            UnityEngine.Object.Destroy(root);
        }

        private static void TestCombinedGating()
        {
            XCombatEntity attacker = NewEntity(0, 0);
            GameObject root = new GameObject("CombinedTestRoot");
            var sink = NewSink(attacker, root, null, null);
            var record = new FxRecord();
            sink.FxPlay = record.Play;

            var combinedFx = new XFxData { Fx = "Fx/Combined", Combined = true, Destroy_Delay = 0.2f };
            var evt = new XSkillTimelineEvent(XSkillEventType.Fx, 0f, "Fx/Combined", combinedFx).WithEnd(0.2f);

            sink.OnFx(evt, false);
            Check(record.Count == 0 && sink.SkippedCombinedFxCount == 1, "Combined：阶段外不播放");

            // 原版 XCameraEffectData.Combined：蓄力阶段震屏同规则——阶段外跳过
            XCameraEffectData camPlayed = null;
            sink.CameraPlay = (data, origin, forward) => camPlayed = data;
            var combinedCam = new XCameraEffectData { Time = 0.2f, FovAmp = 5f, Combined = true };
            var camEvt = new XSkillTimelineEvent(XSkillEventType.CameraEffect, 0f, null, combinedCam);
            sink.OnCameraEffect(camEvt, false);
            Check(camPlayed == null && sink.SkippedCombinedCameraCount == 1, "Combined：震屏阶段外不播放");

            sink.OnCombined(new XSkillTimelineEvent(XSkillEventType.Combined, 0f), false);
            Check(sink.IsCombinedActive && sink.CombinedPhaseCount == 1, "Combined：阶段开始");

            sink.OnFx(evt, false);
            Check(record.Count == 1, "Combined：阶段内播放");

            // 阶段内：蓄力震屏放行，普通震屏不受门控影响
            sink.OnCameraEffect(camEvt, false);
            Check(sink.CameraPlayCount == 1 && ReferenceEquals(camPlayed, combinedCam),
                  "Combined：震屏阶段内播放");

            var plainCam = new XCameraEffectData { Time = 0.2f, FovAmp = 2f };
            sink.OnCameraEffect(new XSkillTimelineEvent(XSkillEventType.CameraEffect, 0f, null, plainCam), false);
            Check(sink.CameraPlayCount == 2 && ReferenceEquals(camPlayed, plainCam),
                  "Combined：普通震屏不受门控影响");

            sink.OnCombined(new XSkillTimelineEvent(XSkillEventType.Combined, 0f), true);
            Check(!sink.IsCombinedActive, "Combined：阶段结束");

            sink.Dispose();
            UnityEngine.Object.Destroy(root);
        }

        // ============================================================
        //  Mob / Manipulation
        // ============================================================

        private static void TestMobLifecycle()
        {
            XCombatEntity attacker = NewEntity(0, 0);
            GameObject root = new GameObject("MobTestRoot");
            var sink = NewSink(attacker, root, null, null);
            sink.CreateMobVisual = false;

            sink.OnMob(new XSkillTimelineEvent(XSkillEventType.Mob, 0f, null,
                new XMobUnitData { TemplateID = 7, LifewithinSkill = true }), false);
            Check(sink.AliveMobCount == 1 && sink.MobsSpawned == 1 && sink.LastMobTemplate == 7,
                  "Mob：随技能创建");

            sink.OnSkillFinished();
            Check(sink.AliveMobCount == 0, "Mob：LifewithinSkill 随技能结束销毁");

            sink.OnMob(new XSkillTimelineEvent(XSkillEventType.Mob, 0f, null,
                new XMobUnitData { TemplateID = 8, LifewithinSkill = false }), false);
            sink.OnSkillFinished();
            Check(sink.AliveMobCount == 1, "Mob：非 LifewithinSkill 技能结束保留");

            sink.Dispose();
            Check(sink.AliveMobCount == 0, "Mob：Dispose 清空");
            UnityEngine.Object.Destroy(root);
        }

        private static void TestManipulation()
        {
            XCombatEntity attacker = NewEntity(0, 0);
            XCombatEntity target = NewEntity(1, 1);
            target.Position = new Vector3(5f, 0f, 0f);

            GameObject root = new GameObject("ManipulationRoot");
            GameObject targetRoot = new GameObject("ManipulationTarget");
            targetRoot.transform.position = target.Position;

            var sink = NewSink(attacker, root, target, targetRoot);
            sink.OnManipulation(new XSkillTimelineEvent(XSkillEventType.Manipulation, 0f, null,
                new XManipulationData { At = 0f, End = 1f, OffsetZ = 2f, OffsetX = 1f, Degree = 90f, Force = 1f }), false);

            Check(sink.ManipulationsStarted == 1 && sink.ActiveManipulationCount == 1, "Manipulation：开始");

            for (int i = 0; i < 25; i++) sink.Tick(Dt);
            Check(Near(target.Position.x, 5.5f) && Near(target.Position.z, 1f),
                  "Manipulation：半程位移 = 前 1m + 右 0.5m");
            Check(Near(targetRoot.transform.position.x, target.Position.x)
                  && Near(targetRoot.transform.position.z, target.Position.z),
                  "Manipulation：表现与目标位移同步");

            for (int i = 0; i < 30; i++) sink.Tick(Dt);
            Check(sink.ActiveManipulationCount == 0, "Manipulation：End 后结束");
            Check(Near(target.Position.x, 6f) && Near(target.Position.z, 2f), "Manipulation：终点位移正确");

            sink.Dispose();
            UnityEngine.Object.Destroy(root);
            UnityEngine.Object.Destroy(targetRoot);
        }

        // ============================================================
        //  Camera / Warning 服务
        // ============================================================

        private static void TestCameraRuntime()
        {
            var data = new XCameraEffectData
            {
                Time = 0.2f, Frequency = 20f, AmplitudeX = 0.1f, AmplitudeY = 0.1f, FovAmp = 3f,
            };
            var runtime = new XCameraShakeRuntime(data, () => 0.5f);

            Vector3 offset;
            float fov;
            runtime.Tick(0.02f);
            bool active = runtime.Sample(out offset, out fov);
            Check(active, "Camera：震动采样有效");
            Check(offset.magnitude > 0f, "Camera：震动产生位移");
            Check(Mathf.Abs(fov) > 0f, "Camera：FOV 脉冲产生");

            runtime.Tick(0.5f);
            Check(!runtime.Sample(out offset, out fov) && offset == Vector3.zero, "Camera：结束后归零");

            var camGo = new GameObject("CameraEffectTest");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            Vector3 start = cam.transform.position;

            XCameraEffectService svc = XCameraEffectService.singleton;
            svc.Initialize(cam);
            svc.Play(data, Vector3.zero, Vector3.forward);
            svc.Tick(0.02f);
            Check((cam.transform.position - start).sqrMagnitude > 0f, "Camera：服务把震动应用到相机");

            svc.StopAll();
            Check(Near(cam.fieldOfView, 60f), "Camera：停止后 FOV 还原");
            svc.TargetCamera = null;
            UnityEngine.Object.Destroy(camGo);
        }

        private static void TestWarningLifecycle()
        {
            XWarningService svc = XWarningService.singleton;

            var circle = new XWarningData { FxDuration = 0.3f, Scale = 1f, Shape = XWarningShape.Circle };
            XWarningHandle handle = svc.Play(circle, new Vector3(0f, 0f, 0f), Vector3.forward);
            Check(handle != null && handle.Procedural, "Warning：资源缺失时程序化圈降级");
            Check(svc.ActiveCount == 1, "Warning：预警开始");

            svc.Tick(0.35f);
            Check(svc.ActiveCount == 0, "Warning：时长结束自动销毁");

            var rect = new XWarningData { FxDuration = 0.5f, Scale = 2f, Shape = XWarningShape.Rect };
            XWarningHandle rectHandle = svc.Play(rect, new Vector3(1f, 0f, 1f), Vector3.forward);
            Check(rectHandle != null && rectHandle.Procedural, "Warning：矩形预警创建");

            var full = new XWarningData { FxDuration = 0.5f, Scale = 1f, Shape = XWarningShape.FullScreen };
            XWarningHandle fullHandle = svc.Play(full, Vector3.zero, Vector3.forward);
            Check(fullHandle != null, "Warning：全屏预警创建");

            svc.StopAll();
            Check(svc.ActiveCount == 0, "Warning：StopAll 清空");
        }

        // ============================================================
        //  战斗反馈 UI
        // ============================================================

        private static void TestFeedbackUI()
        {
            XBattleFeedbackUI ui = XBattleFeedbackUI.Create();
            Check(ui != null, "反馈：UI 创建");

            ui.ShowDamage(Vector3.zero, 34f, false);
            Check(ui.DamageTextCount == 1 && ui.LastDamageText == "34" && !ui.LastDamageIsCritical,
                  "反馈：普通伤害飘字");

            ui.ShowDamage(Vector3.zero, 88f, true);
            Check(ui.DamageTextCount == 2 && ui.LastDamageIsCritical && ui.LastDamageText.Contains("暴击"),
                  "反馈：暴击伤害飘字");

            ui.SetEntityHp(1, 50f, 100f, Vector3.zero);
            Check(ui.HpBarCount == 1, "反馈：世界血条创建");
            ui.SetEntityHp(1, 20f, 100f, Vector3.zero);
            Check(ui.HpBarCount == 1, "反馈：同一实体血条复用");

            ui.ShowHitFeedback("受击", true);
            Check(ui.HasHitFeedback && ui.IsPlayerFlashActive, "反馈：受击提示 + 玩家红屏");

            ui.SetSkillCooldown(0.6f, 1.2f);
            Check(ui.SkillCooldownShown && !ui.IsCooldownReady, "反馈：技能冷却中");
            ui.SetSkillCooldown(0f, 1.2f);
            Check(ui.IsCooldownReady, "反馈：冷却结束显示就绪");

            ui.RemoveEntity(1);
            Check(ui.HpBarCount == 0, "反馈：实体移除后血条清理");

            // 大招黑幕（原版 SolidBlack/Solid_End）：遮罩出现/隐藏 + 透明度曲线
            Check(Near(XBattleFeedbackUI.CurtainAlphaAt(0.1f, 2f), 0.5f), "黑幕：淡入期透明度线性");
            Check(Near(XBattleFeedbackUI.CurtainAlphaAt(1f, 2f), 1f), "黑幕：中段保持全黑");
            Check(Near(XBattleFeedbackUI.CurtainAlphaAt(1.9f, 2f), 0.25f), "黑幕：末段淡出");
            Check(Near(XBattleFeedbackUI.CurtainAlphaAt(2f, 2f), 0f) && Near(XBattleFeedbackUI.CurtainAlphaAt(2.1f, 2f), 0f),
                  "黑幕：结束归零");
            Check(Near(XBattleFeedbackUI.CurtainAlphaAt(0.1f, 0.1f), 0f), "黑幕：时长≤淡入时直接归零不悬挂");
            ui.ShowSolidCurtain(1.2f);
            Check(ui.IsSolidCurtainActive, "黑幕：ShowSolidCurtain 激活遮罩");
            Check(ui.SolidCurtainAlpha <= 0.01f, "黑幕：初始透明度 0 淡入开始");
            ui.HideSolidCurtain();
            Check(!ui.IsSolidCurtainActive, "黑幕：HideSolidCurtain 立即隐藏");

            ui.ClearAll();
            Check(ui.DamageTextCount == 0, "反馈：ClearAll 清空飘字");

            Check(ui.ClassSlotCount == 6, "S1 反馈：职业技能槽=6 实际=" + ui.ClassSlotCount);
            ui.SetClassSkillCooldown(5, 1.5f, 2f);
            Check(ui.GetClassSlotLabel(5) != "就绪", "S1 反馈：第 6 槽冷却显示");
            ui.PressSlot(5);
            Check(ui.ActivePressSlot == 5, "S1 反馈：第 6 槽按压反馈");
            ui.RejectSlot(4);
            Check(ui.ActiveShakeSlot == 4, "S1 反馈：第 5 槽抖动");
            var icons = ClassSkillIconLibrary.Load(1);
            Check(icons != null && icons.Length >= 3 && icons.Length <= 6, "S1 反馈：图标切格 1~6");

            ui.Dispose();
        }

        // ============================================================
        //  辅助
        // ============================================================

        private sealed class FxRecord
        {
            public int Count;
            public Transform Parent;
            public Vector3 Offset;
            public Vector3 Scale;
            public float Duration;
            public Transform Follow;

            public FxHandle Play(string key, Transform parent, Vector3 offset,
                                 Vector3 scale, float duration, Transform followTarget, bool followRotation)
            {
                this.Count++;
                this.Parent = parent;
                this.Offset = offset;
                this.Scale = scale;
                this.Duration = duration;
                this.Follow = followTarget;
                return null;
            }
        }

        private sealed class FakeAnimationPlayer : IXAnimationPlayer
        {
            public string CurrentClip { get; private set; }
            public bool IsPlaying { get; private set; }
            public float Speed { get; private set; } = 1f;
            public string LastClip => this.CurrentClip;
            public float LastNormalizedTime { get; private set; }

            public bool Play(string clip, float fade = 0.1f, float speed = 1f)
            {
                return this.PlayAt(clip, 0f, speed);
            }

            public bool PlayAt(string clip, float normalizedTime, float speed = 1f)
            {
                this.CurrentClip = clip;
                this.IsPlaying = true;
                this.Speed = speed;
                this.LastNormalizedTime = normalizedTime;
                return true;
            }

            public void SetSpeed(float speed) => this.Speed = speed;

            public void Stop()
            {
                this.IsPlaying = false;
                this.CurrentClip = null;
            }
        }

        private static XCombatEntity NewEntity(int id, int team)
        {
            var entity = new XCombatEntity(id, "Entity" + id, team);
            entity.SetBaseAttribute(AttributeType.MaxHP, 100f);
            entity.ResetHp();
            return entity;
        }

        private static XSkillPresentationSink NewSink(XCombatEntity attacker, GameObject root,
                                                      XCombatEntity target, GameObject targetRoot)
        {
            // P1-5：表现后端经构造函数注入（测试用假后端，不依赖框架单例）
            var backends = new XSkillPresentationBackends();
            return new XSkillPresentationSink(
                attacker,
                () => root.transform,
                id => targetRoot != null ? targetRoot.transform : null,
                () => target,
                null,
                backends);
        }

        private static bool Near(float a, float b)
        {
            return Mathf.Abs(a - b) < 0.02f;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.11] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.11] FAIL " + label);
            }
        }
    }
}
