using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using NewFramework.Content;
using NewFramework.OriginalRes;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 内容门禁核心（P8-4 静态层）：一键全量跑四层检查并汇总单报告。
    /// ① ContentAuditService 深度审计；② 三 override Validator；③ EnemyFamilyValidator；
    /// ④ P7-R 接线等价冒烟（无覆盖资产时覆盖/原始两路径必须等值）。
    /// 谓词装配配方与 ContentCatalogWindow 一致（运行时同源）。
    /// </summary>
    public static class ContentGate
    {
        public sealed class GateReport
        {
            public readonly List<string> Lines = new List<string>();
            public int Errors;
            public int Warnings;

            public string Summary
            {
                get { return "门禁: error " + Errors + " / warn " + Warnings; }
            }
        }

        private const int EquivalenceSkillSamples = 3;
        private const int EquivalenceBuffSamples = 3;
        private static readonly string[] EquivalenceAnimNames =
            { "Monster_hopgoblin_idle", "Monster_goblin_attack" };

        public static GateReport RunAll()
        {
            var report = new GateReport();

            // 谓词装配（ContentCatalogWindow 配方）
            Func<string, bool> animExists = OriginalResLoader.AnimExists;
            Func<string, bool> fxExists = OriginalResLoader.FxExists;
            Func<string, bool> modelExists = OriginalResLoader.ModelExists;
            var sndIndex = OriginalAudioClipLoader.LoadSoundIndex();
            Func<string, bool> sndExists = sndIndex != null
                ? (Func<string, bool>)(n => sndIndex.ContainsKey(n))
                : null;
            string resRoot = Path.Combine(Application.dataPath, "Resources");
            Func<string, bool> treeExists = delegate(string path)
            {
                if (string.IsNullOrEmpty(path)) return false;
                return File.Exists(Path.Combine(resRoot, path.Replace('/', Path.DirectorySeparatorChar) + ".asset"));
            };

            SkillContentAsset skillAsset = AssetDatabase.LoadAssetAtPath<SkillContentAsset>(SkillContentImporter.AssetPath);
            BuffContentAsset buffAsset = AssetDatabase.LoadAssetAtPath<BuffContentAsset>(BuffContentImporter.AssetPath);
            EnemyFamilyContentAsset famAsset = AssetDatabase.LoadAssetAtPath<EnemyFamilyContentAsset>(EnemyFamilyContentBuilder.AssetPath);

            // ① 深度审计（ID 冲突/跨引用/缺失资源/时间轴越界）
            report.Lines.Add("—— ① 内容审计（ID/引用/资源/越界） ——");
            if (skillAsset == null && buffAsset == null && famAsset == null)
            {
                report.Lines.Add("[WARN][审计] 三个内容资产均缺失（先运行清单导入器）");
                report.Warnings++;
            }
            var audit = ContentAuditService.Audit(
                skillAsset != null ? skillAsset.Skills : null,
                buffAsset != null ? buffAsset.Buffs : null,
                famAsset != null ? famAsset.Families : null,
                animExists, fxExists, modelExists, sndExists, treeExists);
            foreach (string e in audit.Errors) report.Lines.Add("[ERR][审计] " + e);
            foreach (string w in audit.Warnings) report.Lines.Add("[WARN][审计] " + w);
            report.Errors += audit.Errors.Count;
            report.Warnings += audit.Warnings.Count;
            report.Lines.Add("小计: error " + audit.Errors.Count + " / warn " + audit.Warnings.Count);

            // ② 覆盖资产校验（三 override Validator，无资产跳过）
            report.Lines.Add("—— ② 覆盖资产校验（SkillTimeline/Buff/AnimEvent Validator） ——");
            List<OverrideManagerWindow.OverrideEntry> entries = OverrideManagerWindow.ScanAll();
            HashSet<string> knownKeys = CollectScriptKeys(skillAsset);
            HashSet<int> knownBuffIds = CollectBuffIds(buffAsset);
            if (entries.Count == 0)
            {
                report.Lines.Add("[INFO] 无覆盖资产（Strangler 目录为空，运行时零行为变化）");
            }
            else
            {
                int vErr = 0, vWarn = 0;
                foreach (OverrideManagerWindow.OverrideEntry entry in entries)
                {
                    ContentValidationReport vr = ValidateEntry(entry, knownKeys, knownBuffIds, fxExists, sndExists);
                    foreach (string e in vr.Errors)
                        report.Lines.Add("[ERR][" + entry.TypeLabel + ":" + entry.Key + "] " + e);
                    foreach (string w in vr.Warnings)
                        report.Lines.Add("[WARN][" + entry.TypeLabel + ":" + entry.Key + "] " + w);
                    vErr += vr.Errors.Count;
                    vWarn += vr.Warnings.Count;
                }
                report.Errors += vErr;
                report.Warnings += vWarn;
                report.Lines.Add("小计 " + entries.Count + " 项: error " + vErr + " / warn " + vWarn);
            }

            // ③ 敌人家族校验（P7-4 编辑门禁）
            report.Lines.Add("—— ③ 敌人家族校验（EnemyFamilyValidator） ——");
            if (famAsset != null && famAsset.Families != null && famAsset.Families.Count > 0)
            {
                var fr = EnemyFamilyValidator.Validate(famAsset.Families, modelExists, fxExists, sndExists, treeExists);
                foreach (string e in fr.Errors) report.Lines.Add("[ERR][家族] " + e);
                foreach (string w in fr.Warnings) report.Lines.Add("[WARN][家族] " + w);
                report.Errors += fr.Errors.Count;
                report.Warnings += fr.Warnings.Count;
                report.Lines.Add("小计 " + famAsset.Families.Count + " 家族: error " + fr.Errors.Count
                    + " / warn " + fr.Warnings.Count);
            }
            else
            {
                report.Lines.Add("[INFO] 家族资产缺失，跳过");
            }

            // ④ P7-R 接线等价冒烟
            report.Lines.Add("—— ④ P7-R 接线等价冒烟（无覆盖时覆盖/原始必须等值） ——");
            RunEquivalence(report, entries.Count > 0, skillAsset, buffAsset);

            return report;
        }

        private static ContentValidationReport ValidateEntry(OverrideManagerWindow.OverrideEntry entry,
            HashSet<string> knownKeys, HashSet<int> knownBuffIds,
            Func<string, bool> fxExists, Func<string, bool> sndExists)
        {
            switch (entry.TypeLabel)
            {
                case "技能时间轴":
                    return SkillTimelineValidator.Validate((SkillTimelineDocument)entry.Document, knownKeys);
                case "Buff":
                    return BuffEditValidator.Validate((BuffEditDocument)entry.Document, knownBuffIds);
                case "动画事件":
                    return AnimEventValidator.Validate((AnimEventDocument)entry.Document, fxExists, sndExists);
                default:
                    var unknown = new ContentValidationReport();
                    unknown.Errors.Add("未知覆盖类型: " + entry.TypeLabel);
                    return unknown;
            }
        }

        private static HashSet<string> CollectScriptKeys(SkillContentAsset skillAsset)
        {
            var keys = new HashSet<string>();
            if (skillAsset == null || skillAsset.Skills == null) return keys;
            foreach (SkillManifestEntry s in skillAsset.Skills)
                if (s != null && !string.IsNullOrEmpty(s.ScriptKey)) keys.Add(s.ScriptKey);
            return keys;
        }

        private static HashSet<int> CollectBuffIds(BuffContentAsset buffAsset)
        {
            var ids = new HashSet<int>();
            if (buffAsset == null || buffAsset.Buffs == null) return ids;
            foreach (BuffManifestEntry b in buffAsset.Buffs)
                if (b != null) ids.Add(b.Id);
            return ids;
        }

        /// <summary>P7-R 等价冒烟：无覆盖资产时，走覆盖合并路径与走原始路径的结果必须等值；
        /// 存在覆盖资产时只记录跳过（此时两者按设计可以不同）。</summary>
        private static void RunEquivalence(GateReport report, bool hasOverrides,
            SkillContentAsset skillAsset, BuffContentAsset buffAsset)
        {
            if (hasOverrides)
            {
                report.Lines.Add("[INFO] 存在覆盖资产，严格等价断言跳过（差异视图走 Override Manager）");
                return;
            }

            int eqErrors = 0;

            // 技能：抽样 N 个 ScriptKey
            if (skillAsset != null && skillAsset.Skills != null)
            {
                int sampled = 0;
                foreach (SkillManifestEntry s in skillAsset.Skills)
                {
                    if (s == null || string.IsNullOrEmpty(s.ScriptKey)) continue;
                    string key = s.ScriptKey;
                    SkillDataLoader.ClearCache(key);
                    var pristine = SkillDataLoader.Load(key, applyOverrides: false);
                    SkillDataLoader.ClearCache(key);
                    var merged = SkillDataLoader.Load(key, applyOverrides: true);
                    if (pristine == null && merged == null) continue;
                    if (pristine == null || merged == null)
                    {
                        report.Lines.Add("[ERR][等价] 技能 " + key + " 单侧加载失败");
                        eqErrors++;
                        continue;
                    }
                    var pristineDoc = SkillTimelineDocumentBuilder.FromRaw(pristine, key);
                    var mergedDoc = SkillTimelineDocumentBuilder.FromRaw(merged, key);
                    List<string> diff = OverrideManagerWindow.DiffDocs(
                        pristineDoc, mergedDoc, OverrideManagerWindow.SkillDiffSkip);
                    if (diff.Count > 0)
                    {
                        report.Lines.Add("[ERR][等价] 技能 " + key + " 覆盖/原始不等值（" + diff.Count + " 行）: "
                            + diff[0]);
                        eqErrors++;
                    }
                    sampled++;
                    if (sampled >= EquivalenceSkillSamples) break;
                }
                report.Lines.Add("技能抽样 " + sampled + " 个等值");
            }
            else
            {
                report.Lines.Add("[INFO] 技能清单缺失，跳过技能等价抽样");
            }

            // Buff：抽样 N 行（走表行双路径）
            var provider = BuildBuffProvider();
            if (provider != null && buffAsset != null && buffAsset.Buffs != null)
            {
                int sampled = 0;
                var seen = new HashSet<long>();
                foreach (BuffManifestEntry b in buffAsset.Buffs)
                {
                    if (b == null) continue;
                    long key = ((long)b.Id << 32) | (uint)Math.Max(0, b.Level);
                    if (!seen.Add(key)) continue;

                    var pristine = provider.Create(b.Id, b.Level, applyOverrides: false);
                    var merged = provider.Create(b.Id, b.Level, applyOverrides: true);
                    if (pristine == null && merged == null) continue;
                    if (pristine == null || merged == null)
                    {
                        report.Lines.Add("[ERR][等价] Buff " + b.Id + "/" + b.Level + " 单侧创建失败");
                        eqErrors++;
                        continue;
                    }
                    var pristineDoc = BuffEditDocumentBuilder.FromRaw(pristine, b.Level);
                    var mergedDoc = BuffEditDocumentBuilder.FromRaw(merged, b.Level);
                    List<string> diff = OverrideManagerWindow.DiffDocs(
                        pristineDoc, mergedDoc, OverrideManagerWindow.BuffDiffSkip);
                    if (diff.Count > 0)
                    {
                        report.Lines.Add("[ERR][等价] Buff " + b.Id + "/" + b.Level + " 覆盖/原始不等值（"
                            + diff.Count + " 行）: " + diff[0]);
                        eqErrors++;
                    }
                    sampled++;
                    if (sampled >= EquivalenceBuffSamples) break;
                }
                report.Lines.Add("Buff 抽样 " + sampled + " 行等值");
            }
            else
            {
                report.Lines.Add("[INFO] bufflist 表或清单缺失，跳过 Buff 等价抽样");
            }

            // 动画：固定抽样名（缺失自动跳过）
            int animSampled = 0;
            foreach (string name in EquivalenceAnimNames)
            {
                OriginalResLoader.ClearAllAnimCache();
                var pristine = OriginalResLoader.LoadAnim(name, applyOverrides: false);
                OriginalResLoader.ClearAllAnimCache();
                var merged = OriginalResLoader.LoadAnim(name, applyOverrides: true);
                if (pristine == null && merged == null) continue;
                string mismatch = DiffAnimEvents(pristine, merged);
                if (mismatch != null)
                {
                    report.Lines.Add("[ERR][等价] 动画 " + name + " " + mismatch);
                    eqErrors++;
                }
                animSampled++;
            }
            report.Lines.Add("动画抽样 " + animSampled + " 个等值");

            report.Errors += eqErrors;
            if (eqErrors == 0) report.Lines.Add("[INFO] P7-R 接线等价冒烟通过（零行为变化确认）");
        }

        private static NewFramework.Combat.XBuffTableProvider BuildBuffProvider()
        {
            var table = new NewFramework.Table.Config.BuffTable();
            if (!NewFramework.Table.OriginalTableLoader.TryLoad("bufflist", table, out _, out _))
                return null;
            var provider = new NewFramework.Combat.XBuffTableProvider();
            provider.Load(table);
            return provider;
        }

        /// <summary>动画事件表等值比较（覆盖/原始双路径；返回 null 表示等值）。</summary>
        private static string DiffAnimEvents(OriginalResLoader.OAnim a, OriginalResLoader.OAnim b)
        {
            int ca = a.events != null ? a.events.Length : 0;
            int cb = b.events != null ? b.events.Length : 0;
            if (ca != cb) return "事件数不等 " + ca + " vs " + cb;
            for (int i = 0; i < ca; i++)
            {
                OriginalResLoader.OAnimEvent ea = a.events[i], eb = b.events[i];
                if (ea == null || eb == null)
                {
                    if (ea != null || eb != null) return "第 " + i + " 个事件单侧为 null";
                    continue;
                }
                if (!Mathf.Approximately(ea.t, eb.t) || ea.fn != eb.fn
                    || !Mathf.Approximately(ea.f, eb.f) || ea.i != eb.i)
                    return "第 " + i + " 个事件不等（" + ea.fn + "@" + ea.t + " vs " + eb.fn + "@" + eb.t + "）";
            }
            return null;
        }
    }

    /// <summary>
    /// 内容门禁窗口（P8-4）：Tools/DN/Dev/Content Gate。一键全量门禁报告 + 导出 + 可选导入后自动运行。
    /// </summary>
    public sealed class ContentGateWindow : EditorWindow
    {
        private ContentGate.GateReport _report;
        private Vector2 _scroll;
        private bool _autoRun;

        [MenuItem("Tools/DN/Dev/Content Gate")]
        public static void Open()
        {
            var window = GetWindow<ContentGateWindow>("内容门禁");
            window.minSize = new Vector2(680f, 440f);
        }

        private void OnEnable()
        {
            _autoRun = ContentGateAutoRunner.AutoRun;
            if (_report == null) RefreshGate();
        }

        private void OnGUI()
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("刷新门禁", GUILayout.Width(80))) RefreshGate();
            if (GUILayout.Button("导出报告", GUILayout.Width(80)) && _report != null) ExportReport();
            GUILayout.FlexibleSpace();
            bool auto = EditorGUILayout.Toggle("导入后自动运行", _autoRun, GUILayout.Width(140));
            if (auto != _autoRun)
            {
                _autoRun = auto;
                ContentGateAutoRunner.AutoRun = auto;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            if (_report == null)
            {
                EditorGUILayout.HelpBox("尚未运行门禁。", MessageType.Info);
                return;
            }

            // 汇总：错误时窗口标题加警示后缀（标题无法着色，用 HelpBox Error 突出）
            bool hasErrors = _report.Errors > 0;
            titleContent = new GUIContent(hasErrors ? "内容门禁 ✗" : "内容门禁");
            EditorGUILayout.HelpBox(_report.Summary + (hasErrors ? "（存在错误，禁止放行）" : ""),
                hasErrors ? MessageType.Error : (_report.Warnings > 0 ? MessageType.Warning : MessageType.Info));

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (string line in _report.Lines)
                EditorGUILayout.LabelField(line, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndScrollView();
        }

        private void RefreshGate()
        {
            _report = ContentGate.RunAll();
            Repaint();
        }

        private void ExportReport()
        {
            string path = EditorUtility.SaveFilePanel("导出门禁报告", "", "content-gate-report", "txt");
            if (string.IsNullOrEmpty(path)) return;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("[ContentGate] " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine(_report.Summary);
            sb.AppendLine();
            foreach (string line in _report.Lines) sb.AppendLine(line);
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[ContentGate] 报告已导出: " + path);
        }
    }

    /// <summary>P8-4 可选自动门禁：导入资产后自动跑一遍并打日志汇总（EditorPrefs 开关，默认关）。</summary>
    public sealed class ContentGateAutoRunner : AssetPostprocessor
    {
        private const string PrefKey = "DN.ContentGate.AutoRun";

        public static bool AutoRun
        {
            get { return EditorPrefs.GetBool(PrefKey, false); }
            set { EditorPrefs.SetBool(PrefKey, value); }
        }

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (!AutoRun) return;
            ContentGate.GateReport report = ContentGate.RunAll();
            Debug.Log("[ContentGate] 自动门禁: " + report.Summary
                + (report.Errors > 0 ? "（存在错误，详查 Tools/DN/Dev/Content Gate）" : ""));
        }
    }
}
