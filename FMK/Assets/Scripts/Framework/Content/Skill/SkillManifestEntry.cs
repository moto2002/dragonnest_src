namespace NewFramework.Content
{
    /// <summary>
    /// 技能清单条目（P0）：原版 skillpackage 脚本导入后的轻量、可序列化索引。
    /// 只保留“可校验/可预览/可列出”的字段；完整运行期数据仍由 SkillDataLoader 提供（Strangler）。
    /// </summary>
    [System.Serializable]
    public sealed class SkillManifestEntry
    {
        public string Name;
        /// <summary>脚本键（skillpackage 文件名，不含扩展名）——运行时真实查找键，唯一性以此为准。</summary>
        public string ScriptKey;
        public string Clip;
        public int TypeToken;
        public float Time;
        public float Cooldown;
        public float CastRangeUpper;
        public float CastScope;
        public int ResultCount;
        public int FxCount;
        public bool HasWarning;
        public bool HasAudio;
        public bool HasScript;
        public bool HasCombined;
        public bool HasCharge;
        public bool HasMob;
        public bool HasManipulation;
        public bool ForCombinedOnly;
        public bool NeedTarget;

        // ----- P7-1 校验基座：深度审计数据面 -----

        /// <summary>技能引用的 FX 路径列表（raw.fxs；空技能为 null）。</summary>
        public string[] FxPaths;
        /// <summary>技能引用的音效（raw.audioClip 末段；无音效为 null）。</summary>
        public string[] AudioClips;
        /// <summary>时间轴最大事件时刻（max(results.resultAt / fxAts / fxEnds / warningAt / jaEnd)），
        /// 用于「事件时间 > 技能时长」越界审计；无事件为 0。</summary>
        public float MaxEventTime;
    }
}
