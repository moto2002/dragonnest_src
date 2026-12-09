using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 实体/战斗数值窗口（P8-6）：Tools/DN/Content/Entities &amp; Battle。
    /// 实体页：NpcInfoTable(xnpclist) / EntityPresentation(xentitypresentation) / EntityStatistics(xentitystatistics)
    /// 三表联动只读查看（NpcInfo.PresentID → Presentation 外观；NpcInfo.ID → Statistics 数值），
    /// Prefab 经 OriginalResLoader.ModelExists 检查原版模型产物存在性。
    /// 战斗页：XBattleDefLibrary 全部外置参数反射只读展示。
    /// 勘察结论（P8-6）：XBattleDefLibrary 全部为 C# const / static readonly——编译期固化，
    /// 运行时不可改值，故战斗页只读（改数值需改源码走代码变更流程，符合行为等价约束）。
    /// </summary>
    public sealed class EntityBattleWindow : EditorWindow
    {
        private int _tab;
        private static readonly string[] Tabs = { "实体（三表联动）", "战斗数值（XBattleDefLibrary）" };

        // —— 实体页状态 ——
        private NewFramework.Table.Config.NpcInfoTable _npc;
        private NewFramework.Table.EntityPresentation _presentation;
        private NewFramework.Table.EntityStatistics _statistics;
        private string _tableStatus;
        private string _search = string.Empty;
        private Vector2 _listScroll;
        private Vector2 _detailScroll;
        private uint _selectedNpcId;
        private bool _tableLoadFailed;

        // —— 战斗页状态 ——
        private Vector2 _battleScroll;
        private FieldInfo[] _battleFields;

        [MenuItem("Tools/DN/Content/Entities & Battle")]
        public static void Open()
        {
            var window = GetWindow<EntityBattleWindow>("实体与战斗数值");
            window.minSize = new Vector2(680f, 440f);
        }

        private void OnGUI()
        {
            int tab = GUILayout.Toolbar(_tab, Tabs);
            if (tab != _tab)
            {
                _tab = tab;
                if (_tab == 1 && _battleFields == null) LoadBattleFields();
            }

            EditorGUILayout.Space(4f);
            if (_tab == 0) DrawEntityTab();
            else DrawBattleTab();
        }

        // ============================================================
        //  实体页：三表联动只读
        // ============================================================

        private void EnsureTables()
        {
            if (_tableLoadFailed) return;
            if (_npc == null)
            {
                var table = new NewFramework.Table.Config.NpcInfoTable();
                if (TryLoad("xnpclist", table)) _npc = table;
            }
            if (_presentation == null)
            {
                var table = new NewFramework.Table.EntityPresentation();
                if (TryLoad("xentitypresentation", table)) _presentation = table;
            }
            if (_statistics == null)
            {
                var table = new NewFramework.Table.EntityStatistics();
                if (TryLoad("xentitystatistics", table)) _statistics = table;
            }
            _tableStatus = _npc != null && _presentation != null && _statistics != null
                ? null
                : "三表存在加载失败项（明细见各区块提示；Tables/ 目录缺文件则该表不可用）";
        }

        private static bool TryLoad(string tableName, NewFramework.Table.CVSReader table)
        {
            return NewFramework.Table.OriginalTableLoader.TryLoad(tableName, table, out _, out _);
        }

        private void DrawEntityTab()
        {
            EnsureTables();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("重载三表", GUILayout.Width(70)))
            {
                _npc = null;
                _presentation = null;
                _statistics = null;
                _tableLoadFailed = false;
                _selectedNpcId = 0;
                EnsureTables();
            }
            _search = EditorGUILayout.TextField("搜索（ID/名称）", _search);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            if (!string.IsNullOrEmpty(_tableStatus))
                EditorGUILayout.HelpBox(_tableStatus, MessageType.Warning);

            if (_npc == null || _npc.Table == null || _npc.Table.Count == 0)
            {
                EditorGUILayout.HelpBox("xnpclist 加载失败或为空（Tables/xnpclist.bytes 缺失）。", MessageType.Warning);
                return;
            }

            EditorGUILayout.LabelField(
                "NPC " + _npc.Table.Count + " 行 / 外观 " + (_presentation != null ? _presentation.Table.Count : 0)
                + " 行 / 统计 " + (_statistics != null ? _statistics.Table.Count : 0) + " 行",
                EditorStyles.miniLabel);

            EditorGUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label("NPCID", GUILayout.Width(56));
            GUILayout.Label("名称", GUILayout.MinWidth(110));
            GUILayout.Label("PresentID", GUILayout.Width(66));
            GUILayout.Label("外观 Prefab", GUILayout.MinWidth(140));
            GUILayout.Label("模型", GUILayout.Width(40));
            GUILayout.Label("MaxHP", GUILayout.Width(56));
            EditorGUILayout.EndHorizontal();

            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            string filter = _search == null ? "" : _search.Trim();
            int shown = 0;
            foreach (NewFramework.Table.Config.NpcInfoTable.RowData row in _npc.Table)
            {
                if (row == null) continue;
                if (filter.Length > 0
                    && row.Name != null && row.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                    && !row.ID.ToString().Contains(filter))
                    continue;
                DrawEntityRow(row);
                shown++;
                if (shown >= 300)
                {
                    EditorGUILayout.LabelField("…… 匹配过多，仅显示前 300 行", EditorStyles.miniLabel);
                    break;
                }
            }
            if (shown == 0) EditorGUILayout.LabelField("（无匹配）");
            EditorGUILayout.EndScrollView();

            DrawEntityDetail();
        }

        private void DrawEntityRow(NewFramework.Table.Config.NpcInfoTable.RowData row)
        {
            NewFramework.Table.EntityStatistics.RowData stat = _statistics != null
                ? _statistics.GetByID(row.ID)
                : null;
            NewFramework.Table.EntityPresentation.RowData pres = _presentation != null && row.PresentID > 0
                ? _presentation.GetByPresentID(row.PresentID)
                : null;

            EditorGUILayout.BeginHorizontal(GUI.skin.box);
            var idRect = GUILayoutUtility.GetRect(56f, 18f, GUILayout.ExpandWidth(false));
            GUI.Label(idRect, row.ID.ToString(),
                _selectedNpcId == row.ID ? EditorStyles.boldLabel : EditorStyles.label);
            if (Event.current.type == EventType.MouseDown && idRect.Contains(Event.current.mousePosition))
            {
                _selectedNpcId = row.ID;
                Repaint();
            }
            GUILayout.Label(row.Name ?? "-", GUILayout.MinWidth(110));
            GUILayout.Label(row.PresentID > 0 ? row.PresentID.ToString() : "-", GUILayout.Width(66));
            GUILayout.Label(pres != null ? (pres.Prefab ?? "-") : "（无外观行）", GUILayout.MinWidth(140));

            // 模型产物存在性：Prefab 名走运行时同源谓词
            string modelState = "·";
            Color modelColor = new Color(0.6f, 0.6f, 0.6f);
            if (pres != null && !string.IsNullOrEmpty(pres.Prefab))
            {
                if (OriginalResLoader.ModelExists(pres.Prefab))
                {
                    modelState = "有";
                    modelColor = new Color(0.2f, 0.75f, 0.3f);
                }
                else
                {
                    modelState = "缺";
                    modelColor = new Color(0.9f, 0.25f, 0.2f);
                }
            }
            var st = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = modelColor } };
            GUILayout.Label(modelState, st, GUILayout.Width(40));
            GUILayout.Label(stat != null ? stat.MaxHP.ToString("0") : "-", GUILayout.Width(56));
            EditorGUILayout.EndHorizontal();
        }

        private void DrawEntityDetail()
        {
            if (_selectedNpcId == 0) return;
            NewFramework.Table.Config.NpcInfoTable.RowData npc = _npc.GetByID(_selectedNpcId);
            if (npc == null)
            {
                _selectedNpcId = 0;
                return;
            }
            NewFramework.Table.EntityStatistics.RowData stat = _statistics != null
                ? _statistics.GetByID(npc.ID)
                : null;
            NewFramework.Table.EntityPresentation.RowData pres =
                _presentation != null && npc.PresentID > 0 ? _presentation.GetByPresentID(npc.PresentID) : null;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("明细: " + npc.ID + " " + (npc.Name ?? "-"), EditorStyles.boldLabel);
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll, GUILayout.MinHeight(150f));

            EditorGUILayout.LabelField("—— NPC 配置（xnpclist） ——", EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField("ID=" + npc.ID + "  名称=" + (npc.Name ?? "-")
                + "  PresentID=" + npc.PresentID + "  类型=" + npc.NPCType
                + "  场景=" + npc.SceneID + "  头像=" + (npc.Portrait ?? "-"));
            EditorGUILayout.LabelField("图标=" + (npc.Icon ?? "-") + "  仅头像=" + npc.OnlyHead
                + "  功能列表=" + Join(npc.FunctionList));

            EditorGUILayout.LabelField("—— 实体统计（xentitystatistics） ——", EditorStyles.miniBoldLabel);
            if (stat != null)
                EditorGUILayout.LabelField("MaxHP=" + stat.MaxHP + "  走速=" + stat.WalkSpeed + "  跑速="
                    + stat.RunSpeed + "  视野=" + stat.Sight + "  攻击概率=" + stat.AttackProb
                    + "  阵营=" + stat.Fightgroup + "  AI=" + (stat.AiBehavior ?? "-"));
            else
                EditorGUILayout.LabelField("（无对应统计行）", EditorStyles.miniLabel);

            EditorGUILayout.LabelField("—— 实体外观（xentitypresentation） ——", EditorStyles.miniBoldLabel);
            if (pres != null)
            {
                EditorGUILayout.LabelField("Prefab=" + (pres.Prefab ?? "-")
                    + (OriginalResLoader.ModelExists(pres.Prefab ?? "") ? "（模型产物存在）" : "（原版模型产物缺失）")
                    + "  Avatar=" + (pres.Avatar ?? "-"));
                EditorGUILayout.LabelField("Idle=" + (pres.Idle ?? "-") + "  Walk=" + (pres.Walk ?? "-")
                    + "  Run=" + (pres.Run ?? "-") + "  Death=" + (pres.Death ?? "-"));
                EditorGUILayout.LabelField("受击飞行链=" + Join(pres.HitFly));
            }
            else
            {
                EditorGUILayout.LabelField("（无对应外观行）", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndScrollView();
        }

        private static string Join(int[] values)
        {
            if (values == null || values.Length == 0) return "-";
            return string.Join(",", System.Array.ConvertAll(values, v => v.ToString()));
        }

        private static string Join(string[] values)
        {
            return values == null || values.Length == 0 ? "-" : string.Join("/", values);
        }

        // ============================================================
        //  战斗页：XBattleDefLibrary 反射只读
        // ============================================================

        private void LoadBattleFields()
        {
            FieldInfo[] fields = typeof(GameUI.Battle.XBattleDefLibrary).GetFields(
                BindingFlags.Public | BindingFlags.Static);
            // 按声明顺序展示（GetFields 不保证顺序，MetadataToken 排序即声明序）
            Array.Sort(fields, (a, b) => a.MetadataToken.CompareTo(b.MetadataToken));
            _battleFields = fields;
        }

        private void DrawBattleTab()
        {
            EditorGUILayout.HelpBox(
                "勘察结论：XBattleDefLibrary 全部为 C# const / static readonly（编译期固化），运行时不可改值——" +
                "本页只读展示（改数值需修改源码，走代码变更流程，符合行为等价约束）。",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("复制全部", GUILayout.Width(70)) && _battleFields != null)
                EditorGUIUtility.systemCopyBuffer = BattleDump();
            EditorGUILayout.LabelField(_battleFields != null
                ? _battleFields.Length + " 个外置参数"
                : "尚未加载", EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            _battleScroll = EditorGUILayout.BeginScrollView(_battleScroll);
            if (_battleFields != null)
            {
                foreach (FieldInfo f in _battleFields)
                    DrawBattleField(f);
            }
            EditorGUILayout.EndScrollView();
        }

        private static void DrawBattleField(FieldInfo f)
        {
            EditorGUILayout.BeginHorizontal(GUI.skin.box);
            EditorGUILayout.LabelField(f.Name, GUILayout.MinWidth(240));
            EditorGUILayout.LabelField(f.FieldType.IsArray ? f.FieldType.GetElementType().Name + "[]" : f.FieldType.Name,
                GUILayout.Width(50));
            EditorGUILayout.LabelField(FormatValue(f.GetValue(null)), EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndHorizontal();
        }

        private static string FormatValue(object value)
        {
            if (value == null) return "null";
            if (value is float) return ((float)value).ToString("0.###");
            if (value is Array)
            {
                var array = (Array)value;
                if (array.Length == 0) return "[]";
                var parts = new string[array.Length];
                for (int i = 0; i < array.Length; i++) parts[i] = FormatValue(array.GetValue(i));
                return "[" + string.Join(", ", parts) + "]";
            }
            return value.ToString();
        }

        private string BattleDump()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[XBattleDefLibrary] " + _battleFields.Length + " 个外置参数（P8-6 只读导出）");
            foreach (FieldInfo f in _battleFields)
                sb.AppendLine(f.Name + " (" + f.FieldType.Name + ") = " + FormatValue(f.GetValue(null)));
            return sb.ToString();
        }
    }
}
