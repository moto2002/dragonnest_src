namespace NewFramework.Content
{
    /// <summary>
    /// 敌人家族内容定义（P0 内容层）：原 GameUI.Battle.XEnemyFamilyDef 迁移至此，
    /// 使内容类型不再属于业务命名空间，框架/内容层可被其他项目复用。
    /// 默认值与原 XBattleDefLibrary 常量保持一致，避免行为漂移。
    /// </summary>
    [System.Serializable]
    public sealed class XEnemyFamilyDef
    {
        public string[] Models;
        public string Idle, Attack, Hit, Dead, Run;

        /// <summary>远程家族（站定射击，不播刀光 FX）。</summary>
        public bool Ranged;

        /// <summary>攻击间隔与攻击距离（近战默认 1.5s/2.5m，与原 XBattleDefLibrary 一致）。</summary>
        public float AttackInterval = 1.5f;
        public float AttackRange = 2.5f;

        /// <summary>家族专属攻击/死亡音效；空则回退全员值。</summary>
        public string SndAttack, SndDead;

        /// <summary>受击方向细分与浮空链；空则恒用 front shiver。</summary>
        public string HitLeft, HitRight;
        public string[] FlyChain;

        /// <summary>家族受击音效。</summary>
        public string SndHit;

        /// <summary>家族攻击真版 FX；空用全局刀光降级。</summary>
        public string FxKey;

        /// <summary>攻击段专属 FX（与 AttackPool 平行）。</summary>
        public string[] AttackPoolFxs;

        /// <summary>精英/BOSS 变体：HP/伤害倍率与预警技能。</summary>
        public bool Elite;
        public string EliteSkill;

        /// <summary>受击段名前缀（如 "Monster_goblin_hit_"）。</summary>
        public string HitPrefix;

        /// <summary>翻滚大受击链（goblin 专属）。</summary>
        public string[] RollChain;

        /// <summary>多段攻击轮换池与伤害倍率；空则恒用 Attack。</summary>
        public string[] AttackPool;
        public float[] AttackRates;

        /// <summary>关联敌人技能库家族（goblin/hopgoblin/koboldwarrior/koboldarcher/orc）。</summary>
        public string FamilyKey;

        /// <summary>发现距离（米）。</summary>
        public float DetectRadius = 8f;

        /// <summary>脱战距离（米）。</summary>
        public float LoseRadius = 14f;

        /// <summary>家族移速（米/秒，默认 1.6）。</summary>
        public float MoveSpeed = 1.6f;

        /// <summary>家族同时出手上限（全局默认 2，远程可放宽）。</summary>
        public int MaxConcurrentAttackers = 2;

        /// <summary>
        /// 家族绑定的 BD 行为树资产路径（相对 Resources，如 "AI/Enemy_Goblin"，P3-4）；
        /// 空则使用默认树（AI/Enemy_Default），资产缺失时运行时再回退代码树。
        /// </summary>
        public string BehaviorTree;
    }
}
