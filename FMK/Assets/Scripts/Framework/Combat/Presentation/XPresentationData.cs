using System;
using UnityEngine;
using NewFramework.CameraSystem;
using AudioChannel = NewFramework.Platform.AudioChannel;

namespace NewFramework.Combat.Presentation
{
    /// <summary>剪辑类型（对齐原版 XUtliPoolLib.XClipType）。</summary>
    public enum XClipType
    {
        Actor = 0,
        Player,
        Fx,
        Audio,
        SubTitle,
        Slash,
    }

    /// <summary>特效基准（对齐原版 SkillFxType）。</summary>
    public enum XSkillFxType
    {
        /// <summary>挂在施法者身上。</summary>
        FirerBased = 0,

        /// <summary>挂在目标身上。</summary>
        TargetBased,
    }

    /// <summary>地面预警形状（P9-4.11 扩展：圈 / 矩形 / 全屏）。</summary>
    public enum XWarningShape
    {
        Circle = 0,
        Rect,
        FullScreen,
    }

    /// <summary>
    /// 动画剪辑（对齐原版 XAnimationClip：clip + length）。
    /// length 用于和技能段时长对齐（决定播放速度）。
    /// </summary>
    [Serializable]
    public sealed class XAnimationClip
    {
        public AnimationClip clip;

        /// <summary>剪辑时长（秒）；&lt;=0 时取 clip.length。</summary>
        public float length;

        public float ResolveLength()
        {
            if (this.length > 0f) return this.length;
            return this.clip != null ? this.clip.length : 0f;
        }
    }

    /// <summary>特效数据（字段名对齐原版 XFxData）。</summary>
    [Serializable]
    public sealed class XFxData
    {
        public XSkillFxType Type = XSkillFxType.FirerBased;

        public float At;

        public float End;

        public string Fx;

        /// <summary>骨骼挂点名（空 = 根节点）。</summary>
        public string Bone;

        public float ScaleX = 1f;
        public float ScaleY = 1f;
        public float ScaleZ = 1f;

        public float OffsetX;
        public float OffsetY;
        public float OffsetZ;

        public float Target_OffsetX;
        public float Target_OffsetY;
        public float Target_OffsetZ;

        public bool Follow = true;

        public bool StickToGround;

        /// <summary>延迟销毁（秒）；&lt;=0 时取 End-At。</summary>
        public float Destroy_Delay;

        /// <summary>只在组合技阶段内播放。</summary>
        public bool Combined;

        public Vector3 ResolveScale()
        {
            return new Vector3(
                this.ScaleX > 0f ? this.ScaleX : 1f,
                this.ScaleY > 0f ? this.ScaleY : 1f,
                this.ScaleZ > 0f ? this.ScaleZ : 1f);
        }

        public Vector3 ResolveOffset()
        {
            if (this.Type == XSkillFxType.TargetBased)
                return new Vector3(this.Target_OffsetX, this.Target_OffsetY, this.Target_OffsetZ);
            return new Vector3(this.OffsetX, this.OffsetY, this.OffsetZ);
        }
    }

    /// <summary>音效数据（字段名对齐原版 XAudioData）。</summary>
    [Serializable]
    public sealed class XAudioData
    {
        public float At;

        public string Clip;

        public AudioChannel Channel = AudioChannel.Skill;
    }

    /// <summary>镜头效果数据（字段名对齐原版 XCameraEffectData，补充 PostProcess 扩展）。</summary>
    [Serializable]
    public sealed class XCameraEffectData
    {
        /// <summary>震动总时长（秒）。</summary>
        public float Time = 0.2f;

        /// <summary>FOV 振幅（度）。</summary>
        public float FovAmp;

        /// <summary>震动频率（Hz）。</summary>
        public float Frequency = 20f;

        public XCameraMotionSpace Coordinate = XCameraMotionSpace.World;

        public bool ShakeX = true;
        public bool ShakeY = true;
        public bool ShakeZ = true;

        public float AmplitudeX = 0.05f;
        public float AmplitudeY = 0.05f;
        public float AmplitudeZ = 0.05f;

        public float At;

        public bool Random;

        public bool Combined;

        /// <summary>后处理资源键（P9-4.11 扩展；无后处理栈时只告警）。</summary>
        public string PostProcess;
    }

    /// <summary>
    /// 镜头后处理效果（字段名对齐原版 XCameraPostEffectData）。
    /// 原版实测只有 RadialBlur（径向模糊），按 At~End 窗口生效，强度由后处理层决定。
    /// </summary>
    [Serializable]
    public sealed class XCameraPostEffectData
    {
        public float At;

        public float End;

        /// <summary>效果名（原版值：RadialBlur）。</summary>
        public string Effect;

        /// <summary>强度（原版 XML 未给此字段，默认 1）。</summary>
        public float Strength = 1f;

        // 原版大招黑幕（字段名对齐 XCameraPostEffectData）：Ultra 演出期间全屏黑幕遮罩，
        // 从 Solid_At 出现持续到 Solid_End 淡出（实测 18 条大招，2 条显式 SolidBlack=true）
        /// <summary>黑幕显式启用标记（原版 SolidBlack；实测仅 2 条 coupleultra 显式 true）。</summary>
        public bool SolidBlack;

        /// <summary>黑幕出现时刻（原版 Solid_At；实测 XML 无显式值，恒 0）。</summary>
        public float Solid_At;

        /// <summary>黑幕消失时刻（原版 Solid_End，实测 1.77~7.4s，覆盖整个演出窗口）。</summary>
        public float Solid_End;

        /// <summary>黑幕持续时长（Solid_End - Solid_At；未配置黑幕时为 0）。</summary>
        public float SolidDuration => Mathf.Max(0f, this.Solid_End - this.Solid_At);

        /// <summary>持续时间（秒）。</summary>
        public float Duration => Mathf.Max(0.05f, this.End - this.At);
    }

    /// <summary>
    /// 技能运镜（字段名对齐原版 CameraMotion）：Motion3D 指向相机动画
    /// Animation/Main_Camera/xxx（导出为 anims/Main_Camera_xxx.oanim.json）。
    /// </summary>
    [Serializable]
    public sealed class XCameraMotionData
    {
        /// <summary>相机动画资源路径（末段即资源名，如 Main_Camera_archer_backKick）。</summary>
        public string Motion3D;

        /// <summary>运镜偏移的参考空间（原版 Coordinate：World / Self）。</summary>
        public XCameraMotionSpace Coordinate = XCameraMotionSpace.World;

        /// <summary>运镜期间是否始终注视目标（原版 LookAt_Target）。</summary>
        public bool LookAt_Target = true;

        /// <summary>相机动画资源名（Motion3D 末段；空返回 null）。</summary>
        public string ClipName
        {
            get
            {
                if (string.IsNullOrEmpty(this.Motion3D)) return null;
                int i = this.Motion3D.LastIndexOf('/');
                return i >= 0 && i + 1 < this.Motion3D.Length ? this.Motion3D.Substring(i + 1) : this.Motion3D;
            }
        }
    }

    /// <summary>地面预警数据（字段名对齐原版 XWarningData，补充 Shape 扩展）。</summary>
    [Serializable]
    public sealed class XWarningData
    {
        public float At;

        public float FxDuration;

        public float OffsetX;
        public float OffsetY;
        public float OffsetZ;

        /// <summary>预警特效资源键；空/缺失时用程序化形状降级。</summary>
        public string Fx;

        public float Scale = 1f;

        public bool UnderFeet;

        public bool AttackAll;

        /// <summary>预警形状（圈 / 矩形 / 全屏）。</summary>
        public XWarningShape Shape = XWarningShape.Circle;
    }

    /// <summary>召唤物数据（字段名对齐原版 XMobUnitData）。</summary>
    [Serializable]
    public sealed class XMobUnitData
    {
        public float At;

        public int TemplateID;

        /// <summary>随技能生命周期创建/销毁。</summary>
        public bool LifewithinSkill;

        public float Offset_At_X;
        public float Offset_At_Y;
        public float Offset_At_Z;
    }

    /// <summary>操控/位移数据（字段名对齐原版 XManipulationData）。</summary>
    [Serializable]
    public sealed class XManipulationData
    {
        public float At;

        public float End;

        /// <summary>沿施法者右侧的位移（米）。</summary>
        public float OffsetX;

        /// <summary>沿施法者前方的位移（米）。</summary>
        public float OffsetZ;

        /// <summary>结束时旋转角度（度）。</summary>
        public float Degree;

        /// <summary>作用半径（米，数据保留）。</summary>
        public float Radius;

        /// <summary>力度（&gt;0 时作为位移倍率，否则按 1 处理）。</summary>
        public float Force;

        public float Duration => Mathf.Max(0.01f, this.End - this.At);
    }
}
