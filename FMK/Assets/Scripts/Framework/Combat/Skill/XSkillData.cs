using System;
using System.Collections.Generic;

namespace NewFramework.Combat
{
    /// <summary>技能类型（对齐原版 XSkillData.Skills 的四种实现）。</summary>
    public enum XSkillType
    {
        /// <summary>XJAComboSkill：普攻连招（多段指令推进）。</summary>
        JACombo = 0,

        /// <summary>XArtsSkill：主动技能。</summary>
        Arts = 1,

        /// <summary>XUltraSkill：大招。</summary>
        Ultra = 2,

        /// <summary>XCombinedSkill：组合技（多阶段）。</summary>
        Combined = 3,
    }

    /// <summary>技能状态机阶段。</summary>
    public enum XSkillPhase
    {
        /// <summary>空闲，可起手。</summary>
        Idle = 0,

        /// <summary>前摇：动作起手、尚未判定。</summary>
        WindUp = 1,

        /// <summary>判定：命中事件在此阶段开始时触发。</summary>
        Active = 2,

        /// <summary>后摇：不可再次起手，但可输入连招。</summary>
        Recovery = 3,

        /// <summary>连招窗口：等待下一段输入，超时回到 Idle。</summary>
        ComboWait = 4,
    }

    /// <summary>单段技能数据（前摇 / 判定 / 后摇 / 倍率 / 霸体）。</summary>
    [Serializable]
    public class XSkillSegment
    {
        /// <summary>指令（对齐原版 JA_Command，如 ToJA_1_0；覆盖键形如 A / AA / AAA）。</summary>
        public string Command;

        /// <summary>输入覆盖键（对齐 JaOverrideMap，如 A / AA / AB / AAA）；空则按段序推导。</summary>
        public string OverrideKey;

        /// <summary>前摇时长（秒）。</summary>
        public float WindUp = 0.15f;

        /// <summary>判定时长（秒）。</summary>
        public float Active = 0.08f;

        /// <summary>后摇时长（秒）。</summary>
        public float Recovery = 0.18f;

        /// <summary>伤害倍率（1 = 100%）。</summary>
        public float DamageRate = 1f;

        /// <summary>判定半径（米）。</summary>
        public float Range = 2.5f;

        /// <summary>判定张角（度）；0 = 使用宿主默认值。</summary>
        public float Scope;

        /// <summary>true = 扇形（Scope 为张角）；false = 矩形（Scope 为宽度）。</summary>
        public bool SectorType = true;

        /// <summary>判定原点沿朝向的前向偏移（米）。</summary>
        public float OffsetZ;

        /// <summary>霸体：为 true 时受击不打断本段。</summary>
        public bool SuperArmor;

        /// <summary>
        /// 本段技能事件（P9-4.8）：At/End 相对本段起手时刻。
        /// 事件应落在段时长（前摇+判定+后摇）内，超出部分随段结束丢弃。
        /// </summary>
        public List<XSkillTimelineEvent> Events = new List<XSkillTimelineEvent>();
    }

    /// <summary>
    /// 技能配置（原版 XSkillData 的框架化精简版）。
    ///
    /// 保留 P9-4.3 需要的最小集合：类型、指令、段数、前后摇、冷却、连招窗口、霸体。
    /// 原版的大量表现字段（Fx/Audio/CameraEffect/Charge 等）不在本阶段范围内。
    /// </summary>
    [Serializable]
    public class XSkillData
    {
        /// <summary>四种技能实现（对齐原版 XSkillData.Skills）。</summary>
        public static readonly string[] Skills =
        {
            "XJAComboSkill",
            "XArtsSkill",
            "XUltraSkill",
            "XCombinedSkill",
        };

        /// <summary>连招指令（对齐原版 JA_Command，16 条）。</summary>
        public static readonly string[] JA_Command =
        {
            "ToSkill",
            "ToJA_1_0", "ToJA_2_0", "ToJA_3_0", "ToJA_4_0",
            "ToJA_0_1", "ToJA_0_2",
            "ToJA_1_1", "ToJA_1_2",
            "ToJA_2_1", "ToJA_2_2",
            "ToJA_3_1", "ToJA_3_2",
            "ToJA_4_1", "ToJA_4_2",
            "ToJA_QTE",
        };

        /// <summary>连招覆盖键（对齐原版 JaOverrideMap，16 条）。</summary>
        public static readonly string[] JaOverrideMap =
        {
            "A", "AA", "AAA", "AAAA", "AAAAA",
            "AB", "ABB", "AAB", "AABB",
            "AAAB", "AAABB", "AAAAB", "AAAABB",
            "AAAAAB", "AAAAABB", "QTE",
        };

        /// <summary>组合技阶段指令（对齐原版 Combined_Command，Phase0~9）。</summary>
        public static readonly string[] Combined_Command =
        {
            "ToPhase", "ToPhase1", "ToPhase2", "ToPhase3", "ToPhase4",
            "ToPhase5", "ToPhase6", "ToPhase7", "ToPhase8", "ToPhase9",
        };

        /// <summary>组合技阶段覆盖键（对齐原版 CombinedOverrideMap）。</summary>
        public static readonly string[] CombinedOverrideMap =
        {
            "Phase0", "Phase1", "Phase2", "Phase3", "Phase4",
            "Phase5", "Phase6", "Phase7", "Phase8", "Phase9",
        };

        /// <summary>8 方向覆盖键（对齐原版 MultipleAttackOverrideMap）。</summary>
        public static readonly string[] MultipleAttackOverrideMap =
        {
            "Forward", "RightForward", "Right", "RightBack",
            "LeftForward", "Left", "LeftBack", "Back",
        };

        public int Id;

        public string Name;

        public XSkillType Type = XSkillType.JACombo;

        /// <summary>类型令牌（对齐原版 TypeToken，读写映射到 Type）。</summary>
        public int TypeToken
        {
            get { return (int)this.Type; }
            set { this.Type = (XSkillType)value; }
        }

        /// <summary>冷却时长（秒），连招整段结束后开始计时。</summary>
        public float Cooldown = 1f;

        /// <summary>连招窗口时长（秒）：后摇结束后进入窗口，窗口内输入才能衔接下一段。</summary>
        public float ComboWindow = 0.5f;

        public List<XSkillSegment> Segments = new List<XSkillSegment>();

        /// <summary>逻辑窗口（P9-4.8）：受击响应、移动/转向锁定、可取消、关联技能等。</summary>
        public XSkillLogicalData Logical;

        /// <summary>
        /// 每段各自的逻辑窗口（普攻连段用）：原版每段都声明自己的 QTEData 阶段位
        /// （A1→13、A2→14、A3→15…），连段中段内时间必须按本段窗口判定。
        /// 单段技能为空，使用 <see cref="Logical"/>。
        /// </summary>
        public List<XSkillLogicalData> SegmentLogical = new List<XSkillLogicalData>();

        /// <summary>脚本钩子（P9-4.12）：Start/Update/Result/Stop，Lua 不可用时降级为空实现。</summary>
        public XScriptData Script;

        /// <summary>技能资源预加载键（P9-4.12）：Fx/Warning/子弹 Prefab 之外的补充资源。</summary>
        public List<string> PreLoadSkillRes = new List<string>();

        /// <summary>连招覆盖表（P9-4.9）：输入序列 → 下一段指令。</summary>
        public List<XJAData> Ja = new List<XJAData>();

        /// <summary>蓄力/冲锋（P9-4.9），字段名对齐原版。</summary>
        public List<XChargeData> Charge = new List<XChargeData>();

        /// <summary>镜头后处理（原版 CameraPostEffect，实测只有 RadialBlur）。</summary>
        public System.Collections.Generic.List<Presentation.XCameraPostEffectData> PostEffects =
            new System.Collections.Generic.List<Presentation.XCameraPostEffectData>();

        /// <summary>技能运镜（原版 CameraMotion）：相机动画驱动，单段技能用此字段。</summary>
        public Presentation.XCameraMotionData CameraMotion;

        /// <summary>每段各自的运镜（连段用）：与 Segments 对齐，空段为 null。</summary>
        public List<Presentation.XCameraMotionData> SegmentCameraMotion = new List<Presentation.XCameraMotionData>();

        /// <summary>
        /// 相机回正时长（秒，原版 XSkillData.CameraTurnBack）：技能结束后，
        /// 战斗相机从当前 yaw 平滑转回角色朝向（站在角色背后）所用的时间；0 = 不回正。
        /// </summary>
        public float CameraTurnBack = 1f;

        /// <summary>组合技阶段（P9-4.9），字段名对齐原版。</summary>
        public List<XCombinedData> Combined = new List<XCombinedData>();

        /// <summary>技能链（P9-4.9）：At 时刻链到下一技能。</summary>
        public XCastChain Chain;

        /// <summary>8 方向多段覆盖（P9-4.9）。</summary>
        public List<XSkillDirectionOverride> DirectionOverrides = new List<XSkillDirectionOverride>();

        /// <summary>是否支持 8 方向多段覆盖（对齐原版 MultipleAttackSupported）。</summary>
        public bool MultipleAttackSupported;

        /// <summary>段数。</summary>
        public int SegmentCount => this.Segments != null ? this.Segments.Count : 0;

        /// <summary>整段技能的总时长（不含连招窗口）。</summary>
        public float Duration
        {
            get
            {
                float total = 0f;
                if (this.Segments == null) return total;
                for (int i = 0; i < this.Segments.Count; i++)
                {
                    XSkillSegment s = this.Segments[i];
                    if (s == null) continue;
                    total += s.WindUp + s.Active + s.Recovery;
                }
                return total;
            }
        }

        public XSkillSegment GetSegment(int index)
        {
            if (this.Segments == null || index < 0 || index >= this.Segments.Count) return null;
            return this.Segments[index];
        }

        /// <summary>取指定段的逻辑窗口（连段按段取，单段回退整技能 Logical）。</summary>
        public XSkillLogicalData GetSegmentLogical(int index)
        {
            if (this.SegmentLogical != null && index >= 0 && index < this.SegmentLogical.Count)
            {
                XSkillLogicalData seg = this.SegmentLogical[index];
                if (seg != null) return seg;
            }
            return this.Logical;
        }

        /// <summary>取指定段的运镜（连段按段取，单段回退整技能 CameraMotion）。</summary>
        public Presentation.XCameraMotionData GetSegmentCameraMotion(int index)
        {
            if (this.SegmentCameraMotion != null && index >= 0 && index < this.SegmentCameraMotion.Count)
            {
                Presentation.XCameraMotionData seg = this.SegmentCameraMotion[index];
                if (seg != null) return seg;
            }
            return this.CameraMotion;
        }

        /// <summary>
        /// 生成一个标准 3 段普攻连招（指令 ToJA_1_0 / ToJA_2_0 / ToJA_3_0）。
        /// 副本战斗与技能测试共用，避免两处配置漂移。
        /// </summary>
        public static XSkillData CreateThreeStageCombo(int id, string name, float cooldown)
        {
            var data = new XSkillData
            {
                Id = id,
                Name = name,
                Type = XSkillType.JACombo,
                Cooldown = cooldown,
                ComboWindow = 0.5f,
            };

            data.Segments.Add(new XSkillSegment
            {
                Command = "ToJA_1_0",
                OverrideKey = "A",
                WindUp = 0.15f,
                Active = 0.08f,
                Recovery = 0.18f,
                DamageRate = 1.0f,
            });
            data.Segments.Add(new XSkillSegment
            {
                Command = "ToJA_2_0",
                OverrideKey = "AA",
                WindUp = 0.15f,
                Active = 0.08f,
                Recovery = 0.18f,
                DamageRate = 1.2f,
            });
            data.Segments.Add(new XSkillSegment
            {
                Command = "ToJA_3_0",
                OverrideKey = "AAA",
                WindUp = 0.2f,
                Active = 0.08f,
                Recovery = 0.24f,
                DamageRate = 1.5f,
            });

            data.Ja.Add(new XJAData { Name = "AA", Next_Name = "ToJA_2_0" });
            data.Ja.Add(new XJAData { Name = "AAA", Next_Name = "ToJA_3_0" });
            return data;
        }
    }
}
