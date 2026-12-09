using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.CameraSystem;
using NewFramework.Core;

namespace NewFramework.Combat.Presentation
{
    /// <summary>单次镜头震动的纯计算运行时（可单测、固定步长确定）。</summary>
    public sealed class XCameraShakeRuntime
    {
        private readonly XCameraEffectData _data;
        private readonly Func<float> _random;
        private float _elapsed;
        private readonly float _seedX;
        private readonly float _seedY;
        private readonly float _seedZ;

        public XCameraEffectData Data => _data;

        public bool IsActive => _data != null && _elapsed < Duration;

        public float Duration => _data != null ? Mathf.Max(0.01f, _data.Time) : 0.01f;

        public float Elapsed => _elapsed;

        public XCameraShakeRuntime(XCameraEffectData data, Func<float> random = null)
        {
            _data = data;
            _random = random;
            float s = random != null ? random() * 100f : 0f;
            _seedX = s + 0.37f;
            _seedY = s + 1.73f;
            _seedZ = s + 3.11f;
        }

        public void Tick(float deltaTime)
        {
            _elapsed += Mathf.Max(0f, deltaTime);
        }

        /// <summary>采样当前震动偏移（世界坐标）与 FOV 偏移。无效果时返回 false。</summary>
        public bool Sample(out Vector3 offset, out float fovOffset)
        {
            offset = Vector3.zero;
            fovOffset = 0f;
            if (_data == null || !IsActive) return false;

            float t = _elapsed;
            float envelope = 1f - Mathf.Clamp01(t / this.Duration);
            float phase = t * Mathf.Max(0f, _data.Frequency) * Mathf.PI * 2f;

            float ax = _data.ShakeX ? _data.AmplitudeX : 0f;
            float ay = _data.ShakeY ? _data.AmplitudeY : 0f;
            float az = _data.ShakeZ ? _data.AmplitudeZ : 0f;

            offset = new Vector3(
                ax * Mathf.Sin(phase + _seedX * 0.01f) * envelope,
                ay * Mathf.Sin(phase * 1.3f + _seedY * 0.01f) * envelope,
                az * Mathf.Sin(phase * 0.7f + _seedZ * 0.01f) * envelope);

            if (_data.Random)
            {
                float noise = _random != null ? _random() : UnityEngine.Random.value;
                float noise2 = _random != null ? _random() : UnityEngine.Random.value;
                offset += new Vector3(noise * 2f - 1f, noise2 * 2f - 1f, 0f)
                          * Mathf.Max(ax, Mathf.Max(ay, az)) * envelope * 0.5f;
            }

            fovOffset = _data.FovAmp * Mathf.Sin(phase * 0.5f) * envelope;
            return true;
        }
    }

    /// <summary>
    /// 镜头表现服务（P9-4.11）：震动（World/Self/Camera 空间）+ FOV 脉冲 + 后处理挂钩。
    ///
    /// 挂在 TickManager（Order=200，晚于相机跟随），每帧只把「本帧相对上一帧的增量」
    /// 叠加到相机上，结束时再减回去，因此不会与 XCameraFollowRig 打架。
    /// 没有相机时只记录状态并告警，不影响战斗逻辑。
    /// </summary>
    public sealed class XCameraEffectService : Singleton<XCameraEffectService>
    {
        /// <summary>目标相机；为空时回退 Camera.main。</summary>
        public UnityEngine.Camera TargetCamera;

        /// <summary>后处理挂钩：资源键 + 强度（&gt;0 表示需要，&lt;=0 表示结束）。</summary>
        public Action<string, float> PostProcessHook;

        /// <summary>后处理挂钩（带持续时长，供 RadialBlur 等窗口型效果使用）。</summary>
        public Action<string, float, float> PostProcessDurationHook;

        /// <summary>大招黑幕挂钩（原版 SolidBlack/Solid_End）：参数为黑幕持续秒数，由 UI 层接线。</summary>
        public Action<float> SolidCurtainHook;

        public Func<float> RandomSource;

        private readonly List<XCameraShakeRuntime> _active = new List<XCameraShakeRuntime>();
        private Vector3 _appliedOffset;
        private float _appliedFov;
        private bool _fovCaptured;
        private float _baseFov;
        private uint _tickId;
        private bool _warnedNoCamera;
        private bool _warnedNoCurtain;

        public int ActiveCount => _active.Count;

        public Vector3 AppliedOffset => _appliedOffset;

        public float AppliedFov => _appliedFov;

        public XCameraShakeRuntime LastRuntime { get; private set; }

        public override bool Init()
        {
            this.Initialize();
            return true;
        }

        public override void Uninit() => this.Shutdown();

        public void Initialize(UnityEngine.Camera camera = null)
        {
            if (camera != null) this.TargetCamera = camera;
            if (this.TargetCamera == null) this.TargetCamera = UnityEngine.Camera.main;
            if (_tickId == 0)
                _tickId = TickManager.singleton.Register(this.Tick, order: 200);
        }

        /// <summary>开始一次镜头效果。</summary>
        public XCameraShakeRuntime Play(XCameraEffectData data, Vector3 origin, Vector3 forward)
        {
            if (data == null) return null;
            this.Initialize();

            var runtime = new XCameraShakeRuntime(data, this.RandomSource);
            _active.Add(runtime);
            this.LastRuntime = runtime;

            if (!string.IsNullOrEmpty(data.PostProcess))
            {
                if (this.PostProcessHook != null) this.PostProcessHook(data.PostProcess, 1f);
                else XDebug.singleton.AddWarningLog("[XCameraEffectService] 无后处理栈，忽略: ", data.PostProcess);
            }
            return runtime;
        }

        /// <summary>播放镜头后处理（原版 CameraPostEffect）：交给后处理层实现，无栈时只告警一次。</summary>
        public void PlayPostProcess(string key, float duration, float strength = 1f)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (this.PostProcessDurationHook != null)
            {
                this.PostProcessDurationHook(key, Mathf.Max(0.05f, duration), Mathf.Max(0f, strength));
                return;
            }
            if (this.PostProcessHook != null)
            {
                this.PostProcessHook(key, Mathf.Max(0f, strength));
                return;
            }
            XDebug.singleton.AddWarningLog("[XCameraEffectService] 无后处理栈，忽略: ", key);
        }

        /// <summary>
        /// 播放大招黑幕（原版 SolidBlack/Solid_End）：全屏黑色遮罩从 Solid_At 出现、
        /// Solid_End 淡出，持续时长由调用方折算（SolidDuration）。无 UI 接线时只告警一次。
        /// </summary>
        public void PlaySolidCurtain(float duration)
        {
            if (duration <= 0f) return;
            if (this.SolidCurtainHook != null)
            {
                this.SolidCurtainHook(Mathf.Max(0.1f, duration));
                return;
            }
            if (!_warnedNoCurtain)
            {
                _warnedNoCurtain = true;
                XDebug.singleton.AddWarningLog("[XCameraEffectService] 无黑幕通道，忽略大招黑幕");
            }
        }

        public void Tick(float deltaTime)
        {
            if (_active.Count == 0)
            {
                this.Restore();
                return;
            }

            Vector3 total = Vector3.zero;
            float totalFov = 0f;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                XCameraShakeRuntime runtime = _active[i];
                runtime.Tick(deltaTime);

                Vector3 offset;
                float fov;
                if (runtime.Sample(out offset, out fov))
                {
                    if (runtime.Data.Coordinate != XCameraMotionSpace.World && this.TargetCamera != null)
                        offset = this.TargetCamera.transform.rotation * offset;
                    total += offset;
                    totalFov += fov;
                }

                if (!runtime.IsActive) _active.RemoveAt(i);
            }

            this.Apply(total, totalFov);
            if (_active.Count == 0) this.Restore();
        }

        private void Apply(Vector3 totalOffset, float totalFov)
        {
            if (this.TargetCamera == null)
            {
                if (!_warnedNoCamera)
                {
                    _warnedNoCamera = true;
                    XDebug.singleton.AddWarningLog("[XCameraEffectService] 无相机，镜头效果仅记录不应用");
                }
                _appliedOffset = totalOffset;
                _appliedFov = totalFov;
                return;
            }

            if (!_fovCaptured)
            {
                _baseFov = this.TargetCamera.fieldOfView;
                _fovCaptured = true;
            }

            Vector3 delta = totalOffset - _appliedOffset;
            if (delta.sqrMagnitude > 0f)
                this.TargetCamera.transform.position += delta;

            _appliedOffset = totalOffset;
            _appliedFov = totalFov;
            this.TargetCamera.fieldOfView = _baseFov + totalFov;
        }

        private void Restore()
        {
            if (_appliedOffset != Vector3.zero && this.TargetCamera != null)
                this.TargetCamera.transform.position -= _appliedOffset;

            _appliedOffset = Vector3.zero;
            _appliedFov = 0f;

            if (_fovCaptured && this.TargetCamera != null)
                this.TargetCamera.fieldOfView = _baseFov;
            _fovCaptured = false;
        }

        public void StopAll()
        {
            _active.Clear();
            this.Restore();
        }

        public void Shutdown()
        {
            this.StopAll();
            if (_tickId != 0)
            {
                TickManager.singleton.Unregister(_tickId);
                _tickId = 0;
            }
        }
    }
}
