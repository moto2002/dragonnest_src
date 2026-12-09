using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 测试套件发现与执行核心（P8-1）：口径与既有 execute_code 反射回归完全一致——
    /// 扫描 NewFramework* / GameUI / GameLogin / Bootstrap / Assembly-CSharp 程序集，
    /// 匹配「static class + public static string RunAll()」签名；返回文本含 "FAIL" 判失败。
    /// </summary>
    public static class TestSuiteScanner
    {
        /// <summary>发现结果条目。</summary>
        public sealed class SuiteInfo
        {
            public Type Type;
            public string Name;
            public string Assembly;
        }

        /// <summary>单套件执行结果。</summary>
        public sealed class ResultInfo
        {
            public enum StatusType { Pass, Fail, Error, Skip }

            public StatusType Status;
            /// <summary>RunAll 返回原文（或异常消息）。</summary>
            public string Output;
            public long ElapsedMs;
        }

        public static string[] ScannedAssemblyPrefixes = { "NewFramework" };
        public static string[] ScannedAssemblyNames = { "GameUI", "GameLogin", "Bootstrap", "Assembly-CSharp" };

        /// <summary>扫描全部测试套件（按名称排序，保证列表稳定）。</summary>
        public static List<SuiteInfo> Discover()
        {
            var suites = new List<SuiteInfo>();
            var seen = new HashSet<string>();
            foreach (AssemblySnapshot asm in EnumerateAssemblies())
            {
                foreach (Type t in asm.Types)
                {
                    if (t == null || !t.IsClass || !t.IsAbstract || !t.IsSealed) continue; // static class 口径
                    var method = t.GetMethod("RunAll",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                        null, Type.EmptyTypes, null);
                    if (method == null || method.ReturnType != typeof(string)) continue;
                    if (!seen.Add(t.FullName)) continue;
                    suites.Add(new SuiteInfo { Type = t, Name = t.Name, Assembly = asm.Name });
                }
            }
            suites.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return suites;
        }

        /// <summary>执行单个套件；异常按 Error 捕获，不断链。</summary>
        public static ResultInfo Run(SuiteInfo suite)
        {
            var result = new ResultInfo();
            var sw = Stopwatch.StartNew();
            try
            {
                var method = suite.Type.GetMethod("RunAll",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                    null, Type.EmptyTypes, null);
                string output = (string)method.Invoke(null, null);
                sw.Stop();
                result.ElapsedMs = sw.ElapsedMilliseconds;
                result.Output = output ?? string.Empty;
                result.Status = output != null && output.IndexOf("FAIL") < 0
                    ? ResultInfo.StatusType.Pass
                    : ResultInfo.StatusType.Fail;
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.ElapsedMs = sw.ElapsedMilliseconds;
                result.Status = ResultInfo.StatusType.Error;
                Exception inner = ex.InnerException ?? ex;
                result.Output = "异常: " + inner.Message + "\n" + inner.StackTrace;
            }
            return result;
        }

        private struct AssemblySnapshot
        {
            public string Name;
            public Type[] Types;
        }

        private static IEnumerable<AssemblySnapshot> EnumerateAssemblies()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = asm.GetName().Name;
                bool hit = Array.IndexOf(ScannedAssemblyNames, name) >= 0;
                if (!hit)
                    foreach (string prefix in ScannedAssemblyPrefixes)
                        if (name.StartsWith(prefix, StringComparison.Ordinal)) { hit = true; break; }
                if (!hit) continue;
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (Exception) { continue; }
                yield return new AssemblySnapshot { Name = name, Types = types };
            }
        }
    }

    /// <summary>
    /// 跳过名单（P8-1）：落盘为 Assets/Editor/TestRunnerSkipList.asset，
    /// 默认预填现役 9 个不可在编辑态稳定运行的套件（与 execute_code 回归 skip 名单一致）。
    /// </summary>
    public sealed class TestRunnerSkipList : ScriptableObject
    {
        public const string AssetPath = "Assets/Editor/TestRunnerSkipList.asset";

        public List<string> Names = new List<string>();

        /// <summary>默认 skip 名单（execute_code 反射回归现役口径，P8-1 时点）。</summary>
        public static readonly string[] DefaultNames =
        {
            "XBattlePresentationTest",
            "XGraphicsCameraTest",
            "AudioServiceTest",
            "LuaScriptServiceIntegrationTest",
            "OriginalResTest",
            "NativeResIntegrationTest",
            "BusinessDomainTest",
            "BusinessE2ETest",
            "AudioModuleTest",
        };

        public static TestRunnerSkipList LoadOrCreate()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TestRunnerSkipList>(AssetPath);
            if (asset != null) return asset;

            asset = CreateInstance<TestRunnerSkipList>();
            asset.Names.AddRange(DefaultNames);
            AssetDatabase.CreateAsset(asset, AssetPath);
            AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("[TestRunner] 已创建跳过名单资产: " + AssetPath + "（默认 " + asset.Names.Count + " 项）");
            return asset;
        }

        public bool Contains(string suiteName) { return Names != null && Names.Contains(suiteName); }

        public void SetSkip(string suiteName, bool skip)
        {
            if (Names == null) Names = new List<string>();
            bool has = Names.Contains(suiteName);
            if (skip && !has) Names.Add(suiteName);
            if (!skip && has) Names.Remove(suiteName);
        }

        public void ResetToDefault()
        {
            Names = new List<string>(DefaultNames);
        }
    }

    /// <summary>
    /// 测试 Runner 窗口（P8-1）：Tools/DN/Dev/Test Runner。
    /// 全量/单套件运行、skip 名单勾选落盘、结果明细与汇总、FAIL 输出复制。
    /// </summary>
    public sealed class TestRunnerWindow : EditorWindow
    {
        private static readonly Color PassColor = new Color(0.2f, 0.75f, 0.3f);
        private static readonly Color FailColor = new Color(0.9f, 0.25f, 0.2f);
        private static readonly Color ErrorColor = new Color(0.95f, 0.6f, 0.1f);
        private static readonly Color SkipColor = new Color(0.55f, 0.55f, 0.55f);
        private static readonly Color PendingColor = new Color(0.6f, 0.6f, 0.6f);

        private List<TestSuiteScanner.SuiteInfo> _suites;
        private readonly Dictionary<string, TestSuiteScanner.ResultInfo> _results =
            new Dictionary<string, TestSuiteScanner.ResultInfo>();
        private TestRunnerSkipList _skipList;
        private string _search = string.Empty;
        private string _selected;
        private string _summary = "尚未运行";
        private Vector2 _scroll;
        private Vector2 _detailScroll;

        [MenuItem("Tools/DN/Dev/Test Runner")]
        public static void Open()
        {
            var window = GetWindow<TestRunnerWindow>("Test Runner");
            window.minSize = new Vector2(620f, 420f);
        }

        private void OnEnable()
        {
            _skipList = TestRunnerSkipList.LoadOrCreate();
            if (_suites == null) Rescan();
        }

        private void Rescan()
        {
            _suites = TestSuiteScanner.Discover();
            _summary = "发现 " + _suites.Count + " 个套件（尚未运行）";
        }

        private void OnGUI()
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("刷新", GUILayout.Width(60)))
            {
                Rescan();
                _results.Clear();
            }
            EditorGUI.BeginDisabledGroup(_suites == null || _suites.Count == 0);
            if (GUILayout.Button("全量运行", GUILayout.Width(80))) RunAll();
            EditorGUI.EndDisabledGroup();
            EditorGUI.BeginDisabledGroup(string.IsNullOrEmpty(_selected));
            if (GUILayout.Button("运行选中", GUILayout.Width(80))) RunOne(FindSuite(_selected));
            EditorGUI.EndDisabledGroup();
            if (GUILayout.Button("恢复默认名单", GUILayout.Width(100)))
            {
                _skipList.ResetToDefault();
                PersistSkipList();
            }
            GUILayout.FlexibleSpace();
            _search = EditorGUILayout.TextField("搜索", _search, GUILayout.Width(220));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            EditorGUILayout.HelpBox(_summary, SummaryIcon());
            EditorGUILayout.Space(4f);

            if (_suites == null || _suites.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "未发现任何测试套件，请检查程序集口径（NewFramework*/GameUI/GameLogin/Bootstrap/Assembly-CSharp）。",
                    MessageType.Warning);
                return;
            }

            // 表头
            EditorGUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label("状态", GUILayout.Width(44));
            GUILayout.Label("套件", GUILayout.MinWidth(200));
            GUILayout.Label("程序集", GUILayout.Width(130));
            GUILayout.Label("耗时", GUILayout.Width(52));
            GUILayout.Label("跳过", GUILayout.Width(34));
            EditorGUILayout.EndHorizontal();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            string filter = string.IsNullOrEmpty(_search) ? null : _search.ToLowerInvariant();
            foreach (TestSuiteScanner.SuiteInfo suite in _suites)
            {
                if (filter != null && !suite.Name.ToLowerInvariant().Contains(filter)) continue;
                DrawSuiteRow(suite);
            }
            EditorGUILayout.EndScrollView();

            if (!string.IsNullOrEmpty(_selected)) DrawDetail();
        }

        private MessageType SummaryIcon()
        {
            if (_summary.StartsWith("发现") || _summary == "尚未运行") return MessageType.None;
            return _summary.Contains("FAIL 0 / 异常 0") ? MessageType.Info : MessageType.Warning;
        }

        private void DrawSuiteRow(TestSuiteScanner.SuiteInfo suite)
        {
            TestSuiteScanner.ResultInfo result;
            _results.TryGetValue(suite.Name, out result);

            EditorGUILayout.BeginHorizontal(GUI.skin.box);

            var statusStyle = new GUIStyle(EditorStyles.boldLabel);
            Color statusColor = PendingColor;
            string statusText = "·";
            if (result != null)
            {
                switch (result.Status)
                {
                    case TestSuiteScanner.ResultInfo.StatusType.Pass:
                        statusColor = PassColor; statusText = "PASS"; break;
                    case TestSuiteScanner.ResultInfo.StatusType.Fail:
                        statusColor = FailColor; statusText = "FAIL"; break;
                    case TestSuiteScanner.ResultInfo.StatusType.Error:
                        statusColor = ErrorColor; statusText = "异常"; break;
                    default:
                        statusColor = SkipColor; statusText = "SKIP"; break;
                }
            }
            statusStyle.normal.textColor = statusColor;
            GUILayout.Label(statusText, statusStyle, GUILayout.Width(44));

            // 套件名：点击选中
            var nameRect = GUILayoutUtility.GetRect(200f, 18f, GUILayout.ExpandWidth(false));
            GUI.Label(nameRect, suite.Name, _selected == suite.Name ? EditorStyles.boldLabel : EditorStyles.label);
            if (Event.current.type == EventType.MouseDown && nameRect.Contains(Event.current.mousePosition))
            {
                _selected = suite.Name;
                Repaint();
            }

            GUILayout.Label(suite.Assembly, GUILayout.Width(130));
            GUILayout.Label(
                result != null && result.Status != TestSuiteScanner.ResultInfo.StatusType.Skip
                    ? result.ElapsedMs + "ms"
                    : "-",
                GUILayout.Width(52));

            bool skip = _skipList.Contains(suite.Name);
            bool skipNew = EditorGUILayout.Toggle(skip, GUILayout.Width(34));
            if (skipNew != skip)
            {
                _skipList.SetSkip(suite.Name, skipNew);
                PersistSkipList();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawDetail()
        {
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("明细: " + _selected, EditorStyles.boldLabel);
            TestSuiteScanner.ResultInfo result;
            if (!_results.TryGetValue(_selected, out result))
            {
                EditorGUILayout.HelpBox("该套件尚未运行。", MessageType.None);
                return;
            }
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("复制输出", GUILayout.Width(80)))
                EditorGUIUtility.systemCopyBuffer = result.Output ?? string.Empty;
            GUILayout.Label(result.ElapsedMs + "ms  " + StatusLabel(result), EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll, GUILayout.MinHeight(90f));
            EditorGUILayout.TextArea(result.Output ?? string.Empty, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndScrollView();
        }

        private string StatusLabel(TestSuiteScanner.ResultInfo result)
        {
            switch (result.Status)
            {
                case TestSuiteScanner.ResultInfo.StatusType.Pass: return "PASS";
                case TestSuiteScanner.ResultInfo.StatusType.Fail: return "FAIL";
                case TestSuiteScanner.ResultInfo.StatusType.Error: return "异常";
                default: return "SKIP";
            }
        }

        private void RunAll()
        {
            int pass = 0, fail = 0, error = 0, skip = 0;
            _results.Clear();
            try
            {
                for (int i = 0; i < _suites.Count; i++)
                {
                    TestSuiteScanner.SuiteInfo suite = _suites[i];
                    if (_skipList.Contains(suite.Name))
                    {
                        _results[suite.Name] = new TestSuiteScanner.ResultInfo
                        {
                            Status = TestSuiteScanner.ResultInfo.StatusType.Skip,
                            Output = "按跳过名单略过",
                        };
                        skip++;
                        continue;
                    }
                    EditorUtility.DisplayProgressBar("Test Runner",
                        "[" + (i + 1) + "/" + _suites.Count + "] " + suite.Name, (float)i / _suites.Count);
                    _results[suite.Name] = TestSuiteScanner.Run(suite);
                    switch (_results[suite.Name].Status)
                    {
                        case TestSuiteScanner.ResultInfo.StatusType.Pass: pass++; break;
                        case TestSuiteScanner.ResultInfo.StatusType.Fail: fail++; break;
                        default: error++; break;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            _summary = "总数 " + _suites.Count + " / PASS " + pass + " / FAIL " + fail
                + " / 异常 " + error + " / SKIP " + skip;
            UnityEngine.Debug.Log("[TestRunner] " + _summary);
            Repaint();
        }

        private void RunOne(TestSuiteScanner.SuiteInfo suite)
        {
            if (suite == null) return;
            try
            {
                EditorUtility.DisplayProgressBar("Test Runner", suite.Name, 0.5f);
                _results[suite.Name] = TestSuiteScanner.Run(suite);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            _selected = suite.Name;
            int pass = 0, fail = 0, error = 0, skip = 0;
            Recount(ref pass, ref fail, ref error, ref skip);
            _summary = "总数 " + _suites.Count + " / PASS " + pass + " / FAIL " + fail
                + " / 异常 " + error + " / SKIP " + skip;
            Repaint();
        }

        private void Recount(ref int pass, ref int fail, ref int error, ref int skip)
        {
            foreach (TestSuiteScanner.SuiteInfo suite in _suites)
            {
                TestSuiteScanner.ResultInfo result;
                if (!_results.TryGetValue(suite.Name, out result)) continue;
                switch (result.Status)
                {
                    case TestSuiteScanner.ResultInfo.StatusType.Pass: pass++; break;
                    case TestSuiteScanner.ResultInfo.StatusType.Fail: fail++; break;
                    case TestSuiteScanner.ResultInfo.StatusType.Error: error++; break;
                    default: skip++; break;
                }
            }
        }

        private TestSuiteScanner.SuiteInfo FindSuite(string name)
        {
            foreach (TestSuiteScanner.SuiteInfo suite in _suites)
                if (suite.Name == name) return suite;
            return null;
        }

        private void PersistSkipList()
        {
            EditorUtility.SetDirty(_skipList);
            AssetDatabase.SaveAssets();
        }
    }
}
