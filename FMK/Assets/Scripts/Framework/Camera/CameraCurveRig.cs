using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.CameraSystem
{
    /// <summary>
    /// 相机曲线驱动组件：把 <see cref="CameraCurveTrack"/> 的采样结果应用到 Camera。
    ///
    /// 用法：
    ///   var rig = cameraGo.AddComponent<CameraCurveRig>();
    ///   rig.Play(new[] { CameraPoseKey.At(0, ...), CameraPoseKey.At(2, ...) }, CameraCurveWrap.Once);
    ///
    /// 更新走 TickManager（P3 集中调度），不额外占用 MonoBehaviour.Update。
    /// </summary>
    public sealed class CameraCurveRig : MonoBehaviour
    {
        /// <summary>目标相机；为空时 Awake 自动取同物体上的 Camera。</summary>
        public UnityEngine.Camera TargetCamera;

        /// <summary>true：按世界坐标写 position/rotation；false：按 local（跟随父节点）。</summary>
        public bool ApplyWorldSpace;

        public bool ApplyRotation = true;
        public bool ApplyFieldOfView = true;

        public CameraCurveTrack Track { get; } = new CameraCurveTrack();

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

        private void Tick(float deltaTime)
        {
            if (!Track.IsPlaying) return;
            Apply(Track.Update(deltaTime));
        }

        /// <summary>设置关键帧并开始播放。</summary>
        public void Play(IList<CameraPoseKey> keys, CameraCurveWrap wrap = CameraCurveWrap.Once, float speed = 1f)
        {
            Track.SetKeys(keys);
            Track.Wrap = wrap;
            Track.Speed = speed;
            Track.Play();
        }

        public void Stop() => Track.Stop();

        public void Pause() => Track.Pause();

        public void Resume() => Track.Resume();

        /// <summary>把姿态写入相机。</summary>
        public void Apply(CameraPose pose)
        {
            if (TargetCamera == null) return;

            Transform t = TargetCamera.transform;
            if (ApplyWorldSpace)
            {
                t.position = pose.Position;
                if (ApplyRotation) t.rotation = pose.Rotation;
            }
            else
            {
                t.localPosition = pose.Position;
                if (ApplyRotation) t.localRotation = pose.Rotation;
            }

            if (ApplyFieldOfView) TargetCamera.fieldOfView = pose.FieldOfView;
        }
    }
}
