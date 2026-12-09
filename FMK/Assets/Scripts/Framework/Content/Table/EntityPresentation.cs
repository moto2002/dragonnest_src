using System;
using System.Collections.Generic;
using System.IO;

namespace NewFramework.Table
{
    /// <summary>
    /// 实体外观展示数据表（原 XEntityPresentation）。
    /// P8-6 修复：迁移到泛型 CVSReader&lt;TRow&gt; 并按原版 src/XUtliPoolLib/XEntityPresentation.cs
    /// 的 WriteLine 写出序补全全部 70 列（Prefab..Kiss）——原版二进制
    /// （tools/extract_original_tables.py 原样导出）按该列序写出，
    /// 泛型基类 SupportsOriginalBinary 自动解析；仅收录子集无法对齐二进制布局。
    /// 按 PresentID 升序存储（原版导出即有序），GetByPresentID 使用二分查找。
    /// </summary>
    public class EntityPresentation : CVSReader<EntityPresentation.RowData>
    {
        public class RowData
        {
            public string Prefab;

            public string A;

            public string AA;

            public string AAA;

            public string AAAA;

            public string AAAAA;

            public string Ultra;

            public string[] OtherSkills;

            public string[] Hit_f;

            public string[] HitFly;

            public string Idle;

            public string Walk;

            public string Run;

            public string Death;

            public string Appear;

            public string[] Hit_l;

            public string[] Hit_r;

            public uint PresentID;

            public string[] HitCurves;

            public string AnimLocation;

            public string SkillLocation;

            public string CurveLocation;

            public string Avatar;

            public string[] DeathCurve;

            public float[] HitBackOffsetTimeScale;

            public float[] HitFlyOffsetTimeScale;

            public float Scale;

            public string BoneSuffix;

            public string Disappear;

            public bool Shadow;

            public string Dash;

            public string Freeze;

            public float[] HitBack_Recover;

            public float[] HitFly_Bounce_GetUp;

            public float BoundRadius;

            public float BoundHeight;

            public string AttackIdle;

            public string AttackWalk;

            public string AttackRun;

            public string EnterGame;

            public string[] Hit_Roll;

            public float[] HitRollOffsetTimeScale;

            public float HitRoll_Recover;

            public bool Huge;

            public string MoveFx;

            public string FreezeFx;

            public string HitFx;

            public string DeathFx;

            public string SuperArmorRecoverySkill;

            public string Feeble;

            public string FeebleFx;

            public string ArmorBroken;

            public string RecoveryFX;

            public string RecoveryHitSlowFX;

            public string RecoveryHitStopFX;

            public string FishingIdle;

            public string FishingCast;

            public string FishingPull;

            public float[] BoundRadiusOffset;

            public Seq4ListRef<float> HugeMonsterColliders;

            public float UIAvatarScale;

            public float UIAvatarAngle;

            public string FishingWait;

            public string FishingWin;

            public string FishingLose;

            public string Dance;

            public string[] AvatarPos;

            public string InheritActionOne;

            public string InheritActionTwo;

            public string Kiss;
        }

        public RowData GetByPresentID(uint key) => BinarySearch(Table, r => r.PresentID, key);
    }
}
