namespace NewFramework.Combat
{
    /// <summary>
    /// 战斗属性类型（框架核心集，可按项目扩展；扩展时只需在 Count 前追加）。
    /// 对应原版 XMainClient 的属性枚举（反编译包中缺失，这里按 DragonNest 常见属性重建）。
    /// </summary>
    public enum AttributeType
    {
        None = 0,

        // —— 基础 ——
        MaxHP,
        MaxMP,
        PhysicalAttack,
        MagicAttack,
        PhysicalDefense,
        MagicDefense,

        // —— 暴击 ——
        Critical,
        CriticalResist,
        CriticalDamage,
        CriticalDamageResist,

        // —— 增伤/减伤 ——
        FinalDamageRate,
        FinalDamageReduce,

        // —— 元素 ——
        ElementAttack,
        ElementResist,

        // —— 命中/闪避 ——
        HitRate,
        DodgeRate,

        // —— 速度 ——
        MoveSpeed,
        AttackSpeed,

        // —— 控制 ——
        Stun,
        StunResist,
        Paralyze,
        ParalyzeResist,

        /// <summary>枚举项数量（内部数组长度）。</summary>
        Count,
    }
}
