using System.Collections.Generic;
using System.IO;
using GameUI.Battle;
using NewFramework.Content;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 敌人家族内容资产生成器（P0，Strangler）：
    /// 以当前硬编码的 <see cref="XBattleDefLibrary.EnemyFamilies"/> 为源，快照为
    /// Resources/Content/EnemyFamilies.asset，供 ContentCatalog 与编辑器工具消费。
    /// 运行时暂不切换（仍走旧表），待后续阶段验证等价后再接。
    ///
    /// P7-4 手工修改保护：默认「合并式」快照——只新增旧表有而资产缺的家族，
    /// 已存在家族（按 FamilyKey+Elite 匹配）字段一律不覆盖，策划在窗口/Inspector
    /// 的手工编辑不会丢失；「强制覆盖快照」菜单才整体替换为旧表值。
    /// </summary>
    public static class EnemyFamilyContentBuilder
    {
        public const string Dir = "Assets/Resources/Content";
        public const string AssetPath = Dir + "/EnemyFamilies.asset";

        [MenuItem("Tools/DN/Content/Build Enemy Family Asset")]
        public static void BuildEnemyFamilies()
        {
            int added = MergeFromLegacy(overwriteExisting: false);
            if (added >= 0) Debug.Log("[Content] 敌人家族合并快照完成（保护手工修改）: " + AssetPath + "，新增 " + added + " 条");
        }

        [MenuItem("Tools/DN/Content/Force Rebuild Enemy Family Asset")]
        public static void ForceRebuildEnemyFamilies()
        {
            if (!EditorUtility.DisplayDialog("强制覆盖快照",
                    "将用 XBattleDefLibrary 旧表整体覆盖 EnemyFamilies.asset，\n所有手工修改（含行为树绑定）将丢失。继续？", "覆盖", "取消"))
                return;
            int count = MergeFromLegacy(overwriteExisting: true);
            Debug.Log("[Content] 敌人家族强制覆盖快照完成: " + AssetPath + "，共 " + count + " 条");
        }

        /// <summary>
        /// 从旧表快照到资产。overwriteExisting=false 时按 FamilyKey+Elite 匹配跳过已存在家族（保护手工修改）。
        /// 返回新增条数；强制覆盖时返回总条数；资产加载失败返回 -1。
        /// </summary>
        public static int MergeFromLegacy(bool overwriteExisting)
        {
            if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir);

            EnemyFamilyContentAsset asset = AssetDatabase.LoadAssetAtPath<EnemyFamilyContentAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<EnemyFamilyContentAsset>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }

            // 快照：保留槽位顺序（首领房固定索引依赖顺序）；旧表源是数组
            XEnemyFamilyDef[] legacy = XBattleDefLibrary.EnemyFamilies;
            int added = 0;
            if (overwriteExisting)
            {
                asset.Families = new List<XEnemyFamilyDef>(legacy);
                added = legacy.Length;
            }
            else
            {
                // 已有家族集合：FamilyKey + Elite 标记联合主键（同 key 允许普通/精英变体）
                var existing = new HashSet<string>();
                for (int i = 0; i < asset.Families.Count; i++)
                {
                    XEnemyFamilyDef f = asset.Families[i];
                    if (f != null && !string.IsNullOrEmpty(f.FamilyKey))
                        existing.Add(f.FamilyKey + "|" + f.Elite);
                }
                for (int i = 0; i < legacy.Length; i++)
                {
                    XEnemyFamilyDef f = legacy[i];
                    if (f == null) continue;
                    string key = f.FamilyKey + "|" + f.Elite;
                    if (existing.Contains(key)) continue;
                    asset.Families.Add(f);
                    existing.Add(key);
                    added++;
                }
            }

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return added;
        }
    }
}
