using UnityEngine;

namespace NewFramework.Combat.Presentation
{
    /// <summary>
    /// 操控/位移运行时（P9-4.11）：把 XManipulationData 的位移与旋转
    /// 按 At→End 平铺到目标实体，并把结果同步给表现 Transform。
    /// 纯 C#，固定步长可确定；不参与伤害结算。
    /// </summary>
    public sealed class XManipulationRuntime
    {
        private readonly XCombatEntity _entity;
        private readonly XManipulationData _data;
        private readonly Transform _visual;
        private readonly Vector3 _startPosition;
        private readonly Quaternion _startRotation;
        private readonly Vector3 _forward;
        private readonly Vector3 _right;
        private readonly float _speedScale;

        private float _elapsed;
        private Vector3 _applied;

        public XCombatEntity Entity => _entity;

        public XManipulationData Data => _data;

        public bool IsActive { get; private set; }

        public float Progress => Mathf.Clamp01(_elapsed / _data.Duration);

        public Vector3 AppliedDelta => _applied;

        public XManipulationRuntime(XCombatEntity entity, XManipulationData data,
                                    Vector3 forward, Transform visual = null)
        {
            _entity = entity;
            _data = data ?? new XManipulationData();
            _visual = visual;

            Vector3 f = forward;
            f.y = 0f;
            if (f.sqrMagnitude <= 0.0001f) f = Vector3.forward;
            f.Normalize();
            _forward = f;
            _right = Vector3.Cross(Vector3.up, f);

            _startPosition = entity != null ? entity.Position : Vector3.zero;
            _startRotation = visual != null ? visual.rotation : Quaternion.identity;
            _speedScale = data != null && data.Force > 0f ? data.Force : 1f;

            IsActive = true;
            this.SyncVisual();
        }

        public void Tick(float deltaTime)
        {
            if (!IsActive) return;

            _elapsed += Mathf.Max(0f, deltaTime);
            if (_elapsed >= _data.Duration)
            {
                _elapsed = _data.Duration;
                this.Apply(1f);
                this.Finish();
                return;
            }

            this.Apply(this.Progress);
            this.SyncVisual();
        }

        public void Finish()
        {
            if (!IsActive) return;
            IsActive = false;
            this.SyncVisual();
        }

        private void Apply(float progress)
        {
            Vector3 delta = (_forward * _data.OffsetZ + _right * _data.OffsetX) * progress * _speedScale;
            _applied = delta;

            if (_entity != null) _entity.Position = _startPosition + delta;

            if (_visual != null)
            {
                _visual.position = _startPosition + delta;
                _visual.rotation = _startRotation * Quaternion.Euler(0f, _data.Degree * progress, 0f);
            }
        }

        private void SyncVisual()
        {
            if (_visual == null || _entity == null) return;
            _visual.position = _entity.Position;
        }
    }
}
