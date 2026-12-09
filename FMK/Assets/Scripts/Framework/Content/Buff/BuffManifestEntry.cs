namespace NewFramework.Content
{
    /// <summary>
    /// Buff 清单条目（P0）：bufflist 表导入后的轻量、可序列化索引。
    /// 只保留可校验/可列出字段；完整运行期数据仍由 XBuffTableProvider 提供（Strangler）。
    /// </summary>
    [System.Serializable]
    public sealed class BuffManifestEntry
    {
        public int Id;
        public int Level;
        public string Name;
        public float Duration;
        public int MaxStack;
        /// <summary>叠加规则（XBuffStackRule 枚举值）。</summary>
        public int StackRule;
        public bool IsDebuff;
        /// <summary>控制状态位聚合（XBuffStateFlags 位或）。</summary>
        public int StateFlags;
        public int ModifierCount;
        public int DotCount;
        public bool HasTrigger;
        public bool HasAura;
        public bool HasIcon;
        public bool HasFx;
        public int TriggerBuffId;
        public int AuraBuffId;
        public float ReduceSkillCdSeconds;

        // ----- P7-1 校验基座：原始引用名（供目录窗口展示；存在性校验暂无可靠路径规则，不审计） -----
        public string IconPath;
        public string FxPath;
    }
}
