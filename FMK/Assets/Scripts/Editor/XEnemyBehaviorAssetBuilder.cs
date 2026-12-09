using System.Collections.Generic;
using System.IO;
using BehaviorDesigner.Editor;
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using NewFramework.Combat;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 生成可编辑的敌人行为树资产（ExternalBehaviorTree）。
    ///
    /// 策划可在 Behavior Designer 窗口打开 Assets/Resources/AI/Enemy_Default.asset
    /// 直接拖拽/配置节点；运行时 XDungeonEnemyAgent 优先加载该资产，缺失时回退代码树。
    ///
    /// P7-4 手工修改保护 + 多树：BuildEnemyTrees 默认「存在即跳过」——策划在 BD 窗口
    /// 的手工编辑不会被重建覆盖（菜单 Force Rebuild 才删除重建）；BuildTree(name)
    /// 支持按名生成家族专属树模板（AI/&lt;name&gt;.asset），同样存在即跳过。
    /// </summary>
    public static class XEnemyBehaviorAssetBuilder
    {
        public const string AssetDir = "Assets/Resources/AI";
        public const string AssetPath = AssetDir + "/Enemy_Default.asset";

        [MenuItem("Tools/DN/AI/Build Enemy Trees")]
        public static void BuildEnemyTrees()
        {
            bool created = BuildTree("Enemy_Default", out string error);
            if (created) Debug.Log("[AI] 已生成行为树资产: " + AssetPath);
            else if (error != null) Debug.LogError("[AI] 行为树生成失败: " + error);
            else Debug.Log("[AI] 行为树已存在，跳过（保护手工修改）: " + AssetPath);
        }

        [MenuItem("Tools/DN/AI/Force Rebuild Enemy Default Tree")]
        public static void ForceRebuildEnemyTrees()
        {
            if (!EditorUtility.DisplayDialog("强制重建行为树",
                    "将删除并重建 " + AssetPath + "，\nBehavior Designer 窗口中的手工修改将丢失。继续？", "重建", "取消"))
                return;
            AssetDatabase.DeleteAsset(AssetPath);
            bool created = BuildTree("Enemy_Default", out string error);
            if (created) Debug.Log("[AI] 已强制重建行为树资产: " + AssetPath);
            else Debug.LogError("[AI] 行为树强制重建失败: " + error);
        }

        /// <summary>
        /// 按名生成行为树模板资产（Assets/Resources/AI/&lt;name&gt;.asset）。
        /// 已存在返回 false 且不改动（保护手工修改）；生成失败返回 false 并带 error。
        /// </summary>
        public static bool BuildTree(string name, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(name))
            {
                error = "树名为空";
                return false;
            }

            if (!Directory.Exists(AssetDir)) Directory.CreateDirectory(AssetDir);
            string path = AssetDir + "/" + name + ".asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) return false;

            var asset = ScriptableObject.CreateInstance<ExternalBehaviorTree>();

            var source = new BehaviorSource(asset);
            source.behaviorName = name;
            source.HasSerialized = true;

            Task root = XEnemyBehaviorFactory.BuildDefault();
            XEnemyBehaviorFactory.InitSharedFields(root);
            source.RootTask = root;
            source.DetachedTasks = new List<Task>();

            // 序列化成 BD 资产可读的 TaskData（与编辑器保存逻辑一致）
            SerializeJSON.Save(source);
            asset.SetBehaviorSource(source);

            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return true;
        }
    }
}
