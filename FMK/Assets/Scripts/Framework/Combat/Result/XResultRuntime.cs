using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>一次命中结果（P9-4.10）：近战判定与投射物共用。</summary>
    public sealed class XResultHit
    {
        public XCombatEntity Attacker;
        public XCombatEntity Target;
        public DamageResult Damage;

        /// <summary>受击方向（水平单位向量，来自 Result 的攻击/冲锋方向）。</summary>
        public Vector3 Direction;

        /// <summary>判定原点（世界坐标）。</summary>
        public Vector3 Origin;

        /// <summary>受击反馈数据（可能为空）。</summary>
        public XHitData HitData;

        public int LoopIndex = -1;
        public int GroupIndex = -1;
    }

    /// <summary>
    /// Result 判定运行时（P9-4.10）：按 At/Loop/Group 计划对目标做多次空间判定。
    ///
    /// 规则：
    ///   - Loop 重复整组判定（Cycle 间隔），Group 在每组内按 Angle_Step 生成多方向判定（Time_Step 间隔）；
    ///   - 每次判定内部对同一目标去重；Loop/Group 之间允许同一目标多次受击（多段/多方向）；
    ///   - Attack_All=false 时只命中最近目标，Attack_Only_Target=true 时只命中主目标；
    ///   - 方向由 Affect_Direction 决定（AttackDir 取攻击朝向，ChargeDir 取冲锋方向）；
    ///   - 纯 C#，由 Tick 显式驱动；伤害统一走 XCombatSystem。
    /// </summary>
    public sealed class XResultRuntime
    {
        private const float Epsilon = 1e-4f;

        private struct Step
        {
            public float Time;
            public int Loop;
            public int Group;
            public int Seq;
        }

        private readonly XResultData _data;
        private readonly XCombatEntity _attacker;
        private readonly XCombatSystem _system;
        private readonly IReadOnlyList<XCombatEntity> _targets;
        private readonly XCombatEntity _primaryTarget;
        private readonly Vector3 _origin;
        private readonly Vector3 _baseDirection;

        private readonly List<Step> _schedule = new List<Step>();
        private readonly List<XCombatEntity> _overlap = new List<XCombatEntity>();
        private readonly HashSet<int> _hitIds = new HashSet<int>();

        private int _next;

        public XResultData Data => _data;

        /// <summary>已推进时间（秒）。</summary>
        public float Elapsed { get; private set; }

        /// <summary>是否全部判定结束。</summary>
        public bool IsFinished { get; private set; }

        /// <summary>累计命中次数（含多段）。</summary>
        public int HitCount { get; private set; }

        public int LoopCount { get; private set; }

        public int GroupCount { get; private set; }

        /// <summary>一次命中：参数为近战/范围判定结果。</summary>
        public event Action<XResultHit> OnHit;

        public event Action OnFinished;

        public XResultRuntime(XResultData data, XCombatEntity attacker, IReadOnlyList<XCombatEntity> targets,
                              XCombatSystem system, Vector3 origin, Vector3 forward,
                              Vector3? chargeDirection = null, XCombatEntity primaryTarget = null)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _attacker = attacker;
            _targets = targets;
            _system = system;
            _primaryTarget = primaryTarget;
            _origin = origin;

            Vector3 attackDir = XAttackDirection.Horizontal(forward, Vector3.forward);
            Vector3 chargeDir = chargeDirection.HasValue
                ? XAttackDirection.Horizontal(chargeDirection.Value, attackDir)
                : attackDir;
            _baseDirection = data.Affect_Direction == XResultAffectDirection.ChargeDir ? chargeDir : attackDir;

            LoopCount = data.Loop ? Mathf.Max(1, data.Loop_Count) : 1;
            GroupCount = data.Group ? Mathf.Max(1, data.Group_Count) : 1;

            BuildSchedule();
        }

        private void BuildSchedule()
        {
            float cycle = Mathf.Max(0f, _data.Cycle);
            float timeStep = Mathf.Max(0f, _data.Time_Step);
            float start = Mathf.Max(0f, _data.At);
            int seq = 0;

            for (int loop = 0; loop < LoopCount; loop++)
            {
                float loopStart = start + loop * cycle;
                for (int group = 0; group < GroupCount; group++)
                {
                    var step = new Step
                    {
                        Time = loopStart + group * timeStep,
                        Loop = loop,
                        Group = group,
                        Seq = seq++,
                    };
                    Insert(step);
                }
            }
        }

        private void Insert(Step step)
        {
            int index = _schedule.Count;
            while (index > 0)
            {
                Step prev = _schedule[index - 1];
                if (prev.Time < step.Time || (Mathf.Abs(prev.Time - step.Time) <= Epsilon && prev.Seq < step.Seq)) break;
                index--;
            }
            _schedule.Insert(index, step);
        }

        /// <summary>推进判定计划。</summary>
        public void Tick(float deltaTime)
        {
            if (IsFinished) return;
            if (deltaTime > 0f) Elapsed += deltaTime;

            while (_next < _schedule.Count)
            {
                Step step = _schedule[_next];
                if (step.Time > Elapsed + Epsilon) break;
                _next++;
                Execute(step);
            }

            if (_next >= _schedule.Count)
            {
                IsFinished = true;
                OnFinished?.Invoke();
            }
        }

        private void Execute(Step step)
        {
            float angle = 0f;
            if (GroupCount > 1)
            {
                // 原版 Group 多方向：Deviation 起始，逐方向 Angle_Step；Clockwise=true 时步进反向
                int stepSign = _data.Clockwise ? -1 : 1;
                angle = _data.Deviation_Angle + step.Group * _data.Angle_Step * stepSign;
            }
            // 非扇形（矩形）判定：原版 None_Sector_Angle_Shift 让多束矩形按角度分布（golem 多向激光）
            if (!_data.Sector_Type) angle += _data.None_Sector_Angle_Shift;

            Vector3 direction = XAttackDirection.Rotate(_baseDirection, angle);

            Vector3 right = Vector3.Cross(Vector3.up, _baseDirection);
            if (right.sqrMagnitude <= Epsilon) right = Vector3.right;
            right.Normalize();

            Vector3 origin = _origin + _baseDirection * _data.Offset_Z + right * _data.Offset_X;
            XHitQuery query = BuildQuery(origin, direction);

            XHitDetector.Overlap(query, _targets, _overlap);

            _hitIds.Clear();

            if (_data.Attack_Only_Target)
            {
                if (_primaryTarget != null && Contains(_overlap, _primaryTarget))
                {
                    Apply(_primaryTarget, origin, direction, step);
                }
                return;
            }

            if (_data.Attack_All)
            {
                for (int i = 0; i < _overlap.Count; i++)
                {
                    Apply(_overlap[i], origin, direction, step);
                }
                return;
            }

            XCombatEntity nearest = null;
            float nearestSqr = float.MaxValue;
            for (int i = 0; i < _overlap.Count; i++)
            {
                XCombatEntity target = _overlap[i];
                if (!CanHit(target, origin)) continue;

                float sqr = HorizontalSqrDistance(target.Position, origin);
                if (sqr < nearestSqr)
                {
                    nearestSqr = sqr;
                    nearest = target;
                }
            }
            if (nearest != null) Apply(nearest, origin, direction, step);
        }

        private XHitQuery BuildQuery(Vector3 origin, Vector3 direction)
        {
            float range = Mathf.Max(0f, _data.Range);
            if (_data.Sector_Type)
            {
                float angle = _data.Scope > 0f ? _data.Scope : 90f;
                return XHitQuery.Sector(origin, direction, range, angle);
            }

            float halfWidth = (_data.Scope > 0f ? _data.Scope : 2f) * 0.5f;
            return XHitQuery.Rect(origin, direction, halfWidth, range);
        }

        private bool CanHit(XCombatEntity target, Vector3 origin)
        {
            if (target == null || target.IsDead) return false;
            if (_attacker != null && target.Team == _attacker.Team) return false;

            if (_data.Low_Range > 0f)
            {
                float sqr = HorizontalSqrDistance(target.Position, origin);
                if (sqr < _data.Low_Range * _data.Low_Range) return false;
            }
            return true;
        }

        private void Apply(XCombatEntity target, Vector3 origin, Vector3 direction, Step step)
        {
            if (!CanHit(target, origin)) return;
            if (!_hitIds.Add(target.Id)) return;

            DamageResult damage = _system != null
                ? _system.Resolve(_attacker, target, _data.DamageRate, _data.IsMagic)
                : default(DamageResult);

            HitCount++;
            OnHit?.Invoke(new XResultHit
            {
                Attacker = _attacker,
                Target = target,
                Damage = damage,
                Direction = direction,
                Origin = origin,
                HitData = _data.Hit,
                LoopIndex = step.Loop,
                GroupIndex = step.Group,
            });
        }

        private static bool Contains(List<XCombatEntity> list, XCombatEntity target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == target) return true;
            }
            return false;
        }

        private static float HorizontalSqrDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }
    }
}
