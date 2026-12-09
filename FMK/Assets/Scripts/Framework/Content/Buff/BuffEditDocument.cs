using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Combat;

namespace NewFramework.Content
{
    /// <summary>
    /// Buff 编辑文档（P7-3）：bufflist 表单行（BuffID + 等级）导出的可序列化快照。
    /// 编辑对象是文档快照，保存为编辑器侧覆盖资产（Strangler），不回写 bufflist.bytes，
    /// 运行时仍由 XBuffTableProvider 直接读表；覆盖合并接线留待后续阶段。
    ///
    /// 修正/持续伤害直接复用运行时可序列化类型（XBuffModifier / XBuffDot），
    /// 保证往返转换零失真；状态位聚合成一个 int（原版 States 数组各值本就是位标志）。
    /// </summary>
    [Serializable]
    public sealed class BuffEditDocument
    {
        public int Id;
        public int Level;
        public string Name;
        public float Duration = 5f;
        public int MaxStack = 1;
        public XBuffStackRule StackRule = XBuffStackRule.RefreshDuration;
        public bool IsDebuff;
        public int SubType;

        /// <summary>控制状态位聚合（XBuffStateFlags 位或）。</summary>
        public int StateFlags;

        public List<XBuffModifier> Modifiers = new List<XBuffModifier>();
        public List<XBuffDot> Dots = new List<XBuffDot>();

        // 触发（默认值对齐 XBuffData，避免新建文档被校验判为误编辑）
        public int TriggerCondition;
        public float TriggerRate = 1f;
        public float TriggerCooldown;
        public int TriggerMaxCount;
        public int TriggerBuffId;
        public int TriggerBuffLevel = 1;
        public int TriggerSkillId;

        // 光环
        public int AuraBuffId;
        public int AuraBuffLevel = 1;
        public float AuraInterval = 1f;
        public float AuraRange = 5f;
        public int TargetType;

        // 防御/特殊
        public float DamageReduce;
        public int ClearType;
        public float DamageReflection;
        public float LifeSteal;
        public float ReduceSkillCdSeconds;
        public int ReduceSkillCdId;

        // 引用（只读展示 + 参考校验）
        public string IconPath;
        public string FxPath;
        public int[] ClearTypes;
        public uint[] Tags;
        public string[] TriggerParams;
    }

    /// <summary>
    /// 编辑器侧覆盖资产容器（P7-3 Strangler）：存于 Resources/Content/BuffEditOverrides/&lt;Id&gt;_&lt;Level&gt;.asset。
    /// 运行时经 BuffEditOverrideStore 在 XBuffTableProvider.Create 出口覆盖合并。
    /// </summary>
    public sealed class BuffEditDocumentAsset : ScriptableObject
    {
        public BuffEditDocument Document;
    }

    /// <summary>
    /// P7-3 运行时接线（Strangler）：BuffEditOverrides 覆盖资产的查找与应用。
    /// 覆盖资产不存在（空表）时零行为变化；命中时按 (Id, Level) 把文档快照写回 XBuffData。
    /// </summary>
    public static class BuffEditOverrideStore
    {
        private static Dictionary<long, BuffEditDocument> _docs;

        /// <summary>测试注入点：直接指定覆盖文档集合（传 null 等价清空）。生产路径走 Resources.LoadAll。</summary>
        public static void SetOverridesForTest(params BuffEditDocument[] docs)
        {
            _docs = new Dictionary<long, BuffEditDocument>();
            if (docs == null) return;
            for (int i = 0; i < docs.Length; i++)
            {
                BuffEditDocument d = docs[i];
                if (d != null) _docs[Key(d.Id, d.Level)] = d;
            }
        }

        /// <summary>清空注入的覆盖表（下次访问重新走 Resources.LoadAll）。</summary>
        public static void ClearOverridesForTest()
        {
            _docs = null;
        }

        /// <summary>P8-2：失效覆盖表缓存，下次访问重新走 Resources.LoadAll。
        /// 供编辑器在覆盖资产变更后主动调用；显式调用才生效，不改查找语义。</summary>
        public static void Reload()
        {
            _docs = null;
        }

        public static bool TryGet(int id, int level, out BuffEditDocument doc)
        {
            EnsureLoaded();
            return _docs.TryGetValue(Key(id, level), out doc);
        }

        /// <summary>命中覆盖则把文档快照写回 data；不命中零变化。</summary>
        public static void Apply(XBuffData data, int id, int level)
        {
            if (data == null) return;
            BuffEditDocument doc;
            if (TryGet(id, level, out doc)) BuffEditDocumentBuilder.ApplyTo(doc, data);
        }

        private static void EnsureLoaded()
        {
            if (_docs != null) return;
            _docs = new Dictionary<long, BuffEditDocument>();
            BuffEditDocumentAsset[] assets = Resources.LoadAll<BuffEditDocumentAsset>("Content/BuffEditOverrides");
            for (int i = 0; i < assets.Length; i++)
            {
                BuffEditDocumentAsset asset = assets[i];
                if (asset == null || asset.Document == null) continue;
                _docs[Key(asset.Document.Id, asset.Document.Level)] = asset.Document;
            }
        }

        private static long Key(int id, int level)
        {
            return ((long)id << 32) | (uint)Mathf.Max(0, level);
        }
    }

    /// <summary>Raw → 编辑文档构建器（P7-3）：XBuffData ↔ BuffEditDocument 纯转换，无 IO。</summary>
    public static class BuffEditDocumentBuilder
    {
        /// <summary>由运行时 Buff 数据构建编辑文档（data 为 null 时返回仅含主键的空文档）。</summary>
        public static BuffEditDocument FromRaw(XBuffData data, int level)
        {
            var doc = new BuffEditDocument { Level = level };
            if (data == null) return doc;

            doc.Id = data.Id;
            doc.Level = level;
            doc.Name = data.Name;
            doc.Duration = data.Duration;
            doc.MaxStack = data.MaxStack;
            doc.StackRule = data.StackRule;
            doc.IsDebuff = data.IsDebuff;
            doc.SubType = data.SubType;
            doc.StateFlags = (int)data.StateFlags;

            if (data.Modifiers != null)
                doc.Modifiers.AddRange(data.Modifiers);
            if (data.Dots != null)
                doc.Dots.AddRange(data.Dots);

            doc.TriggerCondition = data.TriggerCondition;
            doc.TriggerRate = data.TriggerRate;
            doc.TriggerCooldown = data.TriggerCooldown;
            doc.TriggerMaxCount = data.TriggerMaxCount;
            doc.TriggerBuffId = data.TriggerBuffId;
            doc.TriggerBuffLevel = data.TriggerBuffLevel;
            doc.TriggerSkillId = data.TriggerSkillId;

            doc.AuraBuffId = data.AuraBuffId;
            doc.AuraBuffLevel = data.AuraBuffLevel;
            doc.AuraInterval = data.AuraInterval;
            doc.AuraRange = data.AuraRange;
            doc.TargetType = data.TargetType;

            doc.DamageReduce = data.DamageReduce;
            doc.ClearType = data.ClearType;
            doc.DamageReflection = data.DamageReflection;
            doc.LifeSteal = data.LifeSteal;
            doc.ReduceSkillCdSeconds = data.ReduceSkillCdSeconds;
            doc.ReduceSkillCdId = data.ReduceSkillCdId;

            doc.IconPath = data.Icon;
            doc.FxPath = data.Fx;
            doc.ClearTypes = data.ClearTypes;
            doc.Tags = data.Tags;
            doc.TriggerParams = data.TriggerParams;
            return doc;
        }

        /// <summary>把编辑文档写回运行时 Buff 数据（覆盖合并接线时复用；纯转换、无 IO）。</summary>
        public static void ApplyTo(BuffEditDocument doc, XBuffData target)
        {
            if (doc == null || target == null) return;

            target.Id = doc.Id;
            target.Name = doc.Name;
            target.Duration = doc.Duration;
            target.MaxStack = doc.MaxStack;
            target.StackRule = doc.StackRule;
            target.IsDebuff = doc.IsDebuff;
            target.SubType = doc.SubType;
            target.States = doc.StateFlags > 0 ? new[] { doc.StateFlags } : null;

            target.Modifiers.Clear();
            if (doc.Modifiers != null) target.Modifiers.AddRange(doc.Modifiers);
            target.Dots.Clear();
            if (doc.Dots != null) target.Dots.AddRange(doc.Dots);

            target.TriggerCondition = doc.TriggerCondition;
            target.TriggerRate = doc.TriggerRate;
            target.TriggerCooldown = doc.TriggerCooldown;
            target.TriggerMaxCount = doc.TriggerMaxCount;
            target.TriggerBuffId = doc.TriggerBuffId;
            target.TriggerBuffLevel = doc.TriggerBuffLevel;
            target.TriggerSkillId = doc.TriggerSkillId;

            target.AuraBuffId = doc.AuraBuffId;
            target.AuraBuffLevel = doc.AuraBuffLevel;
            target.AuraInterval = doc.AuraInterval;
            target.AuraRange = doc.AuraRange;
            target.TargetType = doc.TargetType;

            target.DamageReduce = doc.DamageReduce;
            target.ClearType = doc.ClearType;
            target.ClearTypes = doc.ClearTypes;
            target.DamageReflection = doc.DamageReflection;
            target.LifeSteal = doc.LifeSteal;
            target.ReduceSkillCdSeconds = doc.ReduceSkillCdSeconds;
            target.ReduceSkillCdId = doc.ReduceSkillCdId;

            target.Tags = doc.Tags;
            target.TriggerParams = doc.TriggerParams;
            target.Icon = doc.IconPath;
            target.Fx = doc.FxPath;
        }
    }
}
