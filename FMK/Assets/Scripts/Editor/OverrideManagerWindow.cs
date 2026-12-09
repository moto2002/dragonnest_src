using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using NewFramework.Content;
using NewFramework.OriginalRes;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 覆盖资产统一管理器（P8-3）：Tools/DN/Dev/Override Manager。
    /// 三个 override 目录（SkillTimelineOverrides / BuffEditOverrides / AnimEventOverrides）的总览、
    /// 与原始产物的差异视图、定位/打开对应编辑器、清除单个/全部、覆盖缓存失效（P8-2 接口）。
    /// 只读管理，不做编辑（编辑走各自窗口），不回写 OriginalRes 源数据。
    /// </summary>
    public sealed class OverrideManagerWindow : EditorWindow
    {
        /// <summary>覆盖资产条目。</summary>
        public sealed class OverrideEntry
        {
            public string AssetPath;
            public string TypeLabel;
            public string Key;
            public string Summary;
            public string Modified;
            public ScriptableObject Asset;
            /// <summary>覆盖文档（SkillTimelineDocument / BuffEditDocument / AnimEventDocument）。</summary>
            public object Document;
        }

        private const string SkillDir = "Assets/Resources/Content/SkillTimelineOverrides";
        private const string BuffDir = "Assets/Resources/Content/BuffEditOverrides";
        private const string AnimDir = "Assets/Resources/Content/AnimEventOverrides";

        private List<OverrideEntry> _entries = new List<OverrideEntry>();
        private string _selectedKey;
        private List<string> _diffLines;
        private string _diffHeader;
        private Vector2 _scroll;
        private Vector2 _diffScroll;
        private NewFramework.Combat.XBuffTableProvider _buffProvider;

        [MenuItem("Tools/DN/Dev/Override Manager")]
        public static void Open()
        {
            var window = GetWindow<OverrideManagerWindow>("Override Manager");
            window.minSize = new Vector2(680f, 420f);
            window.Rescan();
        }

        private void OnEnable()
        {
            Rescan();
        }

        // ============================================================
        //  扫描（静态核心，供窗口与冒烟复用）
        // ============================================================

        public static List<OverrideEntry> ScanAll()
        {
            var entries = new List<OverrideEntry>();
            ScanSkillTimeline(entries);
            ScanBuff(entries);
            ScanAnimEvent(entries);
            entries.Sort((a, b) =>
            {
                int byType = string.CompareOrdinal(a.TypeLabel, b.TypeLabel);
                return byType != 0 ? byType : string.CompareOrdinal(a.Key, b.Key);
            });
            return entries;
        }

        private static void ScanSkillTimeline(List<OverrideEntry> entries)
        {
            foreach (var asset in LoadAssetsInDir<SkillTimelineDocumentAsset>(SkillDir))
            {
                if (asset.Document == null) continue;
                SkillTimelineDocument doc = asset.Document;
                entries.Add(new OverrideEntry
                {
                    AssetPath = SkillDir + "/" + asset.name + ".asset",
                    TypeLabel = "技能时间轴",
                    Key = doc.ScriptKey,
                    Summary = "段 " + doc.Segments.Count + " / 事件 " + doc.Events.Count,
                    Modified = ModifiedOf(SkillDir, asset.name),
                    Asset = asset,
                    Document = doc,
                });
            }
        }

        private static void ScanBuff(List<OverrideEntry> entries)
        {
            foreach (var asset in LoadAssetsInDir<BuffEditDocumentAsset>(BuffDir))
            {
                if (asset.Document == null) continue;
                BuffEditDocument doc = asset.Document;
                entries.Add(new OverrideEntry
                {
                    AssetPath = BuffDir + "/" + asset.name + ".asset",
                    TypeLabel = "Buff",
                    Key = doc.Id + "_" + doc.Level,
                    Summary = "修正 " + doc.Modifiers.Count + " / DoT " + doc.Dots.Count,
                    Modified = ModifiedOf(BuffDir, asset.name),
                    Asset = asset,
                    Document = doc,
                });
            }
        }

        private static void ScanAnimEvent(List<OverrideEntry> entries)
        {
            foreach (var asset in LoadAssetsInDir<AnimEventDocumentAsset>(AnimDir))
            {
                if (asset.Document == null) continue;
                AnimEventDocument doc = asset.Document;
                entries.Add(new OverrideEntry
                {
                    AssetPath = AnimDir + "/" + asset.name + ".asset",
                    TypeLabel = "动画事件",
                    Key = doc.AnimName,
                    Summary = "事件 " + doc.Events.Count,
                    Modified = ModifiedOf(AnimDir, asset.name),
                    Asset = asset,
                    Document = doc,
                });
            }
        }

        private static List<T> LoadAssetsInDir<T>(string dir) where T : ScriptableObject
        {
            var assets = new List<T>();
            if (!AssetDatabase.IsValidFolder(dir)) return assets;
            string folder = System.IO.Path.GetFullPath(dir);
            if (!System.IO.Directory.Exists(folder)) return assets;
            foreach (string file in System.IO.Directory.GetFiles(folder, "*.asset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>(dir + "/" + System.IO.Path.GetFileName(file));
                if (asset != null) assets.Add(asset);
            }
            return assets;
        }

        /// <summary>覆盖资产文件修改时间（本地时间，列表展示用）。</summary>
        private static string ModifiedOf(string dir, string assetName)
        {
            string path = System.IO.Path.GetFullPath(dir + "/" + assetName + ".asset");
            return System.IO.File.Exists(path)
                ? System.IO.File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm")
                : "-";
        }

        // ============================================================
        //  差异视图（通用反射逐字段对比：覆盖 ← 原始；静态核心供冒烟复用）
        // ============================================================

        /// <summary>各文档类型的跳过字段（编辑器元数据/展示字段，不参与差异）。</summary>
        public static readonly string[] SkillDiffSkip = { "Label", "Id" };
        public static readonly string[] AnimDiffSkip = { "RefKey" };
        public static readonly string[] BuffDiffSkip = { };

        /// <summary>按类型取跳过字段集。</summary>
        public static string[] DiffSkipFor(OverrideEntry entry)
        {
            switch (entry.TypeLabel)
            {
                case "技能时间轴": return SkillDiffSkip;
                case "动画事件": return AnimDiffSkip;
                default: return BuffDiffSkip;
            }
        }

        /// <summary>
        /// 通用逐字段差异（raw 为原始文档、overrideDoc 为覆盖文档，输出「覆盖值 ← 原始值」）。
        /// 依赖 P7-R 恒等性：未编辑的覆盖文档差异应为空。
        /// </summary>
        public static List<string> DiffDocs(object rawDoc, object overrideDoc, string[] skip)
        {
            return DiffObject(rawDoc, overrideDoc, skip, string.Empty, 0);
        }

        private static List<string> DiffObject(object a, object b, string[] skip, string prefix, int depth)
        {
            var lines = new List<string>();
            if (a == null && b == null) return lines;
            if (a == null || b == null)
            {
                lines.Add(Head(prefix) + (a == null ? "原始不存在，覆盖存在" : "原始存在，覆盖为空"));
                return lines;
            }
            if (a.GetType() != b.GetType())
            {
                lines.Add(Head(prefix) + "类型不同 " + a.GetType().Name + " ← " + b.GetType().Name);
                return lines;
            }

            var fields = a.GetType().GetFields(
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            foreach (var f in fields)
            {
                if (Array.IndexOf(skip, f.Name) >= 0) continue;
                string name = prefix.Length > 0 ? prefix + "." + f.Name : f.Name;
                object va = f.GetValue(a), vb = f.GetValue(b);
                Type ft = f.FieldType;

                if (ft == typeof(float))
                {
                    float fa = (float)va, fb = (float)vb;
                    if (!Mathf.Approximately(fa, fb))
                        lines.Add(Head(name) + Fmt(fb) + " ← " + Fmt(fa));
                }
                else if (ft != typeof(string) && ft != typeof(UnityEngine.Object)
                    && !ft.IsPrimitive && !ft.IsEnum && typeof(System.Collections.IList).IsAssignableFrom(ft))
                {
                    DiffList(lines, name, (System.Collections.IList)va, (System.Collections.IList)vb, skip, depth);
                }
                else if (ft.IsArray)
                {
                    string sa = JoinArray((Array)va), sb = JoinArray((Array)vb);
                    if (sa != sb) lines.Add(Head(name) + sb + " ← " + sa);
                }
                else if (ft.IsPrimitive || ft.IsEnum || ft == typeof(string))
                {
                    if (!object.Equals(va, vb)) lines.Add(Head(name) + Fmt(vb) + " ← " + Fmt(va));
                }
                else if (ft == typeof(UnityEngine.Object))
                {
                    if (!Equals(va, vb)) lines.Add(Head(name) + Fmt(vb) + " ← " + Fmt(va));
                }
                else if (depth < 2)
                {
                    lines.AddRange(DiffObject(va, vb, skip, name, depth + 1));
                }
            }
            return lines;
        }

        private static void DiffList(List<string> lines, string name, System.Collections.IList a,
            System.Collections.IList b, string[] skip, int depth)
        {
            int ca = a != null ? a.Count : 0;
            int cb = b != null ? b.Count : 0;
            if (ca != cb) lines.Add(Head(name + ".Count") + cb + " ← " + ca);
            int n = Mathf.Min(ca, cb);
            for (int i = 0; i < n; i++)
                lines.AddRange(DiffObject(a[i], b[i], skip, name + "[" + i + "]", depth + 1));
        }

        private static string Head(string name) { return name + ": "; }

        private static string Fmt(object v)
        {
            if (v == null) return "null";
            return v is float ? ((float)v).ToString("0.###") : v.ToString();
        }

        private static string JoinArray(Array array)
        {
            if (array == null) return "null";
            if (array.Length == 0) return "[]";
            var parts = new string[array.Length];
            for (int i = 0; i < array.Length; i++) parts[i] = Fmt(array.GetValue(i));
            return "[" + string.Join(",", parts) + "]";
        }

        // ============================================================
        //  窗口 UI
        // ============================================================

        private void Rescan()
        {
            _entries = ScanAll();
            _buffProvider = null;
            if (!string.IsNullOrEmpty(_selectedKey) && FindEntry(_selectedKey) == null)
            {
                _selectedKey = null;
                _diffLines = null;
            }
            Repaint();
        }

        /// <summary>P8-2 失效接口统一调用：覆盖表/解析缓存/动画缓存全失效。</summary>
        private void InvalidateCaches()
        {
            SkillTimelineOverrideStore.Reload();
            BuffEditOverrideStore.Reload();
            SkillDataLoader.ClearCache();
            OriginalResLoader.ClearAllAnimCache();
            AssetDatabase.Refresh();
            Debug.Log("[OverrideManager] 覆盖缓存已全部失效（OverrideStore x2 + SkillDataLoader + AnimCache）");
        }

        private void OnGUI()
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("刷新", GUILayout.Width(60))) Rescan();
            if (GUILayout.Button("失效缓存", GUILayout.Width(80))) InvalidateCaches();
            EditorGUI.BeginDisabledGroup(_entries.Count == 0);
            if (GUILayout.Button("清除全部", GUILayout.Width(80))) ClearAll();
            EditorGUI.EndDisabledGroup();
            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField("覆盖资产 " + _entries.Count + " 项", EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            if (_entries.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "当前没有任何覆盖资产（Strangler 覆盖目录均为空，运行时零行为变化）。\n" +
                    "用各编辑器窗口保存覆盖后在此统一管理：\n" +
                    "  " + SkillDir + "\n  " + BuffDir + "\n  " + AnimDir,
                    MessageType.Info);
                return;
            }

            // 表头
            EditorGUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label("类型", GUILayout.Width(70));
            GUILayout.Label("键", GUILayout.MinWidth(180));
            GUILayout.Label("摘要", GUILayout.MinWidth(120));
            GUILayout.Label("修改时间", GUILayout.Width(120));
            EditorGUILayout.EndHorizontal();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (OverrideEntry entry in _entries)
                DrawEntryRow(entry);
            EditorGUILayout.EndScrollView();

            if (!string.IsNullOrEmpty(_selectedKey)) DrawDetail();
        }

        private void DrawEntryRow(OverrideEntry entry)
        {
            string rowKey = entry.TypeLabel + "/" + entry.Key;
            EditorGUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label(entry.TypeLabel, GUILayout.Width(70));

            var keyRect = GUILayoutUtility.GetRect(180f, 18f, GUILayout.ExpandWidth(false));
            GUI.Label(keyRect, entry.Key, _selectedKey == rowKey ? EditorStyles.boldLabel : EditorStyles.label);
            if (Event.current.type == EventType.MouseDown && keyRect.Contains(Event.current.mousePosition))
            {
                SelectEntry(entry);
                Repaint();
            }

            GUILayout.Label(entry.Summary, GUILayout.MinWidth(120));
            GUILayout.Label(entry.Modified, GUILayout.Width(120));
            EditorGUILayout.EndHorizontal();
        }

        private void SelectEntry(OverrideEntry entry)
        {
            _selectedKey = entry.TypeLabel + "/" + entry.Key;
            RecomputeDiff(entry);
        }

        private OverrideEntry FindEntry(string rowKey)
        {
            foreach (OverrideEntry e in _entries)
                if (e.TypeLabel + "/" + e.Key == rowKey) return e;
            return null;
        }

        private void DrawDetail()
        {
            OverrideEntry entry = FindEntry(_selectedKey);
            if (entry == null) return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField(entry.TypeLabel + ": " + entry.Key, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(entry.AssetPath, EditorStyles.miniLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("定位资产", GUILayout.Width(70))) EditorGUIUtility.PingObject(entry.Asset);
            if (GUILayout.Button("打开编辑器", GUILayout.Width(90))) OpenInEditor(entry);
            if (GUILayout.Button("清除", GUILayout.Width(50))) ClearOne(entry);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("差异（覆盖 ← 原始）", EditorStyles.boldLabel);
            if (_diffLines == null) RecomputeDiff(entry);
            if (_diffLines.Count == 0)
            {
                EditorGUILayout.HelpBox("覆盖与原始产物一致（未编辑或恒等）。", MessageType.Info);
            }
            else
            {
                _diffScroll = EditorGUILayout.BeginScrollView(_diffScroll, GUILayout.MinHeight(120f));
                foreach (string line in _diffLines)
                    EditorGUILayout.LabelField(line, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndScrollView();
            }
        }

        private void RecomputeDiff(OverrideEntry entry)
        {
            object rawDoc = BuildRawDocument(entry, out string error);
            if (rawDoc == null)
            {
                _diffHeader = error ?? "原始产物构建失败";
                _diffLines = new List<string> { _diffHeader };
                return;
            }
            _diffHeader = null;
            _diffLines = DiffDocs(rawDoc, entry.Document, DiffSkipFor(entry));
        }

        /// <summary>重建原始文档（绕过覆盖合并）：技能走 Load(applyOverrides:false)，Buff 走表行 Create，动画走 LoadAnim。</summary>
        private object BuildRawDocument(OverrideEntry entry, out string error)
        {
            error = null;
            switch (entry.TypeLabel)
            {
                case "技能时间轴":
                {
                    SkillDataLoader.XSkillData raw = SkillDataLoader.Load(entry.Key, applyOverrides: false);
                    return raw != null
                        ? SkillTimelineDocumentBuilder.FromRaw(raw, entry.Key)
                        : null;
                }
                case "Buff":
                {
                    int id, level;
                    if (!ParseIdLevel(entry.Key, out id, out level))
                    {
                        error = "键格式非法（应为 Id_Level）: " + entry.Key;
                        return null;
                    }
                    if (_buffProvider == null)
                    {
                        var table = new NewFramework.Table.Config.BuffTable();
                        if (!NewFramework.Table.OriginalTableLoader.TryLoad(
                                "bufflist", table, out _, out string loadError))
                        {
                            error = "bufflist 表加载失败: " + loadError;
                            return null;
                        }
                        _buffProvider = new NewFramework.Combat.XBuffTableProvider();
                        _buffProvider.Load(table);
                    }
                    NewFramework.Combat.XBuffData raw = _buffProvider.Create(id, level, applyOverrides: false);
                    return raw != null ? BuffEditDocumentBuilder.FromRaw(raw, level) : null;
                }
                case "动画事件":
                {
                    OriginalResLoader.OAnim raw = OriginalResLoader.LoadAnim(entry.Key, applyOverrides: false);
                    return raw != null ? AnimEventDocumentBuilder.FromRaw(raw, entry.Key) : null;
                }
                default:
                    error = "未知类型: " + entry.TypeLabel;
                    return null;
            }
        }

        private static bool ParseIdLevel(string key, out int id, out int level)
        {
            id = 0;
            level = 0;
            string[] parts = key.Split('_');
            if (parts.Length != 2) return false;
            return int.TryParse(parts[0], out id) && int.TryParse(parts[1], out level);
        }

        private void OpenInEditor(OverrideEntry entry)
        {
            switch (entry.TypeLabel)
            {
                case "技能时间轴":
                {
                    var window = EditorWindow.GetWindow<SkillTimelineEditorWindow>();
                    typeof(SkillTimelineEditorWindow).GetMethod("LoadSkill",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(window, new object[] { entry.Key });
                    break;
                }
                case "Buff":
                {
                    int id, level;
                    if (!ParseIdLevel(entry.Key, out id, out level)) return;
                    var window = EditorWindow.GetWindow<BuffEditorWindow>();
                    typeof(BuffEditorWindow).GetMethod("LoadBuff",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(window, new object[] { id, level });
                    break;
                }
                case "动画事件":
                {
                    var window = EditorWindow.GetWindow<AnimEventEditorWindow>();
                    typeof(AnimEventEditorWindow).GetMethod("LoadAnim",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
                        null, new[] { typeof(string), typeof(bool) }, null)
                        .Invoke(window, new object[] { entry.Key, false });
                    break;
                }
            }
        }

        private void ClearOne(OverrideEntry entry)
        {
            if (!EditorUtility.DisplayDialog("清除覆盖资产",
                    "确定删除 " + entry.TypeLabel + " 覆盖「" + entry.Key + "」？\n" + entry.AssetPath,
                    "删除", "取消"))
                return;
            if (AssetDatabase.DeleteAsset(entry.AssetPath))
            {
                Debug.Log("[OverrideManager] 已删除覆盖资产: " + entry.AssetPath);
                InvalidateCaches();
                Rescan();
            }
        }

        private void ClearAll()
        {
            if (!EditorUtility.DisplayDialog("清除全部覆盖资产",
                    "确定删除全部 " + _entries.Count + " 项覆盖资产？运行时将回到原始产物。",
                    "全部删除", "取消"))
                return;
            int removed = 0;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (AssetDatabase.DeleteAsset(_entries[i].AssetPath)) removed++;
            }
            Debug.Log("[OverrideManager] 已删除覆盖资产 " + removed + "/" + _entries.Count + " 项");
            InvalidateCaches();
            Rescan();
        }
    }
}
