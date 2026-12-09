using System;
using System.Collections.Generic;
using BehaviorDesigner.Runtime;
using NewFramework.AI;
using UnityEngine;
using UnityEngine.AI;

namespace NewFramework.Combat
{
    /// <summary>
    /// 副本敌人 AI 适配器：把纯 C# 的 <see cref="XCombatEntity"/> + <see cref="XEnemySkillRuntime"/>
    /// 暴露为通用契约 <see cref="IXAIBrainHost"/>，由 Behavior Designer 行为树做决策。
    ///
    /// 职责边界：
    ///   - PreTick：执行层（技能状态机推进、计时、死亡/硬直/外部忙门控、目标与距离缓存、朝向意图）；
    ///   - BD Tick：决策层（感知/警戒/追击/令牌/施法/撤退/走位）；
    ///   - 宿主：应用移动意图、表现与伤害结算（GameUIFlow）。
    /// </summary>
    public sealed class XDungeonEnemyAgent : MonoBehaviour, IXAIBrainHost, IXAIGroupMember
    {
        /// <summary>抵达目标点的水平容差（米）：进入该范围即停止移动，杜绝到点抖动。</summary>
        private const float MoveArriveEpsilon = 0.15f;

        /// <summary>NavMesh 采样半径（米）：目标点/自身落点偏离网格时吸附到最近可行走面。</summary>
        private const float NavSampleRadius = 1.5f;

        private NavMeshPath _navPath;
        private Vector3 _chasePoint;
        private bool _chaseResolved;
        private bool _chaseOnMesh;

        private XEnemySkillRuntime _runtime;
        private EnemyBrainConfig _config;

        private XAIBrainState _state = XAIBrainState.Idle;
        private XCombatEntity _target;
        private bool _hasToken;
        private bool _attackRequested;
        private bool _externalBusy;
        private bool _moveRequested;
        private Vector3 _moveDir;
        private Vector3 _moveTarget;
        private bool _faceRequested;
        private Vector3 _faceDir;
        private float _alertTimer;
        private float _loseTimer;
        private float _distance;
        private Vector3 _forward = Vector3.forward;

        private BehaviorTree _behavior;

        /// <summary>影子模式：不向群体层申请真实令牌，令牌状态由外部提供，仅用于行为对比。</summary>
        public bool ShadowMode;
        public Func<bool> ShadowTokenProvider;

        // ============================================================
        //  对外状态（宿主 / 表现）
        // ============================================================

        public XCombatEntity Entity { get; private set; }
        public XAIBrainState State { get { return _state; } }
        public XCombatEntity Target { get { return _target; } }
        public bool IsCasting { get { return _state == XAIBrainState.Cast; } }
        public bool MoveRequested { get { return _moveRequested; } }
        public Vector3 MoveDir { get { return _moveDir; } }
        /// <summary>移动目标点（宿主按此点做步长钳制，避免越过目标抖动）。</summary>
        public Vector3 MoveTarget { get { return _moveTarget; } }
        public bool FaceRequested { get { return _faceRequested; } }
        public Vector3 FaceDir { get { return _faceDir; } }
        public float MoveSpeed { get { return _config.MoveSpeed; } }
        public float PreferredRange { get { return _config.PreferredRange; } }
        public bool IsRanged { get { return _config.MinCastRange > 0f; } }
        public XEnemySkillEntry CurrentSkill { get { return _runtime != null ? _runtime.CurrentSkill : null; } }
        public XEnemySkillRuntime Runtime { get { return _runtime; } }
        public BehaviorTree Behavior { get { return _behavior; } }

        public event Action<XDungeonEnemyAgent, XEnemySkillEntry> OnCastStarted;
        public event Action<XDungeonEnemyAgent, XEnemySkillEntry, XSkillSegment> OnHit;
        public event Action<XDungeonEnemyAgent, XEnemySkillEntry, float> OnWarning;
        public event Action<XDungeonEnemyAgent, XAIBrainState> OnStateChanged;

        // ============================================================
        //  初始化 / 生命周期
        // ============================================================

        public void Initialize(XCombatEntity entity, IReadOnlyList<XEnemySkillEntry> skills,
                               EnemyBrainConfig config, Func<float> random01)
        {
            Entity = entity;
            _config = config;
            _runtime = new XEnemySkillRuntime(entity, skills, config, random01);

            _runtime.OnCastStarted += entry => { if (OnCastStarted != null) OnCastStarted(this, entry); };
            _runtime.OnHit += (entry, segment) => { if (OnHit != null) OnHit(this, entry, segment); };
            _runtime.OnWarning += (entry, delay) => { if (OnWarning != null) OnWarning(this, entry, delay); };

            Respawn();
        }

        /// <summary>创建/复用行为树（手动调度：先建 Scheduler，防止 BD 自动 Update）。</summary>
        /// <param name="behaviorTreePath">
        /// 家族绑定的行为树资源路径（相对 Resources，P3-4）。解析链：
        /// 家族指定树 → 默认树资产（AI/Enemy_Default）→ 代码树，保证无资产也能跑。
        /// </param>
        public void EnsureBehavior(string behaviorTreePath = null)
        {
            if (_behavior != null) return;

            XBehaviorTreeScheduler.singleton.EnsureCreated();

            _behavior = gameObject.GetComponent<BehaviorTree>();
            if (_behavior == null) _behavior = gameObject.AddComponent<BehaviorTree>();

            _behavior.StartWhenEnabled = false;
            _behavior.RestartWhenComplete = true;

            // P3-4 家族绑定链：优先家族指定树，空/缺失时回退默认树资产
            ExternalBehaviorTree asset = null;
            if (!string.IsNullOrEmpty(behaviorTreePath))
                asset = Resources.Load<ExternalBehaviorTree>(behaviorTreePath);
            if (asset == null)
                asset = Resources.Load<ExternalBehaviorTree>("AI/Enemy_Default");

            if (asset != null)
            {
                // setter 会把 HasSerialized 置 false，EnableBehavior 时从资产反序列化
                _behavior.ExternalBehavior = asset;
            }
            else
            {
                var src = _behavior.GetBehaviorSource();
                src.behaviorName = gameObject.name + "_EnemyAI";
                // 手工建树必须置 HasSerialized，否则反序列化会用空数据覆盖 RootTask
                src.HasSerialized = true;
                var root = XEnemyBehaviorFactory.BuildDefault();
                XEnemyBehaviorFactory.InitSharedFields(root);
                src.RootTask = root;
            }

            _behavior.DisableBehavior(false);
        }

        /// <summary>启用/停用行为树（真死亡/未生成槽位停用）。</summary>
        public void SetBrainActive(bool active)
        {
            EnsureBehavior();
            if (_behavior == null) return;

            if (active)
            {
                _behavior.EnableBehavior();
                if (BehaviorManager.instance != null) BehaviorManager.instance.RestartBehavior(_behavior);
            }
            else
            {
                _behavior.DisableBehavior(false);
            }
        }

        private void OnDestroy()
        {
            if (_behavior != null) _behavior.DisableBehavior(false);
            _runtime?.CancelCast(false);
        }

        // ============================================================
        //  执行层（每帧，先于 BD Tick）
        // ============================================================

        public void PreTick(float deltaTime, XCombatEntity target, bool staggered, bool externalBusy)
        {
            if (_runtime == null) return;
            if (deltaTime < 0f) deltaTime = 0f;

            _moveRequested = false;
            _moveDir = Vector3.zero;
            _moveTarget = Entity != null ? Entity.Position : Vector3.zero;
            _chaseResolved = false;
            _faceRequested = false;
            _faceDir = Vector3.zero;
            _attackRequested = false;

            // 技能状态机先推进（命中/冷却语义与原 XEnemyBrain 一致）
            _runtime.Tick(deltaTime);

            if (_state == XAIBrainState.Dead) return;

            if (Entity == null || Entity.IsDead)
            {
                EnterDead();
                return;
            }

            if (staggered)
            {
                _attackRequested = false;
                _hasToken = false;

                // 当前施法按 StrickenMask 处理：仅 Cease 打断；无敌/霸体保持施法
                if (_state == XAIBrainState.Cast && _runtime.Machine != null)
                {
                    if (_runtime.Machine.StrickenMask != XStrickenResponse.Cease) return;
                    _runtime.CancelCast(true);
                }

                if (_state != XAIBrainState.Stagger) EnterState(XAIBrainState.Stagger);
                return;
            }

            if (externalBusy)
            {
                _attackRequested = false;
                _externalBusy = true;
                return;
            }
            _externalBusy = false;

            if (_state == XAIBrainState.Stagger) EnterState(XAIBrainState.Chase);

            // 施法结束 → 回追击（下一帧由树决策）
            if (_state == XAIBrainState.Cast && !_runtime.IsCasting)
            {
                _runtime.ClearFinishedCast();
                EnterState(XAIBrainState.Chase);
            }

            _target = target;
            if (target == null || target.IsDead)
            {
                _attackRequested = false;
                if (_state == XAIBrainState.Cast) _runtime.CancelCast(true);
                _target = null;
                EnterState(XAIBrainState.Idle);
                return;
            }

            Vector3 toTarget = target.Position - Entity.Position;
            toTarget.y = 0f;
            _distance = toTarget.magnitude;
            _forward = Entity.Forward;
            Vector3 faceDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : _forward;
            _faceRequested = true;
            _faceDir = faceDir;

            // 超出脱战半径：持续 LoseDelay 后回 Idle（与旧 brain 一致）
            if (_distance > _config.LoseRadius)
            {
                _loseTimer += deltaTime;
                if (_loseTimer >= _config.LoseDelay)
                {
                    _attackRequested = false;
                    _target = null;
                    EnterState(XAIBrainState.Idle);
                }
                return;
            }
            _loseTimer = 0f;

            // 警戒计时由执行层累计，树只判断阈值
            if (_state == XAIBrainState.Alert) _alertTimer += deltaTime;
        }

        // ============================================================
        //  外部指令
        // ============================================================

        public void RequestToken()
        {
            _attackRequested = true;
        }

        public void ReleaseToken()
        {
            _attackRequested = false;
            if (!ShadowMode) _hasToken = false;
        }

        public void EnterAlert()
        {
            if (_state != XAIBrainState.Idle) return;
            _alertTimer = 0f;
            EnterState(XAIBrainState.Alert);
        }

        public void EnterChase()
        {
            if (_state == XAIBrainState.Alert || _state == XAIBrainState.Idle)
                EnterState(XAIBrainState.Chase);
        }

        /// <summary>
        /// 刷出即进入交战：副本内敌人刷出即为敌对，不再依赖发现半径，
        /// 避免波次刷在 8m 警戒圈外导致原地待机不追击（脱战仍由 LoseRadius 判定）。
        /// </summary>
        public void Engage()
        {
            if (_state == XAIBrainState.Dead) return;
            if (_state == XAIBrainState.Idle || _state == XAIBrainState.Alert)
                EnterState(XAIBrainState.Chase);
        }

        public void Stop()
        {
            _moveRequested = false;
            _moveDir = Vector3.zero;
        }

        public void FaceTarget()
        {
            if (_target == null) return;
            Vector3 toTarget = _target.Position - Entity.Position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude <= 0.0001f) return;
            _faceRequested = true;
            _faceDir = toTarget.normalized;
        }

        public void MoveToSlot()
        {
            if (_target == null || Entity == null) return;

            Vector3 dest = ResolveChasePoint();
            Vector3 steer = dest;

            // 仅当场景确实烘焙了 NavMesh 时才求路径（无网格时 CalculatePath 会抛 NRE）；
            // 有网格则按路径拐点绕开障碍，无网格退化为直线追击。
            if (_chaseOnMesh)
            {
                // 运行时创建的 MonoBehaviour 不会保留字段初始值，需惰性创建
                if (_navPath == null) _navPath = new NavMeshPath();
                Vector3 src = Entity.Position;
                NavMeshHit srcHit;
                if (NavMesh.SamplePosition(src, out srcHit, NavSampleRadius, NavMesh.AllAreas))
                    src = srcHit.position;
                if (NavMesh.CalculatePath(src, dest, NavMesh.AllAreas, _navPath) &&
                    _navPath.status != NavMeshPathStatus.PathInvalid && _navPath.corners.Length > 1)
                {
                    steer = PickSteerCorner(_navPath);
                }
            }

            Vector3 dir = steer - Entity.Position;
            dir.y = 0f;
            // 已到该拐点（如被墙体挡住无法再靠近）则不再请求移动，避免原地播放跑步动画
            if (dir.sqrMagnitude <= MoveArriveEpsilon * MoveArriveEpsilon)
            {
                _moveRequested = false;
                _moveDir = Vector3.zero;
                return;
            }
            _moveRequested = true;
            _moveDir = dir.normalized;
            _moveTarget = steer;
        }

        public void Retreat()
        {
            if (_target == null || Entity == null) return;
            Vector3 toTarget = _target.Position - Entity.Position;
            toTarget.y = 0f;
            Vector3 faceDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : _forward;
            _moveRequested = true;
            _moveDir = -faceDir;
            // 后撤为持续向外移动，目标点放到足够远，宿主按满速步进
            _moveTarget = Entity.Position - faceDir * 10f;
        }

        /// <summary>取路径上的下一转向拐点（跳过几乎重合的起点），无有效拐点时返回终点。</summary>
        private Vector3 PickSteerCorner(NavMeshPath path)
        {
            Vector3 p = Entity.Position;
            for (int i = 1; i < path.corners.Length; i++)
            {
                Vector3 d = path.corners[i] - p;
                d.y = 0f;
                if (d.sqrMagnitude > 0.09f) return path.corners[i];
            }
            return path.corners[path.corners.Length - 1];
        }

        /// <summary>每帧缓存一次 NavMesh 吸附后的追击目标点，供 ShouldMove 与 MoveToSlot 共用。</summary>
        private Vector3 ResolveChasePoint()
        {
            if (_chaseResolved) return _chasePoint;
            _chaseResolved = true;

            Vector3 raw = DesiredChasePoint();
            NavMeshHit hit;
            _chaseOnMesh = NavMesh.SamplePosition(raw, out hit, NavSampleRadius, NavMesh.AllAreas);
            _chasePoint = _chaseOnMesh ? hit.position : raw;
            return _chasePoint;
        }

        /// <summary>
        /// 追击/走位的目标点：优先使用群体层分配的站位环点（半径=期望交战距离）；
        /// 未分配槽位时回退为「玩家朝我方方向 + 期望距离」，避免直接走到玩家脚下。
        /// </summary>
        private Vector3 DesiredChasePoint()
        {
            if (_target == null || Entity == null) return Entity != null ? Entity.Position : Vector3.zero;

            Vector3 offset = SlotOffset;
            if (offset.sqrMagnitude > 0.0001f) return _target.Position + offset;

            Vector3 to = _target.Position - Entity.Position;
            to.y = 0f;
            Vector3 dir = to.sqrMagnitude > 0.0001f ? to.normalized : _forward;
            // 站在目标朝我方的一侧、距离为期望交战距离的位置（不是目标背面）
            return _target.Position - dir * _config.PreferredRange;
        }

        public bool TryCastBest()
        {
            if (_target == null || _runtime == null) return false;
            if (!_runtime.TryCast(_distance, _target, Entity.Forward, out _)) return false;
            EnterState(XAIBrainState.Cast);
            return true;
        }

        /// <summary>重生/波次刷出：清计时/施法/令牌/意图，回 Idle（宿主负责先回血）。</summary>
        public void Respawn()
        {
            _alertTimer = 0f;
            _loseTimer = 0f;
            _runtime?.Reset();
            _target = null;
            _hasToken = false;
            _attackRequested = false;
            _externalBusy = false;
            _moveRequested = false;
            _moveDir = Vector3.zero;
            _moveTarget = Entity != null ? Entity.Position : Vector3.zero;
            _chaseResolved = false;
            _faceRequested = false;
            _faceDir = Vector3.zero;
            SlotOffset = Vector3.zero;
            _distance = 0f;
            EnterState(XAIBrainState.Idle);
        }

        public void CancelCast(bool startCooldown)
        {
            _runtime?.CancelCast(startCooldown);
            if (_state == XAIBrainState.Cast) EnterState(XAIBrainState.Chase);
        }

        private void EnterDead()
        {
            if (_state == XAIBrainState.Dead) return;
            _runtime?.CancelCast(false);
            _hasToken = false;
            _attackRequested = false;
            _target = null;
            EnterState(XAIBrainState.Dead);
        }

        private void EnterState(XAIBrainState state)
        {
            if (_state == state) return;
            _state = state;
            if (OnStateChanged != null) OnStateChanged(this, state);
        }

        // ============================================================
        //  IXAIBrainHost 查询
        // ============================================================

        public bool IsDead { get { return _state == XAIBrainState.Dead || (Entity != null && Entity.IsDead); } }
        public bool IsStaggered { get { return _state == XAIBrainState.Stagger; } }
        public bool ExternalBusy { get { return _externalBusy; } }
        public bool HasTarget { get { return _target != null && !_target.IsDead; } }
        public bool GapReady { get { return _runtime != null && _runtime.GapReady; } }
        public bool HasUsableSkill
        {
            get { return _target != null && _runtime != null && _runtime.HasUsableSkill(_distance, _target, Entity.Forward); }
        }
        public bool NeedsRetreat
        {
            get { return _target != null && _config.MinCastRange > 0f && _distance < _config.MinCastRange; }
        }
        public bool ShouldMove
        {
            get
            {
                if (_target == null || Entity == null) return false;
                // 以"交战距离"为门控：超出期望交战距离才追击，避免远处有长射程技能时站着不放
                return _distance > _config.PreferredRange;
            }
        }
        public bool CanDetect
        {
            get { return _state == XAIBrainState.Idle && _target != null && _distance <= _config.DetectRadius; }
        }
        public bool AlertReady
        {
            get { return _state == XAIBrainState.Alert && _alertTimer >= _config.AlertDelay; }
        }
        public bool LosingTarget
        {
            get { return _target != null && _distance > _config.LoseRadius; }
        }

        // ============================================================
        //  IXAIGroupMember
        // ============================================================

        public bool IsDeadOrIdle
        {
            get
            {
                return _state == XAIBrainState.Dead || _state == XAIBrainState.Idle ||
                       _state == XAIBrainState.Alert;
            }
        }

        public bool HasToken
        {
            get
            {
                if (ShadowMode) return ShadowTokenProvider != null && ShadowTokenProvider();
                return _hasToken;
            }
        }

        public bool AttackRequested { get { return _attackRequested; } }

        public Vector3 SlotOffset { get; set; }

        public float DistanceToTarget
        {
            get
            {
                if (_target == null || Entity == null) return float.MaxValue;
                Vector3 d = _target.Position - Entity.Position;
                d.y = 0f;
                return d.magnitude;
            }
        }

        public void SetAttackToken(bool granted)
        {
            _hasToken = granted;
        }
    }
}
