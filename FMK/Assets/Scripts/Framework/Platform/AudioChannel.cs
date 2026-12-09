namespace NewFramework.Platform
{
    /// <summary>
    /// 音频播放通道，对应原工程 XUtliPoolLib.AudioChannel。
    /// 独立定义以避免对 UnityEngine 的硬依赖。
    /// </summary>
    public enum AudioChannel
    {
        Motion = 1,
        Action = 2,
        Skill = 4,
        Behit = 8,
        SkillCombine = 16,
    }
}
