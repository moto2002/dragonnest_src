using System.Collections.Generic;
using System.IO;
using BehaviorDesigner.Runtime;
using NewFramework.Content;
using NewFramework.OriginalRes;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// P7-4 敌人家族/行为树编辑器：家族参数可视化编辑 + 行为树绑定管理 + 保存前校验。
    ///
    /// 编辑对象是 Resources/Content/EnemyFamilies.asset 本身（可编辑 SO 资产），
    /// 保存只 SetDirty+SaveAssets，不走 Builder 重建——手工修改天然受保护；
    /// 行为树节点编辑仍在 Behavior Designer 窗口（窗口内按钮选中树资产方便双击打开），
    /// 「生成专属树」经 XEnemyBehaviorAssetBuilder.BuildTree（存在即跳过）。
    ///
    /// 校验：EnemyFamilyValidator（参数合法性 + 谓词注入的资源存在性），保存不受错误阻断
    /// （家族资产编辑即生效于编辑器工具，错误仅提示）；强制覆盖快照有确认弹窗。
    ///
    /// 菜单：Tools/DN/Content/Enemy Families
    /// </summary>
    public sealed class EnemyFamilyEditorWindow : EditorWindow
    {
        private EnemyFamilyContentAsset _asset;
        private int _selected = -1;
        private Vector2 _listScroll;
        private Vector2 _inspScroll;
        private ContentValidationReport _report;

        // 折叠
        private bool _foldBasic = true;
        private bool _foldCombat = true;
        private bool _foldAnims;
        private bool _foldFx;
        private bool _foldPool;
        private bool _foldTree = true;

        // 行为树资产候选（相对 Resources 路径，如 "AI/Enemy_Default"）
        private List<string> _treePaths;

        [MenuItem("Tools/DN/Content/Enemy Families")]
        public static void Open()
        {
            var w = GetWindow<EnemyFamilyEditorWindow>("敌人家族");
            w.minSize = new Vector2(820f, 540f);
            w.Show();
        }

        private void OnGUI()
        {
            DrawToolbar();
            if (_asset == null)
                _asset = AssetDatabase.LoadAssetAtPath<EnemyFamilyContentAsset>(EnemyFamilyContentBuilder.AssetPath);
            if (_asset == null)
            {
                EditorGUILayout.HelpBox(
                    "资产未生成：请先执行 Tools/DN/Content/Build Enemy Family Asset（合并式快照，保护手工修改）。",
                    MessageType.Info);
                return;
            }

            EditorGUILayout.BeginHorizontal();
            DrawFamilyList();
            EditorGUILayout.BeginVertical();
            if (_selected < 0 || _selected >= _asset.Families.Count)
                EditorGUILayout.HelpBox("从左侧选择家族进行编辑；底部可新增/删除家族。", MessageType.Info);
            else
            {
                _inspScroll = EditorGUILayout.BeginScrollView(_inspScroll);
                DrawFamilyInspector(_asset.Families[_selected]);
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("刷新资产", EditorStyles.toolbarButton)) { _asset = null; _treePaths = null; _selected = -1; }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("合并快照(保护手工)", EditorStyles.toolbarButton))
            {
                EnemyFamilyContentBuilder.BuildEnemyFamilies();
                _asset = null;
            }
            if (GUILayout.Button("强制覆盖快照", EditorStyles.toolbarButton))
            {
                EnemyFamilyContentBuilder.ForceRebuildEnemyFamilies();
                _asset = null;
                _selected = -1;
            }
            if (_asset != null)
            {
                if (GUILayout.Button("校验", EditorStyles.toolbarButton)) _report = ValidateFamilies();
                if (GUILayout.Button("保存资产", EditorStyles.toolbarButton)) SaveAsset();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawFamilyList()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(210f));
            EditorGUILayout.LabelField("家族（编成槽位序）", EditorStyles.boldLabel);
            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            for (int i = 0; i < _asset.Families.Count; i++)
            {
                XEnemyFamilyDef f = _asset.Families[i];
                if (f == null) continue;
                string title = "[" + i + "] " + (f.FamilyKey ?? "-") + (f.Elite ? " (精英)" : string.Empty);
                var style = i == _selected ? EditorStyles.boldLabel : EditorStyles.label;
                Rect r = EditorGUILayout.BeginHorizontal();
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { _selected = i; Repaint(); }
                GUILayout.Label(title, style);
                if (!string.IsNullOrEmpty(f.BehaviorTree)) GUILayout.Label("🌳", EditorStyles.miniLabel, GUILayout.Width(18f));
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ 新增家族")) AddFamily();
            GUI.enabled = _selected >= 0;
            if (GUILayout.Button("- 删除选中") && _selected >= 0)
            {
                if (EditorUtility.DisplayDialog("删除家族",
                        "从资产中删除 [" + _selected + "] " + _asset.Families[_selected].FamilyKey + "？", "删除", "取消"))
                {
                    _asset.Families.RemoveAt(_selected);
                    _selected = -1;
                    SaveAsset();
                }
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void AddFamily()
        {
            var def = new XEnemyFamilyDef
            {
                Models = new[] { "" },
                FamilyKey = "new_family",
            };
            _asset.Families.Add(def);
            _selected = _asset.Families.Count - 1;
            SaveAsset();
        }

        // ============================================================
        //  家族 Inspector
        // ============================================================

        private void DrawFamilyInspector(XEnemyFamilyDef f)
        {
            // ---- 基础 ----
            _foldBasic = EditorGUILayout.Foldout(_foldBasic, "基础 / 精英", true);
            if (_foldBasic)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUI.BeginChangeCheck();
                f.FamilyKey = EditorGUILayout.TextField("FamilyKey (技能库关联键)", f.FamilyKey);
                f.Models = DrawStringArray("模型名", f.Models, "如 goblin");
                f.Ranged = EditorGUILayout.Toggle("远程家族（站定射击）", f.Ranged);
                f.Elite = EditorGUILayout.Toggle("精英/BOSS 变体", f.Elite);
                if (f.Elite) f.EliteSkill = EditorGUILayout.TextField("精英预警技能", f.EliteSkill);
                if (EditorGUI.EndChangeCheck()) MarkDirty();
                EditorGUILayout.EndVertical();
            }

            // ---- 交战 ----
            _foldCombat = EditorGUILayout.Foldout(_foldCombat, "交战参数", true);
            if (_foldCombat)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUI.BeginChangeCheck();
                f.AttackInterval = EditorGUILayout.FloatField("攻击间隔 (s)", f.AttackInterval);
                f.AttackRange = EditorGUILayout.FloatField("攻击距离 (m)", f.AttackRange);
                f.DetectRadius = EditorGUILayout.FloatField("发现距离 (m)", f.DetectRadius);
                f.LoseRadius = EditorGUILayout.FloatField("脱战距离 (m)", f.LoseRadius);
                f.MoveSpeed = EditorGUILayout.FloatField("移速 (m/s)", f.MoveSpeed);
                f.MaxConcurrentAttackers = EditorGUILayout.IntField("同时出手上限", f.MaxConcurrentAttackers);
                if (EditorGUI.EndChangeCheck()) MarkDirty();
                EditorGUILayout.EndVertical();
            }

            // ---- 动画/受击 ----
            _foldAnims = EditorGUILayout.Foldout(_foldAnims, "动画段 / 受击链 / 音效", true);
            if (_foldAnims)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUI.BeginChangeCheck();
                f.Idle = EditorGUILayout.TextField("Idle", f.Idle);
                f.Attack = EditorGUILayout.TextField("Attack", f.Attack);
                f.Hit = EditorGUILayout.TextField("Hit", f.Hit);
                f.Dead = EditorGUILayout.TextField("Dead", f.Dead);
                f.Run = EditorGUILayout.TextField("Run", f.Run);
                f.HitPrefix = EditorGUILayout.TextField("受击段前缀", f.HitPrefix);
                f.HitLeft = EditorGUILayout.TextField("受击方向左", f.HitLeft);
                f.HitRight = EditorGUILayout.TextField("受击方向右", f.HitRight);
                f.FlyChain = DrawStringArray("浮空链", f.FlyChain, null);
                f.RollChain = DrawStringArray("翻滚链", f.RollChain, null);
                f.SndAttack = EditorGUILayout.TextField("攻击音效", f.SndAttack);
                f.SndDead = EditorGUILayout.TextField("死亡音效", f.SndDead);
                f.SndHit = EditorGUILayout.TextField("受击音效", f.SndHit);
                if (EditorGUI.EndChangeCheck()) MarkDirty();
                EditorGUILayout.EndVertical();
            }

            // ---- FX ----
            _foldFx = EditorGUILayout.Foldout(_foldFx, "特效", true);
            if (_foldFx)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUI.BeginChangeCheck();
                f.FxKey = EditorGUILayout.TextField("攻击 FX（空=全局刀光降级）", f.FxKey);
                f.AttackPoolFxs = DrawStringArray("段级 FX（与攻击池平行）", f.AttackPoolFxs, null);
                if (EditorGUI.EndChangeCheck()) MarkDirty();
                EditorGUILayout.EndVertical();
            }

            // ---- 攻击池 ----
            _foldPool = EditorGUILayout.Foldout(_foldPool, "多段攻击池", true);
            if (_foldPool)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUI.BeginChangeCheck();
                f.AttackPool = DrawStringArray("攻击段名池", f.AttackPool, null);
                f.AttackRates = DrawFloatArray("伤害倍率（缺项=1）", f.AttackRates);
                if (EditorGUI.EndChangeCheck()) MarkDirty();
                EditorGUILayout.EndVertical();
            }

            // ---- 行为树 ----
            _foldTree = EditorGUILayout.Foldout(_foldTree, "行为树绑定", true);
            if (_foldTree)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                List<string> options = TreeOptions();
                int current = options.IndexOf(f.BehaviorTree ?? string.Empty);
                EditorGUI.BeginChangeCheck();
                int picked = EditorGUILayout.Popup("绑定树（空=默认树）", current, options.ToArray());
                if (EditorGUI.EndChangeCheck() && picked >= 0)
                {
                    string value = options[picked];
                    f.BehaviorTree = string.IsNullOrEmpty(value) ? null : value;
                    MarkDirty();
                }

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("生成专属树模板"))
                {
                    string name = "Enemy_" + (string.IsNullOrEmpty(f.FamilyKey) ? "Unnamed" : f.FamilyKey);
                    string error;
                    bool created = XEnemyBehaviorAssetBuilder.BuildTree(name, out error);
                    if (created)
                    {
                        _treePaths = null;
                        f.BehaviorTree = "AI/" + name;
                        SaveAsset();
                        Debug.Log("[FamilyEditor] 已生成专属树并绑定: " + f.BehaviorTree);
                    }
                    else if (error != null) EditorUtility.DisplayDialog("生成失败", error, "好的");
                    else EditorUtility.DisplayDialog("已存在",
                        "树资产 " + name + " 已存在（保护手工修改，未改动）。\n如需重建请用 Tools/DN/AI/Force Rebuild。", "好的");
                    _report = ValidateFamilies();
                }
                GUI.enabled = current > 0; // 首项是「空=默认树」，只有选中具体树才可定位
                if (GUILayout.Button("定位树资产") && current > 0)
                {
                    var tree = AssetDatabase.LoadAssetAtPath<ExternalBehaviorTree>(
                        "Assets/Resources/" + options[current] + ".asset");
                    if (tree != null)
                    {
                        Selection.activeObject = tree;
                        EditorGUIUtility.PingObject(tree);
                    }
                }
                GUI.enabled = true;
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }

            // ---- 校验报告 ----
            if (_report != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("校验报告", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(_report.ToString(),
                    _report.HasErrors ? MessageType.Error
                        : (_report.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info));
            }
        }

        // ============================================================
        //  数组编辑辅助
        // ============================================================

        private static string[] DrawStringArray(string label, string[] array, string emptyHint)
        {
            EditorGUILayout.LabelField(label + (array == null || array.Length == 0 ? "（空）" : " (" + array.Length + ")"),
                EditorStyles.miniBoldLabel);
            int len = array != null ? array.Length : 0;
            for (int i = 0; i < len; i++)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUI.BeginChangeCheck();
                string value = EditorGUILayout.TextField("[" + i + "]", array[i]);
                if (EditorGUI.EndChangeCheck()) array[i] = value;
                if (GUILayout.Button("×", GUILayout.Width(22f)))
                {
                    array = RemoveAt(array, i);
                    return array; // 删除后本帧不再绘制剩余行
                }
                EditorGUILayout.EndHorizontal();
            }
            if (!string.IsNullOrEmpty(emptyHint) && (array == null || array.Length == 0))
                EditorGUILayout.LabelField(emptyHint, EditorStyles.miniLabel);
            if (GUILayout.Button("+ " + label))
                array = array != null ? Append(array, string.Empty) : new[] { string.Empty };
            return array;
        }

        private static float[] DrawFloatArray(string label, float[] array)
        {
            EditorGUILayout.LabelField(label + (array == null || array.Length == 0 ? "（空）" : " (" + array.Length + ")"),
                EditorStyles.miniBoldLabel);
            int len = array != null ? array.Length : 0;
            for (int i = 0; i < len; i++)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUI.BeginChangeCheck();
                float value = EditorGUILayout.FloatField("[" + i + "]", array[i]);
                if (EditorGUI.EndChangeCheck()) array[i] = value;
                if (GUILayout.Button("×", GUILayout.Width(22f)))
                {
                    array = RemoveAt(array, i);
                    return array;
                }
                EditorGUILayout.EndHorizontal();
            }
            if (GUILayout.Button("+ " + label))
                array = array != null ? Append(array, 1f) : new[] { 1f };
            return array;
        }

        private static string[] RemoveAt(string[] array, int index)
        {
            var list = new List<string>(array);
            list.RemoveAt(index);
            return list.ToArray();
        }

        private static float[] RemoveAt(float[] array, int index)
        {
            var list = new List<float>(array);
            list.RemoveAt(index);
            return list.ToArray();
        }

        private static string[] Append(string[] array, string value)
        {
            var list = new List<string>(array);
            list.Add(value);
            return list.ToArray();
        }

        private static float[] Append(float[] array, float value)
        {
            var list = new List<float>(array);
            list.Add(value);
            return list.ToArray();
        }

        // ============================================================
        //  行为树候选 / 校验 / 保存
        // ============================================================

        private List<string> TreeOptions()
        {
            if (_treePaths == null)
            {
                _treePaths = new List<string> { string.Empty }; // 首项 = 空（默认树）
                string[] guids = AssetDatabase.FindAssets("t:ExternalBehaviorTree", new[] { "Assets/Resources/AI" });
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(path)) continue;
                    string rel = path.StartsWith("Assets/Resources/") ? path.Substring("Assets/Resources/".Length) : path;
                    rel = rel.EndsWith(".asset") ? rel.Substring(0, rel.Length - ".asset".Length) : rel;
                    _treePaths.Add(rel);
                }
            }
            return _treePaths;
        }

        /// <summary>谓词装配与 ContentCatalogWindow（P7-1）同配方。</summary>
        private ContentValidationReport ValidateFamilies()
        {
            System.Func<string, bool> modelExists = OriginalResLoader.ModelExists;
            System.Func<string, bool> fxExists = OriginalResLoader.FxExists;
            var index = OriginalAudioClipLoader.LoadSoundIndex();
            System.Func<string, bool> sndExists = index != null ? n => index.ContainsKey(n) : null;
            string resRoot = Path.Combine(Application.dataPath, "Resources");
            System.Func<string, bool> treeExists = delegate(string path)
            {
                if (string.IsNullOrEmpty(path)) return false;
                return File.Exists(Path.Combine(resRoot, path.Replace('/', Path.DirectorySeparatorChar) + ".asset"));
            };
            return EnemyFamilyValidator.Validate(_asset.Families, modelExists, fxExists, sndExists, treeExists);
        }

        private void MarkDirty()
        {
            EditorUtility.SetDirty(_asset);
            _report = ValidateFamilies();
            Repaint();
        }

        private void SaveAsset()
        {
            EditorUtility.SetDirty(_asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[FamilyEditor] 已保存敌人家族资产: " + EnemyFamilyContentBuilder.AssetPath
                + "，共 " + _asset.Families.Count + " 条");
        }
    }
}
