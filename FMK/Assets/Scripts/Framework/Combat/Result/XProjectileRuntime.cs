using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 投射物运行时（P9-4.10）：弹道 + 命中 + 连发。
    ///
    /// 规则：
    ///   - 纯 C#，由 Tick 显式驱动；命中判定复用 XHitDetector.Circle，伤害走 XCombatSystem；
    ///   - TriggerOnce=true 命中一次结束；false 为穿透，可命中多个目标（同一目标只命中一次）；
    ///   - TriggerAtEnd=true 时飞行途中不判定，生命周期结束时在原地爆炸判定；
    ///   - Follow=true 追踪目标（Turn_Speed 控制转向速度）；
    ///   - Refine_Count/Refine_Cycle 控制连发次数与间隔（从发射点重新飞行）；
    ///   - 命中/结束 Fx、Audio 只抛资源键，表现层在 P9-4.11 消费。
    /// </summary>
    public sealed class XProjectileRuntime
    {
        private const float Epsilon = 1e-4f;

        private readonly XLongAttackResultData _data;
        private readonly XCombatEntity _owner;
        private readonly XCombatSystem _system;
        private readonly IReadOnlyList<XCombatEntity> _targets;
        private XCombatEntity _target;
        private readonly Func<Vector3, float> _terrainHeight;

        private readonly Vector3 _launchOrigin;
        private readonly Vector3 _launchDirection;
        private readonly HashSet<int> _hitIds = new HashSet<int>();
        private readonly List<XCombatEntity> _overlap = new List<XCombatEntity>();

        private float _shotTime;
        private float _refineTimer;
        private int _refinesPending;
        private int _refinesFired;
        private bool _waitingRefine;
        private bool _shotActive;
        private bool _finished;

        public XLongAttackResultData Data => _data;

        /// <summary>整体是否仍在运行（含等待连发）。</summary>
        public bool IsActive => !_finished;

        /// <summary>当前这一发是否在飞行。</summary>
        public bool IsShotActive => _shotActive;

        public Vector3 Position { get; private set; }

        public Vector3 Direction { get; private set; }

        /// <summary>当前这一发飞行距离（米）。</summary>
        public float Travelled { get; private set; }

        /// <summary>累计命中次数（含连发）。</summary>
        public int HitCount { get; private set; }

        /// <summary>已完成的连发次数。</summary>
        public int RefineFired => _refinesFired;

        /// <summary>剩余连发次数。</summary>
        public int RefineRemaining => _refinesPending;

        public event Action<XResultHit> OnHit;

        public event Action<string> OnHitFx;

        public event Action<string> OnEndFx;

        public event Action<string> OnEndAudio;

        /// <summary>连发：参数为本发序号（1 起）。</summary>
        public event Action<int> OnRefine;

        public event Action<XProjectileRuntime> OnFinished;

        public XProjectileRuntime(XLongAttackResultData data, XCombatEntity owner, XCombatSystem system,
                                  IReadOnlyList<XCombatEntity> targets, Vector3 origin, Vector3 forward,
                                  XCombatEntity target = null, Func<Vector3, float> terrainHeight = null)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _owner = owner;
            _system = system;
            _targets = targets;
            _target = target;
            _terrainHeight = terrainHeight;

            Vector3 flatForward = XAttackDirection.Horizontal(forward, Vector3.forward);
            _launchDirection = XAttackDirection.Rotate(flatForward, data.FireAngle);

            Vector3 right = Vector3.Cross(Vector3.up, flatForward);
            if (right.sqrMagnitude <= Epsilon) right = Vector3.right;
            right.Normalize();

            _launchOrigin = origin + flatForward * data.At_Z + right * data.At_X + Vector3.up * data.At_Y;
            _refinesPending = Mathf.Max(0, data.Refine_Count);

            Relaunch();
        }

        /// <summary>切换追踪目标（例如目标复活/换目标）。</summary>
        public void SetTarget(XCombatEntity target)
        {
            _target = target;
        }

        private float EffectiveLifetime => _data.Lifetime > 0f ? _data.Lifetime : 10f;

        /// <summary>推进弹道与判定。</summary>
        public void Tick(float deltaTime)
        {
            if (_finished) return;
            float dt = Mathf.Max(0f, deltaTime);

            if (_waitingRefine)
            {
                _refineTimer -= dt;
                if (_refineTimer > Epsilon) return;

                _waitingRefine = false;
                _refinesFired++;
                OnRefine?.Invoke(_refinesFired);
                Relaunch();
            }

            if (!_shotActive) return;

            _shotTime += dt;
            UpdateHoming(dt);

            float distance = Mathf.Max(0f, _data.Velocity) * dt;
            Position += Direction * distance;
            Travelled += distance;

            if (_data.FlyWithTerrain && _terrainHeight != null)
            {
                Vector3 grounded = Position;
                grounded.y = _terrainHeight(grounded) + Mathf.Max(0f, _data.At_Y);
                Position = grounded;
            }

            if (_data.WithCollision && !_data.TriggerAtEnd)
            {
                CheckCollisions();
            }

            if (_shotActive && _shotTime >= EffectiveLifetime - Epsilon)
            {
                // 结束爆炸只看 TriggerAtEnd：原版 55 条 WithCollision=false 里 51 条同时
                // TriggerAtEnd=true（飞行途中不撞、到点爆炸的 AOE 弹），爆炸判定不能被关掉
                if (_data.TriggerAtEnd)
                {
                    Explode();
                }
                EndShot();
            }
        }

        private void Relaunch()
        {
            Position = _launchOrigin;
            Direction = _launchDirection;
            Travelled = 0f;
            _shotTime = 0f;
            _hitIds.Clear();
            _shotActive = true;
        }

        private void UpdateHoming(float deltaTime)
        {
            if (!_data.Follow || _target == null || _target.IsDead) return;

            Vector3 desired = _target.Position - Position;
            desired.y = 0f;
            if (desired.sqrMagnitude <= Epsilon) return;

            float turn = (_data.Turn_Speed > 0f ? _data.Turn_Speed : 540f) * deltaTime;
            Vector3 next = Vector3.RotateTowards(Direction, desired.normalized, turn * Mathf.Deg2Rad, 0f);
            next.y = 0f;
            if (next.sqrMagnitude > Epsilon) Direction = next.normalized;
        }

        private void CheckCollisions()
        {
            XHitDetector.Overlap(XHitQuery.Circle(Position, Mathf.Max(0f, _data.Radius)), _targets, _overlap);

            for (int i = 0; i < _overlap.Count; i++)
            {
                XCombatEntity target = _overlap[i];
                if (!CanHit(target)) continue;
                if (!_hitIds.Add(target.Id)) continue;

                ApplyHit(target);

                if (_data.TriggerOnce)
                {
                    EndShot();
                    return;
                }
            }
        }

        private void Explode()
        {
            XHitDetector.Overlap(XHitQuery.Circle(Position, Mathf.Max(0f, _data.Radius)), _targets, _overlap);

            for (int i = 0; i < _overlap.Count; i++)
            {
                XCombatEntity target = _overlap[i];
                if (!CanHit(target)) continue;
                if (!_hitIds.Add(target.Id)) continue;
                ApplyHit(target);
            }
        }

        private bool CanHit(XCombatEntity target)
        {
            if (target == null || target.IsDead) return false;
            if (_owner != null && target.Team == _owner.Team) return false;
            return true;
        }

        private void ApplyHit(XCombatEntity target)
        {
            DamageResult damage = _system != null
                ? _system.Resolve(_owner, target, _data.DamageRate, _data.IsMagic)
                : default(DamageResult);

            HitCount++;
            OnHit?.Invoke(new XResultHit
            {
                Attacker = _owner,
                Target = target,
                Damage = damage,
                Direction = Direction,
                Origin = Position,
                HitData = _data.Hit,
            });

            if (!string.IsNullOrEmpty(_data.HitGround_Fx)) OnHitFx?.Invoke(_data.HitGround_Fx);
        }

        private void EndShot()
        {
            if (!_shotActive) return;
            _shotActive = false;

            if (!string.IsNullOrEmpty(_data.End_Fx)) OnEndFx?.Invoke(_data.End_Fx);
            if (!string.IsNullOrEmpty(_data.End_Audio)) OnEndAudio?.Invoke(_data.End_Audio);

            if (_refinesPending > 0)
            {
                _refinesPending--;
                _waitingRefine = true;
                _refineTimer = Mathf.Max(0f, _data.Refine_Cycle);
                return;
            }

            _finished = true;
            OnFinished?.Invoke(this);
        }
    }
}
