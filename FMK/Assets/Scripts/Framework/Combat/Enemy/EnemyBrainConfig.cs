namespace NewFramework.Combat
{
    /// <summary>
    /// 敌人 AI 参数（S2，BD 迁移后保留为数据契约；行为决策已由 Behavior Designer 行为树承担）。
    /// 字段默认值见 <see cref="Default"/>。
    /// </summary>
    public struct EnemyBrainConfig
    {
        /// <summary>发现距离（默认 8）。</summary>
        public float DetectRadius;
        /// <summary>脱战距离（默认 14）。</summary>
        public float LoseRadius;
        /// <summary>脱战持续时长（默认 3s）。</summary>
        public float LoseDelay;
        /// <summary>发现后等待（默认 0.35s）。</summary>
        public float AlertDelay;
        /// <summary>期望交战距离（近战 2.5 / 远程 7）。</summary>
        public float PreferredRange;
        /// <summary>远程近身后撤阈值（>0 表示远程，0 表示近战）。</summary>
        public float MinCastRange;
        /// <summary>移速（米/秒）。</summary>
        public float MoveSpeed;
        /// <summary>两次出手最小间隔（秒）。</summary>
        public float MinAttackGap;
        /// <summary>是否启用预警（Warning）技能（仅精英/BOSS）。</summary>
        public bool AllowWarningSkills;

        public static EnemyBrainConfig Default
        {
            get
            {
                return new EnemyBrainConfig
                {
                    DetectRadius = 8f,
                    LoseRadius = 14f,
                    LoseDelay = 3f,
                    AlertDelay = 0.35f,
                    PreferredRange = 2.5f,
                    MinCastRange = 0f,
                    MoveSpeed = 1.6f,
                    MinAttackGap = 0.4f,
                    AllowWarningSkills = false,
                };
            }
        }
    }
}
