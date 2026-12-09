using UnityEngine;
using GameUI.Battle;
using UnityEngine.SceneManagement;
using System.Collections.Generic;
using GameLogin;
using NewFramework.AI;
using NewFramework.Analytics;
using NewFramework.CameraSystem;
using NewFramework.Combat;
using NewFramework.Combat.Presentation;
using NewFramework.Content;
using NewFramework.Core;
using NewFramework.Effect;
using NewFramework.Lua;
using NewFramework.Net;
using NewFramework.OriginalRes;
using NewFramework.Scene;
using NewFramework.SDK;
using NewFramework.Table;
using NewFramework.Table.Config;
using NewFramework.UI;

namespace GameUI
{
    /// <summary>
    /// 业务 UI 流程（登录 → 主界面 → 背包）。
    ///
    /// 由 Bootstrap 在热更完成（GameShell.OnStartGame）后调用 Start()，
    /// 避免框架初始化阶段直接弹业务界面。
    /// </summary>
    public sealed class GameUIFlow : Singleton<GameUIFlow>
    {
        public const string LoginPrefab = "UI/LoginWindow";
        public const string MainPrefab = "UI/MainWindow";
        public const string BagPrefab = "UI/BagWindow";
        public const string ShopPrefab = "UI/ShopWindow";
        public const string TaskPrefab = "UI/TaskWindow";
        public const string DungeonPrefab = "UI/DungeonWindow";
        public const string LoadingPrefab = "UI/LoadingWindow";

        /// <summary>副本场景名（需在 Build Settings 中）。</summary>
        public const string DungeonScene = "Dungeon";

        /// <summary>副本通关击杀目标数（P4-3 值外置）。</summary>
        public const int DungeonKillTarget = GameUI.Battle.XBattleDefLibrary.DungeonKillTarget;

        /// <summary>副本通关奖励钻石。</summary>
        public const int DungeonRewardDiamond = GameUI.Battle.XBattleDefLibrary.DungeonRewardDiamond;

        /// <summary>每个目标的血量。</summary>
        public const int DungeonEnemyHp = GameUI.Battle.XBattleDefLibrary.DungeonEnemyHp;

        /// <summary>目标血量额外倍率（S7 数值节奏）。</summary>
        private const float DungeonEnemyHpMultiplier = GameUI.Battle.XBattleDefLibrary.DungeonEnemyHpMultiplier;

        /// <summary>玩家实体最大生命（P9-4.6 敌方攻击接入后使用）。</summary>
        public const int DungeonPlayerHp = GameUI.Battle.XBattleDefLibrary.DungeonPlayerHp;

        /// <summary>普攻基础伤害（技能各段按倍率结算）。</summary>
        public const int DungeonAttackBase = GameUI.Battle.XBattleDefLibrary.DungeonAttackBase;

        /// <summary>玩家自动接近目标的距离（米）。</summary>
        private const float DungeonEngageDistance = GameUI.Battle.XBattleDefLibrary.DungeonEngageDistance;

        /// <summary>技能命中扇形张角（度）。</summary>
        private const float DungeonSectorAngle = GameUI.Battle.XBattleDefLibrary.DungeonSectorAngle;

        /// <summary>敌人普攻伤害。</summary>
        private const float DungeonEnemyAttack = GameUI.Battle.XBattleDefLibrary.DungeonEnemyAttack;

        /// <summary>受击硬直时长（秒）。</summary>
        private const float DungeonStaggerDuration = GameUI.Battle.XBattleDefLibrary.DungeonStaggerDuration;

        /// <summary>受击击退距离（米）。</summary>
        private const float DungeonKnockbackDistance = GameUI.Battle.XBattleDefLibrary.DungeonKnockbackDistance;

        /// <summary>玩家普攻技能 id（三段连招）。</summary>
        public const int DungeonComboSkillId = GameUI.Battle.XBattleDefLibrary.DungeonComboSkillId;

        /// <summary>三段连招整段结束后的冷却（秒）。</summary>
        public const float DungeonComboCooldown = GameUI.Battle.XBattleDefLibrary.DungeonComboCooldown;

        /// <summary>玩家开局 Buff id（BuffTable）。</summary>
        private const int DungeonPlayerBuffId = GameUI.Battle.XBattleDefLibrary.DungeonPlayerBuffId;

        /// <summary>副本敌人超甲上限（P9-4.12）。</summary>
        private const int DungeonEnemySuperArmor = GameUI.Battle.XBattleDefLibrary.DungeonEnemySuperArmor;

        /// <summary>副本敌人超甲每秒恢复量。</summary>
        private const float DungeonEnemySuperArmorRecovery = GameUI.Battle.XBattleDefLibrary.DungeonEnemySuperArmorRecovery;

        /// <summary>超甲击破时施加的 Buff id。</summary>
        private const int DungeonBrokenBuffId = GameUI.Battle.XBattleDefLibrary.DungeonBrokenBuffId;

        /// <summary>技能表驱动（BattleCommandTable）：内置 3 行默认指令，后续可由 CSV 表替换。</summary>
        private static readonly XSkillTableProvider DefaultSkillTable = CreateDefaultSkillTable();

        /// <summary>Buff 表驱动（BuffTable）：内置 1 行默认数据。</summary>
        private static readonly XBuffTableProvider DefaultBuffTable = CreateDefaultBuffTable();

        /// <summary>自动攻击间隔（秒）。</summary>
        public const float DungeonAttackInterval = GameUI.Battle.XBattleDefLibrary.DungeonAttackInterval;

        /// <summary>职业技能默认冷却（XSkillData.CoolDown 缺省时兜底，P9-4.52）。</summary>
        public const float DungeonClassSkillDefaultCd = GameUI.Battle.XBattleDefLibrary.DungeonClassSkillDefaultCd;

        /// <summary>职业技能伤害倍率档位（XSkillData 无倍率字段，按槽位近似，P9-4.52）。</summary>
        public static float[] DungeonClassSkillRates
        {
            get { return GameUI.Battle.XBattleDefLibrary.DungeonClassSkillRates; }
        }

        /// <summary>副本场景内可击杀目标的命名前缀（Cube0/Cube1/...）。</summary>
        private const string DungeonTargetPrefix = GameUI.Battle.XBattleDefLibrary.DungeonTargetPrefix;

        /// <summary>角色选择过场残留在常驻场景的 Actor 白模根节点。</summary>
        private const string CutSceneActorRoot = "[CutScene:character_select_archer]";

        /// <summary>敌人原版动画 fallback（家族动画缺失时回退 goblin，P9-4.18/4.21）——P4-3 值外置。</summary>
        private const string DungeonEnemyIdleAnim = GameUI.Battle.XBattleDefLibrary.GoblinIdleAnim;
        private const string DungeonEnemyAttackAnim = GameUI.Battle.XBattleDefLibrary.GoblinAttackAnim;
        private const string DungeonGoblinHitAnim = GameUI.Battle.XBattleDefLibrary.GoblinHitAnim;
        private const string DungeonGoblinDeadAnim = GameUI.Battle.XBattleDefLibrary.GoblinDeadAnim;
        private const string DungeonGoblinRunAnim = GameUI.Battle.XBattleDefLibrary.GoblinRunAnim;

        /// <summary>死亡动画播完后额外停留（秒），随后收起模型（S7-2a 值外置）。</summary>
        private const float DungeonDeathHold = GameUI.Battle.XBattleDefLibrary.DeathHold;

        /// <summary>大受击翻滚阈值（P9-4.28）。</summary>
        private const float DungeonHeavyHitThreshold = GameUI.Battle.XBattleDefLibrary.DungeonHeavyHitThreshold;

        /// <summary>玩家普攻挥剑音效（P9-4.21，FMOD bank 已导）。</summary>
        private const string PlayerSwordSnd = GameUI.Battle.XBattleDefLibrary.PlayerSwordSnd;

        /// <summary>玩家三段连招专属挥剑音（P9-4.37，player.bank 真玩家音，按段号轮换）。</summary>
        private static string[] PlayerSwordSndCombo
        {
            get { return GameUI.Battle.XBattleDefLibrary.PlayerSwordSndCombo; }
        }

        /// <summary>原版模型缩放（导入高度约 0.88，放大到接近玩家身高）——S7-2a 值外置。</summary>
        private const float DungeonEnemyModelScale = GameUI.Battle.XBattleDefLibrary.EnemyModelScale;

        /// <summary>玩家追击移动速度（米/秒，P9-4.35 连续接近+run 循环）。</summary>
        private const float DungeonPlayerMoveSpeed = GameUI.Battle.XBattleDefLibrary.DungeonPlayerMoveSpeed;

        /// <summary>P11 方案 A：各职业详细 rig（S7-2a 外置 XBattlePresenter.PlayerClassDetailedModels）。</summary>
        private static string[] DungeonClassDetailedModels
        {
            get { return GameUI.Battle.XBattlePresenter.PlayerClassDetailedModels; }
        }
        // 玩家模型身高/缩放常量已随装配外置（S7-2）：XBattlePresenter.PlayerTargetHeight / PlayerModelScale
        // P4-3：状态动画命名值外置 XBattleDefLibrary
        private const string PlayerIdleAnim = GameUI.Battle.XBattleDefLibrary.PlayerWarriorIdleAnim;
        private const string PlayerRunAnim = GameUI.Battle.XBattleDefLibrary.PlayerWarriorRunAnim;
        private const string PlayerHitAnim = GameUI.Battle.XBattleDefLibrary.PlayerWarriorHitAnim;
        private const string PlayerDeadAnim = GameUI.Battle.XBattleDefLibrary.PlayerWarriorDeadAnim;

        /// <summary>
        /// P9-4.50 职业表（Tag 实测 1=warrior 2=archer 3=sorceress 4=cleric 5=academic）：
        /// 战斗模型（academic body mesh 未打包 → null 程序化兜底）+ 普攻段 clip 链。
        /// archer/sorceress 真版 Ja 链第二段（attack_mid）clip 未入库 → 降级单段循环；
        /// cleric 真版 A1~A3 三段与 warrior 同构。
        /// 状态动画对外仍用 warrior 命名（PlayerIdleAnim 等），MapPlayerAnimClip 按职业映射成
        /// 真版 clip；各职业 gameplay clip 已用详细 rig 的 TOS 重新导出，轨道可完整绑定。
        /// </summary>
        /// <summary>P9-4.50 职业表（S7-2a 外置 XBattlePresenter.PlayerClassModels，保留公开别名供外部引用）。</summary>
        public static string[] PlayerClassModels
        {
            get { return GameUI.Battle.XBattlePresenter.PlayerClassModels; }
        }

        /// <summary>P9-4.50 职业普攻段 clip 链（P4-3 值外置，保留公开别名供外部引用）。</summary>
        public static string[][] PlayerClassCombos
        {
            get { return GameUI.Battle.XBattleDefLibrary.PlayerClassCombos; }
        }

        /// <summary>
        /// P9-4.51 职业技能表（P4-3 值外置）：Tag → 代表技能脚本键（skillpackage 实名，脚本+clip 双验证）。
        /// 普攻连击结束后按职业轮换播放（XCutScene 式表现层，结算逻辑不变）；
        /// 同时作为 6 槽配装的优选列表（slot0 固定普攻，其余按此顺序填充）。
        /// </summary>
        public static string[][] PlayerClassSkills
        {
            get { return GameUI.Battle.XBattleDefLibrary.PlayerClassSkills; }
        }

        /// <summary>敌人家族模板已外置（S7-2a）：GameUI.Battle.XEnemyFamilyDef / XBattleDefLibrary。</summary>
        /// <summary>敌人家族表（S7-2a 外置：XBattleDefLibrary.EnemyFamilies）。</summary>
        private static XEnemyFamilyDef[] DungeonEnemyFamilies
        {
            get { return GameUI.Battle.XBattleDefLibrary.EnemyFamilies; }
        }

        /// <summary>敌人攻击特效（StreamingAssets/OriginalRes/fx，P9-4.15）：原版刀光 hopgoblin_attack。</summary>
        private const string DungeonEnemyFxName = "hopgoblin_attack";
        private const string DungeonEnemyFxKey = "Fx/Original/hopgoblin_attack";

        /// <summary>敌人原版音效（StreamingAssets/OriginalRes/sounds，P9-4.16）——S7-2a 值外置。</summary>
        private const string DungeonEnemySndAttack = GameUI.Battle.XBattleDefLibrary.SndEnemyAttack;
        private const string DungeonEnemySndBeHit = GameUI.Battle.XBattleDefLibrary.SndEnemyBeHit;
        private const string DungeonEnemySndDead = GameUI.Battle.XBattleDefLibrary.SndEnemyDead;

        /// <summary>副本用到的原版音效清单（启动时后台预载）。</summary>
        private static readonly string[] DungeonSounds =
        {
            DungeonEnemySndAttack, DungeonEnemySndBeHit, DungeonEnemySndDead,
            "Hopgoblin_sword_swing_a", "HopGoblin_Cry_Short_1", "goblin_stand2",
            "monster_koboldwarrior_attack", "orc_shout_a", "orc_dead",
            "player_warrior_bva_01_a", "player_warrior_bva_02_a", "player_warrior_bva_03_c",
        };

        public bool AutoLogin = true;

        public bool IsStarted { get; private set; }
        public LoginWindow Login { get; private set; }
        public MainWindow Main { get; private set; }
        public BagWindow Bag { get; private set; }
        public ShopWindow Shop { get; private set; }
        public TaskWindow Task { get; private set; }
        public DungeonWindow Dungeon { get; private set; }
        public LoadingWindow Loading { get; private set; }

        // 副本战斗状态
        private GameObject[] _dungeonTargets;
        /// <summary>S7-1：战斗表现视图上下文——平行数组槽位状态的强类型化收口（表现层逐步迁入）。</summary>
        private GameUI.Battle.XBattleViewContext _battleView;
        private int _battleKills;
        private uint _battleTickId;

        /// <summary>
        /// 战斗进行中（S7-6：原 _battleActive 手写开关下线，改为按技能机/结算/副本存活状态派生）。
        /// 开战时战斗 tick 注册晚于技能机创建；玩家阵亡/通关结算/回城都会销毁技能机，
        /// 语义与旧开关一致（不把 IsDead 放进条件——阵亡回调里仍需执行死亡处理）。
        /// </summary>
        private bool BattleActive => _playerSkills != null && !_dungeonSettled && Dungeon != null
                                     && _playerEntity != null;

        private bool _dungeonSettled;
        /// <summary>本轮副本是否已发放通关经验（S3）。</summary>
        private bool _clearExpGranted;
        private float _attackInputTimer;

        // ============================================================
        //  副本流转（S6/S7-7）：房间 → 波次 → 清怪 → 流转；驱动与编成在 XBattleDungeonFlowDriver
        // ============================================================

        /// <summary>流转驱动器（默认编成 + 房间/波次文案 + 刷怪/通关回调转发）。</summary>
        private readonly GameUI.Battle.XBattleDungeonFlowDriver _dungeonDriver = new GameUI.Battle.XBattleDungeonFlowDriver();

        /// <summary>技能 AI 状态（职业槽游标/冷却 + 手动缓放技能状态机）。</summary>
        private readonly GameUI.Battle.XBattleSkillAi _skillAi = new GameUI.Battle.XBattleSkillAi();

        /// <summary>
        /// 首领房固定家族（koboldwarrior 精英变体，BOSS 模型未打包 → 同 rig 放大）。
        /// 编成见 XBattleDungeonFlowDriver.BuildDefaultConfig：最后一间为首领房、对应最后一个目标槽位。
        /// S7-2a 值外置 XBattleDefLibrary.DungeonBossFamilyIdx。
        /// </summary>
        private const int DungeonBossFamilyIdx = GameUI.Battle.XBattleDefLibrary.DungeonBossFamilyIdx;

        // ============================================================
        //  手动操作（S7）：WASD 相机相对移动 + 左键/空格普攻 + Tab 切目标
        // ============================================================

        /// <summary>自动战斗开关：默认关闭，关闭时玩家自己移动与出手。</summary>
        private bool _autoBattle;

        /// <summary>手动锁定的目标实体 id（-1 = 跟随最近存活敌人）。</summary>
        private int _manualTargetId = -1;

        /// <summary>手动移动速度（米/秒）。</summary>
        private const float DungeonManualMoveSpeed = 3.2f;

        /// <summary>竞技场可行走半径（略小于场地半径，避免贴墙）。</summary>
        private const float DungeonArenaRadius = 22.5f;

        // 战斗实体（P9-4.5）：玩家 + 每个副本目标一个实体，伤害走 DamageCalculator
        private XCombatSystem _combatSystem;
        private XCombatEntity _playerEntity;
        private XCombatEntity[] _enemyEntities;

        // 数值成长（S3）：真实表驱动玩家属性/等级与敌人数值缩放
        private XPlayerGrowth _playerGrowth;
        private XPlayerProgression _progression;
        private XManaPool _manaPool;

        // 战斗镜头（S4/S7-5）：副本内相机跟随玩家，退出时恢复原机位；运行时状态全在 XBattleCameraPresenter
        private readonly GameUI.Battle.XBattleCameraPresenter _cameraPresenter = new GameUI.Battle.XBattleCameraPresenter();

        /// <summary>副本内加载的原版关卡网格（S5）。</summary>
        private GameObject _originalScene;
        /// <summary>战斗期间隐藏的示例场景 Demo 角色渲染（S6）。</summary>
        private readonly List<MeshRenderer> _suppressedDemoRenderers = new List<MeshRenderer>();

        /// <summary>小地图敌人红点位置缓存（避免每帧分配）。</summary>
        private readonly List<Vector3> _minimapEnemyPositions = new List<Vector3>();

        // 敌人 AI 决策层（BD）：每敌人一个适配 agent + 行为树，群体令牌统一调度
        private XDungeonEnemyAgent[] _enemyBrains;
        private XEnemyGroupDirector _enemyDirector;
        private bool _enemyBrainEnabled;

        // 敌方施放表现桥接（S3）：skillpackage 震屏/后处理/黑幕/不可选中按 At 派发
        private XEnemyCastPresentation[] _enemyCastPresentations;

        private XHitReaction[] _enemyReactions;
        private XHitReaction _playerReaction;

        // S7-6：敌人表现状态（动画/音效/家族/受击链/浮空/闪白/死亡）全部由
        // _battleView 的 XBattleActorView 按槽位持有，宿主不再维护平行数组。

        // ============================================================
        //  S7-3：战斗表现统一时间轴——原 7 个散落 List 池（预警/技能命中/技能FX/
        //  箭矢/冲撞/蓄力位移/操控位移/玩家投射物）收进 _fxTimelines；
        //  条目类型保留为宿主嵌套类（payload），处理经 HandleFxItem 分发。
        // ============================================================
        private readonly GameUI.Battle.XBattleFxTimelines _fxTimelines = new GameUI.Battle.XBattleFxTimelines();

        /// <summary>远程弹道（P9-4.31）：飞行中的箭矢表现（koboldarcher，伤害已由 driver 结算，纯表现）。</summary>
        private const float DungeonArrowSpeed = 12f;
        private const float DungeonArrowDelay = 0.9f;

        /// <summary>orc 冲撞（P9-4.32）：dashattack 段触发——沿出手方向位移并判定一次冲撞伤害。</summary>
        private const float DungeonDashSpeed = 3f;
        private const float DungeonDashDistance = 2f;
        private const float DungeonDashHitRange = 1.5f;
        private const float DungeonDashStopRange = 1.2f;
        private const float DungeonDashRate = 1f;

        private sealed class EnemyDash
        {
            public XCombatEntity Self;
            public Vector3 Dir;
            public float Remaining;
            /// <summary>推进速度（米/秒）；原版 Charge 曲线驱动的冲撞按曲线均值。</summary>
            public float Speed = DungeonDashSpeed;
            public bool Hit;
            /// <summary>原版冲撞技能的 Hit 数据（命中玩家时决定受击表现）。</summary>
            public XHitData HitData;
        }

        // S3 敌方 skillpackage 三通道：蓄力曲线位移 / 召唤物 / 位移操控
        private readonly List<EnemyMobVisual> _enemyMobs = new List<EnemyMobVisual>();
        private static readonly OriginalChargeCurveSampler ChargeSampler = new OriginalChargeCurveSampler();

        // P4-1：EnemyChargeMove 蓄力位移任务已上提 GameUI.Battle（会话构造，宿主推进）

        /// <summary>召唤物占位视觉（S3）：随施法结束/打断销毁（原版 LifewithinSkill 语义）。</summary>
        private sealed class EnemyMobVisual
        {
            public int Src;
            public GameObject Go;
        }

        /// <summary>箭矢表现数据：延迟（拉弓）→ 直线飞行。</summary>
        private sealed class EnemyArrow
        {
            public GameObject View;
            public Vector3 From, To, Dir;
            public float Delay, T, Dur;
        }

        /// <summary>玩家技能投射物表现：逻辑在 XProjectileRuntime，这里只负责跟随渲染。</summary>
        private sealed class PlayerProjectileView
        {
            public XProjectileRuntime Runtime;
            public GameObject View;
        }

        // S7-3：_playerProjectiles List 池已收进 _fxTimelines（PlayerProjectile 条目）

        // 技能表现层（P9-4.11）：事件驱动 Fx/Audio/Camera/Warning/Mob/Manipulation + 战斗反馈 UI
        private XSkillPresentationSink _presentationSink;

        /// <summary>原版判定管线（P11）：消费技能时间轴上的 Result 事件，统一处理
        /// 多段/Loop/Group/扇形矩形/投射物，并按原版 Hit 数据生成受击状态。</summary>
        private XResultSkillSink _resultSink;

        /// <summary>玩家技能命中后延后选择的敌人受击表现（由 HandleResultHit 按原版 Hit.State 决定）。</summary>
        private int _deferredReactionEnemyId = -1;
        private bool _deferredReactionFullHit;
        private bool _deferredReactionBroken;

        /// <summary>敌人技能命中玩家时的原版 Hit 数据（Resolve 前写入，受击表现据此选链）。</summary>
        private XHitData _deferredPlayerHitData;
        private XBattleFeedbackUI _feedbackUI;
        private GameObject _playerAnchor;
        private XAnimationStateController _animationController;

        /// <summary>玩家真版模型与 oanim 播放器（P9-4.33）：挂 PlayerAnchor 下随实体同步。</summary>
        private GameObject _playerModelRoot;
        private IXClipAnimPlayer _playerOriginalAnim;
        /// <summary>玩家职业 Tag（P9-4.50：1=warrior 2=archer 3=sorceress 4=cleric 5=academic）。</summary>
        private int _playerClass = 1;
        /// <summary>当前职业只读（自测/集成用）。</summary>
        public int PlayerClass => _playerClass;

        /// <summary>是否自动战斗（默认关闭，F1 切换；自测/集成用）。</summary>
        public bool AutoBattle => _autoBattle;

        /// <summary>当前手动锁定目标 id（-1 = 未锁定；自测/集成用）。</summary>
        public int ManualTargetId => _manualTargetId;

        /// <summary>设置自动战斗开关（自测/集成用）。</summary>
        public void SetAutoBattle(bool on)
        {
            _autoBattle = on;
            _attackInputTimer = 0f;
        }
        private OriginalAnimPlayerAdapter _playerAnimAdapter;
        private bool _playerAnimBusy;

        /// <summary>玩家受击链表现状态（S7-4）：fly/roll/front 三层链队列+浮空抛物线+QTE 状态位，迁入 XBattlePlayerHitChain。</summary>
        private readonly GameUI.Battle.XBattlePlayerHitChain _playerHitChain = new GameUI.Battle.XBattlePlayerHitChain();

        /// <summary>玩家追击跑动标记（P9-4.35）：run 循环播放中。</summary>
        private bool _playerRunPending;

        private static readonly string[] PlayerFlyChain =
        {
            "Player_warrior_hit_fly_knockback", "Player_warrior_hit_fly_bounce",
            "Player_warrior_hit_fly_down", "Player_warrior_hit_fly_getup",
        };
        private static readonly string[] PlayerRollChain =
        {
            "Player_warrior_hit_roll_shiver", "Player_warrior_hit_roll_back", "Player_warrior_hit_roll_recover",
        };
        private static readonly string[] PlayerFrontChain =
        {
            "Player_warrior_hit_front_shiver", "Player_warrior_hit_front_back", "Player_warrior_hit_front_recover",
        };

        /// <summary>无原版 Hit 脚本的普通攻击兜底：轻击后仰，不击飞（goblin/hopgoblin 等无技能脚本家族）。</summary>
        private static readonly XHitData DefaultEnemyAttackHit = new XHitData
        {
            State = XBeHitState.Hit_Back,
            Time_Present_Straight = 0.1f,
            Time_Hard_Straight = 0.3f,
            Offset = 0.3f,
            Height = 0f,
        };

        // Buff 深化与数据管线（P9-4.12）
        private XBuffRuntime _playerBuffRuntime;
        /// <summary>敌人战斗上下文（P2-3：替代旧 _enemyBuffRuntimes/_enemySuperArmors/_enemyEnmities 数组）。</summary>
        private CombatContext[] _enemyContexts;

        /// <summary>6 槽技能路径的脚本钩子（原版 XScriptData，P9-4.81）：每次成功起手按当前技能数据重建。</summary>
        private XSkillScriptHooks _playerScriptHooks;

        public void Start()
        {
            if (IsStarted) return;
            IsStarted = true;

            // 会话守护事件（断线重连提示）
            SessionKeeper.singleton.OnSessionLost += HandleSessionLost;
            SessionKeeper.singleton.OnSessionRecovered += HandleSessionRecovered;
            SessionKeeper.singleton.OnRecoveryFailed += HandleRecoveryFailed;

            var ui = UIMgr.singleton;
            RegisterPrefab(ui, LoginPrefab);
            RegisterPrefab(ui, MainPrefab);
            RegisterPrefab(ui, BagPrefab);
            RegisterPrefab(ui, ShopPrefab);
            RegisterPrefab(ui, TaskPrefab);
            RegisterPrefab(ui, DungeonPrefab);
            RegisterPrefab(ui, LoadingPrefab);

            // 通用/Lua Open 走工厂，保证业务窗口的 OnOpen/OnClose 生命周期
            ui.RegisterWindow(LoginPrefab, () => new LoginWindow());
            ui.RegisterWindow(MainPrefab, () => new MainWindow());
            ui.RegisterWindow(BagPrefab, () => new BagWindow());
            ui.RegisterWindow(ShopPrefab, () => new ShopWindow());
            ui.RegisterWindow(TaskPrefab, () => new TaskWindow());
            ui.RegisterWindow(DungeonPrefab, () => new DungeonWindow());
            ui.RegisterWindow(LoadingPrefab, () => new LoadingWindow());

            // 原版特效模板（P9-4.15）：离线导出存在才注册
            RegisterOriginalFx();

            // 原版音效后台预载（P9-4.16）：ogg -> AudioClip -> AudioService.RegisterClip("Original/<name>")
            OriginalAudioPreloader.StartPreload(BuildPreloadSounds());

            OpenLogin();

            // SDK 登录结果（游客/QQ/微信 → token → 账号服登录）
            SDKService.singleton.OnLoginResult += HandleSDKLoginResult;

            // 外设状态（手柄/摇杆 → HUD）
            var peripheral = SDKService.singleton.Peripheral;
            if (peripheral != null)
            {
                peripheral.OnButtonChanged += HandlePeripheralButton;
                peripheral.OnStickChanged += HandlePeripheralStick;
            }

            // 有登录态 → 自动登录（下次启动免输入）
            if (AutoLogin && PlayerSession.HasSession && Login != null)
            {
                Login.SetAccount(PlayerSession.Account);
                Login.SetTip("正在恢复登录…");
                Login.SetInteractable(false);
                AttemptLogin(PlayerSession.Account, true);
            }
        }

        /// <summary>
        /// 副本预载音效名单（P9-4.53 扩 + P9-4.60 变体全预载）：基础副本音 + 职业技能音。
        /// 技能音：前缀族变体全枚入名单（exact 主名含内，随机轮换不卡），空池不进（走降级）。
        /// </summary>
        private static List<string> BuildPreloadSounds()
        {
            var list = new List<string>(DungeonSounds);
            SkillDataLoader.Init();
            for (int c = 0; c < PlayerClassSkills.Length; c++)
                foreach (var k in PlayerClassSkills[c])
                {
                    var sk = SkillDataLoader.Load(k);
                    if (sk == null || string.IsNullOrEmpty(sk.audioClip)) continue;
                    foreach (var v in OriginalAudioClipLoader.SoundVariants(sk.audioClip))
                        list.Add(v);
                }
            return list;
        }

        private static void RegisterPrefab(UIMgr ui, string key)
        {
            GameObject prefab = Resources.Load<GameObject>(key);
            if (prefab != null) ui.RegisterPrefab(key, prefab);
            else XDebug.singleton.AddWarningLog("[GameUIFlow] Prefab 缺失（先执行 Tools/Build Demo UI Prefabs）: ", key);
        }

        private void OpenLogin()
        {
            Login = UIMgr.singleton.Open<LoginWindow>(LoginPrefab, UILayer.Window);
            if (Login == null)
            {
                XDebug.singleton.AddWarningLog("[GameUIFlow] LoginWindow 打开失败（检查 Prefab）");
                return;
            }

            Login.OnLogin += HandleLogin;
            Login.OnGuestLogin += HandleGuestLogin;
        }

        private void HandleLogin(string account)
        {
            if (Login == null) return;

            Login.SetTip("登录中…");
            Login.SetInteractable(false);
            AttemptLogin(account, false);
        }

        // ============================================================
        //  SDK 登录（游客 / QQ / 微信）
        // ============================================================

        private void HandleGuestLogin() => LoginWithSDK(SDKLoginType.Guest);

        /// <summary>
        /// 走 SDK 登录拿 token，再用 token 走账号服登录。
        /// 自动化测试可直接调用本方法（例如 LoginWithSDK(SDKLoginType.Guest)）。
        /// </summary>
        public void LoginWithSDK(SDKLoginType type)
        {
            if (Login == null) return;

            if (!SDKService.singleton.IsInitialized)
            {
                Login.SetInteractable(true);
                Login.SetTip("SDK 未就绪");
                return;
            }

            Login.SetTip("正在唤起" + DescribeLoginType(type) + "登录…");
            Login.SetInteractable(false);
            SDKService.singleton.Login(type);
        }

        private static string DescribeLoginType(SDKLoginType type)
        {
            switch (type)
            {
                case SDKLoginType.Guest: return "游客";
                case SDKLoginType.QQ: return "QQ";
                case SDKLoginType.WeChat: return "微信";
                default: return "SDK";
            }
        }

        private void HandleSDKLoginResult(SDKLoginResult result)
        {
            if (Login == null) return;

            if (result == null || !result.Success)
            {
                Login.SetInteractable(true);
                Login.SetTip("SDK 登录失败: " +
                    (result != null && !string.IsNullOrEmpty(result.ErrorMessage)
                        ? result.ErrorMessage
                        : "无回调结果"));
                return;
            }

            // 拿到 token 后交给账号服（与原版 XPlatform.LoginCallBack → Authorization(token) 一致）
            Login.SetTip("登录中…");
            AttemptLogin(result.Token, false);
        }

        private void AttemptLogin(string account, bool auto)
        {
            LoginService.singleton.Login(
                account,
                info => EnterMain(info),
                error =>
                {
                    if (Login == null) return;
                    Login.SetInteractable(true);
                    Login.SetTip((auto ? "自动登录失败: " : "") + error);
                });
        }

        private void EnterMain(PlayerInfo info)
        {
            // 按当前账号重建任务列表并载入领取记录，再把已领取奖励补记到玩家数据
            TaskService.singleton.Reset();
            TaskService.singleton.ApplyClaimedRewards();

            // 成就：同样的账号隔离 + 已领取奖励补记
            AchievementService.singleton.Reset();
            AchievementService.singleton.ApplyClaimedRewards();

            // 按当前账号载入背包
            BagService.singleton.ResetForAccount();

            // 补记奖励后登录回调传入的旧数据已过期，改取服务里的最新值
            info = LoginService.singleton.Player;

            var analytics = XAnalyticsService.Instance;
            analytics.Uid = info.PlayerId.ToString();
            analytics.Log(XAnalyticsEvent.Login,
                          "name", info.Name ?? string.Empty,
                          "level", info.Level.ToString());

            var ui = UIMgr.singleton;
            if (Login != null)
            {
                Login.OnLogin -= HandleLogin;
                Login.OnGuestLogin -= HandleGuestLogin;
                ui.Close(Login);
                Login = null;
            }

            InitPlayerGrowth(info.Level);
            OpenMain(info);
        }

        /// <summary>初始化成长层与会话进度（S3）：等级优先取本地存档。</summary>
        private void InitPlayerGrowth(int loginLevel)
        {
            _playerGrowth = new XPlayerGrowth();
            if (!_playerGrowth.Load())
            {
                Debug.LogWarning("[数值成长] 真实表不可用，回退副本常量");
                _playerGrowth = null;
                return;
            }

            int level = PlayerSession.SavedLevel > 0 ? PlayerSession.SavedLevel : loginLevel;
            long exp = PlayerSession.SavedExp;
            _progression = new XPlayerProgression();
            if (!_progression.Init(_playerGrowth, _playerClass, level, exp))
            {
                _progression = null;
                return;
            }
            Debug.Log("[数值成长] 初始化 职业=" + _playerClass + " 等级=" + _progression.Level
                      + " 经验=" + _progression.Exp + "/" + _progression.ExpToNext);
        }

        /// <summary>打开主界面（登录成功 / 副本返回共用）。</summary>
        private void OpenMain(PlayerInfo info)
        {
            var ui = UIMgr.singleton;
            Main = ui.Open<MainWindow>(MainPrefab, UILayer.Hud);
            if (Main == null) return;

            // 幂等：重复进入主界面时先解绑，避免事件重复订阅
            Main.OnFunction -= HandleFunction;
            Main.OnLogout -= HandleLogout;

            // 成长进度：主界面显示与本地存档保持一致（S3）
            if (_progression != null) PlayerSession.SetProgress(_progression.Level, _progression.Exp);
            int shownLevel = _progression != null ? _progression.Level : info.Level;

            Main.SetPlayerInfo(info.Name, shownLevel, info.Diamond);
            Main.SetConnectionStatus("在线");
            Main.SetDeviceStatus(DescribePeripheral());
            Main.OnFunction += HandleFunction;
            Main.OnLogout += HandleLogout;

            // 交给 Lua 覆盖/扩展主界面表现（脚本缺失时自动跳过）
            LuaScriptService.singleton.Call("on_enter_main", info.Name, shownLevel, info.Diamond);
        }

        // ============================================================
        //  退出登录
        // ============================================================

        /// <summary>退出登录：断线、撤会话守护、清登录态、回到登录界面。</summary>
        public void Logout() => HandleLogout();

        private void HandleLogout()
        {
            var ui = UIMgr.singleton;
            if (Main != null)
            {
                Main.OnFunction -= HandleFunction;
                Main.OnLogout -= HandleLogout;
                ui.Close(Main);
                Main = null;
            }

            // 先解除守护再主动断线，避免触发自动重连
            SessionKeeper.singleton.Disarm();
            var net = NetManager.singleton;
            net.Client.AutoReconnect = false;
            net.Disconnect();

            SDKService.singleton.Logout();
            PlayerSession.Clear();
            BagService.singleton.ResetForAccount();

            OpenLogin();
            if (Login != null)
            {
                Login.SetTip("已退出登录");
                Login.SetInteractable(true);
            }
        }

        // ============================================================
        //  外设回调
        // ============================================================

        private void HandlePeripheralButton(PeripheralButton button, bool down)
        {
            if (Main != null) Main.SetDeviceStatus("外设: " + button + (down ? " ↓" : " ↑"));
        }

        private void HandlePeripheralStick(JoystickAxis left, JoystickAxis right)
        {
            if (Main != null) Main.SetDeviceStatus("外设: 左" + left + " 右" + right);
        }

        private static string DescribePeripheral()
        {
            IPeripheral peripheral = SDKService.singleton.Peripheral;
            if (peripheral == null) return "外设: 未接入";
            return peripheral.IsConnected ? "外设: 已连接" : "外设: 未连接";
        }

        // ============================================================
        //  会话守护回调
        // ============================================================

        private void HandleSessionLost()
        {
            if (Main != null) Main.SetConnectionStatus("连接断开，正在重连…");
        }

        private void HandleSessionRecovered()
        {
            if (Main != null) Main.SetConnectionStatus("在线");
        }

        private void HandleRecoveryFailed(string error)
        {
            if (Main != null) Main.SetConnectionStatus("重连失败: " + error);
        }

        private void HandleFunction(string key)
        {
            // Lua 优先：返回 true 表示脚本已处理，C# 走默认逻辑作为兜底
            object[] luaResult = LuaScriptService.singleton.Call("on_function", key);
            if (luaResult != null && luaResult.Length > 0 && luaResult[0] is bool && (bool)luaResult[0])
                return;

            if (key == "bag") OpenBag();
            else if (key == "shop") OpenShop();
            else if (key == "task") OpenTask();
            else if (key == "scene") EnterDungeon();
            else XDebug.singleton.AddLog("[GameUIFlow] 功能未实现: ", key);
        }

        private void OpenBag()
        {
            var ui = UIMgr.singleton;
            if (ui.IsOpen(BagPrefab)) return;

            Bag = ui.Open<BagWindow>(BagPrefab, UILayer.Popup);
            if (Bag != null) Bag.OnCloseClicked += HandleBagClose;
        }

        private void HandleBagClose()
        {
            if (Bag != null) Bag.OnCloseClicked -= HandleBagClose;
            UIMgr.singleton.Close(Bag);
        }

        private void OpenShop()
        {
            var ui = UIMgr.singleton;
            if (ui.IsOpen(ShopPrefab)) return;

            Shop = ui.Open<ShopWindow>(ShopPrefab, UILayer.Popup);
            if (Shop != null) Shop.OnCloseClicked += HandleShopClose;
        }

        private void HandleShopClose()
        {
            if (Shop != null) Shop.OnCloseClicked -= HandleShopClose;
            UIMgr.singleton.Close(Shop);
        }

        private void OpenTask()
        {
            var ui = UIMgr.singleton;
            if (ui.IsOpen(TaskPrefab)) return;

            Task = ui.Open<TaskWindow>(TaskPrefab, UILayer.Popup);
            if (Task != null) Task.OnCloseClicked += HandleTaskClose;
        }

        private void HandleTaskClose()
        {
            if (Task != null) Task.OnCloseClicked -= HandleTaskClose;
            UIMgr.singleton.Close(Task);
        }

        // ============================================================
        //  Loading 遮罩
        // ============================================================

        private void ShowLoading(string title)
        {
            Loading = UIMgr.singleton.Open<LoadingWindow>(LoadingPrefab, UILayer.Loading);
            if (Loading != null) Loading.SetTitle(title);
        }

        private void CloseLoading()
        {
            if (Loading == null) return;
            UIMgr.singleton.Close(Loading);
            Loading = null;
        }

        // ============================================================
        //  副本场景进入 / 返回
        // ============================================================

        /// <summary>主城 → 副本：Additive 加载，框架与主场景保留。</summary>
        private void EnterDungeon()
        {
            if (Main == null) return;

            Main.SetConnectionStatus("正在进入副本…");
            Main.SetInteractable(false);
            ShowLoading("正在进入副本…");

            bool started = XSceneMgr.singleton.LoadScene(
                DungeonScene, null, LoadSceneMode.Additive, HandleDungeonLoaded);

            if (!started)
            {
                CloseLoading();
                Main.SetInteractable(true);
                Main.SetConnectionStatus("在线");
            }
        }

        private void HandleDungeonLoaded(bool success, string error)
        {
            CloseLoading();

            if (Main != null) Main.SetInteractable(true);

            if (!success)
            {
                if (Main != null) Main.SetConnectionStatus("进入副本失败: " + error);
                return;
            }

            var ui = UIMgr.singleton;
            if (Main != null)
            {
                Main.OnFunction -= HandleFunction;
                Main.OnLogout -= HandleLogout;
                ui.Close(Main);
                Main = null;
            }

            Dungeon = ui.Open<DungeonWindow>(DungeonPrefab, UILayer.Hud);
            if (Dungeon != null)
            {
                Dungeon.OnReturn += HandleDungeonReturn;
                Dungeon.OnStartBattle += HandleDungeonStartBattle;
                Dungeon.SetBattleIdle();
                Dungeon.SetStatus("副本场景已加载: " + DungeonScene);
            }

            CacheDungeonTargets();
            FixDungeonFloorLook();
            LoadOriginalScene();
            // 进入副本即隐藏 Demo 白色基础体（BD_Player/BD_NPC_A/B），否则在原版地图里像白球道具
            SetDemoActorsVisible(false);
            ResetBattleState();

            XAnalyticsService.Instance.Log(XAnalyticsEvent.EnterDungeon,
                                           "scene", DungeonScene,
                                           "kills_target", DungeonKillTarget.ToString());
        }

        /// <summary>副本使用的原版关卡资产名（tools/extract_original_scene.py 导出）。</summary>
        private const string DungeonSceneAsset = "saint_haven";

        /// <summary>
        /// 加载原版关卡合并网格（S5）：中心对齐原点、最低点落地；
        /// 成功后隐藏程序化 Floor，避免与真实地面重叠。
        /// </summary>
        private void LoadOriginalScene()
        {
            if (!OriginalSceneLoader.Exists(DungeonSceneAsset))
            {
                XDebug.singleton.AddWarningLog("[地图] 缺少场景资产: ", DungeonSceneAsset);
                return;
            }
            if (_originalScene != null) return;

            _originalScene = OriginalSceneLoader.BuildScene(DungeonSceneAsset);
            if (_originalScene == null) return;

            Scene scene = SceneManager.GetSceneByName(DungeonScene);
            if (scene.IsValid() && scene.isLoaded)
            {
                GameObject[] roots = scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    MeshRenderer[] renderers = roots[i].GetComponentsInChildren<MeshRenderer>(true);
                    for (int k = 0; k < renderers.Length; k++)
                    {
                        if (renderers[k] != null && renderers[k].gameObject.name == "Floor")
                            renderers[k].enabled = false;
                    }
                }
            }
        }

        // P4-3：副本地面/灯光修正已下沉 XBattlePresenter.FixDungeonFloorLook(sceneName)
        private void FixDungeonFloorLook()
        {
            GameUI.Battle.XBattlePresenter.FixDungeonFloorLook(DungeonScene);
        }

        private void HandleDungeonStartBattle()
        {
            if (Dungeon == null) return;

            ResetBattleState();
            // S6 波次流转：目标全部隐藏未生成，由流程控制器按房间/波次刷出
            SetDungeonTargetsActive(false);
            SetDemoActorsVisible(false);
            CreateCombatEntities();
            MarkAllEnemiesUnspawned();
            CreateBattlePresentation();
            AttachBattleCamera();
            SetupDungeonFlow();

            int playerMaxHp = _playerEntity != null ? Mathf.CeilToInt(_playerEntity.MaxHp) : DungeonPlayerHp;
            // 全部敌人未生成时 FindCurrentTarget 为 null，这里直接读首槽位上限做展示
            XCombatEntity firstTarget = _enemyEntities != null && _enemyEntities.Length > 0 ? _enemyEntities[0] : null;
            int enemyHp = firstTarget != null ? Mathf.CeilToInt(firstTarget.MaxHp) : DungeonEnemyHp;
            Dungeon.SetPlayerHp(playerMaxHp, playerMaxHp);
            Dungeon.SetBattleFighting(_battleKills, DungeonKillTarget, enemyHp, enemyHp);
            XDebug.singleton.AddLog("[数值成长] 玩家 Lv.", _playerEntity != null ? _playerEntity.Level.ToString() : "1",
                                    " HP=", playerMaxHp.ToString(),
                                    " 物攻=", _playerEntity != null ? Mathf.RoundToInt(_playerEntity.Attributes.GetFinal(AttributeType.PhysicalAttack)).ToString() : DungeonAttackBase.ToString(),
                                    "，敌人 HP=", enemyHp.ToString());
            StartBattleTick();
            // 手动操作提示（S7）：默认不自动战斗，进本先告诉玩家键位
            _feedbackUI?.ShowSkillLabel("WASD 移动 · 左键普攻 · Tab 切目标 · F1 自动战斗");
            XDebug.singleton.AddLog("[GameUIFlow] 副本战斗开始（三段连招）: ", DungeonScene,
                                    "，目标击杀 ", DungeonKillTarget.ToString());
        }

        // ============================================================
        //  副本流转（S6）：房间 → 波次 → 清怪 → 流转
        // ============================================================

        /// <summary>启动流转：默认编成与房间/波次文案由驱动器负责，宿主只注入刷怪/提示/结算/日志。</summary>
        private void SetupDungeonFlow()
        {
            int count = _enemyEntities != null ? _enemyEntities.Length : 0;
            _dungeonDriver.Start(count, this.SpawnDungeonEnemy, this.UpdateStageLabel,
                this.SettleDungeonBattle, msg => XDebug.singleton.AddLog(msg));
        }

        /// <summary>流转进度文案（小地图标题位）。</summary>
        private void UpdateStageLabel(string text)
        {
            if (_feedbackUI != null) _feedbackUI.SetStageLabel(text);
            if (Dungeon != null) Dungeon.SetStatus(text);
        }

        /// <summary>S6：战斗开始时全部敌人标记为未生成（0 血死亡态 + 隐藏，由波次刷出）。
        /// 0 血即 IsDead，命中判定/目标选择/AI 全部自动跳过，无需各处加开关；
        /// brain 已预建但注销出群体调度，刷出时 Respawn + 再注册。</summary>
        private void MarkAllEnemiesUnspawned()
        {
            if (_enemyEntities == null) return;
            for (int i = 0; i < _enemyEntities.Length; i++)
            {
                if (_enemyEntities[i] != null) _enemyEntities[i].ResetHp(0f);
                GameUI.Battle.XBattleActorView slot = this.EnemySlot(i);
                if (slot != null) slot.Dead = true;
                if (_enemyDirector != null && _enemyBrains != null && i < _enemyBrains.Length && _enemyBrains[i] != null)
                {
                    _enemyDirector.Unregister(_enemyBrains[i]);
                    _enemyBrains[i].SetBrainActive(false);
                }
            }
        }

        /// <summary>S6：波次刷怪——激活目标、回血、复位表现状态并复活决策层。</summary>
        private void SpawnDungeonEnemy(int index)
        {
            if (_enemyEntities == null || index < 0 || index >= _enemyEntities.Length) return;
            XCombatEntity enemy = _enemyEntities[index];
            if (enemy == null) return;

            enemy.ResetHp();   // 生成即回满（未生成保持 0 血死亡态）
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot != null)
            {
                slot.Dead = false;
                slot.HitAnimPending = false;
                slot.AttackAnimPending = false;
                slot.RunPending = false;
                slot.FlyQueue = null;
                slot.RecoverQueue.Clear();
            }
            if (_enemyReactions != null && index < _enemyReactions.Length && _enemyReactions[index] != null)
                _enemyReactions[index].Reset();

            this.ActivateDungeonTarget(index);

            // S2 决策层：刷出即重置回 Idle 并重新加入群体调度（生成期保持注销）
            if (_enemyBrains != null && index < _enemyBrains.Length && _enemyBrains[index] != null)
            {
                _enemyBrains[index].Respawn();
                _enemyDirector?.Register(_enemyBrains[index]);
                _enemyBrains[index].SetBrainActive(true);
                // 刷出即交战：不依赖发现半径，避免刷在警戒圈外原地待机
                _enemyBrains[index].Engage();
            }
            _feedbackUI?.SetEntityHp(enemy.Id, enemy.CurrentHp, enemy.MaxHp, enemy.Position);

            if (slot != null) slot.AnimPlayer?.Play(EnemyIdleClip(slot), true);
        }

        /// <summary>波次刷怪时激活单个目标节点（占位方块保持隐藏）。</summary>
        private void ActivateDungeonTarget(int index)
        {
            if (_dungeonTargets == null || index < 0 || index >= _dungeonTargets.Length) return;
            GameObject target = _dungeonTargets[index];
            if (target == null) return;

            target.SetActive(true);
            MeshRenderer placeholder = target.GetComponent<MeshRenderer>();
            if (placeholder != null) placeholder.enabled = false;
        }

        /// <summary>把成长快照写入实体（P4-1：由 BattleSession 经 ConfigurePlayer 装配玩家，升级时宿主刷新）；
        /// resetHp=true 回满，false 保留当前血量比例。</summary>
        private void ApplyPlayerGrowth(XCombatEntity entity, bool resetHp)
        {
            if (entity == null || _playerGrowth == null || _progression == null) return;
            XGrowthValues v = _progression.Current;
            float ratio = entity.MaxHp > 0f ? entity.CurrentHp / entity.MaxHp : 1f;

            entity.Level = _progression.Level;
            entity.SetBaseAttribute(AttributeType.MaxHP, v.MaxHP);
            entity.SetBaseAttribute(AttributeType.MaxMP, v.MaxMP);
            entity.SetBaseAttribute(AttributeType.PhysicalAttack, v.PhysicalAttack);
            entity.SetBaseAttribute(AttributeType.MagicAttack, v.MagicAttack);
            entity.SetBaseAttribute(AttributeType.PhysicalDefense, v.PhysicalDefense);
            entity.SetBaseAttribute(AttributeType.MagicDefense, v.MagicDefense);
            entity.SetBaseAttribute(AttributeType.Critical, v.Critical);
            entity.SetBaseAttribute(AttributeType.CriticalResist, v.CriticalResist);
            // 成长表暴伤是百分点（如 301 = +301%），DamageCalculator 按小数倍率计算，需换算
            entity.SetBaseAttribute(AttributeType.CriticalDamage, v.CriticalDamage * 0.01f);
            entity.SetBaseAttribute(AttributeType.Stun, v.Stun);
            entity.SetBaseAttribute(AttributeType.StunResist, v.StunResist);
            entity.SetBaseAttribute(AttributeType.Paralyze, v.Paralyze);
            entity.SetBaseAttribute(AttributeType.ParalyzeResist, v.ParalyzeResist);
            entity.ResetHp(resetHp ? 1f : ratio);

            // MP 池与属性同步（S3）：首建/重开回满，升级保留当前蓝量比例
            if (_manaPool == null)
            {
                _manaPool = new XManaPool();
                resetHp = true;
            }
            float manaRatio = _manaPool.Max > 0f ? _manaPool.Current / _manaPool.Max : 1f;
            _manaPool.SetMax(v.MaxMP, resetHp || _manaPool.Max <= 0f);
            if (!resetHp) _manaPool.SetCurrent(_manaPool.Max * manaRatio);
            this.RefreshManaHud(_manaPool.Current, _manaPool.Max);
        }

        /// <summary>战斗镜头：相机跟随玩家；进副本时接管，返回主城时恢复原机位（S7-5 装配在 Presenter）。</summary>
        private void AttachBattleCamera()
        {
            _cameraPresenter.Attach(this.EnsurePlayerAnchor().transform);
        }

        /// <summary>恢复副本外的原始机位（重开/返回主城）。</summary>
        private void DetachBattleCamera()
        {
            _cameraPresenter.Detach();
        }

        /// <summary>创建玩家与副本目标的战斗实体（位置取自场景目标，伤害走 DamageCalculator）。</summary>
        /// <summary>
        /// P4-1：战斗装配走 BattleSession 深模块（输入编成/家族/成长/表现适配器 → 输出实体/脑/表现器），
        /// 宿主只订阅会话输出的事件并落字段别名（既有读取路径零改动）。
        /// </summary>
        private void CreateCombatEntities()
        {
            var input = new GameUI.Battle.XBattleSession.Input
            {
                EnemyCount = _dungeonTargets != null ? _dungeonTargets.Length : 0,
                Families = DungeonEnemyFamilies,
                EnemySlot = this.EnemySlot,
                EnemyTarget = i => _dungeonTargets != null && i >= 0 && i < _dungeonTargets.Length
                                   && _dungeonTargets[i] != null ? _dungeonTargets[i].transform : null,
                PlayerLevel = _progression != null ? (System.Func<int>)(() => _progression.Level) : null,
                EnemyLevelRatio = _playerGrowth != null && _progression != null
                    ? (System.Func<float>)(() => _playerGrowth.LevelRatio(_progression.Level)) : null,
                ConfigurePlayer = _playerGrowth != null && _progression != null
                    ? (System.Action<XCombatEntity>)(e => ApplyPlayerGrowth(e, true)) : null,
                BuffTable = DefaultBuffTable,
                PlayerBuffId = DungeonPlayerBuffId,
                FallbackPlayerHp = DungeonPlayerHp,
                FallbackPlayerAttack = DungeonAttackBase,
                StaggerDuration = DungeonStaggerDuration,
                KnockbackDistance = DungeonKnockbackDistance,
                EnemyHpBase = DungeonEnemyHp,
                EnemyHpMultiplier = DungeonEnemyHpMultiplier,
                EnemyAttackBase = DungeonEnemyAttack,
                EnemySuperArmor = DungeonEnemySuperArmor,
                EnemySuperArmorRecovery = DungeonEnemySuperArmorRecovery,
                BrokenBuffId = DungeonBrokenBuffId,
                PlayerSpawn = new Vector3(0f, 0f, -6f),
                PlayerForward = Vector3.forward,
                EnemyPhaseAnim = (idx, clip) => this.PlayEnemyAttackAnim(idx, clip),
                TrackFx = (idx, kind, tick) => _fxTimelines.Track(kind, idx, tick),
                TickEnemyChargeMove = this.TickEnemyChargeMoveOne,
                CollectEnemyMob = (idx, go) => _enemyMobs.Add(new EnemyMobVisual { Src = idx, Go = go }),
                EnemyCastStarted = this.HandleEnemyCastStarted,
                EnemyBrainHit = this.HandleEnemyBrainHit,
                EnemyBrainWarning = this.HandleEnemyBrainWarning,
            };

            GameUI.Battle.XBattleSession session = new GameUI.Battle.XBattleSession(input);

            _combatSystem = session.System;
            _combatSystem.OnEntityDied += HandleEntityDied;
            _combatSystem.OnDamageResolved += HandleDamageResolved;

            // 真实表 combatparamlist → DamageCalculator（暴击/防御/元素基数）
            if (_playerGrowth != null) _playerGrowth.ApplyTo(_combatSystem.Calculator);

            _playerEntity = session.Player;
            _playerEntity.OnHpChanged += HandlePlayerHpChanged;
            _playerEntity.OnDied += HandlePlayerDied;
            _playerBuffRuntime = session.PlayerBuffs;
            _playerReaction = session.PlayerReaction;

            _enemyEntities = session.Enemies;
            _enemyReactions = session.Reactions;
            _enemyContexts = session.EnemyContexts;

            _enemyBrains = session.Brains;
            _enemyDirector = session.Director;
            _enemyBrainEnabled = session.BrainEnabled;
            _enemyCastPresentations = session.CastPresentations;

            // S7-1：规则实体后绑到视图上下文（实体在此刻才创建），绑定失败不影响战斗
            if (_battleView != null)
            {
                if (_battleView.Player == null && _playerEntity != null)
                    _battleView.Player = new GameUI.Battle.XBattleActorView { SlotIndex = -1, IsPlayer = true };
                string bindError = _battleView.BindEntities(_playerEntity, _enemyEntities);
                if (bindError != null) XDebug.singleton.AddLog(XDebugColor.XDebug_Yellow, "[S7-1] 视图实体绑定校验失败: ", bindError);
                else XDebug.singleton.AddLog("[S7-1] 视图绑定 ", _battleView.Describe());
            }
        }

        /// <summary>施法开始（S2）：播段动画 + 冲撞/远程表现（伤害在命中帧结算）。</summary>
        private void HandleEnemyCastStarted(int index, XEnemySkillEntry entry)
        {
            if (entry == null) return;
            PlayEnemyAttackAnim(index, entry.Clip);

            // S3 敌方施放表现：登记 skillpackage 表现时间轴（震屏/后处理按 At、黑幕即派发），
            // 不可选中窗口（原版 Logical.Not_Selected）挂到实体谓词，施法结束由每帧检查清除
            XEnemyCastPresentation pres = _enemyCastPresentations != null && index >= 0 &&
                index < _enemyCastPresentations.Length ? _enemyCastPresentations[index] : null;
            if (pres != null)
            {
                pres.BeginCast(entry);
                XCombatEntity self = _enemyEntities != null && index >= 0 && index < _enemyEntities.Length
                    ? _enemyEntities[index] : null;
                if (self != null) self.IsUntargetable = () => pres.IsUntargetableNow;
            }

            if (entry.Kind == XEnemySkillKind.Dash &&
                _enemyEntities != null && index >= 0 && index < _enemyEntities.Length &&
                _enemyEntities[index] != null && _playerEntity != null)
            {
                Vector3 ddir = _playerEntity.Position - _enemyEntities[index].Position;
                ddir.y = 0f;
                if (ddir.sqrMagnitude > 0.001f)
                {
                    float dashDistance, dashSpeed;
                    ResolveDashMotion(entry.Raw, out dashDistance, out dashSpeed);
                    var dash = new EnemyDash
                    {
                        Self = _enemyEntities[index],
                        Dir = ddir.normalized,
                        Remaining = dashDistance,
                        Speed = dashSpeed,
                        HitData = FirstHit(entry.Raw),
                    };
                    _fxTimelines.Track(GameUI.Battle.XBattleFxKind.EnemyDash, index,
                        dt => this.TickEnemyDashOne(dash, dt));
                }
            }

            if (entry.Kind == XEnemySkillKind.Ranged)
                SpawnEnemyArrow(index, _playerEntity);
        }

        /// <summary>预警技能（S2）：播原版预警 FX + 挂延迟结算（沿用精英预警管线）。</summary>
        private void HandleEnemyBrainWarning(int index, XEnemySkillEntry entry)
        {
            if (entry == null || entry.Raw == null) return;
            float at = Mathf.Max(0.1f, entry.Raw.warningAt);
            float dur = Mathf.Max(0.5f, entry.Raw.warningDuration);
            float scale = entry.Raw.warningScale > 0f ? entry.Raw.warningScale : 2f;

            if (!string.IsNullOrEmpty(entry.Raw.warningFx) && _playerEntity != null)
                FxService.singleton.PlayAt(entry.Raw.warningFx, _playerEntity.Position + Vector3.up * 0.05f, at + dur, scale);

            _fxTimelines.Schedule(GameUI.Battle.XBattleFxKind.EliteWarning, index, at + dur,
                new EliteWarning
                {
                    Src = index, Dmg = 25f,
                    HitData = FirstHit(entry.Raw),
                    AttackAll = entry.Raw.warningAttackAll,
                });
        }

        /// <summary>取消某敌人尚未结算的预警（S2：预警施法被硬直打断/死亡时调用）。</summary>
        private void CancelPendingWarnings(int index)
        {
            _fxTimelines.Cancel(GameUI.Battle.XBattleFxKind.EliteWarning, index);
        }

        /// <summary>取原版技能脚本的第一条受击数据（无则 null，受击表现回退到伤害阈值）。</summary>
        private static XHitData FirstHit(SkillDataLoader.XSkillData raw)
        {
            return raw != null && raw.hits != null && raw.hits.Count > 0 ? raw.hits[0] : null;
        }

        /// <summary>用原版 Hit 数据结算一次伤害并返回结果（敌人普攻 driver 的宿主委托入口）。</summary>
        private DamageResult ResolveDamageWithHit(XCombatEntity attacker, XCombatEntity target, float rate, XHitData hit)
        {
            if (_combatSystem == null || attacker == null || target == null) return default(DamageResult);
            _deferredPlayerHitData = target == _playerEntity ? hit : null;
            try { return _combatSystem.Resolve(attacker, target, rate); }
            finally { _deferredPlayerHitData = null; }
        }

        /// <summary>用原版 Hit 数据结算一次对玩家的伤害：Resolve 同步触发受击表现选择。</summary>
        private void ResolvePlayerDamageWithHit(XCombatEntity attacker, float rate, XHitData hit)
        {
            this.ResolveDamageWithHit(attacker, _playerEntity, rate, hit);
        }

        /// <summary>命中帧（S2）：距离校验后按宿主倍率结算（冲撞由 EnemyDash 结算，跳过）。</summary>
        private void HandleEnemyBrainHit(int index, XEnemySkillEntry entry)
        {
            // 冲撞由 EnemyDash 结算、预警由 EliteWarning 延迟结算（S7-3：统一收进 _fxTimelines），这里都跳过防双结算
            if (entry == null || entry.Kind == XEnemySkillKind.Dash || entry.Kind == XEnemySkillKind.Warning) return;
            if (_combatSystem == null || _playerEntity == null || _playerEntity.IsDead) return;
            if (_enemyEntities == null || index < 0 || index >= _enemyEntities.Length) return;

            XCombatEntity enemy = _enemyEntities[index];
            if (enemy == null || enemy.IsDead) return;

            float dist = Vector3.Distance(enemy.Position, _playerEntity.Position);
            if (dist > entry.Range + _playerEntity.Radius) return;

            // 把原版 Hit 数据交给玩家受击表现；无脚本家族用轻击兜底，避免按伤害阈值误判击飞
            this.ResolvePlayerDamageWithHit(enemy, entry.DamageRate, FirstHit(entry.Raw) ?? DefaultEnemyAttackHit);
        }

        /// <summary>敌人 AI 目标解析（S2）：仇恨目标优先，其次玩家（脱战由 brain 判定）。</summary>
        private XCombatEntity ResolveEnemyTarget(int index)
        {
            if (_playerEntity == null) return null;
            XEnmityRuntime enmity = this.EnemyContext(index)?.Enmity;
            if (enmity != null)
            {
                XCombatEntity current = enmity.CurrentTarget;
                if (current != null && !current.IsDead) return current;
            }
            return _playerEntity.IsDead ? null : _playerEntity;
        }

        /// <summary>执行 brain 意图（S2）：移动 + run 循环、转向、分离；不结算伤害。</summary>
        private void ApplyEnemyBrainIntents(int i, XDungeonEnemyAgent brain, float deltaTime)
        {
            XCombatEntity enemy = _enemyEntities != null && i >= 0 && i < _enemyEntities.Length ? _enemyEntities[i] : null;
            if (enemy == null || enemy.IsDead) return;
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(i);

            if (brain.MoveRequested)
            {
                // 按目标点做步长钳制：单帧最多走到目标点，避免低速/低帧率下越过站位点来回抖动
                Vector3 delta = brain.MoveTarget - enemy.Position;
                delta.y = 0f;
                float maxStep = brain.MoveSpeed * deltaTime;
                float step = Mathf.Min(maxStep, delta.magnitude);
                if (step > 0.0001f && delta.sqrMagnitude > 0.0001f)
                {
                    Vector3 next = enemy.Position + delta / delta.magnitude * step;
                    next.y = enemy.Position.y;
                    enemy.Position = next;
                }

                if (slot != null && !slot.RunPending && slot.AnimPlayer != null)
                {
                    string run = !string.IsNullOrEmpty(slot.RunAnim) ? slot.RunAnim : DungeonGoblinRunAnim;
                    if (slot.AnimPlayer.Play(run, true)) slot.RunPending = true;
                }
            }
            else if (slot != null && slot.RunPending)
            {
                slot.RunPending = false;
                slot.AnimPlayer?.Play(EnemyIdleClip(slot), true);
            }

            if (brain.FaceRequested && brain.FaceDir.sqrMagnitude > 0.0001f &&
                _dungeonTargets != null && i < _dungeonTargets.Length && _dungeonTargets[i] != null)
            {
                // 同步实体朝向：技能 CastScope 判定读 Entity.Forward，只转 Transform 会导致
                // 目标在背后时永远判定"不在扇区内"而不出手
                enemy.Forward = brain.FaceDir;
                _dungeonTargets[i].transform.rotation = Quaternion.LookRotation(brain.FaceDir, Vector3.up);
            }

            SeparateEnemyFromAllies(i);
        }

        /// <summary>
        /// BD 决策层统一推进：先手动 Tick 行为树（暂停/热更时不调用即冻结），
        /// 再应用移动/朝向意图并推进施放表现（保证 Director → PreTick → BD → 应用 的时序）。
        /// </summary>
        private void TickEnemyBrains(float deltaTime)
        {
            // P3-3：显式传帧间隔（暂停/热更期不调用即冻结，树内任务不再读 Time.deltaTime）
            XBehaviorTreeScheduler.singleton.Tick(deltaTime);

            if (_enemyBrains == null || _enemyEntities == null) return;
            int count = _enemyEntities.Length;

            for (int i = 0; i < count; i++)
            {
                if (!BattleActive) break;

                GameUI.Battle.XBattleActorView slot = this.EnemySlot(i);
                if (slot == null || slot.Dead) continue;

                XDungeonEnemyAgent brain = i < _enemyBrains.Length ? _enemyBrains[i] : null;
                if (brain == null) continue;

                this.ApplyEnemyBrainIntents(i, brain, deltaTime);

                // S3 敌方施放表现：施法中推进表现时间轴；结束/打断时清空（不可选中谓词随 IsCasting 失效）
                if (_enemyCastPresentations != null && i < _enemyCastPresentations.Length &&
                    _enemyCastPresentations[i] != null)
                {
                    if (brain.IsCasting) _enemyCastPresentations[i].Tick(deltaTime);
                    else if (_enemyCastPresentations[i].IsCasting)
                    {
                        _enemyCastPresentations[i].EndCast();
                        this.ClearEnemyMobs(i);   // 召唤物随施法结束/打断销毁（LifewithinSkill 语义）
                    }
                }

                // 预警期间被硬直打断 → 取消该敌人尚未结算的预警
                if (brain.IsStaggered) this.CancelPendingWarnings(i);
            }
        }

        /// <summary>敌人间分离（P9-4.23，BD 追击与玩家侧路径共用）。</summary>
        private void SeparateEnemyFromAllies(int i)
        {
            if (_enemyEntities == null || i < 0 || i >= _enemyEntities.Length) return;
            XCombatEntity enemy = _enemyEntities[i];
            if (enemy == null) return;

            const float minSep = 0.9f;
            for (int j = 0; j < _enemyEntities.Length; j++)
            {
                if (j == i || _enemyEntities[j] == null || _enemyEntities[j].IsDead) continue;
                Vector3 sep = enemy.Position - _enemyEntities[j].Position;
                sep.y = 0f;
                float d = sep.magnitude;
                if (d > 0.001f && d < minSep)
                {
                    Vector3 pushed = enemy.Position + sep / d * ((minSep - d) * 0.5f);
                    pushed.y = enemy.Position.y;
                    enemy.Position = pushed;
                }
            }
        }

        private void DisposeCombatEntities()
        {
            if (_combatSystem != null)
            {
                _combatSystem.OnEntityDied -= HandleEntityDied;
                _combatSystem.OnDamageResolved -= HandleDamageResolved;
            }
            if (_playerEntity != null)
            {
                _playerEntity.OnHpChanged -= HandlePlayerHpChanged;
                _playerEntity.OnDied -= HandlePlayerDied;
            }

            _combatSystem = null;
            _playerEntity = null;
            _enemyEntities = null;
            _enemyReactions = null;
            _playerReaction = null;

            _playerBuffRuntime = null;
            _enemyContexts = null;

            // 停用 BD 行为树（场景切换/重开战斗时避免继续 Tick）
            if (_enemyBrains != null)
            {
                for (int i = 0; i < _enemyBrains.Length; i++)
                    if (_enemyBrains[i] != null) _enemyBrains[i].SetBrainActive(false);
            }

            _enemyBrains = null;
            _enemyDirector = null;
            _enemyBrainEnabled = false;
            _enemyCastPresentations = null;
            // S7-3：位移/操控类条目随战斗状态销毁清空（原 _enemyChargeMoves/_enemyManipulations 清理）
            _fxTimelines.CancelKind(GameUI.Battle.XBattleFxKind.EnemyChargeMove);
            _fxTimelines.CancelKind(GameUI.Battle.XBattleFxKind.EnemyManipulation);
            for (int i = _enemyMobs.Count - 1; i >= 0; i--)
                if (_enemyMobs[i].Go != null) UnityEngine.Object.Destroy(_enemyMobs[i].Go);
            _enemyMobs.Clear();
        }

        /// <summary>创建玩家普攻三连状态机（每帧推进，命中时结算伤害）。</summary>
        private void DisposeBattleSkillMachine()
        {
            // S1：技能控制器释放，避免退出副本后继续响应输入
            this.EndPlayerScriptHooks();
            _playerSkills = null;
            _attackInputTimer = 0f;
        }

        // ============================================================
        //  技能表现层（P9-4.11）
        // ============================================================

        /// <summary>创建表现层接收者、玩家挂点与战斗反馈 UI。</summary>
        private void CreateBattlePresentation()
        {
            DisposeBattlePresentation();
            XProceduralPresentationAssets.Ensure();

            EnsurePlayerAnchor();
            // 玩家真版模型（P9-4.33）：warrior blademaster + oanim 骨骼采样播放器；
            // 模型/动画缺失时保持程序化 AnimatorAnimationPlayer 降级
            EnsurePlayerOriginalModel();
            if (_playerAnimAdapter != null)
            {
                _animationController = new XAnimationStateController(_playerAnimAdapter, new XAnimationClips
                {
                    Idle = PlayerIdleAnim, Move = PlayerRunAnim,
                    HitFront = PlayerHitAnim, HitLeft = PlayerHitAnim, HitRight = PlayerHitAnim,
                });
                _playerAnimAdapter.PlayIdle(PlayerIdleAnim);
                _playerAnimBusy = false;
            }
            else
            {
                AnimatorAnimationPlayer animatorPlayer = _playerAnchor.GetComponent<AnimatorAnimationPlayer>();
                if (animatorPlayer == null) animatorPlayer = _playerAnchor.AddComponent<AnimatorAnimationPlayer>();
                _animationController = new XAnimationStateController(animatorPlayer);
            }

            _presentationSink = new XSkillPresentationSink(
                _playerEntity,
                () => this.EnsurePlayerAnchor().transform,
                this.FindTargetTransform,
                this.FindCurrentTarget,
                pos => pos.y,
                GameUI.Battle.XBattleSkillPresentationBackends.Create());
            _presentationSink.Animation = _animationController;

            // 镜头表现 hook（S7-5）：后处理由相机 Presenter 播放；大招黑幕交回战斗反馈 UI
            _cameraPresenter.WireEffects(duration =>
            {
                if (_feedbackUI != null) _feedbackUI.ShowSolidCurtain(duration);
            });

            // 原版判定管线：技能时间轴上的 Result 事件 → 范围判定/多段/投射物。
            // 受击表现统一由 HandleCombatResolved 驱动，这里只做判定，避免重复硬直/动画。
            _resultSink = new XResultSkillSink(
                _playerEntity,
                _combatSystem,
                () => _enemyEntities,
                () => _playerEntity != null ? _playerEntity.Position : Vector3.zero,
                () => _playerEntity != null ? _playerEntity.Forward : Vector3.forward,
                null,
                this.FindCurrentTarget,
                pos => pos.y);
            _resultSink.ApplyBeHit = false;
            _resultSink.OnHit += this.HandleResultHit;
            _resultSink.OnProjectileStarted += this.HandlePlayerProjectileStarted;

            _feedbackUI = XBattleFeedbackUI.Create();
            // 原版风格战斗 HUD（S6）：右上角返回按钮接管原副本面板按钮
            _feedbackUI.ReturnClicked = () => this.HandleDungeonReturn();
            _feedbackUI.SetPlayerClass(_playerClass - 1);
            // 左上小地图（原版战斗 HUD）：竞技场已由 OriginalSceneLoader 对齐到原点，半径取导出值
            _feedbackUI.ConfigureMinimap("圣域斗兽场", Vector3.zero, 23f);
            // 战斗 FX 模板预热（P9-4.65）：预注册 15 技能 FX/受击 FX/家族攻击 FX，消首次释放 Build 卡顿
            PreloadBattleFxTemplates();
            // 技能槽点击释放（P9-4.62/4.66）：3 职业槽 + 普攻主槽均为虚拟按键，与键盘同入口
            _feedbackUI.ClassSkillClicked = slot => this.IssueSkillCommand(slot);
            _feedbackUI.AttackClicked = () => this.IssueAttackCommand();
            _feedbackUI.SetSkillIcon(new Color(0.3f, 0.65f, 1f, 0.85f));
            _feedbackUI.SetSkillCooldown(0f, 0f);
            _skillAi.ResetCooldowns();
            // S1：进入副本时按当前职业重建 6 槽技能控制器（技能库为空则回退旧 3 槽路径）
            this.RefreshPlayerSkills();
            // S7-3：开局清空延迟结算池（原 _pendingSkillHits/_pendingSkillFxs 清理）
            _fxTimelines.CancelKind(GameUI.Battle.XBattleFxKind.SkillHit);
            _fxTimelines.CancelKind(GameUI.Battle.XBattleFxKind.SkillFx);

            // 职业技能槽真版图标（P9-4.55）：职业图集切格，缺失时保持程序化配色兜底
            Sprite[] classSkillIcons = ClassSkillIconLibrary.Load(_playerClass);
            if (classSkillIcons != null)
            {
                Color iconTint = ClassSkillIconLibrary.GetTint(_playerClass);
                int iconCount = Mathf.Min(6, classSkillIcons.Length);
                for (int i = 0; i < iconCount; i++)
                    _feedbackUI.SetClassSkillIcon(i, classSkillIcons[i], iconTint);
            }

            // 普攻主槽图标（图集首格，与技能槽不重复）
            Sprite attackIcon = ClassSkillIconLibrary.LoadAttackIcon(_playerClass);
            if (attackIcon != null)
                _feedbackUI.SetAttackIcon(attackIcon, ClassSkillIconLibrary.GetTint(_playerClass));

            // Buff 图标/特效（P9-4.12）
            if (_playerBuffRuntime != null)
            {
                _playerBuffRuntime.OnBuffApplied += HandlePlayerBuffApplied;
                _playerBuffRuntime.OnBuffRemoved += HandlePlayerBuffRemoved;
            }
            this.RefreshBuffIcons();

            // 技能资源预加载（缺失只记录，不阻塞）
            if (_playerSkills != null)
            {
                int requested = 0, loaded = 0, missing = 0;
                for (int i = 0; i < _playerSkills.Slots.Length; i++)
                {
                    ISkillRuntime runtime = _playerSkills.GetRuntime(i);
                    if (runtime == null || runtime.Data == null) continue;
                    XSkillResourceReport report = XSkillResourcePreloader.Preload(runtime.Data);
                    requested += report.RequestedCount;
                    loaded += report.LoadedCount;
                    missing += report.MissingCount;
                }
                XDebug.singleton.AddLog("[副本战斗] 技能资源预加载: 请求 ", requested.ToString(),
                                        "，命中 ", loaded.ToString(),
                                        "，缺失 ", missing.ToString());
            }

            if (_enemyEntities != null)
            {
                for (int i = 0; i < _enemyEntities.Length; i++)
                {
                    XCombatEntity enemy = _enemyEntities[i];
                    if (enemy != null && !enemy.IsDead)
                        _feedbackUI.SetEntityHp(enemy.Id, enemy.CurrentHp, enemy.MaxHp, enemy.Position);
                }
            }
        }

        private void DisposeBattlePresentation()
        {
            if (_resultSink != null)
            {
                _resultSink.OnHit -= this.HandleResultHit;
                _resultSink = null;
            }

            if (_playerBuffRuntime != null)
            {
                _playerBuffRuntime.OnBuffApplied -= HandlePlayerBuffApplied;
                _playerBuffRuntime.OnBuffRemoved -= HandlePlayerBuffRemoved;
            }

            _presentationSink?.Dispose();
            _presentationSink = null;
            _animationController = null;

            // S7-5：镜头表现 hook 交还（Presenter 内部只在仍指向自己时清空）
            _cameraPresenter.UnwireEffects();

            _feedbackUI?.Dispose();
            _feedbackUI = null;

            if (_playerAnchor != null)
            {
                Object.Destroy(_playerAnchor);
                _playerAnchor = null;
            }
            _playerModelRoot = null;
            _playerOriginalAnim = null;
            _playerAnimAdapter = null;
            _playerAnimBusy = false;
            _playerHitChain.Reset();
            _playerRunPending = false;
        }

        private void HandlePlayerBuffApplied(XBuffData data, int stacks)
        {
            this.RefreshBuffIcons();
            if (data == null || string.IsNullOrEmpty(data.Fx)) return;

            // Buff 特效跟随玩家挂点（资源缺失时 FxService 自身告警降级）
            Transform parent = this.EnsurePlayerAnchor().transform;
            FxService.singleton.Play(data.Fx, parent, Vector3.up, 0.8f, 0.6f, parent);
        }

        private void HandlePlayerBuffRemoved(XBuffData data)
        {
            this.RefreshBuffIcons();
        }

        /// <summary>把玩家当前 Buff 同步到反馈 UI 图标行。</summary>
        private void RefreshBuffIcons()
        {
            if (_feedbackUI == null) return;

            var buffs = new List<XBuffData>();
            var stacks = new List<int>();
            _playerBuffRuntime?.CollectActiveBuffs(buffs, stacks);
            _feedbackUI.SetBuffs(buffs, stacks);
        }

        private GameObject EnsurePlayerAnchor()
        {
            if (_playerAnchor == null) _playerAnchor = new GameObject("[PlayerAnchor]");
            if (_playerEntity != null)
            {
                _playerAnchor.transform.position = _playerEntity.Position;
                Vector3 forward = _playerEntity.Forward;
                if (forward.sqrMagnitude > 0.0001f)
                    _playerAnchor.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            }
            return _playerAnchor;
        }

        /// <summary>玩家真版模型（P9-4.33）：BuildModel 失败安全降级（保持程序化表现）。
        /// P9-4.50：模型按职业选择（academic 无模型 → 保持程序化）。
        /// S7-2：装配逻辑迁 XBattlePresenter.AttachPlayerModel，此处仅回写宿主状态。</summary>
        private void EnsurePlayerOriginalModel()
        {
            if (_playerModelRoot != null) return;
            GameObject model;
            IXClipAnimPlayer clipPlayer;
            if (!GameUI.Battle.XBattlePresenter.AttachPlayerModel(
                    _playerClass, EnsurePlayerAnchor().transform,
                    GameUI.Battle.XBattlePresenter.PlayerClassDetailedModels,
                    out model, out clipPlayer))
            {
                return;
            }
            _playerModelRoot = model;
            _playerOriginalAnim = clipPlayer;
            _playerAnimAdapter = new OriginalAnimPlayerAdapter(_playerOriginalAnim, MapPlayerAnimClip);
        }

        /// <summary>P9-4.50 切换职业（重建战斗模型；1~5，越界忽略）。P9-4.75：技能槽图标同步刷新+3 槽 CD 清零。</summary>
        public void SetPlayerClass(int cls)
        {
            if (cls < 1 || cls > PlayerClassModels.Length || cls == _playerClass) return;
            _playerClass = cls;

            // 换职业按新职业权重重算属性（保留当前血量比例）
            if (_playerGrowth != null && _progression != null)
            {
                int level = _progression.Level;
                long exp = _progression.Exp;
                _progression = new XPlayerProgression();
                _progression.Init(_playerGrowth, _playerClass, level, exp);
                if (_playerEntity != null) ApplyPlayerGrowth(_playerEntity, false);
            }
            if (_playerModelRoot != null)
            {
                UnityEngine.Object.Destroy(_playerModelRoot);
                _playerModelRoot = null;
                _playerOriginalAnim = null;
                _playerAnimAdapter = null;
            }
            EnsurePlayerOriginalModel();
            if (_feedbackUI != null)
            {
                // P9-4.75：新职业真版图标（缺失保持程序化兜底）+ 冷却清零即就绪
                Sprite[] icons = ClassSkillIconLibrary.Load(_playerClass);
                if (icons != null)
                {
                    Color tint = ClassSkillIconLibrary.GetTint(_playerClass);
                    int iconCount = Mathf.Min(6, icons.Length);
                    for (int i = 0; i < iconCount; i++) _feedbackUI.SetClassSkillIcon(i, icons[i], tint);
                }
                Sprite attackIcon = ClassSkillIconLibrary.LoadAttackIcon(_playerClass);
                if (attackIcon != null)
                    _feedbackUI.SetAttackIcon(attackIcon, ClassSkillIconLibrary.GetTint(_playerClass));
                _skillAi.ResetCooldowns();
                for (int i = 0; i < 6; i++) _feedbackUI.SetClassSkillCooldown(i, 0f, 0f);
                // S1：切职业后重建 6 槽技能控制器（技能库为空则回退旧 3 槽路径）
                this.RefreshPlayerSkills();
            }
        }

        /// <summary>技能段指令名 → 原版 clip 名（普攻段 ToJA_N_0 → 本职业普攻链，P9-4.50 按职业映射）。
        /// P10-5：状态/受击链沿用 warrior 命名，但原生 Animator 按层级骨骼名绑定，
        /// 各职业骨骼名不同（Bip01_zhanshi/archer/sorceress/cleric），这里一并转成职业真版 clip。</summary>
        private string MapPlayerAnimClip(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return clip;
            var clips = PlayerClassCombos[Mathf.Clamp(_playerClass, 1, PlayerClassCombos.Length) - 1];
            switch (clip)
            {
                case "ToJA_1_0": return clips[0];
                case "ToJA_2_0": return clips.Length > 1 ? clips[1] : clips[0];
                case "ToJA_3_0": return clips.Length > 2 ? clips[2] : clips[0];
            }
            if (clip.StartsWith("Player_warrior_"))
            {
                string rest = clip.Substring("Player_warrior_".Length);
                if (rest == "idle") return PlayerClassIdleClip();
                if (rest == "run") return PlayerClassRunClip();
                return "Player_" + PlayerClassToken() + "_" + rest;
            }
            return clip;
        }

        /// <summary>玩家职业模型/clip 前缀（1=warrior 2=archer 3=sorceress 4=cleric）。</summary>
        private string PlayerClassToken()
        {
            switch (Mathf.Clamp(_playerClass, 1, 5))
            {
                case 2: return "archer";
                case 3: return "sorceress";
                case 4: return "cleric";
                default: return "warrior";
            }
        }

        /// <summary>各职业待机 clip 名（warrior 之外命名不统一，单独映射）。</summary>
        private string PlayerClassIdleClip()
        {
            switch (Mathf.Clamp(_playerClass, 1, 5))
            {
                case 2: return "Player_archer_idle";
                case 3: return "Player_sorceress_element_master_idle_herobattle";
                case 4: return "Player_cleric_idle_fighting";
                default: return "Player_warrior_idle";
            }
        }

        /// <summary>各职业奔跑 clip 名（warrior 用 run，其余用 run_normal）。</summary>
        private string PlayerClassRunClip()
        {
            switch (Mathf.Clamp(_playerClass, 1, 5))
            {
                case 2: return "Player_archer_run_normal";
                case 3: return "Player_sorceress_run_normal";
                case 4: return "Player_cleric_run_normal";
                default: return "Player_warrior_run";
            }
        }

        /// <summary>把逻辑实体位置同步到场景表现（玩家挂点 / 敌人 Cube）。</summary>
        private void UpdatePresentationAnchors()
        {
            if (_playerEntity == null || _presentationSink == null) return;

            EnsurePlayerAnchor();

            if (_enemyEntities == null || _dungeonTargets == null) return;
            int count = Mathf.Min(_enemyEntities.Length, _dungeonTargets.Length);
            for (int i = 0; i < count; i++)
            {
                XCombatEntity enemy = _enemyEntities[i];
                GameObject target = _dungeonTargets[i];
                if (enemy == null || target == null || enemy.IsDead || !target.activeSelf) continue;
                target.transform.position = enemy.Position;
            }
        }

        private Transform FindTargetTransform(int entityId)
        {
            if (_dungeonTargets == null || entityId < 0 || entityId >= _dungeonTargets.Length) return null;
            return _dungeonTargets[entityId] != null ? _dungeonTargets[entityId].transform : null;
        }

        /// <summary>每帧推进技能流程与敌方攻击；按固定间隔下发"攻击/连招"指令。</summary>
        private void HandleBattleTick(float deltaTime)
        {
            if (Dungeon == null || !BattleActive) return;

            // S6 副本流转：房间/波次推进（刷怪与通关都在事件里落宿主）
            _dungeonDriver.Tick(deltaTime);

            if (_autoBattle)
            {
                _attackInputTimer += deltaTime;
                if (_attackInputTimer >= DungeonAttackInterval)
                {
                    _attackInputTimer -= DungeonAttackInterval;
                    if (!this.TryCastSkillAi()) this.IssueAttackCommand();
                }
            }
            else
            {
                _attackInputTimer = 0f;
            }

            // 手动操作（S7）：F1 切换自动战斗，Tab 切目标，左键/空格/J 普攻，1~6 技能
            if (Input.GetKeyDown(KeyCode.F1))
            {
                _autoBattle = !_autoBattle;
                XDebug.singleton.AddLog("[副本战斗] 自动战斗: ", _autoBattle ? "开" : "关");
                _feedbackUI?.ShowSkillLabel(_autoBattle ? "自动战斗 开" : "自动战斗 关");
            }
            if (Input.GetKeyDown(KeyCode.Tab)) this.SelectNextTarget();
            if (Input.GetMouseButtonDown(0) && !this.IsPointerOverUI()) this.IssueAttackCommand();

            for (int i = 0; i < SkillSlotKeys.Length; i++)
                if (Input.GetKeyDown(SkillSlotKeys[i])) this.IssueSkillCommand(i);
            // P9-4.69 普攻主槽键盘释放（空格/J 与槽点击同链路）
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.J)) this.IssueAttackCommand();

            _playerSkills.Tick(deltaTime);
            this.ApplyPlayerCharge();
            // 原版 Script Update 钩子（每帧）
            _playerScriptHooks?.Update(deltaTime);
            if (_playerSkills.ActiveFlow == null)
            {
                // 主动技能结束：召唤物（LifewithinSkill）与操控位移收尾
                if (_castingPlayerSkillSlot >= 0) _presentationSink?.OnSkillFinished();
                this.EndPlayerScriptHooks();
                _castingPlayerSkillSlot = -1;
            }
            this.TickQueuedPlayerSkill();
            this.UpdatePlayerDash(deltaTime);
            // 冲锋状态写回控制器：下一帧的输入由原版 CanCastAt_QTE 位掩码裁决
            this.SyncPlayerQTEState();
            // QTE 接续提示（原版 QTE_Key）：受击/特殊状态窗口激活时显示可接技能与按键编号
            this.TickQteHint();
            this.UpdatePlayerAirState();
            // 原版判定计划/投射物推进（与技能流程同帧）——投射物池已并入 _fxTimelines（S7-3）
            _resultSink?.Tick(deltaTime);
            // MP 回复与 HUD（S3）
            if (_manaPool != null)
            {
                _manaPool.Tick(deltaTime);
                this.RefreshManaHud(_manaPool.Current, _manaPool.Max);
            }
            TickEnemyAttacks(deltaTime);
            // tick 链内阵亡/结算（HandlePlayerDied / SettleDungeonBattle）会停战斗并销毁技能控制器，
            // 后续 HUD 刷新不能再触碰已释放的控制器
            if (!BattleActive) return;
            // S7-3：延迟表现池统一推进（玩家技能命中/FX/精英预警/箭矢/冲撞/蓄力/操控/投射物）
            this.TickBattleFxTimelines(deltaTime);
            // 精英技能结算同样可能链内击杀玩家（同上，保险关口）
            if (!BattleActive) return;

            UpdatePresentationAnchors();
            _presentationSink?.Tick(deltaTime);

            this.RefreshSkillSlotHud();
        }

        /// <summary>推进受击状态与敌人攻击：硬直中敌人不出手，其余按间隔结算。</summary>
        private void TickEnemyAttacks(float deltaTime)
        {
            if (_enemyBrains == null) return;

            // Buff 运行时接管容器计时（含 DoT/触发/光环），避免与 XCombatEntity.Tick 双推进
            if (_playerBuffRuntime != null) _playerBuffRuntime.Tick(deltaTime);
            else _playerEntity?.Tick(deltaTime);
            _playerReaction?.Tick(deltaTime);

            // 玩家动作播完推进（P9-4.33/4.34）：受击链段播完切下段；技能段衔接由 machine 重新 PlaySkill
            // S7-4：链队列与浮空状态迁入 _playerHitChain，播放/回待机回调由宿主注入
            if (_playerOriginalAnim != null && !_playerOriginalAnim.IsPlaying)
            {
                // 外层已确认当前段播完 → animPlaying=false，容器才会移除当前段并切下段；
                // 传 true 会让链永久停留（受击后无法动作/施法）
                bool chainBusy = _playerHitChain.TickAdvance(false,
                    clip => _playerOriginalAnim.Play(clip),
                    () =>
                    {
                        _playerAnimBusy = false;
                        _playerAnimAdapter?.PlayIdle(PlayerIdleAnim);
                    });
                if (!chainBusy && _playerAnimBusy)
                {
                    _playerAnimBusy = false;
                    _playerAnimAdapter?.PlayIdle(PlayerIdleAnim);
                }
            }

            // 玩家浮空抛物线（P9-4.34）：fly 链 airTime 内模型根 y 正弦腾空，落地归零
            _playerHitChain.TickFly(_playerModelRoot != null ? _playerModelRoot.transform : null, Time.time);

            int enemyCount = _enemyEntities != null ? _enemyEntities.Length : 0;
            if (_enemyBrainEnabled) _enemyDirector?.Tick(deltaTime);

            for (int i = 0; i < enemyCount; i++)
            {
                if (!BattleActive) break;

                GameUI.Battle.XBattleActorView slot = this.EnemySlot(i);
                if (slot == null) continue;

                // 死亡敌人（P9-4.19）：停止一切行为，动画停留，延时后收起模型
                if (slot.Dead)
                {
                    // S2：死亡后 brain 不再 Tick，必须显式注销以回收攻击令牌与站位。
                    // S6：未生成（DeathHideAt==0）的敌人保留预建 brain，波次刷出时 Respawn 复用；
                    // 真死亡（死亡动画待收起）才注销并置空。
                    if (_enemyDirector != null && _enemyBrains != null && i < _enemyBrains.Length && _enemyBrains[i] != null
                        && slot.DeathHideAt > 0f)
                    {
                        _enemyDirector.Unregister(_enemyBrains[i]);
                        _enemyBrains[i].SetBrainActive(false);
                        _enemyBrains[i] = null;
                    }
                    this.CancelPendingWarnings(i);
                    if (slot.DeathHideAt > 0f && Time.time >= slot.DeathHideAt)
                    {
                        slot.DeathHideAt = 0f;
                        HideDungeonTarget(i);
                    }
                    continue;
                }

                // 受击闪白还原（P9-4.28）
                if (slot.FlashUntil > 0f && Time.time >= slot.FlashUntil)
                {
                    slot.FlashUntil = 0f;
                    for (int m = 0; m < slot.FlashMats.Count; m++)
                        if (slot.FlashMats[m] != null) slot.FlashMats[m].SetColor("_EmissionColor", Color.black);
                }

                // 浮空链推进（P9-4.24）：当前段播完（循环段限时到）切下段，全完回待机；浮空期停一切行为
                if (slot.FlyQueue != null)
                {
                    GameUI.Battle.XActorFlyState fly = slot.Fly;
                    if (slot.AnimPlayer != null)
                    {
                        bool segDone = fly != null && fly.Until > 0f
                            ? Time.time >= fly.Until : !slot.AnimPlayer.IsPlaying;
                        if (segDone)
                        {
                            slot.FlyQueue.RemoveAt(0);
                            if (slot.FlyQueue.Count == 0)
                            {
                                slot.FlyQueue = null;
                                slot.AnimPlayer.Play(EnemyIdleClip(slot), true);
                            }
                            else
                            {
                                PlayFlySegment(i, slot.FlyQueue[0]);
                            }
                        }
                    }

                    // 抛物线腾空+击退位移（P9-4.25/4.28）：仅浮空链（Fly.Air）有腾空；翻滚链地面
                    var enemyF = _enemyEntities != null && i < _enemyEntities.Length ? _enemyEntities[i] : null;
                    fly = slot.Fly;
                    if (enemyF != null && fly != null && fly.Air && fly.Dir.sqrMagnitude > 0.0001f)
                    {
                        string[] fc = null;
                        if (slot.FamilyIdx >= 0 && slot.FamilyIdx < DungeonEnemyFamilies.Length)
                        {
                            var ch = DungeonEnemyFamilies[slot.FamilyIdx].FlyChain;
                            if (ch != null && ch.Length >= 2) fc = ch;
                        }
                        float tA = 0.6f, tB = 0.6f;
                        if (fc != null)
                        {
                            var a = OriginalResLoader.LoadAnim(fc[0]);
                            var b = OriginalResLoader.LoadAnim(fc[1]);
                            if (a != null) tA = a.duration;
                            if (b != null) tB = b.duration;
                        }
                        float airTime = Mathf.Max(0.1f, tA + tB);
                        float el = Time.time - fly.Start;
                        Vector3 p = enemyF.Position;
                        if (el < airTime)
                        {
                            float k = el / airTime;
                            float flyOffset = fly.Offset > 0f ? fly.Offset : 0.6f;
                            float flyHeight = fly.Height > 0f ? fly.Height : 0.5f;
                            Vector3 slide = fly.Dir * (flyOffset * Mathf.Min(1f, k * 1.4f));
                            // 位移按"起飞点 + 进度偏移"绝对赋值：逐帧累加会以帧率倍数漂移出场景
                            p.x = fly.StartPos.x + slide.x;
                            p.z = fly.StartPos.z + slide.z;
                            p.y = fly.HomeY + 4f * flyHeight * k * (1f - k);   // 上抛高度取原版 Hit.Height
                            enemyF.Position = p;
                        }
                        else if (Mathf.Abs(p.y - fly.HomeY) > 0.01f)
                        {
                            p.y = fly.HomeY;
                            enemyF.Position = p;
                        }
                    }
                    continue;
                }

                // 受击硬直动画（P9-4.19/4.27）：硬直结束→同方向 back→recover→待机
                if (slot.HitAnimPending && slot.AnimPlayer != null)
                {
                    XHitReaction hitReaction = _enemyReactions[i];
                    if (hitReaction == null || !hitReaction.IsStaggered)
                    {
                        slot.HitAnimPending = false;
                        string[] recov = BuildEnemyRecoverChain(i);
                        if (recov != null && recov.Length > 0)
                        {
                            slot.RecoverQueue.Clear();
                            slot.RecoverQueue.AddRange(recov);
                            slot.AnimPlayer.Play(recov[0]);
                        }
                        else
                        {
                            slot.AnimPlayer.Play(EnemyIdleClip(slot), true);
                        }
                    }
                }

                // 恢复链推进（P9-4.27）：back→recover 播完回待机
                if (slot.RecoverQueue.Count > 0 && slot.AnimPlayer != null && !slot.AnimPlayer.IsPlaying)
                {
                    slot.RecoverQueue.RemoveAt(0);
                    if (slot.RecoverQueue.Count == 0) slot.AnimPlayer.Play(EnemyIdleClip(slot), true);
                    else slot.AnimPlayer.Play(slot.RecoverQueue[0]);
                }

                CombatContext enemyCtx = this.EnemyContext(i);
                if (enemyCtx != null)
                {
                    enemyCtx.Buffs?.Tick(deltaTime);
                    enemyCtx.SuperArmor?.Tick(deltaTime);
                    // P2-2：消费嘲讽——Buff 状态位的嘲讽来源写入仇恨，AI 通过 CurrentTarget 生效
                    enemyCtx.Enmity?.Tick(deltaTime);
                    enemyCtx.Enmity?.SetTaunter(enemyCtx.Buffs?.GetTaunter());
                }

                // —— 敌人行为：S2 新决策路径 / 旧 driver 路径 ——
                XCombatEntity enemy = _enemyEntities != null && i < _enemyEntities.Length ? _enemyEntities[i] : null;

                XHitReaction reaction = _enemyReactions[i];
                reaction?.Tick(deltaTime);
                bool canAct = reaction == null || !reaction.IsStaggered;

                if (_enemyBrainEnabled && _enemyBrains != null && i < _enemyBrains.Length && _enemyBrains[i] != null)
                {
                    XDungeonEnemyAgent brain = _enemyBrains[i];
                    bool externalBusy = slot.FlyQueue != null || slot.HitAnimPending || slot.RecoverQueue.Count > 0;

                    // 执行层先推进（技能状态机/计时/死亡/硬直/外部忙门控）；
                    // BD 决策与意图应用在整轮循环结束后统一进行（保证 Director 先于 Brain）。
                    brain.PreTick(deltaTime, this.ResolveEnemyTarget(i), !canAct, externalBusy);
                }

                // 攻击动画（非循环）播完后回落待机（P9-4.14，两条路径共用）
                if (slot.AttackAnimPending && slot.AnimPlayer != null && !slot.AnimPlayer.IsPlaying)
                {
                    slot.AttackAnimPending = false;
                    slot.AnimPlayer.Play(EnemyIdleClip(slot), true);
                }
            }

            // BD 决策层：整轮 PreTick 完成后统一 Tick 一次，再应用意图/施放表现
            if (_enemyBrainEnabled) this.TickEnemyBrains(deltaTime);

            // 远程弹道/冲撞/蓄力/操控已并入 _fxTimelines（S7-3，TickBattleFxTimelines 统一推进）
            // + 玩家追击（P9-4.35）
            UpdatePlayerChase(deltaTime);
            // S7-5：相机输入/回正/锚点同步/技能运镜统一由相机 Presenter 推进
            _cameraPresenter.TickInput();
            ISkillRuntime cameraRuntime = _playerSkills != null ? _playerSkills.ActiveRuntime : null;
            XSkillStateMachine cameraMachine = cameraRuntime != null ? cameraRuntime.Machine : null;
            bool cameraCasting = cameraMachine != null && cameraMachine.Phase != XSkillPhase.Idle && cameraMachine.Data != null;
            _cameraPresenter.TickTurnBack(deltaTime, cameraCasting, cameraCasting ? cameraMachine.Data : null,
                _playerEntity != null ? _playerEntity.Forward : Vector3.forward, HasManualMoveInput());
            _cameraPresenter.SyncTarget(_playerEntity != null ? _playerEntity.Position : Vector3.zero,
                _playerEntity != null ? _playerEntity.Forward : Vector3.forward,
                _playerAnchor != null ? _playerAnchor.transform : null,
                () => this.EnsurePlayerAnchor().transform);
            _cameraPresenter.TickSkillMotion(cameraCasting, cameraCasting ? cameraMachine.Data : null,
                cameraCasting ? cameraMachine.Data.GetSegmentCameraMotion(cameraMachine.SegmentIndex) : null);
            UpdateBattleHud();
        }

        /// <summary>原版风格战斗 HUD（S6/S7-5）：数据快照交给 Presenter 统一刷新。</summary>
        private void UpdateBattleHud()
        {
            if (_feedbackUI == null || _playerEntity == null) return;

            float mp = _manaPool != null ? _manaPool.Current : 0f;
            float maxMp = _manaPool != null ? _manaPool.Max : 0f;
            XCombatEntity target = this.FindCurrentTarget();
            string label = "目标";
            GameUI.Battle.XBattleActorView targetSlot = target != null ? this.EnemySlot(target.Id) : null;
            if (targetSlot != null && targetSlot.FamilyIdx >= 0 && targetSlot.FamilyIdx < DungeonEnemyFamilies.Length)
                label = GameUI.Battle.XBattleHudPresenter.EnemyFamilyDisplayName(DungeonEnemyFamilies[targetSlot.FamilyIdx].FamilyKey);
            GameUI.Battle.XBattleHudPresenter.RefreshBattleHud(_feedbackUI, _playerEntity, mp, maxMp, target, label,
                _battleKills, DungeonKillTarget, _enemyEntities, _minimapEnemyPositions);
        }

        /// <summary>玩家追击（P9-4.35）：距离>engage 时匀速接近+run 循环，到位回 idle；技能/受击链优先。</summary>
        private void UpdatePlayerChase(float deltaTime)
        {
            if (!BattleActive || _playerEntity == null || _playerEntity.IsDead) { StopPlayerRun(); return; }

            // 冲锋期间由 Charge 曲线独占位移（原版 Not_Move 全程锁定）；空中/被控不做地面追击
            if (this.PlayerDashing || _airborne || this.PlayerStunned || this.PlayerRooted) { StopPlayerRun(); return; }

            // 手动模式：不再自动贴怪，改为 WASD 相机相对移动
            if (!_autoBattle)
            {
                // 越界技能点击的临时自动接近；玩家一按移动键立即交还控制权
                if (_skillAi.NeedApproach)
                {
                    if (HasManualMoveInput()) CancelQueuedSkillApproach();
                    else { this.TickQueuedSkillApproach(deltaTime); return; }
                }
                this.UpdateManualMovement(deltaTime);
                return;
            }

            if (_animationController != null && _animationController.State == XAnimationState.Skill) { StopPlayerRun(); return; }
            if (_playerHitChain.Active) { StopPlayerRun(); return; }

            XCombatEntity target = this.FindCurrentTarget();
            if (target == null) { StopPlayerRun(); return; }

            // 技能施法期间的移动/转向锁（S1）：转向锁按 RotateSpeed 限速转向，移动锁原地停跑
            bool turnLocked = _playerSkills != null && _playerSkills.IsTurnLocked;
            if (turnLocked)
            {
                Vector3 face = target.Position - _playerEntity.Position;
                face.y = 0f;
                if (face.sqrMagnitude > 0.0001f)
                {
                    float degPerSec = _playerSkills.RotateSpeed > 0f ? _playerSkills.RotateSpeed : 360f;
                    _playerEntity.Forward = Vector3.RotateTowards(_playerEntity.Forward, face.normalized,
                        degPerSec * Mathf.Deg2Rad * deltaTime, 0f);
                }
            }
            if (_playerSkills != null && _playerSkills.IsMoveLocked)
            {
                StopPlayerRun();
                return;
            }

            Vector3 dir = target.Position - _playerEntity.Position;
            dir.y = 0f;
            float dist = dir.magnitude;
            if (dist > DungeonEngageDistance)
            {
                if (dir.sqrMagnitude > 0.0001f)
                {
                    dir /= dir.magnitude;
                    if (!turnLocked) _playerEntity.Forward = dir;
                }
                float step = Mathf.Min(DungeonPlayerMoveSpeed * deltaTime, dist - DungeonEngageDistance);
                Vector3 next = _playerEntity.Position + dir * step;
                next.y = _playerEntity.Position.y;
                _playerEntity.Position = next;

                if (!_playerRunPending && _playerOriginalAnim != null && !_playerOriginalAnim.IsPlaying)
                {
                    if (_playerOriginalAnim.Play(MapPlayerAnimClip(PlayerRunAnim), true)) _playerRunPending = true;
                }
            }
            else
            {
                StopPlayerRun();
            }
        }

        /// <summary>当前是否有手动移动输入（用于让越界自动接近及时让位）。</summary>
        private static bool HasManualMoveInput()
        {
            return Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.D) ||
                   Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.S) ||
                   Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow) ||
                   Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.DownArrow);
        }

        /// <summary>
        /// 手动移动（S7）：WASD/方向键按镜头朝向换算到地面方向，
        /// 以固定速度平移并播放 run 循环；技能/受击期间让位给动作表现。
        /// </summary>
        private void UpdateManualMovement(float deltaTime)
        {
            if (_animationController != null && _animationController.State == XAnimationState.Skill) { StopPlayerRun(); return; }
            if (_playerHitChain.Active) { StopPlayerRun(); return; }
            // 技能 Not_Move 窗口内不可移动（原版逻辑窗口）；冲锋期间由 Charge 独占位移；眩晕/定身禁移
            if (this.PlayerDashing || _airborne || this.PlayerStunned || this.PlayerRooted) { StopPlayerRun(); return; }
            if (_playerSkills != null && _playerSkills.IsMoveLocked) { StopPlayerRun(); return; }

            float h = 0f;
            float v = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v += 1f;
            if (Mathf.Abs(h) < 0.01f && Mathf.Abs(v) < 0.01f) { StopPlayerRun(); return; }

            UnityEngine.Camera battleCamera = _cameraPresenter.BattleCamera;
            Transform cam = battleCamera != null
                ? battleCamera.transform
                : (UnityEngine.Camera.main != null ? UnityEngine.Camera.main.transform : null);
            Vector3 camForward = cam != null ? cam.forward : Vector3.forward;
            Vector3 camRight = cam != null ? cam.right : Vector3.right;
            camForward.y = 0f;
            camRight.y = 0f;
            camForward = camForward.sqrMagnitude > 0.0001f ? camForward.normalized : Vector3.forward;
            camRight = camRight.sqrMagnitude > 0.0001f ? camRight.normalized : Vector3.right;

            Vector3 dir = camForward * v + camRight * h;
            if (dir.sqrMagnitude < 0.0001f) { StopPlayerRun(); return; }
            dir.Normalize();

            this.ApplyManualMove(dir, deltaTime);
        }

        /// <summary>按已换算好的方向平移玩家（边界钳制 + 朝向 + run 循环），便于测试直接驱动。</summary>
        public void ApplyManualMove(Vector3 dir, float deltaTime)
        {
            if (_playerEntity == null || dir.sqrMagnitude < 0.0001f) return;

            Vector3 pos = _playerEntity.Position;
            Vector3 next = pos + dir * (DungeonManualMoveSpeed * deltaTime);
            next.y = pos.y;
            // 圆形竞技场边界：超出半径按圆心收缩
            Vector3 flat = new Vector3(next.x, 0f, next.z);
            if (flat.magnitude > DungeonArenaRadius)
            {
                flat = flat.normalized * DungeonArenaRadius;
                next.x = flat.x;
                next.z = flat.z;
            }
            _playerEntity.Position = next;
            _playerEntity.Forward = dir;

            if (!_playerRunPending)
            {
                if (_playerAnimAdapter != null && _playerAnimAdapter.PlayLoop(PlayerRunAnim)) _playerRunPending = true;
                else if (_playerOriginalAnim != null && !_playerOriginalAnim.IsPlaying &&
                         _playerOriginalAnim.Play(MapPlayerAnimClip(PlayerRunAnim), true)) _playerRunPending = true;
            }
        }

        /// <summary>鼠标是否悬停在 UI 上（避免点技能槽同时触发普攻）。</summary>
        private bool IsPointerOverUI()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }

        /// <summary>Tab 切换目标：按实体顺序切到下一个存活敌人（循环）。</summary>
        private void SelectNextTarget()
        {
            if (_enemyEntities == null || _enemyEntities.Length == 0) return;

            int start = _manualTargetId >= 0 && _manualTargetId < _enemyEntities.Length ? _manualTargetId : -1;
            for (int n = 1; n <= _enemyEntities.Length; n++)
            {
                int idx = (start + n) % _enemyEntities.Length;
                XCombatEntity enemy = _enemyEntities[idx];
                if (enemy == null || enemy.IsDead) continue;
                _manualTargetId = enemy.Id;
                XDebug.singleton.AddLog("[副本战斗] 锁定目标 #", enemy.Id.ToString());
                _feedbackUI?.ShowSkillLabel("锁定目标");
                return;
            }
        }

        /// <summary>手动出手前把角色转向锁定目标（6 米内），避免背身放技能。</summary>
        private void FaceManualTarget()
        {
            XCombatEntity target = this.FindCurrentTarget();
            if (target == null || _playerEntity == null) return;

            Vector3 dir = target.Position - _playerEntity.Position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f && dir.magnitude <= 6f)
                _playerEntity.Forward = dir.normalized;
        }

        /// <summary>停跑回待机（P9-4.35）：run 在播直接切 idle，程序化降级只清标记。</summary>
        private void StopPlayerRun()
        {
            if (!_playerRunPending) return;
            _playerRunPending = false;
            if (_playerOriginalAnim != null && _playerAnimAdapter != null &&
                _playerAnimAdapter.CurrentClip == PlayerRunAnim)
            {
                _playerAnimAdapter.PlayIdle(PlayerIdleAnim);
            }
        }

        /// <summary>
        /// 远程弹道（P9-4.31）：koboldarcher 出手时生成程序化箭矢——先拉弓延迟（隐藏），
        /// 到点后从胸口向玩家直线飞行，命中位销毁。伤害已由 driver 结算，纯表现层。
        /// </summary>
        private void SpawnEnemyArrow(int index, XCombatEntity target)
        {
            if (target == null) return;
            if (_dungeonTargets == null || index >= _dungeonTargets.Length || _dungeonTargets[index] == null) return;
            Vector3 origin = _dungeonTargets[index].transform.position;
            origin.y += DungeonEnemyModelScale * 0.8f;
            Vector3 dest = target.Position;
            dest.y += 1.0f;
            Vector3 dir = dest - origin;
            float dist = dir.magnitude;
            if (dist < 0.1f) return;
            dir /= dist;

            var view = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(view.GetComponent<Collider>());
            view.name = "EnemyArrow";
            view.transform.localScale = new Vector3(0.06f, 0.06f, 0.5f);
            view.transform.position = origin;
            view.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            view.SetActive(false);

            var arrow = new EnemyArrow
            {
                View = view,
                From = origin,
                To = dest,
                Dir = dir,
                Delay = DungeonArrowDelay,
                Dur = Mathf.Max(0.05f, dist / DungeonArrowSpeed),
            };
            _fxTimelines.Track(GameUI.Battle.XBattleFxKind.EnemyArrow, index,
                dt => this.TickEnemyArrowOne(arrow, dt));
        }

        /// <summary>推进单支箭矢弹道（P9-4.31）：延迟隐藏→直线插值飞行→命中位销毁；返回 false = 结束。</summary>
        private bool TickEnemyArrowOne(EnemyArrow a, float deltaTime)
        {
            if (a.View == null) return false;
            if (a.Delay > 0f)
            {
                a.Delay -= deltaTime;
                if (a.Delay <= 0f) a.View.SetActive(true);
                return true;
            }
            a.T += deltaTime / a.Dur;
            if (a.T >= 1f)
            {
                Object.Destroy(a.View);
                return false;
            }
            a.View.transform.position = Vector3.LerpUnclamped(a.From, a.To, a.T);
            a.View.transform.rotation = Quaternion.LookRotation(a.Dir, Vector3.up);
            return true;
        }

        /// <summary>
        /// 玩家技能投射物表现（原版 LongAttack）：原版子弹 Prefab 未导出到离线资源，
        /// 用程序化球体 + 原版命中/结束 FX 与音效降级；位置/朝向逐帧取自 XProjectileRuntime。
        /// </summary>
        private void HandlePlayerProjectileStarted(XProjectileRuntime runtime)
        {
            if (runtime == null || runtime.Data == null) return;

            var view = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(view.GetComponent<Collider>());
            view.name = "PlayerProjectile";
            float scale = Mathf.Clamp(runtime.Data.Radius * 2f, 0.2f, 1.6f);
            view.transform.localScale = Vector3.one * scale;
            view.transform.position = runtime.Position;

            Renderer renderer = view.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = runtime.Data.IsMagic
                    ? new Color(0.55f, 0.8f, 1f)
                    : new Color(1f, 0.85f, 0.5f);
            }

            if (!string.IsNullOrEmpty(runtime.Data.Audio))
                this.PlayProjectileAudio(runtime.Data.Audio, runtime.Data.Audio_Channel, runtime.Position);
            runtime.OnHitFx += key => this.PlayProjectileFx(key, runtime.Position);
            runtime.OnEndFx += key => this.PlayProjectileFx(key, runtime.Position);
            runtime.OnEndAudio += clip => this.PlayProjectileAudio(clip, runtime.Data.End_Audio_Channel, runtime.Position);

            var pv = new PlayerProjectileView { Runtime = runtime, View = view };
            _fxTimelines.Track(GameUI.Battle.XBattleFxKind.PlayerProjectile, -1,
                dt => this.TickPlayerProjectileOne(pv, dt));
            XDebug.singleton.AddLog("[投射物] 发射 ", runtime.Data.Type.ToString(),
                                    " v=", runtime.Data.Velocity.ToString("0.0"),
                                    " r=", runtime.Data.Radius.ToString("0.00"));
        }

        /// <summary>投射物命中/结束 FX：末段名走离线 ofx，缺失静默跳过。</summary>
        private void PlayProjectileFx(string fxPath, Vector3 position)
        {
            string key = FxKeyOf(fxPath);
            if (string.IsNullOrEmpty(key) || !EnsureSkillFxTemplate(key)) return;
            FxService.singleton.PlayAt(key, position, 0.6f);
        }

        /// <summary>
        /// 投射物音效：末段名走原版音效库。LongAttack 的 Audio/End_Audio 来自旧 bank，
        /// 离线 sounds 目录并不保证有同名 ogg（如 Ar_attack_EX4_02 系），
        /// 未命中则静默跳过，避免 AudioService 回落 AssetBundle 加载报错。
        /// 通道按原版语义区分：Motion=世界空间移动音（3D），其余（Skill/SkillCombine/Behit）=2D 技能音。
        /// 原版 FMOD 每个通道一个 emitter（新音会顶掉同通道旧音），当前 AudioSource 池无此互斥，属近似。
        /// </summary>
        private void PlayProjectileAudio(string clip, NewFramework.Platform.AudioChannel channel, Vector3 position)
        {
            string key = FxKeyOf(clip);
            if (string.IsNullOrEmpty(key)) return;
            string name = OriginalAudioClipLoader.SoundExists(key) ? key : OriginalAudioClipLoader.SoundPrefixMatch(key);
            if (string.IsNullOrEmpty(name)) return;
            string full = OriginalAudioClipLoader.KeyPrefix + name;
            if (channel == NewFramework.Platform.AudioChannel.Motion)
                NewFramework.Audio.AudioService.singleton.PlayOneShot(
                    full, new NewFramework.Platform.Vector3(position.x, position.y, position.z));
            else
                NewFramework.Audio.AudioService.singleton.PlayOneShot2D(full);
        }

        /// <summary>逐帧同步单个投射物视图（连发期间隐藏等待，结束销毁）；返回 false = 结束。</summary>
        private bool TickPlayerProjectileOne(PlayerProjectileView p, float deltaTime)
        {
            if (p.View == null || p.Runtime == null || !p.Runtime.IsActive)
            {
                if (p.View != null) Object.Destroy(p.View);
                return false;
            }
            if (!p.Runtime.IsShotActive)
            {
                if (p.View.activeSelf) p.View.SetActive(false);
                return true;
            }
            if (!p.View.activeSelf) p.View.SetActive(true);
            p.View.transform.position = p.Runtime.Position;
            Vector3 dir = p.Runtime.Direction;
            if (dir.sqrMagnitude > 0.0001f)
                p.View.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            return true;
        }

        /// <summary>
        /// orc 冲撞（P9-4.32）：dashattack 出手后沿方向匀速位移（3m/s×2m），
        /// 路径上进入命中距离时对玩家结算一次冲撞伤害（rate 1.0，走 Resolve 统一链路），
        /// 位移到玩家贴脸距离提前停止；期间锁面向与追击/普攻互斥（攻击动画 pending 已挡追击）。
        /// 返回 false = 本段结束（时间轴移除）。玩家死亡清空由 TickBattleFxTimelines 统一处理。
        /// </summary>
        private bool TickEnemyDashOne(EnemyDash d, float deltaTime)
        {
            if (d.Self == null || d.Self.IsDead) return false;
            if (_playerEntity == null || _playerEntity.IsDead) return false;
            Vector3 pos = d.Self.Position;
            Vector3 toPlayer = _playerEntity.Position - pos;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            // 冲撞命中：进入命中距离且本段未结算过
            if (!d.Hit && dist <= DungeonDashHitRange)
            {
                d.Hit = true;
                this.ResolvePlayerDamageWithHit(d.Self, DungeonDashRate, d.HitData);
            }

            // 位移：贴脸距离外推进，剩余距离耗尽结束
            if (d.Remaining > 0f && dist > DungeonDashStopRange)
            {
                float step = Mathf.Min(d.Speed * deltaTime, d.Remaining);
                if (dist > 0.001f) d.Dir = toPlayer / dist;   // 轻微追踪，避免冲过身后
                Vector3 next = pos + d.Dir * step;
                next.y = pos.y;
                // 竞技场边界：冲撞不允许把敌人推出场地
                Vector3 flat = new Vector3(next.x, 0f, next.z);
                if (flat.magnitude > DungeonArenaRadius)
                {
                    flat = flat.normalized * DungeonArenaRadius;
                    next.x = flat.x;
                    next.z = flat.z;
                }
                d.Self.Position = next;
                d.Remaining -= step;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 蓄力曲线位移推进（S3，原版 Charge/XChargeData）：曲线归一化采样 × 编译期距离
        /// （对齐玩家管线：Offset/SideOffset 存曲线末值、Height 存峰值，Sample 还原原版绝对值）。
        /// 曲线缺失回退线性（Sample 内部 Clamp01）；StandOnAtEnd 结束回贴施放起始高度。
        /// 返回 false = 本段结束（时间轴移除）。
        /// </summary>
        private bool TickEnemyChargeMoveOne(GameUI.Battle.EnemyChargeMove m, float deltaTime)
        {
            if (m.Self == null || m.Self.IsDead) return false;
            m.Elapsed += Mathf.Max(0f, deltaTime);
            float duration = Mathf.Max(0.05f, m.Data.End - m.Data.At);
            float t = Mathf.Clamp01(m.Elapsed / duration);

            float fwdDist = m.Data.Offset * ChargeSampler.Sample(m.Data.Curve_Forward, t);
            float sideDist = m.Data.SideOffset * ChargeSampler.Sample(m.Data.Curve_Side, t);
            Vector3 pos = m.StartPos + m.Forward * fwdDist + m.Right * sideDist;
            if (m.Data.Height > 0f && !string.IsNullOrEmpty(m.Data.Curve_Up))
                pos += Vector3.up * (m.Data.Height * ChargeSampler.SamplePeak(m.Data.Curve_Up, t));
            m.Self.Position = pos;

            if (t >= 1f)
            {
                if (m.Data.StandOnAtEnd) m.Self.Position = new Vector3(pos.x, m.StartPos.y, pos.z);
                return false;
            }
            return true;
        }

        /// <summary>销毁某敌人尚未清理的召唤物视觉（施法结束/打断/战斗重置时调用）。</summary>
        private void ClearEnemyMobs(int index)
        {
            for (int i = _enemyMobs.Count - 1; i >= 0; i--)
            {
                if (_enemyMobs[i].Src != index) continue;
                if (_enemyMobs[i].Go != null) UnityEngine.Object.Destroy(_enemyMobs[i].Go);
                _enemyMobs.RemoveAt(i);
            }
        }

        /// <summary>敌人出手时播放原版攻击动画（播完后由 Tick 回落待机）+ 原版刀光特效（P9-4.15）。</summary>
        private void PlayEnemyAttackAnim(int index, string animName = null)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null || slot.AnimPlayer == null || slot.Dead) return;
            slot.RunPending = false;
            string atk = !string.IsNullOrEmpty(animName) ? animName
                : !string.IsNullOrEmpty(slot.AttackAnim) ? slot.AttackAnim : DungeonEnemyAttackAnim;
            if (slot.AnimPlayer.Play(atk))
            {
                slot.AttackAnimPending = true;
            }

            // 原版刀光特效（缺失时 FxService 走程序化降级）
            if (slot.Target != null)
            {
                var t = slot.Target.transform;
                // 出手时面向玩家（P9-4.20）
                if (_playerEntity != null)
                {
                    Vector3 face = _playerEntity.Position - t.position;
                    face.y = 0f;
                    if (face.sqrMagnitude > 0.0001f) t.rotation = Quaternion.LookRotation(face.normalized, Vector3.up);
                }
                // 家族真版攻击 FX（P9-4.61）：命中导出即播真版（含远程箭光），
                // 缺失退全局刀光 hopgoblin_attack（FxService 程序化降级兜底）
                var fam = slot.FamilyIdx >= 0 && slot.FamilyIdx < DungeonEnemyFamilies.Length
                    ? DungeonEnemyFamilies[slot.FamilyIdx] : null;
                string familyFx = fam != null && !string.IsNullOrEmpty(fam.FxKey) ? fam.FxKey : DungeonEnemyFxName;
                // 段级 FX 覆盖（P9-4.68）：animName 命中家族 AttackPool[k] 时用 AttackPoolFxs[k]，
                // 空壳真版（如 niutou_chongfeng_yanchen）由下方 EnsureSkillFxTemplate 过滤回退
                if (fam != null && fam.AttackPool != null && fam.AttackPoolFxs != null && !string.IsNullOrEmpty(animName))
                {
                    for (int k = 0; k < fam.AttackPool.Length && k < fam.AttackPoolFxs.Length; k++)
                    {
                        if (animName == fam.AttackPool[k] && !string.IsNullOrEmpty(fam.AttackPoolFxs[k]))
                        {
                            familyFx = fam.AttackPoolFxs[k];
                            break;
                        }
                    }
                }
                if (!EnsureSkillFxTemplate(familyFx)) familyFx = DungeonEnemyFxKey;
                FxService.singleton.Play(familyFx, t, new Vector3(0f, 0.8f, 0.5f), 1f, 0.6f);
                if (slot.Ranged) return; // 远程射击仅箭光，无近战刀声音效（P9-4.22）

                // 原版攻击音效（P9-4.16/4.23，按家族；未就绪则本次跳过）
                string sndKey = !string.IsNullOrEmpty(slot.SndAttack) ? slot.SndAttack : DungeonEnemySndAttack;
                if (OriginalAudioClipLoader.IsLoaded(sndKey))
                {
                    var p = t.position;
                    NewFramework.Audio.AudioService.singleton.PlayOneShot("Original/" + sndKey,
                                                                          new NewFramework.Platform.Vector3(p.x, p.y, p.z));
                }
            }
        }

        /// <summary>
        /// 真版 FX 模板懒注册（P9-4.61 抽公共 + P9-4.63 空壳过滤 + P9-4.65 static 化供预热）：
        /// 离线导出命中（FxExists）且**有表现**（有材质节点或动画轨道）才 Build+RegisterTemplate（幂等）。
        /// 空壳真版（xiaolvpi_attack/Jz_putong 实锤：引用子 prefab 未打包）返回 false，
        /// 调用方走程序化降级，避免播空覆盖原有表现。
        /// </summary>
        private static bool EnsureSkillFxTemplate(string fxKey)
        {
            // 统一收口到 OriginalResLoader（过场/受击/技能共用同一套空壳过滤与懒注册）
            return OriginalResLoader.EnsureFxTemplate(fxKey);
        }

        /// <summary>FX 路径 → 模板键（末段名）。</summary>
        public static string FxKeyOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int k = path.LastIndexOf('/');
            return k >= 0 ? path.Substring(k + 1) : path;
        }

        /// <summary>
        /// 原版受击特效（XHitData.Fx）：仅当离线导出的 ofx 存在时播放，
        /// 缺失不降级成程序化发光球，避免每次普攻满屏假特效。
        /// Fx_Follow=true（缺省）且能拿到受击者模型时挂在目标身上；
        /// Fx_StickToGround=true 贴地播放（原版 3 条）。
        /// </summary>
        private void PlayHitFx(XHitData data, Vector3 position, Transform follow = null)
        {
            if (data == null || string.IsNullOrEmpty(data.Fx)) return;
            if (!EnsureSkillFxTemplate(data.Fx)) return;
            if (data.Fx_Follow && follow != null)
            {
                FxService.singleton.Play(data.Fx, follow, new Vector3(0f, 0.8f, 0f), 1f, 0.5f);
                return;
            }
            FxService.singleton.PlayAt(data.Fx, position + Vector3.up * (data.Fx_StickToGround ? 0.02f : 0.8f), 0.5f, 1f);
        }

        /// <summary>受击者模型挂点（玩家锚点 / 副本目标根），没有则返回 null（受击 FX 退世界位）。</summary>
        private Transform FindEntityModel(XCombatEntity entity)
        {
            if (entity == null) return null;
            if (entity == _playerEntity)
                return _playerAnchor != null ? _playerAnchor.transform : null;
            if (_enemyEntities != null && _dungeonTargets != null)
            {
                int count = Mathf.Min(_enemyEntities.Length, _dungeonTargets.Length);
                for (int i = 0; i < count; i++)
                    if (ReferenceEquals(_enemyEntities[i], entity) && _dungeonTargets[i] != null)
                        return _dungeonTargets[i].transform;
            }
            return null;
        }

        /// <summary>
        /// 战斗 FX 模板预热（P9-4.65）：进副本时预注册全部战斗用真版模板
        /// （15 技能全部 FX 条目 + 受击 FX + 5 家族攻击 FX），消首次释放 Build 卡顿；
        /// 空壳真版由 EnsureSkillFxTemplate 过滤（跳过）。
        /// </summary>
        public static void PreloadBattleFxTemplates()
        {
            SkillDataLoader.Init();
            for (int c = 0; c < PlayerClassSkills.Length; c++)
                foreach (var k in PlayerClassSkills[c])
                {
                    var sk = SkillDataLoader.Load(k);
                    if (sk == null) continue;
                    if (sk.fxs != null)
                        for (int i = 0; i < sk.fxs.Count; i++)
                            EnsureSkillFxTemplate(FxKeyOf(sk.fxs[i]));
                    if (!string.IsNullOrEmpty(sk.hitFx)) EnsureSkillFxTemplate(sk.hitFx);
                }
            for (int f = 0; f < DungeonEnemyFamilies.Length; f++)
                if (!string.IsNullOrEmpty(DungeonEnemyFamilies[f].FxKey))
                    EnsureSkillFxTemplate(DungeonEnemyFamilies[f].FxKey);
        }

        /// <summary>敌人死亡（P9-4.19）：播家族死亡动画（非循环，播完停留），延时收起模型。</summary>
        private void PlayEnemyDeathAnim(int index)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null) return;
            slot.Dead = true;
            slot.HitAnimPending = false;
            slot.RunPending = false;
            slot.FlyQueue = null;
            slot.RecoverQueue.Clear();
            if (slot.AnimPlayer == null) return;
            string dead = !string.IsNullOrEmpty(slot.DeadAnim) ? slot.DeadAnim : DungeonGoblinDeadAnim;
            float hold = DungeonDeathHold;
            var data = OriginalResLoader.LoadAnim(dead);
            if (data != null) hold += data.duration;
            slot.AnimPlayer.Play(dead);
            slot.DeathHideAt = Time.time + hold;
        }

        /// <summary>敌人受击硬直（P9-4.19/4.24）：按攻击方位选 front/left/right shiver 循环，硬直结束由 Tick 回待机；打断进行中的攻击动画。</summary>
        private void PlayEnemyHitAnim(int index, Vector3 attackerPos)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null || slot.AnimPlayer == null || slot.Dead) return;
            slot.RunPending = false;

            // 方向判定（P9-4.24/4.27）：攻击者在受击者本地坐标的左/右/正面，并记方向供恢复链用
            string hit = null;
            int hitDir = 0;
            Transform t = slot.Target != null ? slot.Target.transform : null;
            if (t != null)
            {
                Vector3 local = t.InverseTransformDirection(attackerPos - t.position);
                local.y = 0f;
                if (local.normalized.x < -0.45f && !string.IsNullOrEmpty(slot.HitLeftAnim))
                {
                    hit = slot.HitLeftAnim;
                    hitDir = 1;
                }
                else if (local.normalized.x > 0.45f && !string.IsNullOrEmpty(slot.HitRightAnim))
                {
                    hit = slot.HitRightAnim;
                    hitDir = 2;
                }
            }
            slot.HitDir = hitDir;
            if (string.IsNullOrEmpty(hit))
                hit = !string.IsNullOrEmpty(slot.HitFrontAnim) ? slot.HitFrontAnim : DungeonGoblinHitAnim;
            if (!slot.AnimPlayer.Play(hit, true)) return;
            slot.HitAnimPending = true;
            slot.AttackAnimPending = false;
        }

        /// <summary>浮空链（P9-4.24/4.25）：暴击/破甲触发 knockback→bounce→down(循环限时)→getup，由 Tick 推进；附带抛物线腾空+击退位移。</summary>
        private void StartEnemyFlyChain(int index, Vector3 knockDir, XHitData hit = null)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null || slot.AnimPlayer == null) return;
            string[] chain = null;
            if (slot.FamilyIdx >= 0 && slot.FamilyIdx < DungeonEnemyFamilies.Length)
                chain = DungeonEnemyFamilies[slot.FamilyIdx].FlyChain;
            if (chain == null || chain.Length == 0) return;

            slot.FlyQueue = new List<string>(chain);
            slot.HitAnimPending = false;
            slot.AttackAnimPending = false;
            slot.RunPending = false;
            slot.RecoverQueue.Clear();
            this.PlayFlySegment(index, slot.FlyQueue[0]);

            // 抛物线位移参数（P9-4.25）：上抛高度/前推距离优先取原版 Hit 数据
            knockDir.y = 0f;
            var state = new GameUI.Battle.XActorFlyState
            {
                Air = true,
                Start = Time.time,
                Dir = knockDir.sqrMagnitude > 0.0001f ? knockDir.normalized : Vector3.zero,
                Height = hit != null && hit.Height > 0f ? hit.Height : 0.5f,
                Offset = hit != null && hit.Offset > 0f ? hit.Offset : 0.6f,
            };
            var enemy = _enemyEntities != null && index < _enemyEntities.Length ? _enemyEntities[index] : null;
            state.HomeY = enemy != null ? enemy.Position.y : 0f;
            state.StartPos = enemy != null ? enemy.Position : Vector3.zero;
            slot.Fly = state;
        }

        /// <summary>播浮空链当前段；循环段（down）记限时，非循环段等自然播完。</summary>
        private void PlayFlySegment(int index, string seg)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null || slot.AnimPlayer == null) return;
            slot.AnimPlayer.Play(seg);
            var data = OriginalResLoader.LoadAnim(seg);
            if (slot.Fly == null) slot.Fly = new GameUI.Battle.XActorFlyState();
            slot.Fly.Until = data != null && data.loop ? Time.time + Mathf.Max(0.5f, data.duration) : 0f;
        }

        /// <summary>硬直结束的恢复链（P9-4.27）：按受击方向拼 {家族前缀}hit_{dir}_back/recover，两段都存在才返回。</summary>
        private string[] BuildEnemyRecoverChain(int index)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null) return null;
            int fi = slot.FamilyIdx;
            if (fi < 0 || fi >= DungeonEnemyFamilies.Length) return null;
            string prefix = DungeonEnemyFamilies[fi].HitPrefix;
            if (string.IsNullOrEmpty(prefix)) return null;
            string dir = slot.HitDir == 1 ? "left" : slot.HitDir == 2 ? "right" : "front";
            string back = prefix + dir + "_back";
            string recover = prefix + dir + "_recover";
            if (OriginalResLoader.LoadAnim(back) == null || OriginalResLoader.LoadAnim(recover) == null) return null;
            return new[] { back, recover };
        }

        /// <summary>翻滚大受击链（P9-4.28）：家族有 RollChain 才开；地面翻滚无抛物线位移。</summary>
        private void StartEnemyRollChain(int index)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null || slot.AnimPlayer == null) return;
            string[] chain = null;
            if (slot.FamilyIdx >= 0 && slot.FamilyIdx < DungeonEnemyFamilies.Length)
                chain = DungeonEnemyFamilies[slot.FamilyIdx].RollChain;
            if (chain == null || chain.Length == 0) return;

            slot.FlyQueue = new List<string>(chain);
            slot.HitAnimPending = false;
            slot.AttackAnimPending = false;
            slot.RunPending = false;
            slot.RecoverQueue.Clear();
            slot.Fly = new GameUI.Battle.XActorFlyState { Air = false, Until = 0f };
            slot.AnimPlayer.Play(chain[0]);
        }

        /// <summary>受击闪白（P9-4.28）：实例化材质开 Emission 过曝 0.08s，由 Tick 还原。</summary>
        private void FlashEnemyWhite(int index)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null) return;
            if (slot.FlashMats.Count == 0)
            {
                if (slot.Target == null) return;
                var smrs = slot.Target.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (var r in smrs)
                {
                    var m = r.material;   // 首次访问自动实例化
                    if (m != null) slot.FlashMats.Add(m);
                }
            }
            for (int m = 0; m < slot.FlashMats.Count; m++)
            {
                if (slot.FlashMats[m] == null) continue;
                slot.FlashMats[m].EnableKeyword("_EMISSION");
                slot.FlashMats[m].SetColor("_EmissionColor", new Color(2f, 2f, 2f, 1f));
            }
            slot.FlashUntil = Time.time + 0.08f;
        }

        /// <summary>注册原版 FX 模板（P9-4.15）：有离线导出数据用真版重建，否则保持降级。</summary>
        private static void RegisterOriginalFx()
        {
            if (!OriginalResLoader.FxExists(DungeonEnemyFxName)) return;
            var prefab = NativeResProvider.TryBuildFx(DungeonEnemyFxName);
            if (prefab == null) prefab = OriginalFxPlayer.Build(DungeonEnemyFxName);
            if (prefab == null) return;
            prefab.SetActive(false);
            Object.DontDestroyOnLoad(prefab);
            FxService.singleton.RegisterTemplate(DungeonEnemyFxKey, prefab);
        }

        /// <summary>空闲则起手，施法中则尝试连招输入（副本的自动攻击指令）。</summary>
        private void IssueAttackCommand()
        {
            if (this.PlayerDashing)
            {
                // 冲锋中：普攻不能出，攻击键由原版 CanCastAt_QTE 掩码接冲锋斩/冲击拳
                this.TryIssueQteAttack();
                return;
            }

            if (this.PlayerStunned)
            {
                // 眩晕（状态位 11）：正常攻击不可，只放行掩码含 11 的应急技（回避斩 / 自动格挡）
                this.TryIssueQteAttack();
                return;
            }

            if (_playerSkills != null)
            {
                if (Dungeon == null || !BattleActive || _playerEntity == null) return;
                if (!_autoBattle) this.FaceManualTarget();
                _playerSkills.TargetDistance = this.CurrentTargetDistance();
                string deny;
                if (_playerSkills.TryAttackInput(null, out deny)) return;
                // 普攻/连招没接上：按原版 QTE 位掩码接续（冲锋斩→冲锋连击、双飞腿→鹰击长空、回避斩）
                if (this.TryIssueQteAttack()) return;
                // 自动战斗追击途中越界是常态，不打扰；手动出手越界给一次抖动反馈
                if (deny == "OutOfRange")
                {
                    if (!_autoBattle) _feedbackUI?.RejectSlot(-1);
                    return;
                }
                XDebug.singleton.AddLog("[副本战斗] 普攻被拒: ", deny);
                _feedbackUI?.RejectSlot(-1);
                return;
            }
        }

        /// <summary>玩家自动接近当前目标：站到目标正面 1.5m，朝向目标（仅自动战斗；手动模式保持走位）。</summary>
        private void ApproachTarget()
        {
            if (!_autoBattle) return;

            XCombatEntity target = this.FindCurrentTarget();
            if (target == null || _playerEntity == null) return;

            bool moveLocked = _playerSkills != null && _playerSkills.IsMoveLocked;
            bool turnLocked = _playerSkills != null && _playerSkills.IsTurnLocked;

            if (!moveLocked)
            {
                Vector3 approach = target.Position + Vector3.back * DungeonEngageDistance;
                _playerEntity.Position = new Vector3(approach.x, target.Position.y, approach.z);
            }
            if (!turnLocked)
            {
                Vector3 dir = target.Position - _playerEntity.Position;
                _playerEntity.Forward = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
            }
        }

        /// <summary>
        /// 当前攻击目标：手动锁定的敌人优先（死亡/失效时解除），
        /// 否则取距离玩家最近的存活敌人（比固定取首个更符合手动操作直觉）。
        /// </summary>
        private XCombatEntity FindCurrentTarget()
        {
            if (_enemyEntities == null) return null;

            if (_manualTargetId >= 0 && _manualTargetId < _enemyEntities.Length)
            {
                XCombatEntity locked = _enemyEntities[_manualTargetId];
                if (locked != null && !locked.IsDead) return locked;
                _manualTargetId = -1;
            }

            XCombatEntity nearest = null;
            float best = float.MaxValue;
            Vector3 origin = _playerEntity != null ? _playerEntity.Position : Vector3.zero;
            for (int i = 0; i < _enemyEntities.Length; i++)
            {
                XCombatEntity enemy = _enemyEntities[i];
                if (enemy == null || enemy.IsDead) continue;
                float d = (enemy.Position - origin).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    nearest = enemy;
                }
            }
            return nearest;
        }

        /// <summary>敌人死亡：隐藏对应场景对象、计入击杀并上报任务/成就。</summary>
        private void HandleEntityDied(XCombatEntity attacker, XCombatEntity victim)
        {
            if (!BattleActive || Dungeon == null || victim == null || victim.Team != 1) return;

            // P2-2：击杀通知（触发击杀者 OnKill 类 Buff，来源与受击/伤害链路统一）
            if (attacker == _playerEntity) _playerBuffRuntime?.NotifyKill(victim);
            else this.FindEnemyBuffRuntime(attacker)?.NotifyKill(victim);

            // 死亡动画（P9-4.19）：播家族死亡动画，延时收起模型（替代立即隐藏）
            PlayEnemyDeathAnim(victim.Id);
            _feedbackUI?.RemoveEntity(victim.Id);
            _feedbackUI?.ShowHitFeedback("击败", false);
            // 敌人死亡音效（P9-4.16/4.23，按家族）
            GameUI.Battle.XBattleActorView deadSlot = this.EnemySlot(victim.Id);
            string deadSnd = deadSlot != null && !string.IsNullOrEmpty(deadSlot.SndDead)
                ? deadSlot.SndDead : DungeonEnemySndDead;
            if (OriginalAudioClipLoader.IsLoaded(deadSnd))
            {
                var p = victim.Position;
                NewFramework.Audio.AudioService.singleton.PlayOneShot("Original/" + deadSnd,
                                                                      new NewFramework.Platform.Vector3(p.x, p.y, p.z));
            }
            _battleKills++;
            GrantKillExp(victim);
            TaskService.singleton.ReportProgress(TaskEvents.Kill, 1);
            AchievementService.singleton.ReportProgress(AchievementEvents.Kill, 1);
            XDebug.singleton.AddLog("[GameUIFlow] 击杀目标: ", _battleKills.ToString(),
                                    "/", DungeonKillTarget.ToString());

            // S6 副本流转：击杀上报流程控制器，波次/房间推进与通关结算在事件里完成
            if (_dungeonDriver.Started) _dungeonDriver.NotifyEnemyKilled(victim.Id);

            if (_dungeonSettled) return;   // 通关已结算（HUD 已锁定），跳过下一目标刷新

            XCombatEntity next = this.FindCurrentTarget();
            float hp = next != null ? next.CurrentHp : DungeonEnemyHp;
            float maxHp = next != null ? next.MaxHp : DungeonEnemyHp;
            Dungeon.SetBattleFighting(_battleKills, DungeonKillTarget,
                                      Mathf.CeilToInt(hp), Mathf.CeilToInt(maxHp));
        }

        /// <summary>击杀经验：普通 40×等级，精英 ×3。</summary>
        private void GrantKillExp(XCombatEntity enemy)
        {
            if (_progression == null || enemy == null) return;
            long exp = 40L * Mathf.Max(1, enemy.Level);
            if (IsEliteEnemy(enemy.Id)) exp *= 3L;
            int levels = _progression.AddExp(exp);
            XDebug.singleton.AddLog("[数值成长] 获得经验 ", exp.ToString(),
                                    "，当前 Lv.", _progression.Level.ToString(),
                                    " (", _progression.Exp.ToString(), "/", _progression.ExpToNext.ToString(), ")");
            if (levels > 0) this.HandlePlayerLevelUp();
        }

        /// <summary>按家族配置判断该目标是否为精英。</summary>
        private bool IsEliteEnemy(int index)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            return slot != null && slot.FamilyIdx >= 0 && slot.FamilyIdx < DungeonEnemyFamilies.Length
                   && DungeonEnemyFamilies[slot.FamilyIdx].Elite;
        }

        /// <summary>升级：重算属性、保留血量比例、刷新 HUD 与存档。</summary>
        private void HandlePlayerLevelUp()
        {
            if (_progression == null) return;
            this.ApplyPlayerGrowth(_playerEntity, false);

            XDebug.singleton.AddLog("[数值成长] 升级! Lv.", _progression.Level.ToString(),
                                    " HP=", Mathf.RoundToInt(_playerEntity != null ? _playerEntity.MaxHp : 0f).ToString(),
                                    " 物攻=", Mathf.RoundToInt(_progression.Current.PhysicalAttack).ToString());
            if (Main != null && PlayerSession.HasSession)
            {
                PlayerInfo info = PlayerSession.Player;
                Main.SetPlayerInfo(info.Name, _progression.Level, info.Diamond);
            }
            Dungeon?.SetStatus("升级! Lv." + _progression.Level
                               + " EXP " + _progression.Exp + "/" + _progression.ExpToNext);
            PlayerSession.SetProgress(_progression.Level, _progression.Exp);
        }

        /// <summary>伤害结算后触发受击反馈：敌人硬直/击退，玩家打断施法。</summary>
        private void HandleDamageResolved(XCombatEntity attacker, XCombatEntity defender, DamageResult result)
        {
            if (attacker == null || defender == null) return;

            // Buff 反射/吸血/触发（P9-4.12）：玩家侧先结算自身攻防机制
            _playerBuffRuntime?.HandleResolved(attacker, defender, result);

            if (defender == _playerEntity)
            {
                float staggerScale = _playerSkills != null && _playerSkills.StrickenMask == XStrickenResponse.Half_Endure ? 0.5f : 1f;
                XHitData playerHit = _deferredPlayerHitData;
                // 表现半（S7-4）：位移反应/受击特效/受击链选择（样式判定器）/音效
                this.PlayPlayerHitPresentation(attacker, defender, result, playerHit, staggerScale);
                _feedbackUI?.ShowDamage(defender.Position, result.Damage, result.IsCritical);
                _feedbackUI?.ShowHitFeedback("受击", true);
                // 规则半：受击打断施法（霸体不断），P9-4.34 细分逻辑在表现半的样式判定里
                HandlePlayerDamaged(result);
                return;
            }

            // 敌人侧 Buff 机制（受击触发/反射）+ 仇恨累计
            this.FindEnemyBuffRuntime(defender)?.HandleResolved(attacker, defender, result);
            this.FindEnemyEnmity(defender)?.AddFromDamage(attacker, result.Damage);

            // 超甲（P9-4.12）：未破甲时只做轻微后仰；击破才走完整受击表现
            XSuperArmorRuntime armor = this.FindEnemySuperArmor(defender);
            bool fullHit = true;
            bool justBroken = false;
            if (armor != null)
            {
                XSuperArmorHitResult armorResult = armor.Absorb(result.Damage);
                fullHit = armorResult.Broken;
                justBroken = armorResult.JustBroken;
                if (justBroken)
                {
                    _feedbackUI?.ShowHitFeedback("破甲", false);
                    this.FindEnemyBuffRuntime(defender)?.ApplyById(DungeonBrokenBuffId, 1, attacker);
                    XDebug.singleton.AddLog("[副本战斗] 超甲击破: ", defender.Name,
                                            "，恢复 ", armor.Config.SuperArmorRecoveryValue.ToString("0"),
                                            "/", armor.Config.SuperArmorRecoveryInterval.ToString("0.0") + "s");
                }
            }

            // 玩家 6 槽技能：受击链延后到 HandleResultHit，按原版 Hit.State 选择
            bool deferToResult = _playerSkills != null && attacker == _playerEntity;
            if (deferToResult)
            {
                _deferredReactionEnemyId = defender.Id;
                _deferredReactionFullHit = fullHit;
                _deferredReactionBroken = justBroken;
            }

            // 表现半（S7-4）：击退反应/闪白/受击链选择（样式判定器）/音效
            if (fullHit) this.PlayEnemyHitPresentation(attacker, defender, result, justBroken, deferToResult);

            _feedbackUI?.ShowDamage(defender.Position, result.Damage, result.IsCritical);
            _feedbackUI?.SetEntityHp(defender.Id, defender.CurrentHp, defender.MaxHp, defender.Position);
            _feedbackUI?.ShowHitFeedback(result.IsCritical ? "暴击" : (fullHit ? "命中" : "格挡"), false);
        }

        /// <summary>
        /// 玩家受击表现半（S7-4/P4-2）：组装 Request（原版 Hit/霸体/动画态）经 XCombatFeedback
        /// 深模块派发到表现后端（位移反应/受击链/特效/音效）；样式判定收口在 XBattleHitStyleResolver。
        /// </summary>
        private void PlayPlayerHitPresentation(XCombatEntity attacker, XCombatEntity defender, DamageResult result,
                                               XHitData playerHit, float staggerScale)
        {
            var req = new GameUI.Battle.XCombatFeedback.Request
            {
                AttackerPosition = attacker.Position,
                DefenderPosition = defender.Position,
                DefenderId = defender.Id,
                DefenderModel = this.FindEntityModel(defender),
                Damage = result.Damage,
                IsCritical = result.IsCritical,
                Hit = playerHit,
                StaggerScale = staggerScale,
                Armored = PlayerSkillArmored,
                AnimReady = _playerOriginalAnim != null && _playerAnimAdapter != null,
                AnimBusy = _playerAnimBusy,
                ChainActive = _playerHitChain.Active,
                HeavyHitThreshold = DungeonHeavyHitThreshold,
                SndHit = DungeonEnemySndBeHit,
            };
            GameUI.Battle.XCombatFeedback.PlayPlayerHit(req, this.FeedbackPorts);
        }

        /// <summary>战斗反馈表现后端（P4-2）：宿主表现方法注入，CombatFeedback 模块派发；测试可换假后端。</summary>
        private GameUI.Battle.XCombatFeedback.Ports _feedbackPorts;

        private GameUI.Battle.XCombatFeedback.Ports FeedbackPorts
        {
            get
            {
                if (_feedbackPorts != null) return _feedbackPorts;
                _feedbackPorts = new GameUI.Battle.XCombatFeedback.Ports
                {
                    Sound = (name, pos) =>
                    {
                        if (string.IsNullOrEmpty(name) || !OriginalAudioClipLoader.IsLoaded(name)) return;
                        NewFramework.Audio.AudioService.singleton.PlayOneShot("Original/" + name,
                                                                              new NewFramework.Platform.Vector3(pos.x, pos.y, pos.z));
                    },
                    PlayerReactionHit = (pos, hit, scale) => _playerReaction?.ApplyHit(pos, hit, scale),
                    PlayerReactionFallback = (pos, scale) => _playerReaction?.Apply(pos, scale),
                    HitFx = (hit, position, follow) => this.PlayHitFx(hit, position, follow),
                    PlayerChain = (style, flyHeight) =>
                    {
                        switch (style)
                        {
                            case GameUI.Battle.XBattleHitStyle.Fly: this.StartPlayerHitChain(PlayerFlyChain, true, flyHeight); break;
                            case GameUI.Battle.XBattleHitStyle.Roll: this.StartPlayerHitChain(PlayerRollChain, false); break;
                            case GameUI.Battle.XBattleHitStyle.Front: this.StartPlayerHitChain(PlayerFrontChain, false); break;
                        }
                    },
                    PlayerBeHitFallback = () =>
                    {
                        _animationController?.PlayBeHit(XBeHitState_Animation.Hit_Back_Front);
                        _playerAnimBusy = true;
                    },
                    EnemyReaction = (id, attackerPos) =>
                    {
                        XCombatEntity e = _enemyEntities != null && id >= 0 && id < _enemyEntities.Length
                            ? _enemyEntities[id] : null;
                        if (e != null) this.FindEnemyReaction(e)?.Apply(attackerPos);
                    },
                    FlashWhite = id => this.FlashEnemyWhite(id),
                    EnemyFlyChain = (id, knockDir) => this.StartEnemyFlyChain(id, knockDir),
                    EnemyRollChain = id => this.StartEnemyRollChain(id),
                    EnemyHitAnim = (id, attackerPos) => this.PlayEnemyHitAnim(id, attackerPos),
                };
                return _feedbackPorts;
            }
        }

        /// <summary>
        /// 敌人受击表现半（S7-4/P4-2）：组装 Request（破甲/暴击/重击阈值/延后标记）经
        /// XCombatFeedback 深模块派发（击退反应/闪白/受击链/家族音效）；
        /// 玩家 6 槽技能路径延后由 HandleResultHit 按原版 Hit 数据选（deferToResult）。
        /// </summary>
        private void PlayEnemyHitPresentation(XCombatEntity attacker, XCombatEntity defender, DamageResult result,
                                              bool justBroken, bool deferToResult)
        {
            // 家族受击音效（P9-4.25）：槽位配置优先，回退全员值
            GameUI.Battle.XBattleActorView hitSlot = this.EnemySlot(defender.Id);
            string hitSnd = hitSlot != null && !string.IsNullOrEmpty(hitSlot.SndHit)
                ? hitSlot.SndHit : DungeonEnemySndBeHit;

            var req = new GameUI.Battle.XCombatFeedback.Request
            {
                AttackerPosition = attacker.Position,
                DefenderPosition = defender.Position,
                DefenderId = defender.Id,
                Damage = result.Damage,
                IsCritical = result.IsCritical,
                DeferToResult = deferToResult,
                JustBroken = justBroken,
                HeavyHitThreshold = DungeonHeavyHitThreshold,
                SndHit = hitSnd,
            };
            GameUI.Battle.XCombatFeedback.PlayEnemyHit(req, this.FeedbackPorts);
        }

        /// <summary>敌人战斗上下文（P2-3：旧数组访问器的统一入口）。</summary>
        private CombatContext EnemyContext(int index)
        {
            if (_enemyContexts != null && index >= 0 && index < _enemyContexts.Length) return _enemyContexts[index];
            if (_enemyEntities != null && index >= 0 && index < _enemyEntities.Length && _enemyEntities[index] != null)
                return _enemyEntities[index].Context;
            return null;
        }

        /// <summary>敌人战斗上下文（按实体；优先用索引数组，回退实体自身持有的 Context）。</summary>
        private CombatContext EnemyContext(XCombatEntity entity)
        {
            if (entity == null) return null;
            CombatContext byIndex = _enemyContexts != null && entity.Id >= 0 && entity.Id < _enemyContexts.Length
                ? _enemyContexts[entity.Id] : null;
            return byIndex ?? entity.Context;
        }

        private XBuffRuntime FindEnemyBuffRuntime(XCombatEntity entity)
        {
            return this.EnemyContext(entity)?.Buffs;
        }

        private XSuperArmorRuntime FindEnemySuperArmor(XCombatEntity entity)
        {
            return this.EnemyContext(entity)?.SuperArmor;
        }

        private XEnmityRuntime FindEnemyEnmity(XCombatEntity entity)
        {
            return this.EnemyContext(entity)?.Enmity;
        }

        /// <summary>玩家受击：按原版 StrickenMask 决定是否打断（Cease 可断，霸体/无敌不断）。</summary>
        private void HandlePlayerDamaged(DamageResult result)
        {
            bool interrupted = _playerSkills != null && _playerSkills.ActiveFlow != null
                                && _playerSkills.ActiveFlow.Interrupt();
            if (interrupted) _presentationSink?.OnSkillFinished();
            if (interrupted) this.EndPlayerScriptHooks();
            XDebug.singleton.AddLog("[副本战斗] 玩家受击，伤害 ",
                                    Mathf.RoundToInt(result.Damage).ToString(),
                                    interrupted ? "，技能被打断（硬直）"
                                                : (PlayerSkillArmored ? "，技能霸体未打断" : "，霸体/空闲未打断"));
        }

        private void HandlePlayerHpChanged(XCombatEntity entity, float hp, float maxHp)
        {
            if (Dungeon == null) return;
            Dungeon.SetPlayerHp(Mathf.CeilToInt(hp), Mathf.CeilToInt(maxHp));
        }

        /// <summary>MP HUD 刷新（S3）。</summary>
        private void RefreshManaHud(float current, float max)
        {
            Dungeon?.SetPlayerMp(Mathf.CeilToInt(current), Mathf.CeilToInt(max));
        }

        /// <summary>
        /// 玩家受击链入队（P9-4.34）：fly（暴击，带抛物线腾空）/roll（大伤）/front（普通）。
        /// 再次受击重置队列即时切新链；首段 clip 缺失安全降级（保持旧 PlayBeHit 路径由上层处理）。
        /// </summary>
        private void StartPlayerHitChain(string[] chain, bool air, float flyHeight = 0.5f)
        {
            if (_playerOriginalAnim == null || _playerAnimAdapter == null || chain == null || chain.Length == 0) return;
            var seg = OriginalResLoader.LoadAnim(MapPlayerAnimClip(chain[0]));
            if (seg == null) return;
            _playerRunPending = false;
            // S7-4：链队列/浮空状态迁入 _playerHitChain（按职业映射后登记）
            var mapped = new string[chain.Length];
            for (int i = 0; i < chain.Length; i++) mapped[i] = MapPlayerAnimClip(chain[i]);
            float airTime = 0f;
            if (air)
            {
                // 抛物线 airTime = 浮空链前两段时长和（原逻辑每帧重算，起链时算一次）
                var b = OriginalResLoader.LoadAnim(mapped.Length > 1 ? mapped[1] : null);
                airTime = Mathf.Max(0.1f, seg.duration + (b != null ? b.duration : 0.6f));
            }
            _playerHitChain.Begin(mapped, air, flyHeight, airTime, Time.time);
            if (_playerOriginalAnim.Play(mapped[0])) _playerAnimBusy = true;
        }

        /// <summary>玩家阵亡：停止战斗，播原版死亡动画（模型保留至复活重开时重建），恢复"复活再战"按钮。</summary>
        private void HandlePlayerDied(XCombatEntity entity)
        {
            if (!BattleActive || Dungeon == null) return;

            CancelQueuedSkillApproach();
            _castingPlayerSkillSlot = -1;
            DisposeBattleSkillMachine();
            StopBattleTick();

            // P9-4.33：真版死亡动画（非循环播完定格）；无模型时程序化降级不受影响
            if (_playerOriginalAnim != null) _playerOriginalAnim.Play(MapPlayerAnimClip(PlayerDeadAnim));
            _playerAnimBusy = false;
            _playerRunPending = false;

            Dungeon.SetBattleDefeated("玩家阵亡！点击「复活再战」重新开始");
            XDebug.singleton.AddLog("[副本战斗] 玩家阵亡，战斗终止（可复活重开）");
        }

        private XHitReaction FindEnemyReaction(XCombatEntity entity)
        {
            if (_enemyReactions == null || entity == null) return null;
            if (entity.Id < 0 || entity.Id >= _enemyReactions.Length) return null;
            return _enemyReactions[entity.Id];
        }

        // ============================================================
        //  表驱动默认数据（无 CSV 资源时等价于内置表）
        // ============================================================

        private static XSkillTableProvider CreateDefaultSkillTable()
        {
            var provider = new XSkillTableProvider();
            provider.SetRow(new BattleCommandTable.RowData { id = 1, name = "普攻一段", content = "ToJA_1_0" });
            provider.SetRow(new BattleCommandTable.RowData { id = 2, name = "普攻二段", content = "ToJA_2_0" });
            provider.SetRow(new BattleCommandTable.RowData { id = 3, name = "普攻三段", content = "ToJA_3_0" });
            return provider;
        }

        private static string _buffTableSource;

        /// <summary>Buff 表数据来源（"bufflist.bytes(N行)" / "builtin"），供测试与日志观测。</summary>
        public static string BuffTableSource
        {
            get
            {
                if (_buffTableSource == null)
                    _buffTableSource = ProbeBuffTableSource();
                return _buffTableSource;
            }
            private set { _buffTableSource = value; }
        }

        private static string ProbeBuffTableSource()
        {
            var table = new BuffTable();
            return OriginalTableLoader.TryLoad("bufflist", table, out int rows, out _)
                ? "bufflist.bytes(" + rows + "行)"
                : "builtin";
        }

        private static XBuffTableProvider CreateDefaultBuffTable()
        {
            var provider = new XBuffTableProvider();

            // 优先加载真实配置表（StreamingAssets/Tables/bufflist.bytes）
            var realTable = new BuffTable();
            if (OriginalTableLoader.TryLoad("bufflist", realTable, out int rows, out string error)
                && provider.Load(realTable))
            {
                BuffTableSource = "bufflist.bytes(" + rows + "行)";
                Debug.Log("[表] bufflist 真实表已加载: " + rows + " 行");
            }
            else
            {
                BuffTableSource = "builtin";
                Debug.LogWarning("[表] bufflist 真实表不可用，回退内置默认行: " + error);
            }

            // 副本自用 Buff 叠加在真实表之上（ID 9001/9002 不与真实表冲突）
            provider.SetRow(new BuffTable.RowData
            {
                BuffID = DungeonPlayerBuffId,
                BuffLevel = 1,
                BuffName = "副本强化",
                BuffDuration = 60f,
                BuffMergeType = 0,
                StackMaxCount = 1,
                BuffChangeAttribute = new CVSReader.Seq3ListRef<float>
                {
                    Items = new[] { (float)AttributeType.MaxHP, 0.1f, 1f },
                },

                // P9-4.12：减伤、图标/特效、标签、减 CD
                DamageReduce = new CVSReader.Seq2ListRef<double>
                {
                    Items = new[] { 0.0, 0.1 },
                },
                BuffIcon = "强化",
                BuffFx = XProceduralPresentationAssets.DemoFxKey,
                Tags = new uint[] { 1 },
                ReduceSkillCD = new CVSReader.Seq3ListRef<string>
                {
                    Items = new[] { DungeonComboSkillId.ToString(), "0.2", string.Empty },
                },
            });

            // 超甲击破时挂载的减益（无属性修正，仅表现/驱散）
            provider.SetRow(new BuffTable.RowData
            {
                BuffID = DungeonBrokenBuffId,
                BuffLevel = 1,
                BuffName = "破甲",
                BuffDuration = 3f,
                BuffMergeType = 0,
                StackMaxCount = 1,
                BuffSubType = 2,
                BuffIcon = "破甲",
                BuffClearType = 1,
                ClearTypes = new[] { 1, 2 },
            });
            return provider;
        }


        /// <summary>P9-4.51 职业技能轮换游标。</summary>
        // P4-3：PlayClassSkillFx（无引用的职业表现轮换）已删除，_skillFxIndex 随之清理

        // ---- P9-4.52：职业技能释放 + 冷却（S7-7：冷却/游标/缓放状态迁入 XBattleSkillAi）----

        /// <summary>S1 技能控制器（null = 回退旧 3 槽路径）。</summary>
        private PlayerSkillController _playerSkills;

        /// <summary>原版 Charge 位移增量跟踪（见 ApplyPlayerCharge）。</summary>
        private ISkillRuntime _chargeRuntime;
        private Vector3 _chargePrevOffset;

        /// <summary>施法前的地面高度：上抛曲线是相对它的离地偏移。</summary>
        private float _chargeBaseY;

        /// <summary>当前 Charge 段索引（段切换时重置偏移，避免位移被"拉回"）。</summary>
        private int _chargeSegment = -1;

        // ---- 玩家冲刺（原版按住式 dash）----

        /// <summary>冲刺键：按住持续冲锋，松开结束。</summary>
        private const KeyCode DashKey = KeyCode.LeftShift;

        /// <summary>冲刺位移数据（来自子技能 player_*_charge：Offset=300 / End=60 / 曲线）。</summary>
        private XSkillData _dashData;

        /// <summary>冲刺起手段（player_*_dash_start）：提供原版 DashState(21) 窗口，决定冲锋早期可接哪些技能。</summary>
        private XSkillData _dashStartData;

        /// <summary>冲刺主脚本（player_*_dash）：提供原版 ChargeState(22) 窗口（位移在子技能 charge 上）。</summary>
        private XSkillData _dashStateData;

        /// <summary>本轮冲锋接出的技能（冲锋斩/冲击拳）：其 DashAttackState(23) 窗口内可再接下一段。</summary>
        private SkillEntry _chargeAttackEntry;

        /// <summary>
        /// 原版 XQTEState 未命名的受控状态位（由掩码反推）：
        /// 11 = 眩晕（掩码出现于 回避斩 4030 / 自动格挡 8126，且有 Player_*_Stun 动画）；
        /// 12 = 定身类控制（仅自动格挡 8126 使用，属推断，接 Buff Root）。
        /// </summary>
        private const int QTEStateStun = 11;
        private const int QTEStateRoot = 12;
        private int _dashClassTag = -1;
        private ISkillRuntime _dashRuntime;
        private Vector3 _dashPrevOffset;
        private float _dashBaseY;
        private float _dashCooldownEnd;

        /// <summary>是否正在按住冲锋。</summary>
        private bool PlayerDashing => _dashRuntime != null;

        /// <summary>冲锋已进入循环段（原版 dash_start → dash/charge 两段表现）。</summary>
        private bool _dashRunPhase;
        private float _dashElapsed;
        private float _dashClipDuration;

        /// <summary>空中状态（原版 QTE=24 StayInAir）：技能期间角色离地。</summary>
        private bool _airborne;

        /// <summary>落地动画结束时刻（0 表示未在播）。</summary>
        private float _landingUntil;

        /// <summary>是否处于原版空中状态（QTE=24 窗口内）。</summary>
        public bool PlayerAirborne => _airborne;

        // 缓放技能（Busy/越界接近）状态机在 _skillAi（S7-7）

        /// <summary>当前施法是否霸体/无敌：完全由原版 StrickenMask 决定（Cease 可被打断）。</summary>
        private bool PlayerSkillArmored =>
            _playerSkills != null && _playerSkills.StrickenMask != XStrickenResponse.Cease;

        /// <summary>当前正在施放的技能槽（-1 无）：用于忽略对自身施法的重复点击。</summary>
        private int _castingPlayerSkillSlot = -1;

        /// <summary>AI 自动尝试期间的拒绝反馈抑制（避免追击时 HUD 抖动）。</summary>
        private bool _suppressSkillReject;

        private static readonly KeyCode[] SkillSlotKeys =
        {
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3,
            KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6,
        };

        /// <summary>已释放、等待 At 帧延迟结算的技能（S7-3：Delay 由时间轴调度，条目不再保存）。</summary>
        private sealed class PendingSkillHit
        {
            public float Rate;
            public string Key;
        }

        /// <summary>等待 XFxData At 时序延迟播放的真版 FX（P9-4.56）。</summary>
        private sealed class PendingSkillFx
        {
            public string FxKey;
            public float Dur;
            public bool Follow = true;
            /// <summary>骨骼挂点名末段（null=玩家锚点，P9-4.57）。</summary>
            public string Bone;
            /// <summary>原版 XFxData 放置参数（偏移/缩放/挂目标/贴地）。</summary>
            public Vector3 Offset;
            public Vector3 Scale = Vector3.one;
            public bool TargetBased;
            public bool StickToGround;
            /// <summary>原版 XFxData.Combined：属于组合技阶段，技能中断后不得再补播。</summary>
            public bool Combined;
        }

        // S7-3：_pendingSkillHits/_pendingSkillFxs/_pendingEliteWarnings 三个 List 池已收进
        // _fxTimelines（Schedule + HandleFxItem 分发），条目类型保留于此。

        /// <summary>精英 BOSS 技能预警结算排队（P9-4.76）：预警播完按距离结算伤害。</summary>
        private sealed class EliteWarning
        {
            public int Src;
            public float Dmg;
            /// <summary>原版预警技能的 Hit 数据（结算命中时决定受击表现）。</summary>
            public XHitData HitData;
            /// <summary>原版 XWarningData.AttackAll：true 时全场命中，不做距离校验。</summary>
            public bool AttackAll;
        }

        // ============================================================
        //  P9-4.52：职业技能按键释放 + 冷却
        // ============================================================

        /// <summary>技能 AI：空闲拍从游标槽起轮换尝试，有技能出手返回 true。</summary>
        private bool TryCastClassSkillAi()
        {
            for (int n = 0; n < GameUI.Battle.XBattleSkillAi.ClassSlotCount; n++)
            {
                int slot = _skillAi.SlotFromCursor(n, GameUI.Battle.XBattleSkillAi.ClassSlotCount);
                if (_skillAi.IsCoolingDown(slot)) continue;
                if (!this.IssueSkillCommand(slot)) continue;
                _skillAi.MarkCast(slot, GameUI.Battle.XBattleSkillAi.ClassSlotCount);
                return true;
            }
            return false;
        }

        /// <summary>S1 技能 AI：6 槽轮换，空闲帧尝试。</summary>
        private bool TryCastSkillAi()
        {
            if (_playerSkills == null) return false;
            _suppressSkillReject = true;
            try
            {
                for (int n = 0; n < GameUI.Battle.XBattleSkillAi.SkillSlotCount; n++)
                {
                    int slot = _skillAi.SlotFromCursor(n, GameUI.Battle.XBattleSkillAi.SkillSlotCount);
                    if (_playerSkills.CooldownRemaining(slot) > 0f) continue;
                    _playerSkills.TargetDistance = this.CurrentTargetDistance();
                    bool casted = slot == 0
                        ? _playerSkills.TryAttackInput(null, out _)
                        : _playerSkills.TryCastSlot(slot, out _);
                    if (!casted) continue;
                    _skillAi.MarkCast(slot, GameUI.Battle.XBattleSkillAi.SkillSlotCount);
                    return true;
                }
                return false;
            }
            finally
            {
                _suppressSkillReject = false;
            }
        }

        /// <summary>
        /// 原版技能前冲/上抛（XChargeData + Curve/… 曲线）：把当前技能运行时的 ChargeOffset
        /// 换算到角色前向/侧向/垂直。水平用增量平移，垂直用绝对赋值（上抛曲线即离地高度，
        /// 技能结束/取消或 StandOnAtEnd 时落回施法前的基准高度）。
        /// </summary>
        private void ApplyPlayerCharge()
        {
            if (_playerEntity == null || _playerEntity.IsDead) return;

            ISkillRuntime runtime = _playerSkills != null ? _playerSkills.ActiveRuntime : null;
            if (runtime != _chargeRuntime)
            {
                // 技能结束/切换/被打断：上抛位移必须落回地面，避免残留悬空
                if (_chargeRuntime != null)
                {
                    Vector3 landed = _playerEntity.Position;
                    landed.y = _chargeBaseY;
                    _playerEntity.Position = landed;
                }
                _chargeRuntime = runtime;
                _chargePrevOffset = Vector3.zero;
                _chargeBaseY = _playerEntity.Position.y;
                _chargeSegment = -1;
            }
            if (runtime == null) return;

            // 段切换时段内 Charge 会从 0 重新累计，必须清掉上一段的偏移，否则角色会被"拉回"
            int segment = runtime.Machine != null ? runtime.Machine.SegmentIndex : -1;
            if (segment != _chargeSegment)
            {
                _chargeSegment = segment;
                _chargePrevOffset = Vector3.zero;
            }

            this.ApplyChargeOffset(runtime.ChargeOffset, ref _chargePrevOffset, _chargeBaseY);
        }

        /// <summary>
        /// 把一次 Charge 偏移应用到玩家实体：水平增量平移 + 垂直绝对赋值 + 竞技场边界。
        /// 玩家技能与 dash 共用（dash 的位移由 player_*_charge 子技能提供）。
        /// </summary>
        private void ApplyChargeOffset(Vector3 current, ref Vector3 prevOffset, float baseY)
        {
            Vector3 delta = current - prevOffset;
            prevOffset = current;

            // 垂直：绝对赋值（外部若把 y 归地，下一帧会按曲线纠正回来）
            if (Mathf.Abs(delta.y) > 1e-6f || Mathf.Abs(current.y) > 1e-6f)
            {
                Vector3 lifted = _playerEntity.Position;
                lifted.y = baseY + current.y;
                _playerEntity.Position = lifted;
            }

            if (Mathf.Abs(delta.z) < 1e-6f && Mathf.Abs(delta.x) < 1e-6f) return;

            Vector3 forward = _playerEntity.Forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);

            Vector3 next = _playerEntity.Position + forward * delta.z + right * delta.x;
            next.y = _playerEntity.Position.y;
            // 圆形竞技场边界（与手动移动同一约束）
            Vector3 flat = new Vector3(next.x, 0f, next.z);
            if (flat.magnitude > DungeonArenaRadius)
            {
                flat = flat.normalized * DungeonArenaRadius;
                next.x = flat.x;
                next.z = flat.z;
            }
            _playerEntity.Position = next;
        }

        /// <summary>
        /// 玩家冲刺（原版按住式 dash）。数据链与原作一致：
        ///   player_*_dash（三段表现：dash_start / dash_mid / charge）本身没有位移，
        ///   位移与冷却都在子技能 player_*_charge 上：
        ///     Charge.Offset = 300（世界单位，即按住全程的总位移）
        ///     Charge.End    = 60 秒
        ///     Curve_Forward = 速度形状曲线（1.47s 内 6.15 幅度，按末值归一化）
        ///   单位校准：速度 = Offset / End = 5 单位/秒（世界单位＝米），
        ///   曲线只做形状调制，总位移精确等于 Offset，因此不需要额外缩放系数。
        /// </summary>
        private void UpdatePlayerDash(float deltaTime)
        {
            if (!BattleActive || _playerEntity == null || _playerEntity.IsDead)
            {
                this.EndPlayerDash(false);
                return;
            }

            if (_dashRuntime != null)
            {
                // 松开即结束（原版按住式冲锋；没有"松手后继续滑行"的数据）
                if (!Input.GetKey(DashKey))
                {
                    this.EndPlayerDash(true);
                    return;
                }

                _dashElapsed += deltaTime;
                _dashRuntime.Tick(deltaTime);
                if (!_dashRuntime.IsCasting)
                {
                    this.EndPlayerDash(true);
                    return;
                }

                // 原版两段表现：dash_start（起手，播完一次）→ dash_mid/charge（循环）
                if (!_dashRunPhase && _dashElapsed >= _dashClipDuration)
                {
                    _dashRunPhase = true;
                    this.PlayPlayerDashLoop();
                }

                this.ApplyChargeOffset(_dashRuntime.ChargeOffset, ref _dashPrevOffset, _dashBaseY);
                return;
            }

            if (!Input.GetKeyDown(DashKey)) return;
            if (Time.time < _dashCooldownEnd) return;
            // 眩晕/定身（状态位 11/12）期间不能起手冲锋
            if (this.PlayerStunned || this.PlayerRooted) return;

            // 技能施法中：只有原版 QTE=20（CanDash）窗口内才允许被冲刺取消
            ISkillFlow flow = _playerSkills != null ? _playerSkills.ActiveFlow : null;
            if (flow != null)
            {
                if (!flow.CanDashNow) return;
                _playerSkills.CancelActive(true);
                this.ResetPlayerSkillPresentation();
            }

            // 受击链中（浮空受击位 6/7/8）：dash 脚本的 CanCastAt_QTE 允许才可冲刺受身
            int hitMask = this.CurrentPlayerHitQTEStateMask();
            if (hitMask != 0)
            {
                this.EnsureDashData();
                XSkillLogicalData dashLogic = _dashStateData != null ? _dashStateData.Logical : null;
                if (dashLogic == null || !dashLogic.CanCastAtQTEAny(hitMask)) return;
                this.BreakPlayerHitChain();
            }

            this.StartPlayerDash();
        }

        /// <summary>
        /// 空中状态表现（原版 QTE=24 StayInAir）：技能在窗口内把角色置为"空中"，
        /// 该期间不做贴地、不吃地面推挤；窗口结束或被击断时补播落地动画。
        /// 腾空高度本身由技能动画/上抛曲线提供，这里只负责状态与落地收尾。
        /// </summary>
        private void UpdatePlayerAirState()
        {
            bool air = this.IsPlayerSkillInAir();

            if (air && !_airborne)
            {
                _airborne = true;
                _landingUntil = 0f;
            }
            else if (!air && _airborne)
            {
                _airborne = false;
                // 受击链/冲锋有自己的收尾，不抢动画
                if (!_playerHitChain.Active && !this.PlayerDashing && _landingUntil <= 0f)
                    this.PlayPlayerLanding();
            }

            if (_landingUntil > 0f && Time.time >= _landingUntil)
            {
                _landingUntil = 0f;
                _playerAnimBusy = false;
                _playerAnimAdapter?.PlayIdle(PlayerIdleAnim);
            }
        }

        /// <summary>当前施法技能是否处于原版 QTE=24（空中）窗口。</summary>
        private bool IsPlayerSkillInAir()
        {
            ISkillFlow flow = _playerSkills != null ? _playerSkills.ActiveFlow : null;
            if (flow == null || flow.Phase == XSkillPhase.Idle || flow.Data == null) return false;
            return flow.Data.Logical != null
                && flow.Data.Logical.QTEActive((int)XQTEState.StayInAir, flow.CastTime);
        }

        /// <summary>落地收尾动画（原版 *_jump_landing；缺失职业回退战士版）。</summary>
        private void PlayPlayerLanding()
        {
            if (_playerOriginalAnim == null || _playerAnimAdapter == null) return;

            string token = this.PlayerClassToken();
            string clip = "Player_" + token + "_jump_landing";
            if (!_playerOriginalAnim.Play(MapPlayerAnimClip(clip), false))
                _playerOriginalAnim.Play(MapPlayerAnimClip("Player_warrior_jump_landing"), false);

            _playerAnimBusy = true;
            _landingUntil = Time.time + Mathf.Clamp(_playerOriginalAnim.Duration, 0.15f, 1.0f);
        }

        /// <summary>技能被冲刺取消后的表现复位（动画回到待机、槽位清空）。</summary>
        private void ResetPlayerSkillPresentation()
        {
            _castingPlayerSkillSlot = -1;
            this.EndPlayerScriptHooks();
            _playerAnimBusy = false;
            _playerAnimAdapter?.PlayIdle(PlayerIdleAnim);
        }

        /// <summary>载入当前职业的冲刺位移数据（player_*_charge，强制加载跳过技能表过滤）。</summary>
        private void EnsureDashData()
        {
            int tag = Mathf.Clamp(_playerClass, 1, 5);
            if (_dashClassTag == tag && _dashData != null) return;

            _dashClassTag = tag;
            _dashData = null;
            _dashStartData = null;
            _dashStateData = null;
            string token = this.PlayerClassToken();

            SkillEntry entry;
            if (SkillLibrary.TryGetForced("player_" + token + "_charge", out entry) && entry.Data != null)
                _dashData = entry.Data;
            // 状态窗口在 dash 主脚本与 dash_start 子技能上（位移在 charge 子技能上，两者分工不同）
            if (SkillLibrary.TryGetForced("player_" + token + "_dash", out entry) && entry.Data != null)
                _dashStateData = entry.Data;
            if (SkillLibrary.TryGetForced("player_" + token + "_dash_start", out entry) && entry.Data != null)
                _dashStartData = entry.Data;
            // 除战士外，其它职业没有独立 charge 子技能，前冲位移内联在 dash 主脚本上
            if (_dashData == null && _dashStateData != null
                && _dashStateData.Charge != null && _dashStateData.Charge.Count > 0)
                _dashData = _dashStateData;
        }

        /// <summary>
        /// 冲锋期间的当前原版 QTE 状态位（取自脚本 QTEData）：
        /// 战士早期是 DashState(21)（dash_start 窗口）、之后 ChargeState(22)；
        /// 其余职业的 dash 主脚本直接声明 DashState(21)（0.233s 起）。
        /// </summary>
        private int CurrentDashQTEStateMask()
        {
            if (_dashRuntime == null) return 0;

            int mask = WindowStateMask(_dashStateData != null ? _dashStateData.Logical : null, _dashElapsed);
            mask |= WindowStateMask(_dashStartData != null ? _dashStartData.Logical : null, _dashElapsed);
            return mask;
        }

        /// <summary>
        /// 玩家受击状态位（原版 XQTEState 受击系列 1~10）：受击链当前段决定
        /// （被击飞瞬间 / 浮空 / 落地 / 起身 / 翻滚 / 硬直），冲刺（掩码 6,7,8）与受身技据此判断能否出手。
        /// </summary>
        private int CurrentPlayerHitQTEStateMask()
        {
            // S7-4：受击链状态迁入 _playerHitChain，QTE 状态位由链容器判定
            return _playerHitChain.QteStateMask();
        }

        /// <summary>脚本 QTEData 中覆盖 t 时刻的全部状态位（可同时成立多个）。</summary>
        private static int WindowStateMask(XSkillLogicalData logical, float t)
        {
            if (logical == null || logical.QTEData == null) return 0;
            int mask = 0;
            for (int i = 0; i < logical.QTEData.Count; i++)
            {
                XQTEData q = logical.QTEData[i];
                if (q == null || q.End <= q.At || t < q.At || t >= q.End) continue;
                if (q.QTE <= 0 || q.QTE >= 31) continue;
                mask |= 1 << q.QTE;
            }
            return mask;
        }

        /// <summary>
        /// 硬锁定状态（写回控制器，裁决槽位技能/普攻能否施放）：冲锋中 + 受击链。
        /// 施法中技能自己声明的 QTE 窗口（23/24/29 等）不进这里，只用于攻击键接续，
        /// 否则一个技能的 CanDash 窗口会把正常换技能也一并锁死。
        /// </summary>
        private int CurrentPlayerLockQTEStateMask()
        {
            int mask = this.CurrentDashQTEStateMask() | this.CurrentPlayerHitQTEStateMask();

            // 11/12：Buff 控制状态（眩晕 / 定身）。受控时正常技能一律被掩码拒绝，
            // 只放行掩码声明了这两个位的应急技（回避斩 4030 / 自动格挡 8126）。
            XBuffStateComponent buffState = _playerBuffRuntime != null ? _playerBuffRuntime.State : null;
            if (buffState != null)
            {
                if (buffState.IsStunned) mask |= 1 << QTEStateStun;
                if (buffState.IsRooted) mask |= 1 << QTEStateRoot;
            }
            return mask;
        }

        /// <summary>眩晕中：禁止移动与出手（原版被控状态）。</summary>
        private bool PlayerStunned =>
            _playerBuffRuntime != null && _playerBuffRuntime.State != null && _playerBuffRuntime.State.IsStunned;

        /// <summary>定身中：禁止移动（仍可出手）。</summary>
        private bool PlayerRooted =>
            _playerBuffRuntime != null && _playerBuffRuntime.State != null && _playerBuffRuntime.State.IsRooted;

        /// <summary>攻击键接续用的状态位：硬锁定状态 + 当前施法段自身声明的窗口。</summary>
        private int CurrentChainQTEStateMask()
        {
            return this.CurrentPlayerLockQTEStateMask() | SegmentWindowStateMask(_playerSkills != null ? _playerSkills.ActiveFlow : null);
        }

        /// <summary>
        /// 当前施法段自身声明的状态位：按段内时间判定（连段每段窗口独立，
        /// 原版 A1→13 / A2→14 / A3→15 / A4→16 等阶段位靠这里暴露）。
        /// </summary>
        private static int SegmentWindowStateMask(ISkillFlow flow)
        {
            if (flow == null || flow.Phase == XSkillPhase.Idle || flow.Data == null) return 0;
            XSkillLogicalData logical = flow.Data.GetSegmentLogical(flow.SegmentIndex);
            return WindowStateMask(logical, flow.SegmentTime);
        }

        /// <summary>
        /// 打断受击链（受身/冲刺起身）：清队列、停浮空抛物线、模型归地，
        /// 避免浮空高度继续被写回模型根。
        /// </summary>
        private void BreakPlayerHitChain()
        {
            if (!_playerHitChain.Active && !_playerHitChain.FlyActive) return;
            // S7-4：队列/浮空清理由链容器接管（不动 _playerAnimBusy：受身动作/技能动画已由调用方接管）
            _playerHitChain.Break(_playerModelRoot != null ? _playerModelRoot.transform : null);
            XDebug.singleton.AddLog("[副本战斗] 受击链被受身打断");
        }

        /// <summary>
        /// QTE 接续提示每帧刷新（原版 QTE_Key）：受击链/冲锋/浮空等特殊状态窗口激活且
        /// 存在可接技能时，屏幕显示"QTE→技能名（按键 N）"；窗口消失隐藏。
        /// </summary>
        private void TickQteHint()
        {
            if (_feedbackUI == null) return;

            string hint = null;
            if (Dungeon != null && BattleActive && _playerSkills != null)
            {
                int mask = this.CurrentChainQTEStateMask();
                if (mask != 0)
                {
                    // 接续歧义与 TryIssueQteAttack 同款：用 Ja 接续名消除，排除当前技能自身
                    string preferred = _chargeAttackEntry != null && _chargeAttackEntry.Raw != null
                        ? _chargeAttackEntry.Raw.jaNext
                        : null;
                    string current = _playerSkills.ActiveRuntime != null && _playerSkills.ActiveRuntime.Data != null
                        ? _playerSkills.ActiveRuntime.Data.Name
                        : null;
                    hint = SkillLibrary.BuildQteHint(Mathf.Clamp(_playerClass, 1, 5), mask, preferred, current);
                }
            }
            _feedbackUI.ShowQteHint(hint);
        }

        /// <summary>把玩家当前 QTE 状态集合写回控制器，供 CanCastAt_QTE 位掩码裁决施放许可。</summary>
        private void SyncPlayerQTEState()
        {
            if (_playerSkills == null) return;

            // 冲锋接出的技能结束后本轮接续即失效（下次冲锋重新开始）
            if (_playerSkills.ActiveFlow == null) _chargeAttackEntry = null;

            _playerSkills.QTEStateMask = this.CurrentPlayerLockQTEStateMask();
        }

        /// <summary>
        /// 特殊状态（冲锋中 21/22、冲锋攻击中 23、空中 24、双飞腿追击 29、浮空受击 1~10）下按攻击键接技能：
        /// 按原版 CanCastAt_QTE 位掩码在职业脚本里找可接的那一个
        /// （冲锋斩→冲锋连击、双飞腿→鹰击长空等）。
        /// </summary>
        private bool TryIssueQteAttack()
        {
            if (_playerSkills == null || _playerEntity == null) return false;
            if (Dungeon == null || !BattleActive) return false;

            int mask = this.CurrentChainQTEStateMask();
            if (mask == 0) return false;

            // 接续歧义用当前技能的 Ja 接续名消除（冲锋斩→冲锋连击、冲击拳→踢飞连击）；
            // 同时排除当前技能自身（同状态位下会命中自己，如冰锥刺声明 13 且掩码也含 13）
            string preferred = _chargeAttackEntry != null && _chargeAttackEntry.Raw != null
                ? _chargeAttackEntry.Raw.jaNext
                : null;
            string current = _playerSkills.ActiveRuntime != null && _playerSkills.ActiveRuntime.Data != null
                ? _playerSkills.ActiveRuntime.Data.Name
                : null;

            SkillEntry entry;
            if (!SkillLibrary.TryGetCastableAtQTE(Mathf.Clamp(_playerClass, 1, 5), mask, out entry, preferred, current)
                || entry == null)
                return false;

            _playerSkills.TargetDistance = this.CurrentTargetDistance();
            XSkillCastReject reject;
            if (!_playerSkills.TryCastExtra(entry, true, out reject))
            {
                XDebug.singleton.AddLog("[副本战斗] QTE 接技能被拒 ", entry.SkillId, " ", reject.ToString());
                return false;
            }

            // 冲锋中接技能：收起冲锋但不抢动画（动画由 OnCast 播放）
            if (this.PlayerDashing) this.EndPlayerDash(true, true);
            // 受击态被受身技打断：清受击链/浮空高度
            this.BreakPlayerHitChain();
            _chargeAttackEntry = entry;
            XDebug.singleton.AddLog("[副本战斗] QTE 接技能 ", entry.SkillId,
                                    "（QTE 状态位 ", mask.ToString(), "）");
            return true;
        }

        private bool StartPlayerDash()
        {
            this.EnsureDashData();
            if (_dashData == null || _dashData.Charge == null || _dashData.Charge.Count == 0) return false;

            var runtime = XSkillRuntimeFactory.Create(_dashData);
            runtime.CurveSampler = new OriginalChargeCurveSampler();
            runtime.AimDirection = _playerEntity.Forward;

            string reason;
            if (!runtime.TryCast(out reason)) return false;

            _dashRuntime = runtime;
            _dashPrevOffset = Vector3.zero;
            _dashBaseY = _playerEntity.Position.y;
            _dashRunPhase = false;
            _dashElapsed = 0f;
            _dashClipDuration = 0.3f;
            _chargeAttackEntry = null;

            // 原版 dash_start：起手动画只播一次，播完切到循环段
            if (_playerOriginalAnim != null)
            {
                string token = this.PlayerClassToken();
                string clip = "Player_" + token + "_dash";
                bool played = _playerOriginalAnim.Play(MapPlayerAnimClip(clip), false);
                if (!played)
                    played = _playerOriginalAnim.Play(MapPlayerAnimClip("Player_warrior_dash"), false);
                if (played)
                {
                    _dashClipDuration = Mathf.Clamp(_playerOriginalAnim.Duration, 0.1f, 1.2f);
                    _playerAnimBusy = true;
                }
            }
            return true;
        }

        /// <summary>冲锋循环段（原版 dash_mid / charge）：没有 charge 资源的职业回退 dash 循环。</summary>
        private void PlayPlayerDashLoop()
        {
            if (_playerOriginalAnim == null) return;
            string token = this.PlayerClassToken();
            string clip = "Player_" + token + "_charge";
            if (!_playerOriginalAnim.Play(MapPlayerAnimClip(clip), true))
            {
                clip = "Player_" + token + "_dash";
                if (!_playerOriginalAnim.Play(MapPlayerAnimClip(clip), true))
                    _playerOriginalAnim.Play(MapPlayerAnimClip("Player_warrior_charge"), true);
            }
            _playerAnimBusy = true;
        }

        /// <summary>
        /// 结束冲锋：落地、停动画、按原版 CoolDown（10s）计时。
        /// keepPresentation=true 时保留当前动画（冲锋中接技能，动画由新技能接管）。
        /// </summary>
        private void EndPlayerDash(bool applyCooldown, bool keepPresentation = false)
        {
            if (_dashRuntime == null) return;

            _dashRuntime.Cancel(false);
            _dashRuntime = null;
            _dashPrevOffset = Vector3.zero;
            _dashRunPhase = false;
            _dashElapsed = 0f;

            if (_playerEntity != null)
            {
                Vector3 p = _playerEntity.Position;
                p.y = _dashBaseY;
                _playerEntity.Position = p;
            }

            if (applyCooldown)
            {
                float cd = _dashData != null ? _dashData.Cooldown : 10f;
                _dashCooldownEnd = Time.time + Mathf.Max(0.5f, cd);
            }

            _playerAnimBusy = false;
            if (!keepPresentation) _playerAnimAdapter?.PlayIdle(PlayerIdleAnim);
        }

        /// <summary>
        /// 冲撞位移参数：优先取原版 Charge 曲线（末值=总距离，均值=速度）；
        /// 曲线缺失时回退到内置常量（旧行为）。
        /// </summary>
        private static void ResolveDashMotion(SkillDataLoader.XSkillData skill, out float distance, out float speed)
        {
            distance = DungeonDashDistance;
            speed = DungeonDashSpeed;
            if (skill == null || skill.charges == null || skill.charges.Count == 0) return;

            XChargeData charge = skill.charges[0];
            if (charge == null) return;
            float length = Mathf.Abs(OriginalChargeCurveSampler.EndValueOf(charge.Curve_Forward));
            float duration = OriginalChargeCurveSampler.DurationOf(charge.Curve_Forward);
            if (length < 0.1f) return;

            distance = length;
            if (duration > 0.1f) speed = Mathf.Max(0.5f, length / duration);
        }

        /// <summary>按当前职业构建 6 槽控制器；技能库为空则保持 null（回退旧路径）。</summary>
        private void RefreshPlayerSkills()
        {
            _playerSkills = null;
            int tag = Mathf.Clamp(_playerClass, 1, 5);
            var preferred = GameUIFlow.PlayerClassSkills[tag - 1];
            var controller = new PlayerSkillController(tag, preferred);

            bool any = false;
            for (int i = 0; i < controller.Slots.Length; i++)
            {
                if (controller.Slots[i] != null) { any = true; break; }
            }
            if (!any) return;

            controller.OnCast += this.HandlePlayerSkillCast;
            // 原版事件管线：Result 交给判定 sink，CameraEffect/Fx/Audio 交给表现 sink
            controller.RuntimePrepared += this.PreparePlayerSkillRuntime;
            controller.OnSegment += this.HandlePlayerSkillSegment;
            for (int i = 0; i < controller.Slots.Length; i++)
                this.PreparePlayerSkillRuntime(controller.GetRuntime(i), controller.Slots[i]);
            controller.OnRejected += this.HandlePlayerSkillRejected;

            // MP 接线（S3）：释放校验/扣除 + HUD 刷新
            if (_manaPool == null) _manaPool = new XManaPool();
            controller.Mana = _manaPool;
            controller.ManaCostResolver = entry => XManaPool.DefaultCost(entry.Category);
            controller.OnManaChanged += (cur, max) => this.RefreshManaHud(cur, max);
            this.RefreshManaHud(_manaPool.Current, _manaPool.Max);

            // 普攻整段结束复用旧路径的收尾（表现结束 + Buff 减 CD）
            var comboRuntime = controller.GetRuntime(0);
            if (comboRuntime != null)
            {
                comboRuntime.Machine.OnComboFinished += this.HandlePlayerComboFinished;
            }

            _playerSkills = controller;
            // 进本/换职业后起手不等待（原 CreateBattleSkillMachine 的行为）
            _attackInputTimer = DungeonAttackInterval;
        }

        /// <summary>运行时就绪（槽位与冲锋接技能共用）：挂判定/表现 sink 与原版 Charge 曲线采样。</summary>
        private void PreparePlayerSkillRuntime(ISkillRuntime runtime, SkillEntry entry)
        {
            XSkillStateMachine machine = runtime != null ? runtime.Machine : null;
            if (machine == null) return;
            runtime.CurveSampler = new OriginalChargeCurveSampler();
            if (_resultSink != null) machine.AddEventSink(_resultSink);
            if (_presentationSink != null) machine.AddEventSink(_presentationSink);

            // 原版 Chain（技能链）：At 时刻链式施放另一个技能脚本，仅接表现层
            var chainRuntime = runtime as XSkillRuntimeBase;
            if (chainRuntime != null)
            {
                chainRuntime.OnChain -= this.HandlePlayerSkillChain;
                chainRuntime.OnChain += this.HandlePlayerSkillChain;
            }

            // 原版 Script（Result 钩子）：段内 Result 事件触发时转发给当前施法的脚本钩子
            machine.OnSkillEventBegin -= this.HandlePlayerSkillEventBegin;
            machine.OnSkillEventBegin += this.HandlePlayerSkillEventBegin;
        }

        /// <summary>技能时间轴事件：仅把 Result 事件转发给原版脚本钩子（CallBomber 等）。</summary>
        private void HandlePlayerSkillEventBegin(XSkillTimelineEvent evt)
        {
            if (evt == null || evt.Type != XSkillEventType.Result) return;
            int segment = _playerSkills != null && _playerSkills.ActiveFlow != null
                ? _playerSkills.ActiveFlow.SegmentIndex : 0;
            // 伤害在判定 sink 内部结算，这里没有可读值，按 0 传入（原版 Result 钩子主要用技能/段信息）
            _playerScriptHooks?.Result(segment, 0f);
        }

        /// <summary>原版 XScriptData（P9-4.81）：本次施放绑定技能脚本钩子并触发 Start。</summary>
        private void BeginPlayerScriptHooks(SkillEntry entry)
        {
            this.EndPlayerScriptHooks();
            if (entry == null || entry.Data == null || entry.Data.Script == null) return;

            _playerScriptHooks = new XSkillScriptHooks(entry.Data);
            _playerScriptHooks.Begin();

            XScriptData script = entry.Data.Script;
            XDebug.singleton.AddLog("[技能脚本] ", entry.SkillId,
                                    " Start=", script.StartHook ?? "-",
                                    " Update=", script.UpdateHook ?? "-",
                                    " Result=", script.ResultHook ?? "-",
                                    " Stop=", script.StopHook ?? "-");
        }

        /// <summary>结束本次技能脚本生命周期（Stop 钩子），中断/结束/切段都走这里。</summary>
        private void EndPlayerScriptHooks()
        {
            _playerScriptHooks?.End();
            _playerScriptHooks = null;
        }

        /// <summary>任意技能换段：按条目记录的段动画播放（普攻 A1..A5、冲锋斩→冲锋连击）。</summary>
        private void HandlePlayerSkillSegment(int index, XSkillSegment segment, SkillEntry entry)
        {
            if (entry == null || entry.SegmentClips == null) return;
            if (index < 0 || index >= entry.SegmentClips.Length) return;
            string clip = entry.SegmentClips[index];
            if (string.IsNullOrEmpty(clip)) return;
            if (_playerOriginalAnim != null && _playerOriginalAnim.Play(clip, false)) _playerAnimBusy = true;
        }

        /// <summary>新路径普攻整段结束：表现收尾 + Buff 减 6 槽冷却。</summary>
        private void HandlePlayerComboFinished()
        {
            _presentationSink?.OnSkillFinished();

            float reduce = _playerBuffRuntime != null
                ? _playerBuffRuntime.GetReduceSkillCdSeconds(DungeonComboSkillId)
                : 0f;
            if (reduce > 0f && _playerSkills != null)
                for (int i = 0; i < 6; i++) _playerSkills.ReduceCooldown(i, reduce);
        }

        private void HandlePlayerSkillCast(int slot, SkillEntry entry)
        {
            // 成功起手即消费手动点击缓存，避免旧队列在技能结束后再补放一次
            _skillAi.CancelQueued();
            _castingPlayerSkillSlot = slot;
            // P2-2：技能施放通知（触发 OnSkillCast 类 Buff；id 仅作稳定标识）
            _playerBuffRuntime?.NotifySkillCast(entry != null && !string.IsNullOrEmpty(entry.SkillId)
                ? entry.SkillId.GetHashCode() : 0);
            // 原版 Script 钩子：按本次施放技能的数据重建并触发 Start
            this.BeginPlayerScriptHooks(entry);
            // 原版 Charge.AimTarget：本技能的蓄力/前冲朝当前目标（无目标时保持当前朝向）
            if (_playerSkills != null && _playerSkills.ActiveRuntime != null && _playerEntity != null)
            {
                Vector3 aim = _playerEntity.Forward;
                XCombatEntity aimTarget = this.FindCurrentTarget();
                if (aimTarget != null && !aimTarget.IsDead)
                {
                    Vector3 d = aimTarget.Position - _playerEntity.Position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.0001f) aim = d.normalized;
                }
                _playerSkills.ActiveRuntime.AimDirection = aim;
            }
            _feedbackUI?.PressSlot(slot);
            // 中文名优先（原版表无名字段，按脚本名映射）；未收录时保留原显示名
            _feedbackUI?.ShowSkillLabel(SkillLibrary.ChineseName(entry.SkillId) ?? entry.DisplayName);
            // 普攻动画由 OnSegmentStarted 逐段驱动，这里只处理主动技能首段
            // 部分 Ex/变体槽位原版表没有 clip（如战士 banyuezhan_ex），此时回退本职业普攻首段，
            // 保证点击技能图标一定有可见的角色动作，而不是"只出特效不见施法"。
            string castClip = entry.Clip;
            if (string.IsNullOrEmpty(castClip) && entry.Raw != null) castClip = entry.Raw.clip;
            if (string.IsNullOrEmpty(castClip))
            {
                var combos = PlayerClassCombos[Mathf.Clamp(_playerClass, 1, PlayerClassCombos.Length) - 1];
                if (combos != null && combos.Length > 0) castClip = combos[0];
            }
            if (entry.Category != SkillCategory.Combo &&
                _playerOriginalAnim != null && !string.IsNullOrEmpty(castClip))
            {
                // 播完由 TickEnemyAttacks 的 _playerAnimBusy 分支回待机，避免停在末帧
                if (_playerOriginalAnim.Play(castClip, false)) _playerAnimBusy = true;
            }
            if (entry.Raw != null)
            {
                this.PlayClassSkillFxOriginal(entry.Raw);
                this.PlayClassSkillSound(slot, entry.Raw);
            }
        }

        /// <summary>原版 Result 命中回调：伤害已由 XCombatSystem 结算，这里选择受击表现并刷新 HUD。</summary>
        private void HandleResultHit(XResultHit hit)
        {
            if (hit.Target == null) return;
            XCombatEntity target = hit.Target;

            bool deferred = _deferredReactionEnemyId == target.Id;
            bool fullHit = _deferredReactionFullHit;
            bool broken = _deferredReactionBroken;
            if (deferred) _deferredReactionEnemyId = -1;

            XDebug.singleton.AddLog("[副本战斗] 技能命中 ", target.Name,
                                    "，伤害 ", Mathf.RoundToInt(hit.Damage.Damage).ToString(),
                                    "，剩余 ", Mathf.CeilToInt(target.CurrentHp).ToString());
            if (target.IsDead || !BattleActive || Dungeon == null) return;
            if (deferred && fullHit) this.ApplyEnemyHitReaction(target, hit, broken);

            XCombatEntity current = this.FindCurrentTarget();
            if (current == null) return;
            Dungeon.SetBattleFighting(_battleKills, DungeonKillTarget,
                                      Mathf.CeilToInt(current.CurrentHp), Mathf.CeilToInt(current.MaxHp));
        }

        /// <summary>按原版 Hit 数据选择敌人受击表现：Hit_Fly→浮空链，Hit_Roll→翻滚链，其余→方向硬直。</summary>
        private void ApplyEnemyHitReaction(XCombatEntity target, XResultHit hit, bool broken)
        {
            int index = target.Id;
            XHitData data = hit.HitData;
            Vector3 knock = hit.Direction;
            if (knock.sqrMagnitude <= 0.0001f)
            {
                knock = target.Position - hit.Origin;
                knock.y = 0f;
            }

            XHitReaction reaction = this.FindEnemyReaction(target);
            this.PlayHitFx(data, target.Position, this.FindEntityModel(target));
            if (broken || (data != null && (data.State == XBeHitState.Hit_Fly || data.Height > 0f)))
            {
                // 浮空：位移由浮空链抛物线接管（高度/前推均取 Hit 数据）
                StartEnemyFlyChain(index, knock, data);
            }
            else if (data != null && data.State == XBeHitState.Hit_Roll)
            {
                // 翻滚：地面位移取 Hit.Offset
                reaction?.ApplyHit(hit.Origin, data, 1f);
                StartEnemyRollChain(index);
            }
            else
            {
                // 轻击/普通受击：清掉残留的浮空链，改用方向硬直 + 原版位移
                ClearEnemyFlyState(index);
                if (data != null) reaction?.ApplyHit(hit.Origin, data, 1f);
                else reaction?.Apply(hit.Origin);
                PlayEnemyHitAnim(index, hit.Origin);
            }
        }

        /// <summary>清掉敌人当前浮空链状态（切换到更轻的受击表现时调用）。</summary>
        private void ClearEnemyFlyState(int index)
        {
            GameUI.Battle.XBattleActorView slot = this.EnemySlot(index);
            if (slot == null) return;
            slot.FlyQueue = null;
            slot.Fly = null;
        }

        private void HandlePlayerSkillRejected(int slot, XSkillCastReject reject)
        {
            if (_suppressSkillReject) return;
            string hint = null;
            switch (reject)
            {
                case XSkillCastReject.CoolingDown: hint = "冷却中"; break;
                case XSkillCastReject.OutOfRange: hint = "距离太远"; break;
                case XSkillCastReject.Busy: hint = "施放中"; break;
                case XSkillCastReject.NoMana: hint = "魔力不足"; break;
            }
            if (!string.IsNullOrEmpty(hint)) _feedbackUI?.ShowSkillLabel(hint);
            if (reject == XSkillCastReject.CoolingDown || reject == XSkillCastReject.OutOfRange ||
                reject == XSkillCastReject.Busy || reject == XSkillCastReject.NoMana)
                _feedbackUI?.RejectSlot(slot);
            // 手动模式下点击被"当前技能未结束"拒绝时，记住该槽，当前技能播完自动接上，
            // 避免长技能（战士 3s+）期间连点技能图标完全没有反馈。
            if (reject == XSkillCastReject.Busy && !_autoBattle && slot >= 0 && slot != _castingPlayerSkillSlot)
            {
                _skillAi.QueueBusy(slot, Time.time);
            }
            // 手动越界：先自动走近，进入射程后补放（只针对已点名的槽，2 秒内有效）
            if (reject == XSkillCastReject.OutOfRange && !_autoBattle && slot >= 0)
            {
                _skillAi.QueueOutOfRange(slot, Mathf.Max(DungeonEngageDistance, ResolveSkillRange(slot)), Time.time);
            }
        }

        /// <summary>槽位射程（原版表 castRangeUpper；无数据时按近战距离）。</summary>
        private float ResolveSkillRange(int slot)
        {
            var slots = _playerSkills != null ? _playerSkills.Slots : null;
            if (slots != null && slot >= 0 && slot < slots.Length && slots[slot] != null &&
                slots[slot].Raw != null && slots[slot].Raw.castRangeUpper > 0f)
                return slots[slot].Raw.castRangeUpper;
            return DungeonEngageDistance;
        }

        /// <summary>手动越界后的自动接近：走到射程内即停，下一帧由缓存放技能（状态机在 XBattleSkillAi）。</summary>
        private void TickQueuedSkillApproach(float deltaTime)
        {
            if (!_skillAi.NeedApproach) return;

            XCombatEntity target = this.FindCurrentTarget();
            float dist = 0f;
            Vector3 dir = Vector3.zero;
            if (target != null && _playerEntity != null)
            {
                dir = target.Position - _playerEntity.Position;
                dir.y = 0f;
                dist = dir.magnitude;
            }

            bool blocked = _playerHitChain.Active || _playerEntity == null || _playerEntity.IsDead;
            var step = _skillAi.TickApproach(Time.time, blocked, target != null, dist);
            switch (step)
            {
                case GameUI.Battle.XQueuedApproachStep.Move:
                    if (dist > 0.001f) this.ApplyManualMove(dir / dist, deltaTime);
                    break;
                case GameUI.Battle.XQueuedApproachStep.Stop:
                    StopPlayerRun();
                    break;
            }
        }

        private void CancelQueuedSkillApproach()
        {
            _skillAi.CancelQueued();
        }

        /// <summary>缓存的技能点击：当前技能结束（ActiveMachine 为空）后补放一次，失败短暂重试。</summary>
        private void TickQueuedPlayerSkill()
        {
            if (!_skillAi.HasQueued) return;
            _skillAi.TickQueued(Time.time,
                _playerSkills != null ? _playerSkills.ActiveFlow : null,
                _playerSkills != null && BattleActive && _playerEntity != null && !_playerEntity.IsDead,
                slot =>
                {
                    // 重试期间抑制拒绝提示，避免每 0.2s 抖动一次 HUD
                    _suppressSkillReject = true;
                    try { return this.IssueSkillCommand(slot); }
                    finally { _suppressSkillReject = false; }
                });
        }

        private float CurrentTargetDistance()
        {
            XCombatEntity target = this.FindCurrentTarget();
            if (target == null || _playerEntity == null) return 0f;
            Vector3 d = target.Position - _playerEntity.Position;
            d.y = 0f;
            return d.magnitude;
        }

        private void RefreshSkillSlotHud()
        {
            for (int i = 0; i < 6; i++)
                _feedbackUI?.SetClassSkillCooldown(i, _playerSkills.CooldownRemaining(i), _playerSkills.CooldownTotal(i));

            // 普攻主槽（-1）显示 slot0 冷却
            _feedbackUI?.SetSkillCooldown(_playerSkills.CooldownRemaining(0), _playerSkills.CooldownTotal(0));

            ISkillFlow flow = _playerSkills != null ? _playerSkills.ActiveFlow : null;
            _feedbackUI?.SetComboStep(flow != null && flow.Phase != XSkillPhase.Idle ? flow.SegmentIndex : -1);
        }

        /// <summary>
        /// 释放指定槽位职业技能：冷却检查 → XSkillData 脚本 → 原版动画 →
        /// 进入冷却并登记 At 帧延迟结算。返回是否成功出手。
        /// </summary>
        private bool IssueSkillCommand(int slot)
        {
            // 眩晕（状态位 11）中不支持技能槽出手；应急技走攻击键的掩码接续
            if (this.PlayerStunned) return false;

            if (_playerSkills != null)
            {
                if (Dungeon == null || !BattleActive || _playerEntity == null) return false;
                if (!_autoBattle) this.FaceManualTarget();
                _playerSkills.TargetDistance = this.CurrentTargetDistance();
                // 槽 0 是普攻：走攻击输入以支持连招推进，其余走技能释放
                bool casted = slot == 0
                    ? _playerSkills.TryAttackInput(null, out _)
                    : _playerSkills.TryCastSlot(slot, out _);
                // 冲锋中只有 CanCastAt_QTE 掩码放行的技能会真正起手（控制器已裁决），
                // 起手成功后收起冲锋，动画交给技能
                if (casted && this.PlayerDashing) this.EndPlayerDash(true, true);
                // 受击态出手（受身技）：打断受击链，避免受击动画继续抢占
                if (casted && _playerHitChain.Active) this.BreakPlayerHitChain();
                return casted;
            }

            if (this.PlayerDashing) return false;   // 旧路径：冲锋期间不接受技能指令

            if (Dungeon == null || !BattleActive || _playerEntity == null || _enemyEntities == null) return false;
            if (slot < 0 || slot >= 3) return false;
            if (_skillAi.IsCoolingDown(slot))
            {
                _feedbackUI?.RejectSlot(slot); // P9-4.71：CD 中按下被拒抖动
                return false;
            }

            var keys = PlayerClassSkills[Mathf.Clamp(_playerClass, 1, PlayerClassSkills.Length) - 1];
            string key = keys != null && slot < keys.Length ? keys[slot] : null;
            var skill = string.IsNullOrEmpty(key) ? null : SkillDataLoader.Load(key);
            if (skill == null || string.IsNullOrEmpty(skill.clip)) return false;
            if (_playerOriginalAnim == null || !_playerOriginalAnim.Play(skill.clip, false)) return false;

            float total = skill.coolDown > 0f ? skill.coolDown : DungeonClassSkillDefaultCd;
            _skillAi.StartCooldown(slot, total);
            _fxTimelines.Schedule(GameUI.Battle.XBattleFxKind.SkillHit, -1,
                Mathf.Max(0.05f, skill.resultAt),
                new PendingSkillHit
                {
                    Rate = DungeonClassSkillRates[slot],
                    Key = key,
                });

            XDebug.singleton.AddLog("[副本战斗] 职业技能释放 slot ", slot.ToString(), " ", key,
                                    " -> ", skill.clip, " CD ", total.ToString("0.0"), "s");

            // P9-4.53：技能 FX + 音效（真版缺失走程序化/静默降级）
            this.PlayClassSkillFxOriginal(skill);
            this.PlayClassSkillSound(slot, skill);
            // P9-4.69：释放成功按压反馈；P9-4.71：技能名浮现
            _feedbackUI?.PressSlot(slot);
            _feedbackUI?.ShowSkillLabel(SkillLibrary.ChineseName(key)
                                        ?? (string.IsNullOrEmpty(skill.name) ? key : skill.name));
            return true;
        }

        /// <summary>
        /// 技能 FX（P9-4.54 真版 + P9-4.56 At 时序 + P9-4.57 End/Bone）：
        /// 离线导出命中（FxExists）则懒注册模板（OriginalFxPlayer.Build，幂等）；
        /// 播放时长取 End−At（End 缺省用总时长−At）；At>0.02s 延迟登记到期播，
        /// Bone 命中玩家模型骨骼则挂骨骼、否则玩家锚点。真版全缺时退回首条
        /// 程序化发光球降级（FxService 内建），保证可见。
        /// </summary>
        private void PlayClassSkillFxOriginal(SkillDataLoader.XSkillData skill, bool ignoreCombinedGate = false)
        {
            if (skill.fxs == null || skill.fxs.Count == 0) return;
            float total = Mathf.Clamp(skill.time > 0f ? skill.time : 1f, 0.5f, 3f);
            Transform anchor = this.EnsurePlayerAnchor().transform;
            bool played = false;
            int real = 0;
            int deferred = 0;

            for (int i = 0; i < skill.fxs.Count; i++)
            {
                string fxPath = skill.fxs[i];
                string fxKey = fxPath;
                int k = fxKey.LastIndexOf('/');
                if (k >= 0) fxKey = fxKey.Substring(k + 1);
                if (string.IsNullOrEmpty(fxKey)) continue;

                if (!EnsureSkillFxTemplate(fxKey)) continue;

                float at = skill.fxAts != null && i < skill.fxAts.Count ? skill.fxAts[i] : 0f;
                float end = skill.fxEnds != null && i < skill.fxEnds.Count ? skill.fxEnds[i] : 0f;
                string bone = skill.fxBones != null && i < skill.fxBones.Count ? skill.fxBones[i] : null;
                // P9-4.74：Follow 显式 false=世界位瞬时播放；缺省/true=跟随
                bool follow = skill.fxFollows == null || i >= skill.fxFollows.Count || skill.fxFollows[i];
                // 原版 XFxData 放置参数：偏移 / 缩放 / 挂目标 / 贴地 / Destroy_Delay
                Vector3 offset = skill.fxOffsets != null && i < skill.fxOffsets.Count ? skill.fxOffsets[i] : Vector3.zero;
                Vector3 fxScale = skill.fxScales != null && i < skill.fxScales.Count ? skill.fxScales[i] : Vector3.one;
                bool targetBased = skill.fxTargetBased != null && i < skill.fxTargetBased.Count && skill.fxTargetBased[i];
                bool stick = skill.fxStickToGround != null && i < skill.fxStickToGround.Count && skill.fxStickToGround[i];
                bool combinedFx = skill.fxCombined != null && i < skill.fxCombined.Count && skill.fxCombined[i];
                float destroyDelay = skill.fxDestroyDelays != null && i < skill.fxDestroyDelays.Count ? skill.fxDestroyDelays[i] : 0f;
                // 播放时长：Destroy_Delay 优先（原版字段），缺省 End−At，再缺省 总时长−At（下限 0.2s）
                float dur = destroyDelay > 0f ? destroyDelay : (end > at ? end - at : Mathf.Max(0.2f, total - at));

                if (at > 0.02f)
                {
                    _fxTimelines.Schedule(GameUI.Battle.XBattleFxKind.SkillFx, -1, at,
                        new PendingSkillFx
                        {
                            FxKey = fxKey, Dur = dur, Bone = bone, Follow = follow,
                            Offset = offset, Scale = fxScale, TargetBased = targetBased, StickToGround = stick,
                            Combined = combinedFx && !ignoreCombinedGate,
                        });
                    deferred++;
                }
                else
                {
                    this.PlaySkillFx(fxKey, bone, dur, follow, offset, fxScale, targetBased, stick);
                }
                real++;
                played = true;
            }

            if (!played)
            {
                // 真版全缺 → 首条名走程序化降级（ResolveTemplate miss 自动 PlayProcedural）
                string fb = skill.fxs[0];
                int j = fb.LastIndexOf('/');
                if (j >= 0) fb = fb.Substring(j + 1);
                FxService.singleton.Play(fb, anchor, new Vector3(0f, 1f, 0.3f), 1f, total);
            }
            XDebug.singleton.AddLog("[副本战斗] 技能 FX 真版 ", real.ToString(), "/", skill.fxs.Count.ToString(),
                                    " 条，At 延迟 ", deferred.ToString(), " 条，时长 ", total.ToString("0.0"), "s");
        }

        /// <summary>
        /// 单条技能 FX 播放（P9-4.58 + 原版 XFxData 放置参数）：
        /// Bone 命中骨骼 → 挂骨骼（本地偏移取 OffsetX/Y/Z，缩放取 ScaleX/Y/Z）；
        /// TargetBased → 挂在当前目标位置（原版 2 条，追踪类技能）；
        /// 未命中 → follow=锚点（无偏移时沿用历史补偿 (0,1,0.3)，有偏移按原版数据）；
        /// follow=false 或 StickToGround → 世界位一次性播放。
        /// </summary>
        private void PlaySkillFx(string fxKey, string bone, float dur, bool follow,
                                 Vector3 offset, Vector3 scale, bool targetBased, bool stick)
        {
            Transform anchor = this.EnsurePlayerAnchor().transform;

            if (targetBased)
            {
                XCombatEntity target = this.FindCurrentTarget();
                Vector3 world = (target != null ? target.Position : anchor.position) + offset;
                if (stick) world.y = anchor.position.y + 0.02f;
                FxHandle handle = FxService.singleton.Play(fxKey, null, Vector3.zero, scale, dur, null, false);
                if (handle != null && handle.Instance != null) handle.Instance.transform.position = world;
                return;
            }

            Transform mount = this.FindPlayerFxBone(bone);
            if (mount != null)
            {
                FxService.singleton.Play(fxKey, mount, offset, scale, dur, null, false);
                return;
            }

            // 未挂骨骼：原版无偏移时沿用历史地面补偿，保证脚下 FX 不埋地
            Vector3 local = offset.sqrMagnitude > 0.0001f ? offset : new Vector3(0f, 1f, 0.3f);
            if (stick) local.y = 0.02f;

            if (!follow)
            {
                Vector3 world = anchor.position + anchor.TransformVector(local);
                FxHandle handle = FxService.singleton.Play(fxKey, null, Vector3.zero, scale, dur, null, false);
                if (handle != null && handle.Instance != null) handle.Instance.transform.position = world;
                return;
            }
            FxService.singleton.Play(fxKey, anchor, local, scale, dur, null, false);
        }

        /// <summary>到期 FX 播放（P9-4.56）：骨骼挂点运行期取（P9-4.57/4.58），缺骨退玩家锚点。</summary>
        private void ProcessClassSkillFxOne(PendingSkillFx fx)
        {
            // 原版 XFxData.Combined：阶段 FX 只在组合技仍在施放时补播（中断/结束后不再出现）
            if (fx.Combined && !this.IsCombinedSkillActive()) return;
            this.PlaySkillFx(fx.FxKey, fx.Bone, fx.Dur, fx.Follow, fx.Offset, fx.Scale, fx.TargetBased, fx.StickToGround);
        }

        /// <summary>S7-3 统一入口：每帧推进全部延迟表现池（玩家死亡清空冲撞的全局守卫保留于此）。</summary>
        private void TickBattleFxTimelines(float deltaTime)
        {
            if (_playerEntity == null || _playerEntity.IsDead)
                _fxTimelines.CancelKind(GameUI.Battle.XBattleFxKind.EnemyDash);
            _fxTimelines.Tick(deltaTime, this.HandleFxItem);
        }

        /// <summary>S7-3 统一分发：延迟条目到期时按类型调原处理逻辑（第 4 步迁入 Presenter）。</summary>
        private void HandleFxItem(GameUI.Battle.XBattleFxItem item)
        {
            switch (item.Kind)
            {
                case GameUI.Battle.XBattleFxKind.EliteWarning:
                    this.ProcessEliteWarningOne((EliteWarning)item.Payload);
                    break;
                case GameUI.Battle.XBattleFxKind.SkillHit:
                    this.ProcessClassSkillHitOne((PendingSkillHit)item.Payload);
                    break;
                case GameUI.Battle.XBattleFxKind.SkillFx:
                    this.ProcessClassSkillFxOne((PendingSkillFx)item.Payload);
                    break;
            }
        }

        /// <summary>当前是否仍在施放组合技（原版 TypeToken=3）：XFxData.Combined 的补播条件。</summary>
        private bool IsCombinedSkillActive()
        {
            ISkillFlow flow = _playerSkills != null ? _playerSkills.ActiveFlow : null;
            return flow != null && flow.Data != null && flow.Data.Type == XSkillType.Combined;
        }

        /// <summary>
        /// 原版 XCastChain（P9-4.80）：At 时刻链式施放另一个技能脚本的表现。
        /// 实测仅学者「重磅炸弹」使用：0.5s → Monster_duck_bomb（组合技 start/loop/end）。
        /// 被链脚本是完整的技能数据（自带 FX/音效/组合阶段），这里只接表现层；
        /// 实体替换与伤害结算仍走父技能自身数据，不伪造被链技能的战斗判定。
        /// </summary>
        private void HandlePlayerSkillChain(XCastChain chain)
        {
            if (chain == null || string.IsNullOrEmpty(chain.Name)) return;

            var chained = SkillDataLoader.Load(chain.Name);
            if (chained == null)
            {
                XDebug.singleton.AddWarningLog("[技能链] 脚本缺失: ", chain.Name);
                return;
            }

            XDebug.singleton.AddLog("[技能链] ", chain.Name, " TemplateID ", chain.TemplateID.ToString());
            // 被链脚本的 FX 全部属组合阶段（实测 364/364），这里按"链式组合技正在播放"处理，不做 Combined 门控
            this.PlayClassSkillFxOriginal(chained, true);
            if (!string.IsNullOrEmpty(chained.audioClip))
                this.PlayChainedSkillAudio(chained.audioClip, chained.audioChannel);
        }

        /// <summary>被链技能的释放音效（按原版通道播放；同通道新音停旧音）。</summary>
        private void PlayChainedSkillAudio(string clip, string channel)
        {
            string name = this.PickSkillSoundVariant(clip);
            if (string.IsNullOrEmpty(name)) return;
            NewFramework.Audio.AudioService.singleton.PlayOneShot2DOnChannel(
                OriginalAudioClipLoader.KeyPrefix + name,
                string.IsNullOrEmpty(channel) ? "Skill" : channel);
        }

        /// <summary>精英 BOSS 技能预警结算（P9-4.76）：预警期结束，玩家仍在施法者 3.5m 内则吃伤害。</summary>
        private void ProcessEliteWarningOne(EliteWarning w)
        {
            if (!BattleActive || _playerEntity == null || _playerEntity.CurrentHp <= 0) return;
            GameUI.Battle.XBattleActorView srcSlot = this.EnemySlot(w.Src);
            if (srcSlot != null && srcSlot.Dead) return;
            if (w.Src < 0 || _enemyEntities == null || w.Src >= _enemyEntities.Length || _enemyEntities[w.Src] == null) return;
            Vector3 srcPos = srcSlot != null && srcSlot.Target != null
                ? srcSlot.Target.transform.position : _enemyEntities[w.Src].Position;
            float dist = Vector3.Distance(srcPos, _playerEntity.Position);
            // 原版 XWarningData.AttackAll=true：全场命中，不做距离校验
            if (w.AttackAll || dist <= 3.5f)
            {
                // w.Dmg 是设计上的固定伤害值（P9-4.76：25 点），而结算的倍率参数按
                // "物攻×倍率"计算——直接传会把 25 当 25 倍放大成致命伤害，这里换算成等价倍率
                float atk = _enemyEntities[w.Src].Attributes.GetFinal(AttributeType.PhysicalAttack);
                float rate = atk > 0.01f ? w.Dmg / atk : 0f;
                this.ResolvePlayerDamageWithHit(_enemyEntities[w.Src], rate, w.HitData);
                XDebug.singleton.AddLog("[副本战斗] 精英 BOSS 技能结算: ",
                                        w.AttackAll ? "AttackAll 全场" : "玩家距离 " + dist.ToString("0.0") + "m 内",
                                        " → 受伤 ", w.Dmg.ToString("0"));
            }
        }

        /// <summary>
        /// 玩家模型骨骼挂点（P9-4.57）：按名末段精确匹配；模型未建/名字空/未命中
        /// 返回 null（调用方退玩家锚点）。Bone 原文可为路径（取末段）或独立挂点名。
        /// </summary>
        private Transform FindPlayerFxBone(string bone)
        {
            if (string.IsNullOrEmpty(bone) || _playerModelRoot == null) return null;
            string name = bone;
            int i = name.LastIndexOf('/');
            if (i >= 0) name = name.Substring(i + 1);
            if (string.IsNullOrEmpty(name)) return null;
            foreach (Transform t in _playerModelRoot.GetComponentsInChildren<Transform>())
                if (t.name == name) return t;
            // P9-4.70 武器骨别名：脚本用 *_weapon 短名（zhanshi_weapon），实骨带装扮前缀
            // （wa_costume_myth_a01_sword_weapon）→ 尾缀 _weapon 唯一回退
            if (name.EndsWith("_weapon"))
            {
                foreach (Transform t in _playerModelRoot.GetComponentsInChildren<Transform>())
                    if (t.name.EndsWith("_weapon")) return t;
            }
            return null;
        }

        /// <summary>
        /// 技能音效（P9-4.53 + P9-4.60 变体轮换）：统一走前缀族变体池
        /// （exact 主名也入池；优先 _cry* 喊声变体，原版释放喊声按枚随机轮换；
        /// 无 cry 用全池）→ 池空降级职业三段挥剑音。
        /// </summary>
        private void PlayClassSkillSound(int slot, SkillDataLoader.XSkillData skill)
        {
            string name = this.PickSkillSoundVariant(skill.audioClip)
                          ?? PlayerSwordSndCombo[Mathf.Clamp(slot, 0, PlayerSwordSndCombo.Length - 1)];
            // 原版 XAudioData.Channel：Skill / SkillCombine 各占一个通道，同通道新音停旧音
            string channel = skill != null && !string.IsNullOrEmpty(skill.audioChannel) ? skill.audioChannel : "Skill";
            NewFramework.Audio.AudioService.singleton.PlayOneShot2DOnChannel(
                OriginalAudioClipLoader.KeyPrefix + name, channel);
            XDebug.singleton.AddLog("[副本战斗] 技能音效 ", name, " 通道 ", channel);
        }

        /// <summary>
        /// 前缀族变体挑一枚（P9-4.60）：exact 存在时由调用方直接用（不进本方法）；
        /// cry 变体（原版释放喊声 _cry1/_cry2/…）优先随机，无 cry 退全池随机；空池 null。
        /// </summary>
        private string PickSkillSoundVariant(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return null;
            var variants = OriginalAudioClipLoader.SoundVariants(clip);
            if (variants.Count == 0) return null;

            var cries = new List<string>();
            foreach (var v in variants)
                if (v.ToLowerInvariant().Contains("_cry")) cries.Add(v);

            var pool = cries.Count > 0 ? cries : variants;
            return pool[UnityEngine.Random.Range(0, pool.Count)];
        }

        /// <summary>到期技能按 XSkillData 判定参数做扇形范围结算（伤害反馈走 OnDamageResolved 统一路径）。</summary>
        private void ProcessClassSkillHitOne(PendingSkillHit hit)
        {
            this.ResolveClassSkillHit(hit);
        }

        private void ResolveClassSkillHit(PendingSkillHit hit)
        {
            if (!BattleActive || _combatSystem == null || _playerEntity == null || _enemyEntities == null) return;

            var skill = SkillDataLoader.Load(hit.Key);
            float range = skill != null && skill.resultRange > 0f ? skill.resultRange : 2.5f;
            float angle = skill != null && skill.resultScope > 0f ? skill.resultScope : DungeonSectorAngle;

            ApproachTarget();
            XHitQuery query = XHitQuery.Sector(_playerEntity.Position, _playerEntity.Forward, range, angle);
            int hitCount = _combatSystem.ResolveArea(_playerEntity, query, _enemyEntities, hit.Rate);
            XDebug.singleton.AddLog("[副本战斗] 职业技能命中 ", hit.Key, "：",
                                    hitCount.ToString(), " 个目标（范围 ", range.ToString("0.0"), "m）");

            // 受击 FX（P9-4.63）：命中时在群体中心播 XSkillData.hitFx（Jz_putong 等）；
            // 真版空壳（renderers=0 且无动画轨道）跳过，避免播空
            if (hitCount > 0 && skill != null && !string.IsNullOrEmpty(skill.hitFx))
                this.PlayHitFxAt(skill.hitFx,
                                 _playerEntity.Position + _playerEntity.Forward * (range * 0.6f));
        }

        /// <summary>
        /// 受击 FX（P9-4.63）：真版模板懒注册 + 世界位播放；空壳真版
        /// （全节点无材质且无动画轨道，Jz_putong 实锤）跳过不播。
        /// </summary>
        private void PlayHitFxAt(string fxKey, Vector3 worldPos)
        {
            if (string.IsNullOrEmpty(fxKey)) return;
            var data = OriginalResLoader.LoadFx(fxKey);
            if (data != null && OriginalResLoader.FxHasNoPresentation(data)) return;
            if (!EnsureSkillFxTemplate(fxKey)) return;
            FxService.singleton.PlayAt(fxKey, worldPos, 0.6f);
        }

        private void StartBattleTick()
        {
            if (_battleTickId != 0) return;
            // 每帧推进状态机；攻击指令的 0.7s 节拍在 HandleBattleTick 内部累计
            _battleTickId = TickManager.singleton.Register(HandleBattleTick, 0, 0f);
        }

        private void StopBattleTick()
        {
            if (_battleTickId == 0) return;
            TickManager.singleton.Unregister(_battleTickId);
            _battleTickId = 0;
            // 战斗停止时回收飞行中的箭矢（P9-4.31）与冲撞（P9-4.32）
            // S7-3：视图销毁保持原语义，列表清空统一收进 _fxTimelines
            _fxTimelines.ForEach(XBattleFxKind.EnemyArrow, o =>
            {
                var a = o as EnemyArrow;
                if (a != null && a.View != null) Object.Destroy(a.View);
            });
            _fxTimelines.ForEach(XBattleFxKind.PlayerProjectile, o =>
            {
                var p = o as PlayerProjectileView;
                if (p != null && p.View != null) Object.Destroy(p.View);
            });
            _fxTimelines.Clear();
        }

        /// <summary>副本结算：停止自动攻击、发放奖励并锁定战斗按钮（返回按钮仍可用）。</summary>
        private void SettleDungeonBattle()
        {
            if (_dungeonSettled) return;   // 同一轮副本只结算一次，避免重复发奖
            _dungeonSettled = true;

            // 通关奖励经验（S3）：每轮副本只发一次
            if (!_clearExpGranted && _progression != null)
            {
                _clearExpGranted = true;
                long clearExp = 80L * Mathf.Max(1, _progression.Level);
                int clearLevels = _progression.AddExp(clearExp);
                XDebug.singleton.AddLog("[数值成长] 通关奖励经验 ", clearExp.ToString(),
                                        "，当前 Lv.", _progression.Level.ToString());
                if (clearLevels > 0) this.HandlePlayerLevelUp();
                PlayerSession.SetProgress(_progression.Level, _progression.Exp);
            }

            DisposeBattleSkillMachine();
            DisposeBattlePresentation();
            StopBattleTick();

            TaskService.singleton.ReportProgress(TaskEvents.DungeonClear, 1);
            AchievementService.singleton.ReportProgress(AchievementEvents.DungeonClear, 1);
            LoginService.singleton.AddDiamond(DungeonRewardDiamond);
            Dungeon.SetBattleSettled("副本通关！奖励 +" + DungeonRewardDiamond + " 钻石");
            XDebug.singleton.AddLog("[GameUIFlow] 副本结算: +", DungeonRewardDiamond.ToString(),
                                    " 钻石，当前钻石=", LoginService.singleton.Player.Diamond.ToString());

            XAnalyticsService.Instance.Log(XAnalyticsEvent.Settle,
                                           "scene", DungeonScene,
                                           "kills", _battleKills.ToString(),
                                           "reward", DungeonRewardDiamond.ToString(),
                                           "diamond", LoginService.singleton.Player.Diamond.ToString());
        }

        // ============================================================
        //  副本目标（Dungeon 场景内的 Cube0..N）
        // ============================================================

        private void CacheDungeonTargets()
        {
            var found = new List<GameObject>();
            var scene = SceneManager.GetSceneByName(DungeonScene);
            if (scene.IsValid() && scene.isLoaded)
            {
                GameObject[] roots = scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                    CollectDungeonTargets(roots[i].transform, found);
            }

            _dungeonTargets = found.ToArray();
            // S7-6：平行数组已删除，静态配置与运行态全部由视图持有
            AttachOriginalModels(_dungeonTargets);
            XDebug.singleton.AddLog("[GameUIFlow] 副本目标数量: ", _dungeonTargets.Length.ToString());
        }

        /// <summary>
        /// 给副本目标挂原版模型（P9-4.14）。S7-2/6：装配逻辑在 XBattlePresenter.AttachEnemyViews，
        /// 此处只创建视图上下文并调用装配器（装配产物即唯一数据源）。
        /// </summary>
        private void AttachOriginalModels(GameObject[] targets)
        {
            if (targets == null) return;

            _battleView = new GameUI.Battle.XBattleViewContext();
            GameUI.Battle.XBattlePresenter.AttachEnemyViews(targets, _battleView);
        }

        /// <summary>S7-6：槽位视图（敌人表现状态的唯一读写入口，索引 = 槽位 = 实体 Id）。</summary>
        private GameUI.Battle.XBattleActorView EnemySlot(int index)
        {
            return _battleView != null ? _battleView.GetEnemy(index) : null;
        }

        /// <summary>槽位待机 clip 名（家族未配置时回退 goblin）。</summary>
        private static string EnemyIdleClip(GameUI.Battle.XBattleActorView view)
        {
            return view != null && !string.IsNullOrEmpty(view.IdleAnim) ? view.IdleAnim : DungeonEnemyIdleAnim;
        }

        private static void CollectDungeonTargets(Transform parent, List<GameObject> found)
        {
            if (parent.name.StartsWith(DungeonTargetPrefix)) found.Add(parent.gameObject);

            for (int i = 0; i < parent.childCount; i++)
                CollectDungeonTargets(parent.GetChild(i), found);
        }

        private void SetDungeonTargetsActive(bool active)
        {
            if (_dungeonTargets == null) return;

            for (int i = 0; i < _dungeonTargets.Length; i++)
            {
                if (_dungeonTargets[i] == null) continue;
                _dungeonTargets[i].SetActive(active);
                // Cube 只是占位/挂点，白色方块本身不能出现在战斗画面里
                if (active)
                {
                    MeshRenderer placeholder = _dungeonTargets[i].GetComponent<MeshRenderer>();
                    if (placeholder != null) placeholder.enabled = false;
                }
            }
        }

        /// <summary>
        /// 示例场景的 Demo 白色模型：BD_Player/BD_NPC_A/B 基础体 + 角色选择过场留下的
        /// Default-Material 白模（远看像白色团块），进入副本/战斗期间统一隐藏。
        /// </summary>
        private void SetDemoActorsVisible(bool visible)
        {
            if (visible)
            {
                for (int i = 0; i < _suppressedDemoRenderers.Count; i++)
                    if (_suppressedDemoRenderers[i] != null) _suppressedDemoRenderers[i].enabled = true;
                _suppressedDemoRenderers.Clear();
                return;
            }

            string[] names = { "BD_Player", "BD_NPC_A", "BD_NPC_B" };
            for (int n = 0; n < names.Length; n++)
            {
                GameObject go = GameObject.Find(names[n]);
                if (go == null) continue;
                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                mr.enabled = false;
                _suppressedDemoRenderers.Add(mr);
            }

            // 角色选择过场残留的 Actor 白模（同名根节点在常驻场景里可能有多份）
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid()) return;
            GameObject[] roots = active.GetRootGameObjects();
            for (int r = 0; r < roots.Length; r++)
            {
                if (roots[r] == null || roots[r].name != CutSceneActorRoot) continue;
                MeshRenderer[] children = roots[r].GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < children.Length; i++)
                {
                    if (children[i] == null || !children[i].enabled) continue;
                    children[i].enabled = false;
                    _suppressedDemoRenderers.Add(children[i]);
                }
            }
        }

        private void HideDungeonTarget(int index)
        {
            if (_dungeonTargets == null || index < 0 || index >= _dungeonTargets.Length) return;
            if (_dungeonTargets[index] != null) _dungeonTargets[index].SetActive(false);
        }

        private void ResetBattleState()
        {
            _battleKills = 0;
            _manualTargetId = -1;
            CancelQueuedSkillApproach();
            _skillAi.ResetCooldowns();
            _castingPlayerSkillSlot = -1;
            _dungeonSettled = false;
            _clearExpGranted = false;
            // S6/S7-7：重置并丢弃流转驱动器（下一轮战斗重新构建）
            _dungeonDriver.Reset();
            DetachBattleCamera();
            DisposeBattleSkillMachine();
            DisposeBattlePresentation();
            StopBattleTick();
            DisposeCombatEntities();
        }

        private void HandleDungeonReturn()
        {
            // 中途返回也保留本轮已获得的经验（S3）
            if (_progression != null) PlayerSession.SetProgress(_progression.Level, _progression.Exp);

            // 地图创建在常驻场景，副本卸载不会带走，需手动销毁（S5）
            if (_originalScene != null)
            {
                Object.Destroy(_originalScene);
                _originalScene = null;
            }

            if (Dungeon != null)
            {
                Dungeon.OnReturn -= HandleDungeonReturn;
                Dungeon.OnStartBattle -= HandleDungeonStartBattle;
                UIMgr.singleton.Close(Dungeon);
                Dungeon = null;
            }

            ResetBattleState();
            SetDemoActorsVisible(true);
            _dungeonTargets = null;

            ShowLoading("正在返回主城…");
            // 失败分支也会同步回调 HandleDungeonUnloaded
            XSceneMgr.singleton.UnloadScene(DungeonScene, HandleDungeonUnloaded);
        }

        private void HandleDungeonUnloaded(bool success, string error)
        {
            CloseLoading();

            PlayerInfo info = LoginService.singleton.Player;
            if (info.PlayerId > 0) OpenMain(info);
            else OpenLogin();

            if (!success && Main != null)
                Main.SetConnectionStatus("返回主城失败: " + error);
        }

        /// <summary>调试/自动化：模拟点击主界面功能。</summary>
        public void ClickFunction(string key) => Main?.ClickFunction(key);
    }
}
