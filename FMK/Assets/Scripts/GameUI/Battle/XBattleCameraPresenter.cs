using System;
using System.Collections.Generic;
using NewFramework.CameraSystem;
using NewFramework.Combat;
using NewFramework.Combat.Presentation;
using NewFramework.Core;
using NewFramework.Graphics;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// 战斗相机表现中枢（S7-5）：跟随 rig 装配/恢复、右键环绕与滚轮缩放、技能收尾回正、
    /// 技能运镜（CameraMotion）、镜头后处理与大招黑幕 hook。
    /// 宿主只保留 Attach/Detach/Tick 入口，相机运行时状态全部收在此类（原 GameUIFlow 的
    /// _battleCameraRig/_cameraMotion/_cameraTurnBack* 等散落字段）。
    /// </summary>
    public sealed class XBattleCameraPresenter
    {
        // —— 轨道参数（原宿主 DungeonCamera* 常量外置）——
        public const float DefaultDistance = 9f;
        public const float DefaultHeight = 1.2f;
        public const float DefaultPitch = 19.5f;
        public const float DefaultLookAtHeight = 1.2f;
        public const float DefaultSmooth = 10f;
        public const float YawSpeed = 4f;
        public const float PitchSpeed = 3f;
        public const float PitchMin = 6f;
        public const float PitchMax = 62f;
        public const float ZoomSpeed = 14f;
        public const float DistanceMin = 5.5f;
        public const float DistanceMax = 15f;

        /// <summary>技能未声明 CameraTurnBack 时的回正时长（秒）。</summary>
        public const float DefaultTurnBack = 1f;
        public const float MinTurnBack = 0.05f;
        public const float MaxTurnBack = 5f;

        private XCameraFollowRig _rig;
        private Camera _camera;
        private XCameraSkillMotion _motion;
        private XSkillData _motionData;
        private XCameraMotionData _motionClip;
        private XSkillData _turnBackData;
        private float _turnBackRemaining;
        private float _turnBackDuration;
        private float _turnBackFromYaw;
        private float _turnBackToYaw;
        private bool _skillWasActive;
        private Vector3 _savedPosition;
        private Quaternion _savedRotation;
        private float _savedDepth;
        private readonly List<Camera> _suppressed = new List<Camera>();
        private Action<float> _solidCurtain;

        /// <summary>相机 rig 已接管（战斗中）。</summary>
        public bool Attached => this._rig != null;

        /// <summary>接管的战斗相机（未接管为 null）。</summary>
        public Camera BattleCamera => this._camera;

        /// <summary>
        /// 接管战斗相机：首次记录原机位、关闭其它相机、挂跟随 rig/运镜/后处理；
        /// 已接管但锚点被销毁时按传入锚点重新绑定。
        /// </summary>
        public void Attach(Transform anchor)
        {
            if (this._rig != null)
            {
                if (this._rig.Target != null) return;
                // 上一轮战斗的锚点已被销毁：按当前实体重新绑定
                this._rig.Target = anchor;
                this._rig.ApplyNow();
                if (this._motion != null) this._motion.Anchor = anchor;
                return;
            }

            this._camera = Camera.main;
            if (this._camera == null)
            {
                XDebug.singleton.AddWarningLog("[战斗镜头] 未找到主相机，跳过跟随");
                return;
            }

            this._savedPosition = this._camera.transform.position;
            this._savedRotation = this._camera.transform.rotation;
            this._savedDepth = this._camera.depth;

            // 场景里还有多个 depth=0 的 cutscene 相机，会整屏覆盖战斗画面：
            // 战斗期间临时关闭它们，并把主相机 depth 提到最高。
            this._suppressed.Clear();
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera cam = cameras[i];
                if (cam == null || cam == this._camera || !cam.enabled) continue;
                cam.enabled = false;
                this._suppressed.Add(cam);
            }
            this._camera.depth = 10f;
            XDebug.singleton.AddLog("[战斗镜头] 关闭其它相机 ", this._suppressed.Count.ToString(), " 个");

            this._rig = this._camera.gameObject.AddComponent<XCameraFollowRig>();
            this._rig.TargetCamera = this._camera;
            this._rig.Target = anchor;
            // 轨道模式：右键拖动环绕、滚轮缩放（默认参数等价原 World offset (0,4.2,-8.5)）
            this._rig.Space = XCameraMotionSpace.Camera;
            this._rig.Distance = DefaultDistance;
            this._rig.Height = DefaultHeight;
            this._rig.Pitch = DefaultPitch;
            this._rig.Yaw = 0f;
            this._rig.LookAtHeight = DefaultLookAtHeight;
            this._rig.Smooth = DefaultSmooth;
            this._rig.ApplyNow();

            // 镜头后处理（原版 CameraPostEffect/RadialBlur）：战斗相机按需挂载一次后处理组件
            if (this._camera.GetComponent<XPostProcessEffect>() == null)
                this._camera.gameObject.AddComponent<XPostProcessEffect>();

            // 技能运镜（原版 CameraMotion）：相机动画驱动 XCameraFollowRig 的运镜覆盖
            this._motion = this._camera.gameObject.AddComponent<XCameraSkillMotion>();
            this._motion.Rig = this._rig;
            this._motion.Anchor = this._rig.Target;
            this._motionData = null;
            this._motionClip = null;

            XDebug.singleton.AddLog("[战斗镜头] 跟随玩家（轨道模式，右键环绕/滚轮缩放）");
        }

        /// <summary>恢复副本外的原始机位（重开/返回主城）。</summary>
        public void Detach()
        {
            if (this._rig == null) return;

            if (this._camera != null)
            {
                if (this._motion != null)
                {
                    UnityEngine.Object.Destroy(this._motion);
                    this._motion = null;
                }
                UnityEngine.Object.Destroy(this._rig);
                this._camera.transform.SetPositionAndRotation(this._savedPosition, this._savedRotation);
                this._camera.depth = this._savedDepth;
            }
            for (int i = 0; i < this._suppressed.Count; i++)
                if (this._suppressed[i] != null) this._suppressed[i].enabled = true;
            this._suppressed.Clear();

            this._rig = null;
            this._camera = null;
            this._motionData = null;
            this._motionClip = null;
            this.CancelTurnBack();
        }

        /// <summary>右键环绕（Yaw/Pitch）+ 滚轮缩放；只在战斗相机接管后生效。</summary>
        public void TickInput()
        {
            if (this._rig == null) return;

            if (Input.GetMouseButton(1))
            {
                float dx = Input.GetAxis("Mouse X");
                float dy = Input.GetAxis("Mouse Y");
                this._rig.Yaw += dx * YawSpeed;
                this._rig.Pitch = Mathf.Clamp(this._rig.Pitch - dy * PitchSpeed, PitchMin, PitchMax);
                // 玩家主动转镜头时放弃自动回正
                if (Mathf.Abs(dx) > 0.001f) this._turnBackRemaining = 0f;
            }

            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.0001f)
                this._rig.Distance = Mathf.Clamp(this._rig.Distance - scroll * ZoomSpeed, DistanceMin, DistanceMax);
        }

        /// <summary>
        /// 技能收尾回正（原版 XSkillData.CameraTurnBack）：施法中记录技能数据，
        /// 收招/被打断后按该技能的时长把 yaw 平滑转回角色背后；玩家移动输入取消回正。
        /// </summary>
        public void TickTurnBack(float deltaTime, bool casting, XSkillData castingData, Vector3 playerForward,
                                 bool manualMove)
        {
            if (this._rig == null) return;

            if (casting)
            {
                this._skillWasActive = true;
                this._turnBackData = castingData;
                this._turnBackRemaining = 0f;
                return;
            }

            if (this._skillWasActive)
            {
                this._skillWasActive = false;
                // 正常收招/被打断都按该技能的数据回正
                this.StartTurnBack(this._turnBackData != null ? this._turnBackData.CameraTurnBack : DefaultTurnBack,
                                   playerForward);
            }

            if (this._turnBackRemaining <= 0f) return;
            if (manualMove)
            {
                this._turnBackRemaining = 0f;
                return;
            }

            this._turnBackRemaining = Mathf.Max(0f, this._turnBackRemaining - Mathf.Max(0f, deltaTime));
            float t = 1f - this._turnBackRemaining / Mathf.Max(0.01f, this._turnBackDuration);
            this._rig.Yaw = Mathf.LerpAngle(this._turnBackFromYaw, this._turnBackToYaw, Mathf.SmoothStep(0f, 1f, t));
        }

        /// <summary>按技能数据开始一次相机回正；时长 &lt;= 0 表示不回正。</summary>
        public void StartTurnBack(float duration, Vector3 playerForward)
        {
            if (duration <= 0.01f || this._rig == null) return;

            Vector3 forward = playerForward;
            forward.y = 0f;
            if (forward.sqrMagnitude <= 0.0001f) return;

            this._turnBackDuration = Mathf.Clamp(duration, MinTurnBack, MaxTurnBack);
            this._turnBackRemaining = this._turnBackDuration;
            this._turnBackFromYaw = this._rig.Yaw;
            this._turnBackToYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        /// <summary>取消回正（重开/返回主城等硬切换时调用）。</summary>
        public void CancelTurnBack()
        {
            this._turnBackRemaining = 0f;
            this._turnBackDuration = 0f;
            this._skillWasActive = false;
            this._turnBackData = null;
        }

        /// <summary>
        /// 相机锚点跟随玩家：rig 目标被战斗重置销毁时用 anchorProvider 重建；
        /// 否则把传入锚点同步到玩家位置/朝向。
        /// </summary>
        public void SyncTarget(Vector3 position, Vector3 forward, Transform anchor, Func<Transform> anchorProvider)
        {
            if (this._rig == null) return;

            if (this._rig.Target == null)
            {
                Transform t = anchorProvider != null ? anchorProvider() : anchor;
                if (t == null) return;
                this._rig.Target = t;
                this._rig.ApplyNow();
                if (this._motion != null) this._motion.Anchor = t;
                XDebug.singleton.AddLog("[战斗镜头] 锚点已失效，重新绑定玩家");
                return;
            }
            if (anchor == null) return;

            anchor.position = position;
            if (forward.sqrMagnitude > 0.0001f)
                anchor.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }

        /// <summary>
        /// 技能运镜（原版 CameraMotion）：当前施法段声明了 Motion3D 就起播相机动画；
        /// 同一技能换段但运镜数据未变时继续播放，运镜结束/技能结束/被打断时停止
        /// （由 rig 按权重淡出回常规跟随）。
        /// </summary>
        public void TickSkillMotion(bool casting, XSkillData data, XCameraMotionData motion)
        {
            if (this._motion == null) return;

            if (!casting || data == null)
            {
                if (this._motionData != null)
                {
                    this._motion.Stop();
                    this._motionData = null;
                    this._motionClip = null;
                }
                return;
            }

            // 原版 CameraMotion 是技能级数据（连段各段回退到同一条动画）：
            // 按运镜数据对象比对，换段时同一动画继续播，不从头重启
            if (ReferenceEquals(this._motionData, data) && ReferenceEquals(this._motionClip, motion)) return;

            this._motionData = data;
            this._motionClip = motion;
            if (motion == null || string.IsNullOrEmpty(motion.Motion3D))
            {
                this._motion.Stop();
                return;
            }

            this._motion.Play(motion.Motion3D, motion.Coordinate, motion.LookAt_Target);
            XDebug.singleton.AddLog("[技能运镜] ", data.Name, " → ", motion.ClipName);
        }

        /// <summary>
        /// 接管镜头表现 hook：后处理（RadialBlur 等）由本类播放，大招黑幕交给宿主 UI 回调。
        /// </summary>
        public void WireEffects(Action<float> solidCurtain)
        {
            this._solidCurtain = solidCurtain;
            XCameraEffectService svc = XCameraEffectService.singleton;
            if (svc == null) return;
            svc.PostProcessDurationHook = PlayPostProcess;
            svc.SolidCurtainHook = duration =>
            {
                if (this._solidCurtain != null) this._solidCurtain(duration);
            };
        }

        /// <summary>释放镜头表现 hook（仅当仍指向本类时清空，避免抢别的接管者）。</summary>
        public void UnwireEffects()
        {
            XCameraEffectService svc = XCameraEffectService.singleton;
            if (svc != null)
            {
                if (svc.PostProcessDurationHook == (Action<string, float, float>)PlayPostProcess)
                    svc.PostProcessDurationHook = null;
                svc.SolidCurtainHook = null;
            }
            this._solidCurtain = null;
        }

        /// <summary>镜头后处理（原版 CameraPostEffect/RadialBlur）：表现 sink → 服务 → 后处理组件。</summary>
        public static void PlayPostProcess(string key, float duration, float strength)
        {
            if (string.IsNullOrEmpty(key)) return;
            XPostProcessEffect post = XQualityService.Instance != null ? XQualityService.Instance.PostProcess : null;
            if (post == null) return;

            if (key.IndexOf("RadialBlur", StringComparison.OrdinalIgnoreCase) >= 0)
                post.PlayRadialBlur(strength <= 0f ? 1f : strength, duration);
        }
    }
}
