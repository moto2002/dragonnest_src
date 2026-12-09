using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NewFramework.Content;
using NewFramework.OriginalRes;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 内容目录/校验窗口（P7-1）：ContentCatalog ID 索引查询 + 深度审计
    /// （缺失资源 / 时间轴越界 / 引用完整性 / ID 冲突）。校验规则在 ContentAuditService（纯 C#），
    /// 本窗口只做数据装配（资产加载 + 存在性谓词）与展示，不触碰运行时单例。
    /// 清单校验（Skill/Buff Manifest Validator）仍走 Tools/DN/Content/Validate（P0-6）。
    /// </summary>
    public sealed class ContentCatalogWindow : EditorWindow
    {
        private const int MaxLines = 500;

        private ContentAuditReport _report;
        private Func<string, bool> _animExists, _fxExists, _modelExists, _sndExists, _treeExists;
        private string _search = "";
        private List<string> _searchResults = new List<string>();
        private string[] _auditLines;
        private Vector2 _scroll;
        private bool _dirty = true;

        [MenuItem("Tools/DN/Content/Catalog")]
        public static void Open()
        {
            var window = GetWindow<ContentCatalogWindow>("内容目录");
            window.minSize = new Vector2(640f, 420f);
            window._dirty = true;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("刷新审计", GUILayout.Height(24))) Refresh();
            if (GUILayout.Button("导入技能清单", GUILayout.Height(24)))
            {
                SkillContentImporter.ImportAll();
                Refresh();
            }
            if (GUILayout.Button("导入 Buff 清单", GUILayout.Height(24)))
            {
                BuffContentImporter.ImportAll();
                Refresh();
            }
            if (GUILayout.Button("重建敌人家族", GUILayout.Height(24)))
            {
                EnemyFamilyContentBuilder.BuildEnemyFamilies();
                Refresh();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            if (_report == null)
            {
                EditorGUILayout.HelpBox("尚未审计（可先导入内容资产再刷新）。", MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField(_report.ToString(), EditorStyles.boldLabel);
            if (_report.HasErrors)
                EditorGUILayout.HelpBox("存在错误（冲突/引用缺失/模型或行为树缺失），请修复。", MessageType.Error);
            else
                EditorGUILayout.HelpBox("无错误；警告为可接受项（数据问题/FX 音效缺失等）。", _report.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info);

            DrawSearch();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("审计明细", EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (_auditLines != null)
                for (int i = 0; i < _auditLines.Length; i++)
                    EditorGUILayout.LabelField(_auditLines[i]);
            EditorGUILayout.EndScrollView();
        }

        /// <summary>ID 索引查询：关键字匹配技能 ScriptKey/Name、Buff Id/Name、家族 FamilyKey。</summary>
        private void DrawSearch()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("ID 索引查询", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            string next = EditorGUILayout.TextField("关键字（技能/Buff/家族）", _search);
            bool searchNow = GUILayout.Button("查询", GUILayout.Width(50));
            EditorGUILayout.EndHorizontal();
            if (next != _search)
            {
                _search = next;
                searchNow = true;
            }
            if (searchNow) RunSearch();

            if (_searchResults.Count == 0)
            {
                if (!string.IsNullOrEmpty(_search))
                    EditorGUILayout.LabelField("（无匹配）");
                return;
            }
            for (int i = 0; i < _searchResults.Count && i < 100; i++)
                EditorGUILayout.LabelField("  " + _searchResults[i]);
            if (_searchResults.Count > 100)
                EditorGUILayout.LabelField("…… 其余 " + (_searchResults.Count - 100) + " 条省略");
        }

        private void RunSearch()
        {
            _searchResults.Clear();
            string key = _search == null ? "" : _search.Trim();
            if (key.Length == 0) return;
            foreach (var kv in _report.SkillIndex)
            {
                var s = kv.Value;
                if ((s.ScriptKey != null && s.ScriptKey.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    || (s.Name != null && s.Name.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0))
                    _searchResults.Add(string.Format("[技能] {0}  名称={1} 时长={2:0.00}s 事件={3:0.00}s FX={4} 音效={5}",
                        kv.Key, s.Name, s.Time, s.MaxEventTime, s.FxPaths != null ? s.FxPaths.Length : 0, s.AudioClips != null ? s.AudioClips.Length : 0));
            }
            int buffId;
            if (int.TryParse(key, out buffId))
            {
                BuffManifestEntry b;
                if (_report.BuffIndex.TryGetValue(buffId, out b))
                    _searchResults.Add(string.Format("[Buff] {0}  名称={1} Lv={2} 时长={3:0.00}s 叠层={4}",
                        buffId, b.Name, b.Level, b.Duration, b.MaxStack));
            }
            foreach (var kv in _report.BuffIndex)
            {
                if (kv.Value.Name != null && kv.Value.Name.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0
                    && !SearchListed("[Buff] " + kv.Key))
                    _searchResults.Add(string.Format("[Buff] {0}  名称={1} Lv={2} 时长={3:0.00}s", kv.Key, kv.Value.Name, kv.Value.Level, kv.Value.Duration));
            }
            foreach (var kv in _report.FamilyIndex)
            {
                if (kv.Key.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _searchResults.Add(string.Format("[家族] {0}  模型={1} 树={2} 行为=近战",
                        kv.Key, kv.Value.Models != null ? string.Join("/", kv.Value.Models) : "-",
                        string.IsNullOrEmpty(kv.Value.BehaviorTree) ? "默认" : kv.Value.BehaviorTree));
            }
        }

        private bool SearchListed(string prefix)
        {
            for (int i = 0; i < _searchResults.Count; i++)
                if (_searchResults[i].StartsWith(prefix)) return true;
            return false;
        }

        private void Refresh()
        {
            SkillContentAsset skill = AssetDatabase.LoadAssetAtPath<SkillContentAsset>(SkillContentImporter.AssetPath);
            BuffContentAsset buff = AssetDatabase.LoadAssetAtPath<BuffContentAsset>(BuffContentImporter.AssetPath);
            EnemyFamilyContentAsset fam = AssetDatabase.LoadAssetAtPath<EnemyFamilyContentAsset>(EnemyFamilyContentBuilder.AssetPath);

            BuildPredicates();
            _report = ContentAuditService.Audit(
                skill != null ? skill.Skills : null,
                buff != null ? buff.Buffs : null,
                fam != null ? fam.Families : null,
                _animExists, _fxExists, _modelExists, _sndExists, _treeExists);

            var lines = new List<string>();
            for (int i = 0; i < _report.Errors.Count && lines.Count < MaxLines; i++)
                lines.Add("[ERR] " + _report.Errors[i]);
            for (int i = 0; i < _report.Warnings.Count && lines.Count < MaxLines; i++)
                lines.Add("[WARN] " + _report.Warnings[i]);
            int total = _report.Errors.Count + _report.Warnings.Count;
            if (total > lines.Count)
                lines.Add("…… 其余 " + (total - lines.Count) + " 条省略");
            _auditLines = lines.ToArray();
            RunSearch();
            Repaint();
        }

        /// <summary>存在性谓词装配：FX/动画/模型走 OriginalResLoader（运行时同源），
        /// 音效走 sounds/index.json 全量索引，行为树查 Resources 目录文件。</summary>
        private void BuildPredicates()
        {
            _animExists = OriginalResLoader.AnimExists;
            _fxExists = OriginalResLoader.FxExists;
            _modelExists = OriginalResLoader.ModelExists;

            var index = OriginalAudioClipLoader.LoadSoundIndex();
            if (index != null)
                _sndExists = n => index.ContainsKey(n);
            else
                _sndExists = null;   // 索引缺失 → 跳过音效检查

            string resRoot = Path.Combine(Application.dataPath, "Resources");
            _treeExists = delegate(string path)
            {
                if (string.IsNullOrEmpty(path)) return false;
                return File.Exists(Path.Combine(resRoot, path.Replace('/', Path.DirectorySeparatorChar) + ".asset"));
            };
        }
    }
}
