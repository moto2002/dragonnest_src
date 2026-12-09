using UnityEngine;
using NewFramework.Core;

namespace NewFramework.CameraSystem
{
    /// <summary>相机跟随运动空间（对齐原版 XUtliPoolLib.CameraMotionSpace）。</summary>
    public enum XCameraMotionSpace
    {
        /// <summary>世界空间：偏移不随目标旋转。</summary>
        World = 0,

        /// <summary>自身空间：偏移随目标朝向旋转。</summary>
        Self = 1,

        /// <summary>相机空间：以 Yaw/Pitch 环绕目标（第三人称轨道）。</summary>
        Camera = 2,
    }

    /// <summary>
    /// 第三人称相机跟随（P9-5.4）：World / Self / Camera 三种运动空间可切换。
    ///
    /// 更新走 TickManager，不占用 MonoBehaviour.Update；
    /// 提供 CalculateDesiredPosition / CalculateRotation 供纯逻辑测试。
    /// </summary>
    public sealed class XCameraFollowRig : MonoBehaviour
    {
        [Header("目标")]
        public Transform Target;

        public UnityEngine.Camera TargetCamera;

        [Header("运动空间")]
        public XCameraMotionSpace Space = XCameraMotionSpace.World;

        /// <summary>World 模式的固定世界偏移。</summary>
        public Vector3 WorldOffset = new Vector3(0f, 2f, -5f);

        /// <summary>Self 模式相对目标自身的偏移（会随目标旋转）。</summary>
        public Vector3 SelfOffset = new Vector3(0f, 2f, -5f);

        [Header("Camera 模式（轨道）")]
        public float Distance = 5f;
        public float Height = 2f;
        public float Yaw;
        public float Pitch = 10f;

        [Header("注视与平滑")]
        public float LookAtHeight = 1.5f;

        /// <summary>平滑系数（越大越硬）。&lt;= 0 表示立即到位。</summary>
        public float Smooth = 8f;

        [Header("技能运镜覆盖（由 XCameraSkillMotion 写入）")]
        /// <summary>是否由技能运镜接管（权重为 0 时忽略）。</summary>
        public bool HasMotionOverride;

        /// <summary>运镜目标世界位置。</summary>
        public Vector3 MotionPosition;

        /// <summary>运镜目标旋转。</summary>
        public Quaternion MotionRotation = Quaternion.identity;

        /// <summary>运镜权重（0~1，自带淡入淡出，运镜期间按此与常规跟随混合）。</summary>
        [Range(0f, 1f)]
        public float MotionWeight;

        public bool LogOnModeChange = true;

        private uint _tickId;

        private void Awake()
        {
            if (TargetCamera == null) TargetCamera = GetComponent<UnityEngine.Camera>();
        }

        private void OnEnable()
        {
            if (_tickId == 0) _tickId = TickManager.singleton.Register(Tick);
        }

        private void OnDisable()
        {
            if (_tickId != 0)
            {
                TickManager.singleton.Unregister(_tickId);
                _tickId = 0;
            }
        }

        /// <summary>切换运动空间（World / Self / Camera）。</summary>
        public void SetSpace(XCameraMotionSpace space)
        {
            Space = space;
            if (LogOnModeChange)
                XDebug.singleton.AddLog("[XCameraFollowRig] 运动空间切换为 ", space.ToString());
        }

        /// <summary>立即按当前参数把相机贴到位（不做平滑，任务入口/切镜时用）。</summary>
        public void ApplyNow()
        {
            if (Target == null || TargetCamera == null) return;

            Vector3 pos = CalculateDesiredPosition();
            Quaternion rot = CalculateRotation(pos);
            TargetCamera.transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>按当前运动空间计算期望相机位置。</summary>
        public Vector3 CalculateDesiredPosition()
        {
            if (Target == null)
                return TargetCamera != null ? TargetCamera.transform.position : Vector3.zero;

            switch (Space)
            {
                case XCameraMotionSpace.Self:
                    return Target.position + Target.rotation * SelfOffset;

                case XCameraMotionSpace.Camera:
                    return Target.position
                           + Quaternion.Euler(Pitch, Yaw, 0f) * new Vector3(0f, 0f, -Distance)
                           + Vector3.up * Height;

                default:
                    return Target.position + WorldOffset;
            }
        }

        /// <summary>计算注视目标的旋转。</summary>
        public Quaternion CalculateRotation(Vector3 position)
        {
            if (Target == null) return Quaternion.identity;

            Vector3 lookAt = Target.position + Vector3.up * LookAtHeight;
            Vector3 dir = lookAt - position;
            if (dir.sqrMagnitude < 0.0001f)
                return TargetCamera != null ? TargetCamera.transform.rotation : Quaternion.identity;

            return Quaternion.LookRotation(dir, Vector3.up);
        }

        private void Tick(float deltaTime)
        {
            if (Target == null || TargetCamera == null) return;

            Vector3 desiredPos = CalculateDesiredPosition();
            Quaternion desiredRot = CalculateRotation(desiredPos);

            // 技能运镜：权重自带淡入淡出，期间直接到位，避免与跟随平滑叠加造成迟钝
            bool motion = this.HasMotionOverride && this.MotionWeight > 0.0001f;
            if (motion)
            {
                float w = Mathf.Clamp01(this.MotionWeight);
                desiredPos = Vector3.Lerp(desiredPos, this.MotionPosition, w);
                desiredRot = Quaternion.Slerp(desiredRot, this.MotionRotation, w);
            }

            Transform cam = TargetCamera.transform;
            float t = motion ? 1f : (Smooth <= 0f ? 1f : 1f - Mathf.Exp(-Smooth * deltaTime));
            cam.position = Vector3.Lerp(cam.position, desiredPos, t);
            cam.rotation = Quaternion.Slerp(cam.rotation, desiredRot, t);
        }
    }
}
