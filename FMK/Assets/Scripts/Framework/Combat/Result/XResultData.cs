using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>判定方向来源（对齐原版 XResultAffectDirection）。</summary>
    public enum XResultAffectDirection
    {
        /// <summary>按施法/攻击朝向。</summary>
        AttackDir = 0,

        /// <summary>按冲锋方向（蓄力位移方向）。</summary>
        ChargeDir = 1,
    }

    /// <summary>投射物形态（对齐原版 XResultBulletType）。</summary>
    public enum XResultBulletType
    {
        Sphere = 0,
        Plane = 1,
    }

    /// <summary>受击状态（对齐原版 XBeHitState，顺序一致）。</summary>
    public enum XBeHitState
    {
        Hit_Back = 0,
        Hit_Fly = 1,
        Hit_Roll = 2,
        Hit_Freezed = 3,
        Hit_Free = 4,
    }

    /// <summary>受击动画方向（对齐原版 XBeHitState_Animation，3 方向）。</summary>
    public enum XBeHitState_Animation
    {
        Hit_Back_Front = 0,
        Hit_Back_Left = 1,
        Hit_Back_Right = 2,
    }

    /// <summary>受击相位（对齐原版 XBeHitPhase，4 相位）。</summary>
    public enum XBeHitPhase
    {
        Hit_Present = 0,
        Hit_Landing = 1,
        Hit_Hard = 2,
        Hit_GetUp = 3,
    }

    /// <summary>
    /// 单个目标的受击反馈数据（P9-4.10）。
    /// 字段名对齐原版 XHitData：位移/上抛/状态/随机角度/受击 Fx/冻结/追加击。
    /// </summary>
    [Serializable]
    public sealed class XHitData
    {
        /// <summary>推后（Present）时长（秒）。</summary>
        public float Time_Present_Straight = 0.1f;

        /// <summary>倒地硬直（Hard）时长（秒）。</summary>
        public float Time_Hard_Straight = 0.3f;

        /// <summary>落地（Landing）时长（秒），框架补充字段。</summary>
        public float Time_Landing_Straight = 0.2f;

        /// <summary>起身（GetUp）时长（秒），框架补充字段。</summary>
        public float Time_GetUp_Straight = 0.15f;

        /// <summary>水平位移距离（米，沿受击方向）。</summary>
        public float Offset;

        /// <summary>上抛高度（米）。</summary>
        public float Height;

        /// <summary>受击状态；Height/FreezeDuration 会覆盖为对应状态。</summary>
        public XBeHitState State = XBeHitState.Hit_Back;

        /// <summary>配置的动画方向（仅数据保留，运行时按实际受击方向计算）。</summary>
        public XBeHitState_Animation State_Animation = XBeHitState_Animation.Hit_Back_Front;

        /// <summary>随机角度范围（度）：受击方向在 ±Random_Range 内随机偏移。</summary>
        public float Random_Range;

        /// <summary>受击特效资源键。</summary>
        public string Fx;

        /// <summary>特效是否跟随实体。</summary>
        public bool Fx_Follow = true;

        /// <summary>特效是否贴地。</summary>
        public bool Fx_StickToGround;

        /// <summary>位移是否使用曲线（表现层预留）。</summary>
        public bool CurveUsing;

        /// <summary>冻结是否发生在 Present 相位（原版默认 false=落在硬直相位；实测 8 条显式 true）。</summary>
        public bool FreezePresent;

        /// <summary>冻结时长（秒），&gt; 0 时进入 Hit_Freezed。</summary>
        public float FreezeDuration;

        /// <summary>追加击是否沿用默认受击参数。</summary>
        public bool Additional_Using_Default = true;

        /// <summary>首次追加击延迟（秒）。</summary>
        public float Additional_Hit_Time_Present_Straight;

        /// <summary>追加击硬直时长（秒，数据保留）。</summary>
        public float Additional_Hit_Time_Hard_Straight;

        /// <summary>每次追加击的额外位移（米）。</summary>
        public float Additional_Hit_Offset;

        /// <summary>每次追加击的额外上抛高度（米，数据保留）。</summary>
        public float Additional_Hit_Height;

        /// <summary>追加击次数（框架补充字段）。</summary>
        public int Additional_Hit_Count;

        /// <summary>追加击间隔（秒，框架补充字段）。</summary>
        public float Additional_Hit_Interval = 0.1f;

        /// <summary>按数据推导受击状态：冻结 &gt; 击飞 &gt; 翻滚 &gt; 自由 &gt; 后仰。</summary>
        public XBeHitState ResolveState()
        {
            if (this.FreezeDuration > 0f || this.State == XBeHitState.Hit_Freezed) return XBeHitState.Hit_Freezed;
            if (this.Height > 0f) return XBeHitState.Hit_Fly;
            if (this.State == XBeHitState.Hit_Roll) return XBeHitState.Hit_Roll;
            if (this.State == XBeHitState.Hit_Free) return XBeHitState.Hit_Free;
            return XBeHitState.Hit_Back;
        }

        /// <summary>浅拷贝（超甲/打断等需要派生一份受击参数时使用）。</summary>
        public XHitData Clone()
        {
            return (XHitData)this.MemberwiseClone();
        }
    }

    /// <summary>
    /// 一次技能判定数据（P9-4.10）。
    /// 字段名对齐原版 XResultData：At/范围/Loop/Group/方向；伤害倍率与 Hit 为框架补充。
    /// </summary>
    [Serializable]
    public sealed class XResultData
    {
        /// <summary>是否走投射物（同时 LongAttackData 非空时生效）。</summary>
        public bool LongAttackEffect;

        /// <summary>只命中主目标。</summary>
        public bool Attack_Only_Target;

        /// <summary>命中范围内全部目标；false 时只命中最近目标。</summary>
        public bool Attack_All;

        /// <summary>true = 扇形（Scope 为张角），false = 矩形（Scope 为宽度）。</summary>
        public bool Sector_Type = true;

        /// <summary>矩形只对半程生效（数据保留）。</summary>
        public bool Rect_HalfEffect;

        /// <summary>无扇形时的角度偏移（数据保留）。</summary>
        public int None_Sector_Angle_Shift;

        /// <summary>判定开始时刻（秒，相对技能时间轴）。</summary>
        public float At;

        /// <summary>近身死区（米）：距离小于该值的目标不命中。</summary>
        public float Low_Range;

        /// <summary>判定距离（扇形半径 / 矩形前向长度，米）。</summary>
        public float Range = 2f;

        /// <summary>扇形张角（度）或矩形宽度（米）。</summary>
        public float Scope = 90f;

        /// <summary>判定原点局部横向偏移（米）。</summary>
        public float Offset_X;

        /// <summary>判定原点局部前向偏移（米）。</summary>
        public float Offset_Z;

        /// <summary>是否按 Loop_Count 重复判定。</summary>
        public bool Loop;

        /// <summary>是否按 Group_Count 分方向组。</summary>
        public bool Group;

        /// <summary>Loop 间隔（秒）。</summary>
        public float Cycle;

        /// <summary>Loop 次数（Loop 为 true 时生效）。</summary>
        public int Loop_Count;

        /// <summary>Group 起始角度偏移（度）。</summary>
        public int Deviation_Angle;

        /// <summary>Group 每个方向的角度步进（度）。</summary>
        public int Angle_Step;

        /// <summary>Group 之间的时间间隔（秒）。</summary>
        public float Time_Step;

        /// <summary>Group 数量。</summary>
        public int Group_Count;

        /// <summary>判定标识（业务索引）。</summary>
        public int Token;

        /// <summary>角度步进是否反向（数据保留）。</summary>
        public bool Clockwise;

        /// <summary>投射物数据（LongAttackEffect 为 true 时使用）。</summary>
        public XLongAttackResultData LongAttackData;

        /// <summary>是否关联地面预警（数据保留，P9-4.11 消费）。</summary>
        public bool Warning;

        public int Warning_Idx;

        /// <summary>判定方向来源：攻击朝向 / 冲锋方向。</summary>
        public XResultAffectDirection Affect_Direction = XResultAffectDirection.AttackDir;

        /// <summary>伤害倍率（1 = 100%，框架补充）。</summary>
        public float DamageRate = 1f;

        /// <summary>是否魔法伤害（框架补充）。</summary>
        public bool IsMagic;

        /// <summary>命中后的受击反馈（框架补充）。</summary>
        public XHitData Hit = new XHitData();

        /// <summary>浅拷贝（事件管线按 At 调度后需要把运行时起点归零，避免 At 计算两次）。</summary>
        public XResultData Clone()
        {
            var copy = (XResultData)this.MemberwiseClone();
            copy.Hit = this.Hit != null ? this.Hit.Clone() : new XHitData();
            return copy;
        }
    }

    /// <summary>
    /// 投射物数据（P9-4.10）。
    /// 字段名对齐原版 XLongAttackResultData；Hit/DamageRate 为框架补充。
    /// </summary>
    [Serializable]
    public sealed class XLongAttackResultData
    {
        public XResultBulletType Type = XResultBulletType.Sphere;

        /// <summary>飞行途中是否参与碰撞判定；false 时途中不撞目标（TriggerAtEnd 到点仍会爆炸判定）。</summary>
        public bool WithCollision = true;

        /// <summary>是否追踪目标。</summary>
        public bool Follow;

        /// <summary>追踪转向速度（度/秒，框架补充）。</summary>
        public float Turn_Speed = 540f;

        /// <summary>存活时长（秒）；&lt;= 0 按 10 秒处理。</summary>
        public float Lifetime = 2f;

        /// <summary>飞行速度（米/秒）。</summary>
        public float Velocity = 10f;

        /// <summary>碰撞半径（米）。</summary>
        public float Radius = 0.5f;

        /// <summary>表现资源键（P9-4.11 消费）。</summary>
        public string Prefab;

        /// <summary>命中一次即结束。</summary>
        public bool TriggerOnce = true;

        /// <summary>只在结束时触发判定（爆炸型）。</summary>
        public bool TriggerAtEnd;

        /// <summary>发射角（度，绕 Y 轴）。</summary>
        public int FireAngle;

        /// <summary>命中地面特效键。</summary>
        public string HitGround_Fx;

        public float HitGroundFx_LifeTime;

        /// <summary>结束特效键。</summary>
        public string End_Fx;

        public float EndFx_LifeTime;

        /// <summary>结束特效是否贴地。</summary>
        public bool EndFx_Ground = true;

        /// <summary>飞行音效键。</summary>
        public string Audio;

        /// <summary>飞行音效通道（原版 Audio_Channel；Motion=世界空间移动音，其余按 2D 技能音）。</summary>
        public NewFramework.Platform.AudioChannel Audio_Channel = NewFramework.Platform.AudioChannel.Skill;

        /// <summary>结束音效键。</summary>
        public string End_Audio;

        /// <summary>结束音效通道（原版 End_Audio_Channel）。</summary>
        public NewFramework.Platform.AudioChannel End_Audio_Channel = NewFramework.Platform.AudioChannel.Skill;

        /// <summary>是否贴合地形（需要注入高度采样器）。</summary>
        public bool FlyWithTerrain = true;

        /// <summary>是否瞄准目标中心（数据保留）。</summary>
        public bool AimTargetCenter = true;

        /// <summary>发射点局部偏移。</summary>
        public float At_X;

        public float At_Y;

        public float At_Z;

        /// <summary>连发间隔（秒）。</summary>
        public float Refine_Cycle;

        /// <summary>连发次数（首次之外）。</summary>
        public int Refine_Count;

        /// <summary>伤害倍率（框架补充）。</summary>
        public float DamageRate = 1f;

        /// <summary>是否魔法伤害（框架补充）。</summary>
        public bool IsMagic;

        /// <summary>命中后的受击反馈（框架补充）。</summary>
        public XHitData Hit = new XHitData();
    }

    /// <summary>
    /// 8 方向映射（P9-4.10）：与 XSkillData.MultipleAttackOverrideMap 顺序一致。
    /// 下标 0=Forward 1=RightForward 2=Right 3=RightBack
    ///      4=LeftForward 5=Left 6=LeftBack 7=Back。
    /// </summary>
    public static class XAttackDirection
    {
        private const float Epsilon = 1e-5f;

        /// <summary>取水平方向；为零时回退到 fallback。</summary>
        public static Vector3 Horizontal(Vector3 value, Vector3 fallback)
        {
            value.y = 0f;
            if (value.sqrMagnitude <= Epsilon)
            {
                value = fallback;
                value.y = 0f;
            }
            return value.sqrMagnitude > Epsilon ? value.normalized : Vector3.forward;
        }

        /// <summary>绕 Y 轴旋转方向（正角度向右侧）。</summary>
        public static Vector3 Rotate(Vector3 direction, float degrees)
        {
            if (Mathf.Abs(degrees) <= Epsilon) return direction;
            return Quaternion.AngleAxis(degrees, Vector3.up) * direction;
        }

        /// <summary>把方向映射到 8 方向下标（0~7）。</summary>
        public static int ToIndex(Vector3 forward, Vector3 direction)
        {
            Vector3 f = Horizontal(forward, Vector3.forward);
            Vector3 d = Horizontal(direction, f);

            float signed = Mathf.Atan2(Vector3.Cross(f, d).y, Vector3.Dot(f, d)) * Mathf.Rad2Deg;

            if (signed >= -22.5f && signed < 22.5f) return 0;
            if (signed >= 22.5f && signed < 67.5f) return 1;
            if (signed >= 67.5f && signed < 112.5f) return 2;
            if (signed >= 112.5f && signed < 157.5f) return 3;
            if (signed >= 157.5f || signed < -157.5f) return 7;
            if (signed >= -67.5f) return 4;
            if (signed >= -112.5f) return 5;
            return 6;
        }

        /// <summary>把方向映射到覆盖键（Forward / RightForward / ... / Back）。</summary>
        public static string ToKey(Vector3 forward, Vector3 direction)
        {
            return XSkillData.MultipleAttackOverrideMap[ToIndex(forward, direction)];
        }
    }
}
