using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.CameraSystem
{
    /// <summary>相机姿态：位置 + 朝向 + 视野。</summary>
    public struct CameraPose
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public float FieldOfView;

        public CameraPose(Vector3 position, Quaternion rotation, float fov)
        {
            Position = position;
            Rotation = rotation;
            FieldOfView = fov;
        }

        public override string ToString() => $"pos={Position} fov={FieldOfView:F1}";
    }

    /// <summary>相机轨迹关键帧。</summary>
    public struct CameraPoseKey
    {
        /// <summary>相对轨迹起点的时间（秒）。</summary>
        public float Time;
        public Vector3 Position;
        public Quaternion Rotation;
        public float FieldOfView;

        public static CameraPoseKey At(float time, Vector3 pos, Quaternion rot, float fov = 60f)
        {
            return new CameraPoseKey { Time = time, Position = pos, Rotation = rot, FieldOfView = fov };
        }
    }

    public enum CameraCurveWrap
    {
        Once,
        Loop,
        PingPong,
    }

    /// <summary>
    /// 相机曲线插值轨迹（对应原版 XCameraMotionData + XCurve 的运行时部分）。
    ///
    /// 职责：把若干关键帧按时间插值成连续姿态。
    ///   - 位置 LerpUnclamped、旋转 Slerp、FOV Lerp；
    ///   - EaseCurve（AnimationCurve）对每段局部 t 做重映射，实现缓入缓出；
    ///   - 支持 Once / Loop / PingPong 三种循环方式。
    ///
    /// 纯 C# 类，不依赖场景对象——采样结果由 <see cref="CameraCurveRig"/> 或业务自行应用。
    /// </summary>
    public sealed class CameraCurveTrack
    {
        private readonly List<CameraPoseKey> _keys = new List<CameraPoseKey>();

        /// <summary>缓动曲线；为空或没有关键帧时按线性插值。</summary>
        public AnimationCurve EaseCurve { get; set; }

        public CameraCurveWrap Wrap { get; set; } = CameraCurveWrap.Once;

        /// <summary>播放速度倍率。</summary>
        public float Speed { get; set; } = 1f;

        public bool IsPlaying { get; private set; }
        public bool IsPaused { get; private set; }
        public float Time { get; private set; }

        public int KeyCount => _keys.Count;

        /// <summary>轨迹总时长（最后一帧时间）。</summary>
        public float Duration => _keys.Count == 0 ? 0f : _keys[_keys.Count - 1].Time;

        /// <summary>Once 模式播放结束。</summary>
        public event Action OnComplete;

        public void SetKeys(IList<CameraPoseKey> keys)
        {
            _keys.Clear();
            if (keys != null)
            {
                for (int i = 0; i < keys.Count; i++) _keys.Add(keys[i]);
                _keys.Sort((a, b) => a.Time.CompareTo(b.Time));
            }
            Time = 0f;
        }

        public void Play(bool restart = true)
        {
            if (restart) Time = 0f;
            IsPlaying = true;
            IsPaused = false;
        }

        public void Pause() => IsPaused = true;

        public void Resume() => IsPaused = false;

        public void Stop()
        {
            IsPlaying = false;
            IsPaused = false;
            Time = 0f;
        }

        /// <summary>推进时间并返回当前姿态。</summary>
        public CameraPose Update(float deltaTime)
        {
            if (!IsPlaying) return Sample(Time);
            if (IsPaused || deltaTime <= 0f) return Sample(Time);

            float duration = Duration;
            Time += deltaTime * Speed;

            bool completed = false;
            if (duration > 0f && Time >= duration)
            {
                if (Wrap == CameraCurveWrap.Once)
                {
                    Time = duration;
                    IsPlaying = false;
                    completed = true;
                }
                else
                {
                    Time = ApplyWrap(Time);
                }
            }
            else if (duration <= 0f)
            {
                IsPlaying = false;
                completed = true;
            }

            CameraPose pose = Sample(Time);
            if (completed) OnComplete?.Invoke();
            return pose;
        }

        /// <summary>按绝对轨迹时间采样（不做循环回绕）。</summary>
        public CameraPose Sample(float time)
        {
            if (_keys.Count == 0) return default;
            if (_keys.Count == 1) return ToPose(_keys[0]);

            float duration = Duration;
            if (duration <= 0f) return ToPose(_keys[_keys.Count - 1]);

            time = Mathf.Clamp(time, 0f, duration);

            int index = FindSegment(time);
            CameraPoseKey a = _keys[index];
            CameraPoseKey b = _keys[index + 1];

            float span = b.Time - a.Time;
            float t = span > 0f ? (time - a.Time) / span : 1f;
            float eased = EvaluateEase(t);

            return new CameraPose(
                Vector3.LerpUnclamped(a.Position, b.Position, eased),
                Quaternion.SlerpUnclamped(a.Rotation, b.Rotation, eased),
                Mathf.LerpUnclamped(a.FieldOfView, b.FieldOfView, eased));
        }

        // ============================================================
        //  内部
        // ============================================================

        private int FindSegment(float time)
        {
            for (int i = 0; i < _keys.Count - 1; i++)
            {
                if (time <= _keys[i + 1].Time) return i;
            }
            return _keys.Count - 2;
        }

        private float EvaluateEase(float t)
        {
            if (EaseCurve == null || EaseCurve.length == 0) return t;
            return EaseCurve.Evaluate(Mathf.Clamp01(t));
        }

        private float ApplyWrap(float time)
        {
            float duration = Duration;
            if (duration <= 0f) return 0f;

            switch (Wrap)
            {
                case CameraCurveWrap.Loop:
                    return Mathf.Repeat(time, duration);

                case CameraCurveWrap.PingPong:
                {
                    float cycle = Mathf.Repeat(time, duration * 2f);
                    return cycle <= duration ? cycle : duration * 2f - cycle;
                }

                default:
                    return duration;
            }
        }

        private static CameraPose ToPose(CameraPoseKey key)
        {
            return new CameraPose(key.Position, key.Rotation, key.FieldOfView);
        }
    }
}
