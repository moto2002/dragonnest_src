using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// Result 技能事件接收者（P9-4.10）：把 P9-4.8 时间轴上的 Result 事件接到判定/投射物。
    ///
    /// 用法：
    ///   - 创建后 AddEventSink 到 XSkillStateMachine（或 XSkillTimeline）；
    ///   - 每帧调用 Tick(deltaTime)，由本类统一推进判定计划、投射物与受击状态机；
    ///   - Payload 为 XResultData 时执行范围判定，为 XLongAttackResultData 时发射投射物；
    ///     XResultData.LongAttackEffect=true 且 LongAttackData 非空时也走投射物；
    ///   - ApplyBeHit=true 时命中后自动创建 XBeHitStateMachine（纯逻辑，无表现）。
    /// </summary>
    public sealed class XResultSkillSink : XSkillEventSinkBase
    {
        private readonly XCombatEntity _attacker;
        private readonly XCombatSystem _system;
        private readonly Func<IReadOnlyList<XCombatEntity>> _targets;
        private readonly Func<Vector3> _origin;
        private readonly Func<Vector3> _forward;
        private readonly Func<Vector3> _chargeDirection;
        private readonly Func<XCombatEntity> _primaryTarget;
        private readonly Func<Vector3, float> _terrainHeight;
        private readonly Func<float> _random;

        private readonly List<XResultRuntime> _results = new List<XResultRuntime>();
        private readonly List<XProjectileRuntime> _projectiles = new List<XProjectileRuntime>();
        private readonly List<XBeHitStateMachine> _beHits = new List<XBeHitStateMachine>();

        /// <summary>命中后是否自动创建受击状态机。</summary>
        public bool ApplyBeHit = true;

        public IReadOnlyList<XResultRuntime> Results => _results;

        public IReadOnlyList<XProjectileRuntime> Projectiles => _projectiles;

        public IReadOnlyList<XBeHitStateMachine> BeHits => _beHits;

        /// <summary>任一命中（范围判定 + 投射物）。</summary>
        public event Action<XResultHit> OnHit;

        public event Action<XResultRuntime> OnResultStarted;

        public event Action<XProjectileRuntime> OnProjectileStarted;

        public event Action<XCombatEntity, XBeHitStateMachine> OnBeHitStarted;

        public event Action<XCombatEntity, XBeHitPhase> OnBeHitPhaseChanged;

        public event Action<XCombatEntity, string> OnBeHitFx;

        public XResultSkillSink(XCombatEntity attacker, XCombatSystem system,
                                Func<IReadOnlyList<XCombatEntity>> targets,
                                Func<Vector3> origin, Func<Vector3> forward,
                                Func<Vector3> chargeDirection = null,
                                Func<XCombatEntity> primaryTarget = null,
                                Func<Vector3, float> terrainHeight = null,
                                Func<float> random = null)
        {
            _attacker = attacker;
            _system = system;
            _targets = targets;
            _origin = origin;
            _forward = forward;
            _chargeDirection = chargeDirection;
            _primaryTarget = primaryTarget;
            _terrainHeight = terrainHeight;
            _random = random;
        }

        public override void OnResult(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null || isEnd) return;

            if (e.LongAttack != null)
            {
                LaunchProjectile(e.LongAttack);
                return;
            }

            XResultData result = e.Result;
            if (result == null) return;

            if (result.LongAttackEffect && result.LongAttackData != null)
            {
                LaunchProjectile(result.LongAttackData);
                return;
            }

            // 事件本身已按原版 At 调度到时间轴；运行时计划从 0 开始，避免 At 被计算两次
            XResultData runtimeData = result.Clone();
            runtimeData.At = 0f;
            StartResult(runtimeData);
        }

        /// <summary>立即开始一次范围判定。</summary>
        public XResultRuntime StartResult(XResultData data)
        {
            Vector3 charge = _chargeDirection != null ? _chargeDirection() : (_forward != null ? _forward() : Vector3.forward);
            var runtime = new XResultRuntime(
                data,
                _attacker,
                _targets != null ? _targets() : null,
                _system,
                _origin != null ? _origin() : Vector3.zero,
                _forward != null ? _forward() : Vector3.forward,
                charge,
                _primaryTarget != null ? _primaryTarget() : null);

            runtime.OnHit += this.HandleHit;
            _results.Add(runtime);
            OnResultStarted?.Invoke(runtime);
            return runtime;
        }

        /// <summary>立即发射一颗投射物。</summary>
        public XProjectileRuntime LaunchProjectile(XLongAttackResultData data)
        {
            var runtime = new XProjectileRuntime(
                data,
                _attacker,
                _system,
                _targets != null ? _targets() : null,
                _origin != null ? _origin() : Vector3.zero,
                _forward != null ? _forward() : Vector3.forward,
                _primaryTarget != null ? _primaryTarget() : null,
                _terrainHeight);

            runtime.OnHit += this.HandleHit;
            _projectiles.Add(runtime);
            OnProjectileStarted?.Invoke(runtime);
            return runtime;
        }

        /// <summary>推进所有判定、投射物与受击状态机，并清理已完成对象。</summary>
        public void Tick(float deltaTime)
        {
            for (int i = _results.Count - 1; i >= 0; i--)
            {
                XResultRuntime runtime = _results[i];
                runtime.Tick(deltaTime);
                if (runtime.IsFinished) _results.RemoveAt(i);
            }

            for (int i = _projectiles.Count - 1; i >= 0; i--)
            {
                XProjectileRuntime runtime = _projectiles[i];
                runtime.Tick(deltaTime);
                if (!runtime.IsActive) _projectiles.RemoveAt(i);
            }

            for (int i = _beHits.Count - 1; i >= 0; i--)
            {
                XBeHitStateMachine machine = _beHits[i];
                machine.Tick(deltaTime);
                if (!machine.IsActive) _beHits.RemoveAt(i);
            }
        }

        private void HandleHit(XResultHit hit)
        {
            OnHit?.Invoke(hit);
            if (!ApplyBeHit || hit.Target == null || hit.Target.IsDead) return;

            var machine = new XBeHitStateMachine(hit.Target, hit.HitData, hit.Direction, _random);
            machine.OnPhaseChanged += phase => OnBeHitPhaseChanged?.Invoke(hit.Target, phase);
            machine.OnFx += key => OnBeHitFx?.Invoke(hit.Target, key);

            _beHits.Add(machine);
            OnBeHitStarted?.Invoke(hit.Target, machine);
            OnBeHitPhaseChanged?.Invoke(hit.Target, machine.Phase);
        }
    }
}
