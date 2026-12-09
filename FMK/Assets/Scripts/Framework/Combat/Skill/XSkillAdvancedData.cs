using System;

namespace NewFramework.Combat
{
    /// <summary>连招覆盖数据（P9-4.9）：输入序列命中 Name 后跳到 Next_Name 对应的段。</summary>
    [Serializable]
    public sealed class XJAData
    {
        /// <summary>输入序列键（对齐 XSkillData.JaOverrideMap，如 AA / AB / AAA）。</summary>
        public string Name;

        /// <summary>下一段的指令（对齐 XSkillData.JA_Command，如 ToJA_2_0）。</summary>
        public string Next_Name;

        /// <summary>可输入窗口起点（秒，0/0 表示全程可输入）。</summary>
        public float At;

        /// <summary>可输入窗口终点（秒）。</summary>
        public float End;

        /// <summary>输入判定点（秒，预留）。</summary>
        public float Point;
    }

    /// <summary>蓄力/冲锋数据（P9-4.9，字段名对齐原版 XChargeData）。</summary>
    [Serializable]
    public sealed class XChargeData
    {
        public float At;

        public float End;

        /// <summary>前向位移距离（米）。</summary>
        public float Offset;

        /// <summary>上抛高度（米）。</summary>
        public float Height;

        /// <summary>侧向位移距离（米）；原版只有侧向曲线名，框架补数值便于单机验证。</summary>
        public float SideOffset;

        /// <summary>旋转速度（度/秒）。</summary>
        public float Rotation_Speed;

        /// <summary>是否使用曲线。</summary>
        public bool Using_Curve;

        /// <summary>前向曲线名。</summary>
        public string Curve_Forward;

        /// <summary>侧向曲线名。</summary>
        public string Curve_Side;

        /// <summary>是否使用上抛曲线。</summary>
        public bool Using_Up;

        /// <summary>上抛曲线名。</summary>
        public string Curve_Up;

        /// <summary>结束时贴地。</summary>
        public bool StandOnAtEnd = true;

        /// <summary>朝目标方向位移。</summary>
        public bool AimTarget;
    }

    /// <summary>组合技阶段（P9-4.9，字段名对齐原版 XCombinedData）。</summary>
    [Serializable]
    public sealed class XCombinedData
    {
        /// <summary>阶段序号（原版 XBaseData.Index，0 起；XML 文档顺序已与之相同）。</summary>
        public int Index;

        /// <summary>阶段名（对齐 CombinedOverrideMap，如 Phase0 / Phase1）。</summary>
        public string Name;

        public float At;

        public float End;

        /// <summary>该阶段是否覆盖表现（换模型/动作）。</summary>
        public bool Override_Presentation;
    }

    /// <summary>QTE 窗口（P9-4.9，字段名对齐原版 XQTEData）。</summary>
    [Serializable]
    public sealed class XQTEData
    {
        /// <summary>QTE 键值。</summary>
        public int QTE;

        public float At;

        public float End;
    }

    /// <summary>技能链（P9-4.9，字段名对齐原版 XCastChain）。</summary>
    [Serializable]
    public sealed class XCastChain
    {
        /// <summary>链接触发时刻（秒）。</summary>
        public float At;

        /// <summary>下一技能模板 id。</summary>
        public int TemplateID;

        /// <summary>下一技能名。</summary>
        public string Name;
    }

    /// <summary>
    /// 8 方向多段覆盖（P9-4.9）：Direction 对齐 MultipleAttackOverrideMap，
    /// 命中后直接跳到 SegmentIndex 段。
    /// </summary>
    [Serializable]
    public sealed class XSkillDirectionOverride
    {
        /// <summary>方向键（Forward / RightForward / Right / RightBack / LeftForward / Left / LeftBack / Back）。</summary>
        public string Direction;

        /// <summary>覆盖后的输入键（可选，为空则直接按段索引跳转）。</summary>
        public string OverrideKey;

        /// <summary>目标段索引（-1 = 无效）。</summary>
        public int SegmentIndex = -1;
    }
}
