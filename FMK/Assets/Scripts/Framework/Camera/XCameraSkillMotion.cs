using UnityEngine;
using NewFramework.Core;
using NewFramework.OriginalRes;

namespace NewFramework.CameraSystem
{
    /// <summary>
    /// 技能运镜播放器（原版 CameraMotion）：读取 anims/Main_Camera_*.oanim.json，
    /// 按 Main_Camera 轨道驱动 <see cref="XCameraFollowRig"/> 的运镜覆盖。
    ///
    /// 数据说明：原版相机动画有两级节点——根节点（轨道 p=""，常量 y=0.8、-90°X）
    /// 与 Main_Camera 子节点（位置/旋转轨道）。本项目没有原版相机骨架，
    /// 因此把根节点当作"角色锚点上的相机骨架"：
    ///   world = anchor + spaceRot * (rootPos + rootRot * camLocalPos)
    ///   rot   = spaceRot * (camLocalRot * rootRot)   // 导出数据的四元数按 local*root 合成
    /// 该合成已用 15 个 LookAt_Target=false 的原版技能动画校验：相机 forward 与
    /// "锚点 - 相机位置"夹角为 0°，即轨道旋转本身就是注视锚点的朝向。
    /// </summary>
    public sealed class XCameraSkillMotion : MonoBehaviour
    {
        /// <summary>淡入时长（秒）。</summary>
        private const float BlendIn = 0.15f;

        /// <summary>淡出时长（秒）。</summary>
        private const float BlendOut = 0.25f;

        /// <summary>根节点缺省位置（原版相机骨架常量，y = 角色锚点高度）。</summary>
        private static readonly Vector3 DefaultRootPosition = new Vector3(0f, 0.8f, 0f);

        /// <summary>根节点缺省旋转（原版相机骨架 -90°X：把模型 Y 轴换成世界前向）。</summary>
        private static readonly Quaternion DefaultRootRotation = Quaternion.Euler(-90f, 0f, 0f);

        public XCameraFollowRig Rig;

        /// <summary>运镜锚点（玩家模型根）。</summary>
        public Transform Anchor;

        private OriginalResLoader.OAnim _anim;
        private XCameraMotionSpace _space;
        private bool _lookAt = true;
        private Quaternion _cameraSpaceRotation = Quaternion.identity;
        private float _time;
        private bool _playing;

        /// <summary>起播瞬间的实际相机位姿（衔接上一段运镜/上一帧画面，避免起步瞬移）。</summary>
        private Vector3 _fromPosition;
        private Quaternion _fromRotation = Quaternion.identity;

        /// <summary>淡入进度（0~1）：从起播位姿插值到动画采样位姿。</summary>
        private float _blend;

        private uint _tickId;

        public bool IsPlaying => this._playing;

        /// <summary>当前相机动画名（调试/HUD）。</summary>
        public string CurrentMotion { get; private set; }

        /// <summary>开始播放一段技能运镜（同名重复调用会重新起播）。</summary>
        public void Play(string motion3D, XCameraMotionSpace space, bool lookAt)
        {
            if (this.Rig == null || this.Anchor == null || string.IsNullOrEmpty(motion3D)) return;

            string key = LastSegment(motion3D);
            var anim = OriginalResLoader.LoadAnim(key);
            if (anim == null)
            {
                XDebug.singleton.AddLog("[技能运镜] 相机动画缺失: ", key);
                this.Stop();
                return;
            }

            this._anim = anim;
            this._space = space;
            this._lookAt = lookAt;
            // Camera 空间按起播瞬间的相机 yaw 固定，运镜期间不再随输入漂移
            this._cameraSpaceRotation = space == XCameraMotionSpace.Camera && this.Rig != null
                ? Quaternion.Euler(0f, this.Rig.Yaw, 0f)
                : Quaternion.identity;
            this._time = 0f;
            this._blend = 0f;
            // 从相机当前实际位姿起步：连续接续上一段运镜的淡出/当前画面，不硬切
            if (this.Rig.TargetCamera != null)
            {
                this._fromPosition = this.Rig.TargetCamera.transform.position;
                this._fromRotation = this.Rig.TargetCamera.transform.rotation;
            }
            else
            {
                this._fromPosition = this.Rig.MotionPosition;
                this._fromRotation = this.Rig.MotionRotation;
            }
            this._playing = true;
            this.CurrentMotion = key;
        }

        /// <summary>结束运镜（交给 rig 按权重淡出回常规跟随，不硬切）。</summary>
        public void Stop()
        {
            if (!this._playing && this._anim == null) return;
            this._playing = false;
            this._anim = null;
            this.CurrentMotion = null;
            this._blend = 0f;
            // 保留 Rig.MotionWeight（及最近一次运镜位姿），由 Update 的淡出分支逐帧归零
        }

        /// <summary>
        /// 采样相机动画的局部姿态（纯函数，测试与播放共用）：
        /// rootPosition/rootRotation 为根节点轨道（p=""），localPosition/localRotation 为
        /// Main_Camera 轨道；动画没有 Main_Camera 位置轨道时返回 false。
        /// </summary>
        public static bool TrySamplePose(OriginalResLoader.OAnim anim, float time,
                                         out Vector3 rootPosition, out Quaternion rootRotation,
                                         out Vector3 localPosition, out Quaternion localRotation)
        {
            rootPosition = DefaultRootPosition;
            rootRotation = DefaultRootRotation;
            localPosition = Vector3.zero;
            localRotation = Quaternion.identity;
            if (anim == null || anim.tracks == null) return false;

            bool hasLocalPosition = false;
            for (int i = 0; i < anim.tracks.Length; i++)
            {
                OriginalResLoader.OAnimTrack tr = anim.tracks[i];
                if (tr == null || tr.ch == null) continue;

                if (tr.a == 1 && tr.ch.Length >= 3)
                {
                    Vector3 value = new Vector3(
                        OriginalResLoader.SampleChannel(tr.ch[0], time),
                        OriginalResLoader.SampleChannel(tr.ch[1], time),
                        OriginalResLoader.SampleChannel(tr.ch[2], time));
                    if (tr.p == "Main_Camera")
                    {
                        localPosition = value;
                        hasLocalPosition = true;
                    }
                    else if (string.IsNullOrEmpty(tr.p))
                    {
                        rootPosition = value;
                    }
                }
                else if (tr.a == 2 && tr.ch.Length >= 4)
                {
                    Quaternion value = SampleQuaternion(tr, time);
                    if (tr.p == "Main_Camera") localRotation = value;
                    else if (string.IsNullOrEmpty(tr.p)) rootRotation = value;
                }
            }
            return hasLocalPosition;
        }

        /// <summary>
        /// 合成相机世界位置：anchor + spaceRot * (rootPos + rootRot * 局部位置)。
        /// 原版根节点带 -90°X，局部轨道的 y 实际对应世界"身后距离"。
        /// </summary>
        public static Vector3 ComposePosition(Vector3 anchorPosition, Quaternion spaceRotation,
                                              Vector3 rootPosition, Quaternion rootRotation,
                                              Vector3 localPosition)
        {
            return anchorPosition + spaceRotation * (rootPosition + rootRotation * localPosition);
        }

        /// <summary>
        /// 合成相机世界旋转：导出数据的四元数按 local * root 合成（已用原版动画校验），
        /// 再叠加偏移空间旋转（Self/Camera 空间时）。
        /// </summary>
        public static Quaternion ComposeRotation(Quaternion spaceRotation, Quaternion rootRotation,
                                                 Quaternion localRotation)
        {
            return spaceRotation * (localRotation * rootRotation);
        }

        /// <summary>
        /// 走 TickManager 并排在 rig 之前（order -10）：同一帧内先写入运镜位姿，
        /// 再由 XCameraFollowRig 应用，避免 MonoBehaviour.Update 与 GameShell.Update 的执行顺序不确定。
        /// </summary>
        private void OnEnable()
        {
            if (_tickId == 0) _tickId = TickManager.singleton.Register(this.Tick, order: -10);
        }

        private void OnDisable()
        {
            if (_tickId != 0)
            {
                TickManager.singleton.Unregister(_tickId);
                _tickId = 0;
            }
            if (this.Rig != null)
            {
                this.Rig.HasMotionOverride = false;
                this.Rig.MotionWeight = 0f;
            }
        }

        private void Tick(float deltaTime)
        {
            if (this.Rig == null) return;

            if (!this._playing || this._anim == null)
            {
                // 淡出：权重归零后交还常规跟随
                if (this.Rig.MotionWeight > 0f)
                    this.Rig.MotionWeight = Mathf.MoveTowards(this.Rig.MotionWeight, 0f, deltaTime / BlendOut);
                if (this.Rig.MotionWeight <= 0f) this.Rig.HasMotionOverride = false;
                return;
            }

            this._time += deltaTime;
            if (this._time >= this._anim.duration)
            {
                this.Stop();
                return;
            }
            this._blend = Mathf.MoveTowards(this._blend, 1f, deltaTime / BlendIn);

            Vector3 rootPosition;
            Quaternion rootRotation;
            Vector3 localPosition;
            Quaternion localRotation;
            if (!TrySamplePose(this._anim, this._time, out rootPosition, out rootRotation,
                               out localPosition, out localRotation))
            {
                this.Stop();
                return;
            }

            Quaternion spaceRotation = Quaternion.identity;
            if (this._space == XCameraMotionSpace.Self)
                spaceRotation = this.Anchor.rotation;
            else if (this._space == XCameraMotionSpace.Camera)
                spaceRotation = this._cameraSpaceRotation;

            Vector3 anchor = this.Anchor.position;
            Vector3 world = ComposePosition(anchor, spaceRotation, rootPosition, rootRotation, localPosition);

            Quaternion rot;
            if (this._lookAt)
            {
                // 注视锚点（根节点高度即原版 target 点高度）
                Vector3 target = anchor + Vector3.up * Mathf.Clamp(rootPosition.y, 0.2f, 3f);
                Vector3 dir = target - world;
                rot = dir.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(dir, Vector3.up)
                    : this.Rig.MotionRotation;
            }
            else
            {
                rot = ComposeRotation(spaceRotation, rootRotation, localRotation);
            }

            // 淡入：从起播瞬间的实际位姿插值到动画采样位姿，再由 rig 全权接管（权重 1）
            this.Rig.MotionPosition = Vector3.Lerp(this._fromPosition, world, this._blend);
            this.Rig.MotionRotation = Quaternion.Slerp(this._fromRotation, rot, this._blend);
            this.Rig.MotionWeight = 1f;
            this.Rig.HasMotionOverride = true;
        }

        /// <summary>采样四元数轨道（xyzw，分量独立采样后归一）。</summary>
        private static Quaternion SampleQuaternion(OriginalResLoader.OAnimTrack track, float time)
        {
            Quaternion q = new Quaternion(
                OriginalResLoader.SampleChannel(track.ch[0], time),
                OriginalResLoader.SampleChannel(track.ch[1], time),
                OriginalResLoader.SampleChannel(track.ch[2], time),
                OriginalResLoader.SampleChannel(track.ch[3], time));
            return q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 1e-8f
                ? Quaternion.Normalize(q)
                : Quaternion.identity;
        }

        private static string LastSegment(string path)
        {
            int i = path.LastIndexOf('/');
            return i >= 0 && i + 1 < path.Length ? path.Substring(i + 1) : path;
        }

        private void OnDestroy()
        {
            if (this.Rig == null) return;
            this.Rig.HasMotionOverride = false;
            this.Rig.MotionWeight = 0f;
        }
    }
}
