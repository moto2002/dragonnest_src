using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 受击状态机（P9-4.10）：5 状态 / 4 相位 / 3 方向动画。
    ///
    /// 状态：Hit_Back / Hit_Fly / Hit_Roll / Hit_Freezed / Hit_Free
    /// 相位：Hit_Present →（Hit_Landing）→ Hit_Hard → Hit_GetUp
    ///
    /// 规则：
    ///   - 纯 C#，与伤害公式解耦；由 XCombatSystem 的结算事件或业务层创建后 Tick 驱动；
    ///   - 受击方向取 Result 的判定方向（XResultHit.Direction），随机范围按 Random_Range 注入随机源偏移；
    ///   - Hit_Fly 在 Present+Landing 期间走水平位移 + 上抛抛物线；其余状态只做水平位移；
    ///   - 冻结（FreezeDuration）延长 Present；追加击在 Hard 相位按次数/间隔触发额外位移与事件；
    ///   - 动画方向按"实体朝向 vs 受击方向"计算 Front/Left/Right，供 P9-4.11 选动画。
    /// </summary>
    public sealed class XBeHitStateMachine
    {
        private const float Epsilon = 1e-4f;

        private readonly XCombatEntity _entity;
        private readonly XHitData _hit;
        private readonly Vector3 _direction;
        private readonly float _groundY;

        private readonly float _presentDuration;
        private readonly float _landingDuration;
        private readonly float _hardDuration;
        private readonly float _getUpDuration;
        private readonly float _airDuration;

        private float _phaseTime;
        private float _phaseDuration;
        private float _appliedDistance;
        private float _appliedHeight;

        private int _extraPending;
        private float _extraTimer;
        private int _extraFired;

        public XCombatEntity Entity => _entity;

        public XHitData Hit => _hit;

        public XBeHitState State { get; }

        public XBeHitState_Animation Animation { get; }

        public XBeHitPhase Phase { get; private set; }

        /// <summary>受击方向（水平单位向量，已含随机偏移）。</summary>
        public Vector3 Direction => _direction;

        /// <summary>是否仍在受击流程中。</summary>
        public bool IsActive { get; private set; }

        /// <summary>当前相位已持续时长（秒）。</summary>
        public float PhaseTime => _phaseTime;

        /// <summary>当前相位总时长（秒）。</summary>
        public float PhaseDuration => _phaseDuration;

        /// <summary>当前上抛高度偏移（米，Hit_Fly 期间 &gt; 0）。</summary>
        public float VerticalOffset => _appliedHeight;

        /// <summary>已触发追加击次数。</summary>
        public int ExtraHitsFired => _extraFired;

        /// <summary>整段受击总时长（秒）。</summary>
        public float TotalDuration => _presentDuration + _landingDuration + _hardDuration + _getUpDuration;

        public string FxKey => _hit.Fx;

        public bool FxFollow => _hit.Fx_Follow;

        public bool FxStickToGround => _hit.Fx_StickToGround;

        /// <summary>相位变化（新相位）。</summary>
        public event Action<XBeHitPhase> OnPhaseChanged;

        /// <summary>追加击（序号 1 起）。</summary>
        public event Action<int> OnAdditionalHit;

        /// <summary>受击特效（资源键，创建时触发一次）。</summary>
        public event Action<string> OnFx;

        public event Action<XBeHitStateMachine> OnFinished;

        public XBeHitStateMachine(XCombatEntity entity, XHitData hit, Vector3 direction, Func<float> random = null)
        {
            _entity = entity ?? throw new ArgumentNullException(nameof(entity));
            _hit = hit ?? new XHitData();

            _groundY = entity.Position.y;
            State = _hit.ResolveState();

            Vector3 dir = direction;
            dir.y = 0f;
            if (dir.sqrMagnitude <= Epsilon) dir = XAttackDirection.Horizontal(entity.Forward, Vector3.forward);
            dir.Normalize();

            float range = Mathf.Max(0f, _hit.Random_Range);
            if (range > 0f)
            {
                float sample = random != null ? Mathf.Clamp01(random()) : 0.5f;
                float offset = (sample * 2f - 1f) * range;
                dir = XAttackDirection.Rotate(dir, offset);
            }
            _direction = dir;

            Animation = ResolveAnimation(entity.Forward, dir);

            _presentDuration = Mathf.Max(0.01f, _hit.Time_Present_Straight);
            _hardDuration = Mathf.Max(0f, _hit.Time_Hard_Straight);
            _getUpDuration = Mathf.Max(0f, _hit.Time_GetUp_Straight);
            _landingDuration = State == XBeHitState.Hit_Fly || State == XBeHitState.Hit_Roll
                ? Mathf.Max(0.01f, _hit.Time_Landing_Straight)
                : 0f;

            if (State == XBeHitState.Hit_Freezed)
            {
                // 原版：FreezePresent=true 冻结在 Present（推后）相位；缺省 false 冻结在硬直（Hard）相位
                if (_hit.FreezePresent) _presentDuration += Mathf.Max(0f, _hit.FreezeDuration);
                else _hardDuration += Mathf.Max(0f, _hit.FreezeDuration);
            }

            _airDuration = _presentDuration + _landingDuration;

            IsActive = true;
            SetPhase(XBeHitPhase.Hit_Present);

            if (!string.IsNullOrEmpty(_hit.Fx)) OnFx?.Invoke(_hit.Fx);
        }

        /// <summary>推进受击流程（固定步长可完全确定）。</summary>
        public void Tick(float deltaTime)
        {
            if (!IsActive) return;

            float remaining = Mathf.Max(0f, deltaTime);
            int guard = 0;
            while (remaining > Epsilon && IsActive && guard++ < 16)
            {
                float step = _phaseDuration - _phaseTime;
                if (step <= Epsilon)
                {
                    AdvancePhase();
                    continue;
                }

                float use = Mathf.Min(remaining, step);
                _phaseTime += use;
                remaining -= use;

                UpdateAdditionalHits(use);
                UpdateMotion();

                if (_phaseTime >= _phaseDuration - Epsilon) AdvancePhase();
            }

            if (deltaTime <= 0f) UpdateMotion();
        }

        private void SetPhase(XBeHitPhase phase)
        {
            Phase = phase;
            _phaseTime = 0f;

            switch (phase)
            {
                case XBeHitPhase.Hit_Present:
                    _phaseDuration = _presentDuration;
                    break;
                case XBeHitPhase.Hit_Landing:
                    _phaseDuration = _landingDuration;
                    break;
                case XBeHitPhase.Hit_Hard:
                    _phaseDuration = _hardDuration;
                    _extraPending = Mathf.Max(0, _hit.Additional_Hit_Count);
                    _extraTimer = Mathf.Max(0f, _hit.Additional_Hit_Time_Present_Straight);
                    break;
                default:
                    _phaseDuration = _getUpDuration;
                    break;
            }

            OnPhaseChanged?.Invoke(phase);
        }

        private void AdvancePhase()
        {
            switch (Phase)
            {
                case XBeHitPhase.Hit_Present:
                    if (State == XBeHitState.Hit_Free)
                    {
                        Finish();
                        return;
                    }
                    if (State == XBeHitState.Hit_Fly || State == XBeHitState.Hit_Roll)
                    {
                        SetPhase(XBeHitPhase.Hit_Landing);
                        return;
                    }
                    SetPhase(XBeHitPhase.Hit_Hard);
                    return;

                case XBeHitPhase.Hit_Landing:
                    SetPhase(XBeHitPhase.Hit_Hard);
                    return;

                case XBeHitPhase.Hit_Hard:
                    SetPhase(XBeHitPhase.Hit_GetUp);
                    return;

                default:
                    Finish();
                    return;
            }
        }

        private void UpdateAdditionalHits(float deltaTime)
        {
            if (Phase != XBeHitPhase.Hit_Hard || _extraPending <= 0) return;

            _extraTimer -= deltaTime;
            while (_extraTimer <= Epsilon && _extraPending > 0)
            {
                _extraPending--;
                _extraFired++;

                if (Mathf.Abs(_hit.Additional_Hit_Offset) > Epsilon)
                {
                    _entity.Position += _direction * _hit.Additional_Hit_Offset;
                }

                OnAdditionalHit?.Invoke(_extraFired);
                _extraTimer += Mathf.Max(0.01f, _hit.Additional_Hit_Interval);
            }
        }

        private void UpdateMotion()
        {
            float targetDistance = 0f;
            float targetHeight = 0f;

            switch (State)
            {
                case XBeHitState.Hit_Back:
                    targetDistance = _hit.Offset * (Phase == XBeHitPhase.Hit_Present
                        ? Mathf.Clamp01(_phaseTime / Mathf.Max(Epsilon, _presentDuration))
                        : 1f);
                    break;

                case XBeHitState.Hit_Fly:
                    float air = _airDuration > Epsilon ? Mathf.Clamp01(AirElapsed() / _airDuration) : 1f;
                    targetDistance = _hit.Offset * air;
                    targetHeight = _hit.Height * Mathf.Sin(Mathf.PI * air);
                    break;

                case XBeHitState.Hit_Roll:
                    float roll = Phase == XBeHitPhase.Hit_Landing
                        ? Mathf.Clamp01(_phaseTime / Mathf.Max(Epsilon, _landingDuration))
                        : (Phase == XBeHitPhase.Hit_Present ? 0f : 1f);
                    targetDistance = _hit.Offset * roll;
                    break;
            }

            float distanceDelta = targetDistance - _appliedDistance;
            float heightDelta = targetHeight - _appliedHeight;
            if (Mathf.Abs(distanceDelta) <= Epsilon && Mathf.Abs(heightDelta) <= Epsilon) return;

            _entity.Position += _direction * distanceDelta + Vector3.up * heightDelta;
            _appliedDistance = targetDistance;
            _appliedHeight = targetHeight;
        }

        private float AirElapsed()
        {
            if (Phase == XBeHitPhase.Hit_Present) return _phaseTime;
            if (Phase == XBeHitPhase.Hit_Landing) return _presentDuration + _phaseTime;
            return _airDuration;
        }

        private void Finish()
        {
            if (!IsActive) return;

            IsActive = false;
            _entity.Position = new Vector3(_entity.Position.x, _groundY, _entity.Position.z);
            OnFinished?.Invoke(this);
        }

        private static XBeHitState_Animation ResolveAnimation(Vector3 forward, Vector3 direction)
        {
            Vector3 f = XAttackDirection.Horizontal(forward, Vector3.forward);
            float signed = Mathf.Atan2(Vector3.Cross(f, direction).y, Vector3.Dot(f, direction)) * Mathf.Rad2Deg;

            if (Mathf.Abs(signed) <= 45f) return XBeHitState_Animation.Hit_Back_Front;
            return signed > 0f ? XBeHitState_Animation.Hit_Back_Right : XBeHitState_Animation.Hit_Back_Left;
        }
    }
}
