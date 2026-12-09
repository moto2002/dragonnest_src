using System.Collections.Generic;
using NewFramework.Content;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 内容校验/预览基座（P0）：集中展示敌人家族 / 技能清单 / Buff 清单的数量与校验结果，
    /// 并提供一键重新生成资产入口。只依赖 Content 资产与校验服务，不触碰运行时单例。
    /// </summary>
    public sealed class ContentValidationWindow : EditorWindow
    {
        private const int MaxLines = 500;

        private ContentValidationSummary _summary;
        private string[] _lines;
        private Vector2 _scroll;
        private bool _dirty = true;

        [MenuItem("Tools/DN/Content/Validate")]
        public static void Open()
        {
            var window = GetWindow<ContentValidationWindow>("内容校验");
            window.minSize = new Vector2(560f, 380f);
            window._dirty = true;
            window.Repaint();
        }

        private void OnGUI()
        {
            if (_dirty)
            {
                Refresh();
                _dirty = false;
            }

            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("刷新校验", GUILayout.Height(24))) Refresh();
            if (GUILayout.Button("重建敌人家族", GUILayout.Height(24)))
            {
                EnemyFamilyContentBuilder.BuildEnemyFamilies();
                Refresh();
            }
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
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            if (_summary == null)
            {
                EditorGUILayout.HelpBox("尚未加载内容资产（可先点击上方导入按钮生成）。", MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField(_summary.ToString(), EditorStyles.boldLabel);
            if (_summary.HasErrors)
                EditorGUILayout.HelpBox("存在错误：请修复后再进入下一阶段。", MessageType.Error);
            else if (_summary.HasWarnings)
                EditorGUILayout.HelpBox("存在警告：永久/特殊 Buff、缺 Clip 等属可接受项。", MessageType.Warning);
            else
                EditorGUILayout.HelpBox("内容校验通过。", MessageType.Info);

            EditorGUILayout.Space();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (_lines != null)
                for (int i = 0; i < _lines.Length; i++)
                    EditorGUILayout.LabelField(_lines[i]);
            EditorGUILayout.EndScrollView();
        }

        private void Refresh()
        {
            EnemyFamilyContentAsset fam = AssetDatabase.LoadAssetAtPath<EnemyFamilyContentAsset>(EnemyFamilyContentBuilder.AssetPath);
            SkillContentAsset skill = AssetDatabase.LoadAssetAtPath<SkillContentAsset>(SkillContentImporter.AssetPath);
            BuffContentAsset buff = AssetDatabase.LoadAssetAtPath<BuffContentAsset>(BuffContentImporter.AssetPath);

            _summary = ContentValidationService.Validate(
                fam != null ? fam.Families : null,
                skill != null ? skill.Skills : null,
                buff != null ? buff.Buffs : null);

            var lines = new List<string>();
            ContentValidationReport report = _summary.Report;
            for (int i = 0; i < report.Errors.Count && lines.Count < MaxLines; i++)
                lines.Add("[ERR] " + report.Errors[i]);
            for (int i = 0; i < report.Warnings.Count && lines.Count < MaxLines; i++)
                lines.Add("[WARN] " + report.Warnings[i]);

            int total = report.Errors.Count + report.Warnings.Count;
            if (total > lines.Count)
                lines.Add("…… 其余 " + (total - lines.Count) + " 条省略");

            _lines = lines.ToArray();
            Repaint();
        }
    }
}
