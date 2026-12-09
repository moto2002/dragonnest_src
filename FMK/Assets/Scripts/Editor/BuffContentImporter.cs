using System.Collections.Generic;
using System.IO;
using NewFramework.Combat;
using NewFramework.Content;
using NewFramework.Table;
using NewFramework.Table.Config;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// Buff 清单导入器（P0，Strangler）：
    /// 读取 StreamingAssets/Tables/bufflist.bytes，经 BuffTable + XBuffTableProvider 映射，
    /// 生成 Resources/Content/BuffManifest.asset（轻量索引，不改动运行时 Buff 链路）。
    /// </summary>
    public static class BuffContentImporter
    {
        public const string AssetDir = "Assets/Resources/Content";
        public const string AssetPath = AssetDir + "/BuffManifest.asset";
        public const string TableName = "bufflist";

        [MenuItem("Tools/DN/Content/Import Buff Manifest")]
        public static void ImportAll()
        {
            var table = new BuffTable();
            int rows;
            string error;
            if (!OriginalTableLoader.TryLoad(TableName, table, out rows, out error))
            {
                Debug.LogError("[Content] Buff 表加载失败: " + error);
                return;
            }

            var provider = new XBuffTableProvider();
            provider.Load(table);

            var entries = new List<BuffManifestEntry>();
            for (int i = 0; i < table.Table.Count; i++)
            {
                BuffTable.RowData row = table.Table[i];
                if (row == null) continue;
                XBuffData data = provider.Create(row.BuffID, row.BuffLevel);
                if (data == null) continue;
                entries.Add(ToEntry(row, data));
            }

            ContentValidationReport report = BuffManifestValidator.Validate(entries);

            if (!Directory.Exists(AssetDir)) Directory.CreateDirectory(AssetDir);
            BuffContentAsset asset = AssetDatabase.LoadAssetAtPath<BuffContentAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<BuffContentAsset>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }
            asset.Buffs = entries;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 数据校验问题以警告输出，避免污染运行期 error=0 基线
            string summary = "[Content] Buff 清单导入: " + entries.Count + " 条（表行 " + rows + "），" + report;
            if (report.HasErrors) Debug.LogWarning(summary);
            else Debug.Log(summary);
        }

        private static BuffManifestEntry ToEntry(BuffTable.RowData row, XBuffData data)
        {
            return new BuffManifestEntry
            {
                Id = data.Id,
                Level = row.BuffLevel,
                Name = data.Name,
                Duration = data.Duration,
                MaxStack = data.MaxStack,
                StackRule = (int)data.StackRule,
                IsDebuff = data.IsDebuff,
                StateFlags = (int)data.StateFlags,
                ModifierCount = data.Modifiers != null ? data.Modifiers.Count : 0,
                DotCount = data.Dots != null ? data.Dots.Count : 0,
                HasTrigger = data.TriggerCondition != 0,
                HasAura = data.AuraBuffId != 0,
                HasIcon = !string.IsNullOrEmpty(data.Icon),
                HasFx = !string.IsNullOrEmpty(data.Fx),
                TriggerBuffId = data.TriggerBuffId,
                AuraBuffId = data.AuraBuffId,
                ReduceSkillCdSeconds = data.ReduceSkillCdSeconds,
                IconPath = data.Icon,
                FxPath = data.Fx,
            };
        }
    }
}
