using NewFramework.Content;

namespace GameUI.Battle
{
    /// <summary>
    /// 副本战斗静态配置库（S7-2a，原 GameUIFlow 家族表与相关常量外置）：
    /// 换游戏时替换此文件即可换掉全部敌人编成/模型/动画/音效知识。
    /// </summary>
    public static class XBattleDefLibrary
    {
        // ============================================================
        //  家族默认参数（原 GameUIFlow 私有常量）
        // ============================================================

        /// <summary>敌人普攻间隔（秒）。</summary>
        public const float DefaultAttackInterval = 1.5f;

        /// <summary>敌人普攻距离（米，另叠加玩家受击半径）。</summary>
        public const float DefaultAttackRange = 2.5f;

        /// <summary>敌人追击移动速度（米/秒，P9-4.20）。</summary>
        public const float DefaultMoveSpeed = 1.6f;

        /// <summary>远程敌人攻击间隔/距离（P9-4.22，koboldarcher 站定射击）。</summary>
        public const float RangedAttackInterval = 2.5f;
        public const float RangedAttackRange = 7f;

        // —— goblin 系 fallback 动画（家族动画缺失时回退，P9-4.18/4.21）——
        public const string GoblinHitAnim = "Monster_goblin_hit_front_shiver";
        public const string GoblinDeadAnim = "Monster_goblin_dead";
        public const string GoblinRunAnim = "Monster_goblin_run";

        // —— 敌人原版音效（StreamingAssets/OriginalRes/sounds，P9-4.16，FMOD bank 导出）——
        public const string SndEnemyAttack = "Monster_hopgoblin_attack";
        public const string SndEnemyBeHit = "Monster_hopgoblin_behit";
        public const string SndEnemyDead = "goblin_dead";

        // ============================================================
        //  表现常量（原 GameUIFlow 私有常量，装配/表现共用）
        // ============================================================

        /// <summary>原版模型缩放（导入高度约 0.88，放大到接近玩家身高）。</summary>
        public const float EnemyModelScale = 1.5f;

        /// <summary>普通敌人目标身高（米）。</summary>
        public const float EnemyTargetHeight = 1.45f;

        /// <summary>精英敌人目标身高（米）。</summary>
        public const float EnemyEliteTargetHeight = 2.4f;

        /// <summary>首领房固定精英家族索引。</summary>
        public const int DungeonBossFamilyIdx = 3;

        /// <summary>死亡动画播完后额外停留（秒），随后收起模型。</summary>
        public const float DeathHold = 0.4f;

        // ============================================================
        //  副本战斗数值（P4-3，原 GameUIFlow 常量值外置；宿主保留同名别名引用）
        // ============================================================

        /// <summary>副本通关击杀目标数。</summary>
        public const int DungeonKillTarget = 3;

        /// <summary>副本通关奖励钻石。</summary>
        public const int DungeonRewardDiamond = 200;

        /// <summary>每个目标的血量。</summary>
        public const int DungeonEnemyHp = 100;

        /// <summary>目标血量额外倍率（S7 数值节奏）：避免暴击修复后一套连招秒杀。</summary>
        public const float DungeonEnemyHpMultiplier = 6f;

        /// <summary>玩家实体最大生命。</summary>
        public const int DungeonPlayerHp = 1000;

        /// <summary>普攻基础伤害（技能各段按倍率结算）。</summary>
        public const int DungeonAttackBase = 34;

        /// <summary>玩家自动接近目标的距离（米）。</summary>
        public const float DungeonEngageDistance = 1.5f;

        /// <summary>技能命中扇形张角（度）。</summary>
        public const float DungeonSectorAngle = 120f;

        /// <summary>敌人普攻伤害。</summary>
        public const float DungeonEnemyAttack = 10f;

        /// <summary>受击硬直时长（秒）。</summary>
        public const float DungeonStaggerDuration = 0.25f;

        /// <summary>受击击退距离（米）。</summary>
        public const float DungeonKnockbackDistance = 0.2f;

        /// <summary>玩家普攻技能 id（三段连招）。</summary>
        public const int DungeonComboSkillId = 1001;

        /// <summary>三段连招整段结束后的冷却（秒）。</summary>
        public const float DungeonComboCooldown = 1.2f;

        /// <summary>玩家开局 Buff id（BuffTable）。</summary>
        public const int DungeonPlayerBuffId = 9001;

        /// <summary>副本敌人超甲上限（P9-4.12）。</summary>
        public const int DungeonEnemySuperArmor = 40;

        /// <summary>副本敌人超甲每秒恢复量。</summary>
        public const float DungeonEnemySuperArmorRecovery = 10f;

        /// <summary>超甲击破时施加的 Buff id。</summary>
        public const int DungeonBrokenBuffId = 9002;

        /// <summary>自动攻击间隔（秒）。</summary>
        public const float DungeonAttackInterval = 0.7f;

        /// <summary>职业技能默认冷却（XSkillData.CoolDown 缺省时兜底，P9-4.52）。</summary>
        public const float DungeonClassSkillDefaultCd = 3f;

        /// <summary>职业技能伤害倍率档位（XSkillData 无倍率字段，按槽位近似，P9-4.52）。</summary>
        public static readonly float[] DungeonClassSkillRates = { 2f, 2.6f, 3.2f };

        /// <summary>大受击翻滚阈值（P9-4.28）：fullHit 伤害≥此值且非暴击/破甲时播 roll 链。</summary>
        public const float DungeonHeavyHitThreshold = 40f;

        /// <summary>玩家追击移动速度（米/秒，P9-4.35）。</summary>
        public const float DungeonPlayerMoveSpeed = 3f;

        /// <summary>副本场景内可击杀目标的命名前缀（Cube0/Cube1/...）。</summary>
        public const string DungeonTargetPrefix = "Cube";

        // —— goblin 状态动画 fallback（家族动画缺失时回退）——
        public const string GoblinIdleAnim = "Monster_goblin_idle";
        public const string GoblinAttackAnim = "Monster_goblin_attack";

        // —— 玩家状态动画（warrior 命名，MapPlayerAnimClip 按职业映射）——
        public const string PlayerWarriorIdleAnim = "Player_warrior_idle";
        public const string PlayerWarriorRunAnim = "Player_warrior_run";
        public const string PlayerWarriorHitAnim = "Player_warrior_hit_front_shiver";
        public const string PlayerWarriorDeadAnim = "Player_warrior_dead";

        // —— 玩家挥剑音效（P9-4.21/4.37，player.bank 真玩家音按段号轮换）——
        public const string PlayerSwordSnd = "Hopgoblin_sword_swing_a";
        public static readonly string[] PlayerSwordSndCombo =
        {
            "player_warrior_bva_01_a", "player_warrior_bva_02_a", "player_warrior_bva_03_c",
        };

        // —— 职业表（P9-4.50/4.51：普攻段 clip 链 + 6 槽技能脚本键；宿主保留公开别名）——
        public static readonly string[][] PlayerClassCombos =
        {
            new[] { "Player_warrior_attack_A1", "Player_warrior_attack_A2", "Player_warrior_attack_A3" },
            new[] { "Player_archer_attack_run" },
            new[] { "Player_sorceress_attack" },
            new[] { "Player_cleric_attack_A1", "Player_cleric_attack_A2", "Player_cleric_attack_A3" },
            new[] { "Player_academic_attack_stand" },
        };

        public static readonly string[][] PlayerClassSkills =
        {
            new[] { "player_warrior_attack_banyuezhan", "player_warrior_attack_chengjiebo", "player_warrior_attack_chengfagongji" },
            new[] { "player_archer_attack_baolieti", "player_archer_attack_baozhajianshi", "player_archer_attack_mihuanxinxing" },
            new[]
            {
                "player_sorceress_attack_bingci", "player_sorceress_attack_bingjianzhu", "player_sorceress_attack_bingwu",
                "player_sorceress_attack_huoqiu", "player_sorceress_attack_huoqiu_ex",
            },
            new[] { "player_cleric_attack_chongjizhishou", "player_cleric_attack_dunchong", "player_cleric_attack_dianguangjian" },
            new[]
            {
                "player_academic_attack_aiqingbingdu", "player_academic_attack_bingzhushifang", "player_academic_attack_bingxueliantian",
                "player_academic_attack_penshe", "player_academic_attack_chaodazhongbangzhadan",
            },
        };

        // ============================================================
        //  敌人家族表（原 GameUIFlow.DungeonEnemyFamilies 全量迁移）
        // ============================================================

        public static readonly XEnemyFamilyDef[] EnemyFamilies =
        {
            new XEnemyFamilyDef
            {
                // goblin 系（P9-4.17 批量导出；28 骨同 rig，动画通用）
                FamilyKey = "goblin",
                Models = new[]
                {
                    "monster_goblin_green", "monster_goblin_blue", "monster_goblin_red",
                    "monster_goblin_gray", "monster_goblin_purple",
                },
                Idle = "Monster_goblin_idle", Attack = "Monster_goblin_attack",
                Hit = GoblinHitAnim, Dead = GoblinDeadAnim, Run = GoblinRunAnim,
                SndAttack = SndEnemyAttack, SndDead = SndEnemyDead,
                HitLeft = "Monster_goblin_hit_left_shiver", HitRight = "Monster_goblin_hit_right_shiver",
                FlyChain = new[] { "Monster_goblin_hit_fly_knockback", "Monster_goblin_hit_fly_bounce", "Monster_goblin_hit_fly_down", "Monster_goblin_hit_fly_getup" },
                SndHit = SndEnemyBeHit,
                HitPrefix = "Monster_goblin_hit_",
                RollChain = new[] { "Monster_goblin_hit_roll_start", "Monster_goblin_hit_roll_mid", "Monster_goblin_hit_roll_end" },
                FxKey = "xiaolvpi_attack",
            },
            new XEnemyFamilyDef
            {
                // hopgoblin 系（P9-4.18 异 rig；32/30 骨，专属动画）
                FamilyKey = "hopgoblin",
                Models = new[] { "monster_hopgoblin_green", "monster_hopgoblin_black" },
                Idle = "Monster_hopgoblin_idle", Attack = "Monster_hopgoblin_attack",
                Hit = "Monster_hopgoblin_hit_front_shiver", Dead = "Monster_hopgoblin_dead", Run = "Monster_hopgoblin_run",
                SndAttack = SndEnemyAttack, SndDead = SndEnemyDead,
                HitLeft = "Monster_hopgoblin_hit_left_shiver", HitRight = "Monster_hopgoblin_hit_right_shiver",
                FlyChain = new[] { "Monster_hopgoblin_hit_fly_knockback", "Monster_hopgoblin_hit_fly_bounce", "Monster_hopgoblin_hit_fly_down", "Monster_hopgoblin_hit_fly_getup" },
                SndHit = SndEnemyBeHit,
                HitPrefix = "Monster_hopgoblin_hit_",
                FxKey = "hopgoblin_attack",
            },
            new XEnemyFamilyDef
            {
                // koboldwarrior 系（P9-4.21 入池；P9-4.30 三段攻击轮换，rollingattack 2.17s 适配 2.5s 间隔）
                FamilyKey = "koboldwarrior",
                Models = new[] { "monster_koboldwarrior_green" },
                Idle = "Monster_koboldwarrior_idle", Attack = "Monster_koboldwarrior_attack",
                Hit = "Monster_koboldwarrior_hit_front_shiver", Dead = "Monster_koboldwarrior_dead", Run = "Monster_koboldwarrior_run",
                AttackInterval = 2.5f,
                SndAttack = "monster_koboldwarrior_attack", SndDead = SndEnemyDead,
                SndHit = SndEnemyBeHit,
                HitPrefix = "Monster_koboldwarrior_hit_",
                HitLeft = "Monster_koboldwarrior_hit_left_shiver", HitRight = "Monster_koboldwarrior_hit_right_shiver",
                FlyChain = new[] { "Monster_koboldwarrior_hit_fly_knockback", "Monster_koboldwarrior_hit_fly_bounce", "Monster_koboldwarrior_hit_fly_down", "Monster_koboldwarrior_hit_fly_getup" },
                AttackPool = new[] { "Monster_koboldwarrior_attack", "Monster_koboldwarrior_middleattack", "Monster_koboldwarrior_rollingattack" },
                AttackRates = new[] { 1f, 1.5f, 2f },
                FxKey = "koboldwarrior_att",
                AttackPoolFxs = new[] { "koboldwarrior_att", "koboldwarrior_middleattack", "niutou_chongfeng_yanchen" },
            },
            new XEnemyFamilyDef
            {
                // koboldwarrior 精英（P9-4.76，BOSS 模型未打包 → 同 rig 放大变体）：
                // 每 2 次普攻施放 broo_darktouch 真版技能（0.5s 前摇预警→2s 后结算）
                FamilyKey = "koboldwarrior",
                Models = new[] { "monster_koboldwarrior_green" },
                Idle = "Monster_koboldwarrior_idle", Attack = "Monster_koboldwarrior_attack",
                Hit = "Monster_koboldwarrior_hit_front_shiver", Dead = "Monster_koboldwarrior_dead", Run = "Monster_koboldwarrior_run",
                AttackInterval = 3.5f,
                SndAttack = "monster_koboldwarrior_attack", SndDead = SndEnemyDead,
                SndHit = SndEnemyBeHit,
                HitPrefix = "Monster_koboldwarrior_hit_",
                HitLeft = "Monster_koboldwarrior_hit_left_shiver", HitRight = "Monster_koboldwarrior_hit_right_shiver",
                FlyChain = new[] { "Monster_koboldwarrior_hit_fly_knockback", "Monster_koboldwarrior_hit_fly_bounce", "Monster_koboldwarrior_hit_fly_down", "Monster_koboldwarrior_hit_fly_getup" },
                FxKey = "koboldwarrior_att",
                Elite = true,
                EliteSkill = "monster_broo_darktouch",
            },
            new XEnemyFamilyDef
            {
                // orc 系（P9-4.21 入池；P9-4.29 多段攻击轮换，长动画适配 3s 间隔）
                FamilyKey = "orc",
                Models = new[] { "monster_orc_green" },
                Idle = "Monster_orc_idle", Attack = "Monster_orc_attack",
                Hit = "Monster_orc_hit_front_shiver", Dead = "Monster_orc_dead", Run = "Monster_orc_run",
                AttackInterval = 3f,
                SndAttack = "orc_shout_a", SndDead = "orc_dead",
                SndHit = "orc_cryshort_a",
                HitPrefix = "Monster_orc_hit_",
                HitLeft = "Monster_orc_hit_left_shiver", HitRight = "Monster_orc_hit_right_shiver",
                FlyChain = new[] { "Monster_orc_hit_fly_knockback", "Monster_orc_hit_fly_bounce", "Monster_orc_hit_fly_down", "Monster_orc_hit_fly_getup" },
                AttackPool = new[] { "Monster_orc_attack", "Monster_orc_sideattack", "Monster_orc_heavyattack", "Monster_orc_dashattack" },
                AttackRates = new[] { 1f, 1.5f, 2f, 2.5f },
                FxKey = "redorc_zhongji_01",
            },
            new XEnemyFamilyDef
            {
                // koboldarcher 远程系（P9-4.22 入池：站定射击）
                FamilyKey = "koboldarcher",
                Models = new[] { "monster_koboldarcher_green" },
                Idle = "Monster_koboldarcher_idle", Attack = "Monster_koboldarcher_attack",
                Hit = "Monster_koboldarcher_hit_front_shiver", Dead = "Monster_koboldarcher_dead", Run = "Monster_koboldarcher_run",
                Ranged = true, AttackInterval = RangedAttackInterval, AttackRange = RangedAttackRange,
                SndAttack = null, SndDead = SndEnemyDead,
                SndHit = SndEnemyBeHit,
                HitPrefix = "Monster_koboldarcher_hit_",
                HitLeft = "Monster_koboldarcher_hit_left_shiver", HitRight = "Monster_koboldarcher_hit_right_shiver",
                FlyChain = new[] { "Monster_koboldarcher_hit_fly_knockback", "Monster_koboldarcher_hit_fly_bounce", "Monster_koboldarcher_hit_fly_down", "Monster_koboldarcher_hit_fly_getup" },
                FxKey = "koboldarcher_yellow_att",
            },
        };
    }
}
