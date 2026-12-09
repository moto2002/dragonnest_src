namespace NewFramework.Business
{
    /// <summary>
    /// 业务域条目视图模型（P9-6.1）。
    ///
    /// 对应原版 XUtliPoolLib 各业务数据结构在 UI 层的最小展示单元：
    /// 领域对象（表行）先转成本类型，再由 UI 渲染，避免 UI 直接依赖配置表 RowData。
    /// </summary>
    public sealed class BusinessEntryView
    {
        /// <summary>业务 id（表主键或稳定的行索引）。</summary>
        public int Id;

        /// <summary>标题（必填）。</summary>
        public string Title;

        /// <summary>副标题（描述/价格/等级等，可为空）。</summary>
        public string Subtitle;

        /// <summary>图标 key（资源路径或表内 icon 字段，可为空）。</summary>
        public string IconKey;

        public static BusinessEntryView Create(int id, string title, string subtitle = null, string iconKey = null)
        {
            return new BusinessEntryView
            {
                Id = id,
                Title = string.IsNullOrEmpty(title) ? "未命名" : title,
                Subtitle = subtitle,
                IconKey = iconKey,
            };
        }
    }
}
