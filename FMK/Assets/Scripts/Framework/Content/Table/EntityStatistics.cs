using System;
using System.Collections.Generic;
using System.IO;

namespace NewFramework.Table
{
    /// <summary>
    /// 实体统计数据表（原 XEntityStatistics）。
    /// P8-6 修复：迁移到泛型 CVSReader&lt;TRow&gt; 并按原版 src/XUtliPoolLib/XEntityStatistics.cs
    /// 的 RowData 声明序补全全部 55 列——原版二进制（tools/extract_original_tables.py 原样导出）
    /// 按列写出顺序即该声明序，泛型基类 SupportsOriginalBinary 自动解析。
    /// 仅收录运行时已消费字段的子集不够对齐二进制布局，必须全列（含 Seq 类型）。
    /// 按 ID 升序存储（原版导出即有序），GetByID 使用二分查找。
    /// </summary>
    public class EntityStatistics : CVSReader<EntityStatistics.RowData>
    {
        public class RowData
        {
            public string Name;

            public uint PresentID;

            public float WalkSpeed;

            public float RunSpeed;

            public float[] FloatHeight;

            public float RotateSpeed;

            public float MaxHP;

            public float AttackProb;

            public float Sight;

            public int Type;

            public uint ID;

            public Seq2ListRef<int> InBornBuff;

            public float AttackBase;

            public bool IsWander;

            public bool Block;

            public float AIStartTime;

            public float AIActionGap;

            public uint FashionTemplate;

            public int MaxSuperArmor;

            public bool IsFixedInCD;

            public uint HpSection;

            public bool EndShow;

            public bool Highlight;

            public float MagicAttackBase;

            public int UseMyMesh;

            public Seq2Ref<uint> ExtraReward;

            public float FightTogetherDis;

            public int aihit;

            public double SuperArmorRecoveryValue;

            public double SuperArmorRecoveryMax;

            public Seq2Ref<int> SuperArmorBrokenBuff;

            public bool WeakStatus;

            public int InitEnmity;

            public bool AlwaysHpBar;

            public string AiBehavior;

            public int Fightgroup;

            public bool SoloShow;

            public bool UsingGeneralCutscene;

            public bool HideName;

            public float AttackSpeed;

            public float ratioleft;

            public float ratioright;

            public float ratioidle;

            public float ratiodistance;

            public float ratioskill;

            public float ratioexp;

            public float SkillCD;

            public bool BeLocked;

            public Seq4ListRef<float> navigation;

            public int IsNavPingpong;

            public bool HideInMiniMap;

            public uint Fov;

            public Seq2ListRef<uint> Access;

            public int SummonGroup;

            public bool SameBillBoard;
        }

        public RowData GetByID(uint key) => BinarySearch(Table, r => r.ID, key);
    }
}
