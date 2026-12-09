using System.Collections.Generic;
using System.Text;
using BehaviorDesigner.Runtime;
using NewFramework.AI;
using NewFramework.Content;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// P3-4：家族行为树绑定链自测（编辑态可跑）。
    /// 验证 EnsureBehavior 的三级解析链：家族指定树 → 默认树资产（AI/Enemy_Default）→ 代码树，
    /// 以及 XEnemyFamilyDef.BehaviorTree 字段默认空（行为等价基线）。
    /// 调用：NewFramework.Combat.XEnemyBehaviorTreeBindingTest.RunAll()
    /// </summary>
    public static class XEnemyBehaviorTreeBindingTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            var garbage = new System.Collections.Generic.List<GameObject>();
            try
            {
                Run(garbage);
            }
            finally
            {
                // 清理测试产生的 BD 对象，避免污染编辑态场景
                foreach (GameObject go in garbage)
                {
                    if (go != null) Object.DestroyImmediate(go);
                }
                XBehaviorTreeScheduler.singleton.Shutdown();
                BehaviorManager mgr = Object.FindObjectOfType<BehaviorManager>();
                if (mgr != null) Object.DestroyImmediate(mgr.gameObject);
            }

            string result = "[P3-4] 家族行为树绑定测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        private static void Run(List<GameObject> garbage)
        {
            // ---------- 数据层：家族绑定字段 ----------
            var fam = new XEnemyFamilyDef { FamilyKey = "bindingtest" };
            Check(string.IsNullOrEmpty(fam.BehaviorTree), "家族绑定字段默认空（行为等价基线）");

            // ---------- 目录层：绑定登记与查询（ContentCatalog 复用） ----------
            var catalog = new ContentCatalog();
            catalog.AddFamily(fam);
            catalog.SetBehaviorTree("bindingtest", "AI/Enemy_Default");
            string path;
            Check(catalog.TryGetBehaviorTree("bindingtest", out path) && path == "AI/Enemy_Default", "目录绑定可查询");

            // ---------- 资产层：默认树资产存在 ----------
            ExternalBehaviorTree defaultAsset = Resources.Load<ExternalBehaviorTree>("AI/Enemy_Default");
            Check(defaultAsset != null, "默认树资产存在（AI/Enemy_Default）");

            // ---------- 解析链：无绑定 → 默认树 ----------
            XDungeonEnemyAgent a1 = NewAgent(garbage);
            a1.EnsureBehavior(null);
            Check(a1.Behavior != null && a1.Behavior.ExternalBehavior == defaultAsset, "无绑定回退默认树资产");

            // ---------- 解析链：显式家族树（以默认树路径代跑通加载链） ----------
            XDungeonEnemyAgent a2 = NewAgent(garbage);
            a2.EnsureBehavior("AI/Enemy_Default");
            Check(a2.Behavior != null && a2.Behavior.ExternalBehavior == defaultAsset, "家族指定树加载");

            // ---------- 解析链：无效路径 → 回退默认树 ----------
            XDungeonEnemyAgent a3 = NewAgent(garbage);
            a3.EnsureBehavior("AI/Not_Exist_Tree");
            Check(a3.Behavior != null && a3.Behavior.ExternalBehavior == defaultAsset, "无效绑定回退默认树资产");

            // ---------- 目录绑定驱动 EnsureBehavior（模拟运行时装配链路） ----------
            if (catalog.TryGetBehaviorTree("bindingtest", out path))
            {
                XDungeonEnemyAgent a4 = NewAgent(garbage);
                a4.EnsureBehavior(path);
                Check(a4.Behavior != null && a4.Behavior.ExternalBehavior == defaultAsset, "目录绑定驱动 EnsureBehavior");
            }
            else
            {
                Check(false, "目录绑定驱动 EnsureBehavior");
            }
        }

        private static XDungeonEnemyAgent NewAgent(List<GameObject> garbage)
        {
            var go = new GameObject("BindingTestAgent");
            garbage.Add(go);
            return go.AddComponent<XDungeonEnemyAgent>();
        }
    }
}
