using System.Collections.Generic;
using System.IO;
using NewFramework.Content;
using NewFramework.OriginalRes;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// P7-5 动画事件编辑器：基于离线导出动画产物（StreamingAssets/OriginalRes/anims/*.oanim.json）
    /// 编辑事件点（原版 AnimationClip.m_Events，由 extract_original_assets._anim_events 补导；
    /// 旧产物无 events 字段 → 空事件文档可新增）。
    ///
    /// 数据流（Strangler，运行时不动）：
    ///   oanim.json → OriginalResLoader.LoadAnim（只读）→ AnimEventDocumentBuilder
    ///   → 编辑文档 → 保存为 Resources/Content/AnimEventOverrides/&lt;AnimName&gt;.asset 覆盖资产。
    ///   不回写 oanim.json；运行时接线（动画重建/播放时投递事件）留待后续阶段。
    ///
    /// 时间轴配方复用 P7-2（标尺自适应刻度 + 事件块选中/拖拽平移 + 标尺点击定位）。
    ///
    /// 菜单：Tools/DN/Content/Anim Events
    /// </summary>
    public sealed class AnimEventEditorWindow : EditorWindow
    {
        private const string OverrideDir = "Assets/Resources/Content/AnimEventOverrides";
        private const string AnimDir = "anims";
        private const float RowHeight = 26f;
        private const float RulerHeight = 22f;

        private string[] _animNames;
        private string _search = string.Empty;
        private Vector2 _listScroll;

        private string _selectedName;
        private AnimEventDocument _doc;
        private bool _docDirty;
        private ContentValidationReport _report;
        private int _selectedEventId = -1;

        // 时间轴视图
        private float _timeScale = 220f;
        private Vector2 _timelineScroll;
        private float _playhead;
        private int _dragEventId = -1;
        private float _dragStartMouseX;
        private float _dragStartTime;

        // 预览（P8-5）：复用运行时 OriginalAnimPlayer 采样链路。
        // 勘察结论：oanim 不构建 Unity AnimationClip——运行时经 OriginalAnimPlayer 按轨道采样直接驱动骨骼，
        // 因此预览不走 AnimationMode（Clip 采样配方），而是 BuildModel + OriginalAnimPlayer.SetTime 同源驱动。
        private string[] _modelNames;
        private int _previewModelIndex = -1;
        private GameObject _previewInstance;
        private OriginalAnimPlayer _previewPlayer;
        private bool _playing;
        private double _lastTick;
        private string _previewStatus;

        [MenuItem("Tools/DN/Content/Anim Events")]
        public static void Open()
        {
            var w = GetWindow<AnimEventEditorWindow>("动画事件");
            w.minSize = new Vector2(820f, 500f);
            w.Show();
        }

        private void OnEnable()
        {
            EditorApplication.update += Tick;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            StopPreview();
        }

        private void OnGUI()
        {
            DrawToolbar();
            EditorGUILayout.BeginHorizontal();
            DrawAnimList();
            EditorGUILayout.BeginVertical();
            if (_doc == null)
            {
                EditorGUILayout.HelpBox("先从左侧动画列表选择一个动画（.oanim.json）。", MessageType.Info);
            }
            else
            {
                DrawDocHeader();
                DrawTimeline();
                DrawPreview();
                DrawEventInspector();
                DrawReport();
            }
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("刷新动画列表", EditorStyles.toolbarButton)) _animNames = null;
            _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
            if (GUILayout.Button("清除", EditorStyles.toolbarButton)) _search = string.Empty;
            GUILayout.FlexibleSpace();
            if (_doc != null)
            {
                GUILayout.Label(_docDirty ? "● 未保存修改" : "已保存", EditorStyles.toolbarButton);
                if (GUILayout.Button("校验", EditorStyles.toolbarButton)) ValidateDoc();
                if (GUILayout.Button("保存覆盖资产", EditorStyles.toolbarButton)) SaveDoc();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawAnimList()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(240f));
            EditorGUILayout.LabelField("动画（anims 目录）", EditorStyles.boldLabel);
            if (_animNames == null)
            {
                var names = new List<string>();
                string dir = Path.Combine(Application.streamingAssetsPath, "OriginalRes", AnimDir);
                if (Directory.Exists(dir))
                {
                    foreach (string file in Directory.GetFiles(dir, "*.oanim.json"))
                    {
                        string n = Path.GetFileName(file);
                        if (n.EndsWith(".oanim.json")) n = n.Substring(0, n.Length - ".oanim.json".Length);
                        names.Add(n);
                    }
                    names.Sort(System.StringComparer.OrdinalIgnoreCase);
                }
                _animNames = names.ToArray();
            }
            if (_animNames.Length == 0)
            {
                EditorGUILayout.HelpBox("anims 目录未找到动画产物。", MessageType.Warning);
                EditorGUILayout.EndVertical();
                return;
            }

            bool empty = string.IsNullOrEmpty(_search);
            EditorGUILayout.LabelField("匹配 " + FilterCount() + " / " + _animNames.Length);
            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            for (int i = 0; i < _animNames.Length && i < 900; i++)
            {
                string n = _animNames[i];
                if (!empty && n.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var style = n == _selectedName ? EditorStyles.boldLabel : EditorStyles.label;
                Rect r = EditorGUILayout.BeginHorizontal();
                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                    LoadAnim(n);
                GUILayout.Label(n, style);
                EditorGUILayout.EndHorizontal();
                if (i > 900) break;
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private int FilterCount()
        {
            if (string.IsNullOrEmpty(_search)) return _animNames.Length;
            int c = 0;
            for (int i = 0; i < _animNames.Length; i++)
                if (_animNames[i].IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) >= 0) c++;
            return c;
        }

        private void DrawDocHeader()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField(_doc.AnimName, EditorStyles.boldLabel, GUILayout.Width(280f));
            GUILayout.Label("时长=" + _doc.Duration.ToString("0.###") + "s" + (_doc.Loop ? "  循环" : string.Empty)
                + "  事件=" + _doc.Events.Count);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("重新导入原始产物"))
                LoadAnim(_selectedName, forceReload: true);
            EditorGUILayout.EndHorizontal();
        }

        // ============================================================
        //  时间轴
        // ============================================================

        private void DrawTimeline()
        {
            float total = _doc.Duration > 0f ? _doc.Duration : 1f;
            float contentWidth = Mathf.Max(200f, total * _timeScale + 16f);

            EditorGUILayout.BeginHorizontal();
            _timeScale = EditorGUILayout.Slider("缩放", _timeScale, 60f, 800f);
            GUILayout.Label("播放头 " + _playhead.ToString("0.###") + "s", GUILayout.Width(110f));
            EditorGUILayout.EndHorizontal();

            float contentHeight = RulerHeight + RowHeight;
            Rect area = EditorGUILayout.GetControlRect(GUILayout.Height(contentHeight + 4f));
            GUI.Box(area, GUIContent.none, EditorStyles.textArea);
            Rect view = new Rect(area.x + 2f, area.y + 2f, area.width - 4f, area.height - 4f);
            Rect content = new Rect(0f, 0f, contentWidth, contentHeight);
            _timelineScroll = GUI.BeginScrollView(view, _timelineScroll, content, false, false);

            DrawRuler(total);
            DrawEventRow(total);
            DrawPlayhead(contentHeight);

            GUI.EndScrollView();
            HandleTimelineInput(view, content, total);
        }

        private float TimeToX(float t) { return 50f + t * _timeScale; }
        private float XToTime(float x) { return Mathf.Max(0f, (x - 50f) / _timeScale); }

        private void DrawRuler(float total)
        {
            EditorGUI.DrawRect(new Rect(0f, 0f, 8000f, RulerHeight), new Color(0f, 0f, 0f, 0.12f));
            float step = 1f;
            if (_timeScale >= 500f) step = 0.1f;
            else if (_timeScale >= 260f) step = 0.25f;
            else if (_timeScale >= 120f) step = 0.5f;
            for (float t = 0f; t <= total + 0.0001f; t += step)
            {
                float x = TimeToX(t);
                EditorGUI.DrawRect(new Rect(x, RulerHeight - 6f, 1f, 6f), new Color(1f, 1f, 1f, 0.5f));
                GUI.Label(new Rect(x + 1f, 0f, 60f, RulerHeight), t.ToString("0.#"), EditorStyles.miniLabel);
            }
        }

        private void DrawEventRow(float total)
        {
            float y = RulerHeight;
            EditorGUI.DrawRect(new Rect(0f, y, 8000f, RowHeight), new Color(1f, 1f, 1f, 0.03f));
            GUI.Label(new Rect(4f, y + 4f, 44f, RowHeight), "事件", EditorStyles.miniLabel);
            for (int i = 0; i < _doc.Events.Count; i++)
            {
                AnimEventDoc e = _doc.Events[i];
                if (e == null) continue;
                Rect r = new Rect(TimeToX(e.Time) - 6f, y + 3f, 14f, RowHeight - 6f);
                bool selected = i == _selectedEventId;
                Color c = e.Enabled ? new Color(0.95f, 0.78f, 0.25f) : new Color(0.4f, 0.4f, 0.4f, 0.6f);
                EditorGUI.DrawRect(r, selected ? Color.Lerp(c, Color.white, 0.45f) : c);
                if (selected)
                    EditorGUI.DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(1f, 1f, 1f, 0.8f));
                if (!string.IsNullOrEmpty(e.Function) && r.width > 20f)
                    GUI.Label(new Rect(r.x, r.y - 12f, 160f, 12f), e.Function, EditorStyles.miniLabel);
            }
        }

        private void DrawPlayhead(float height)
        {
            float x = TimeToX(_playhead);
            EditorGUI.DrawRect(new Rect(x - 1f, 0f, 2f, height), new Color(1f, 0.9f, 0.3f, 0.95f));
        }

        private void HandleTimelineInput(Rect view, Rect content, float total)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && view.Contains(e.mousePosition)
                && e.mousePosition.y - view.y < content.height)
            {
                Vector2 m = e.mousePosition - new Vector2(view.x, view.y) + _timelineScroll;
                if (m.y < RulerHeight)
                {
                    _playhead = Mathf.Min(XToTime(m.x), total);
                    if (_previewPlayer != null) _previewPlayer.SetTime(_playhead);
                    Repaint();
                    e.Use();
                    return;
                }
                _selectedEventId = HitTestEvent(m);
                if (_selectedEventId >= 0)
                {
                    _dragEventId = _selectedEventId;
                    _dragStartMouseX = m.x;
                    _dragStartTime = _doc.Events[_selectedEventId].Time;
                }
                e.Use();
                Repaint();
            }
            else if (e.type == EventType.MouseDrag && _dragEventId >= 0)
            {
                Vector2 m = e.mousePosition - new Vector2(view.x, view.y) + _timelineScroll;
                AnimEventDoc evt = _doc.Events[_dragEventId];
                if (evt != null)
                {
                    evt.Time = Mathf.Max(0f, _dragStartTime + (m.x - _dragStartMouseX) / _timeScale);
                    _docDirty = true;
                    ValidateDoc();
                    Repaint();
                }
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _dragEventId >= 0)
            {
                _dragEventId = -1;
                e.Use();
            }
        }

        private int HitTestEvent(Vector2 contentMouse)
        {
            float y = RulerHeight;
            if (contentMouse.y < y || contentMouse.y > y + RowHeight) return -1;
            for (int i = 0; i < _doc.Events.Count; i++)
            {
                AnimEventDoc e = _doc.Events[i];
                if (e == null) continue;
                float x0 = TimeToX(e.Time) - 6f;
                if (contentMouse.x >= x0 && contentMouse.x <= x0 + 14f) return i;
            }
            return -1;
        }

        // ============================================================
        //  事件 Inspector
        // ============================================================

        private void DrawEventInspector()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            bool has = _selectedEventId >= 0 && _selectedEventId < _doc.Events.Count;
            AnimEventDoc evt = has ? _doc.Events[_selectedEventId] : null;

            if (evt == null)
            {
                EditorGUILayout.LabelField("选中时间轴上的事件块进行编辑；拖动块可平移时刻。");
            }
            else
            {
                EditorGUILayout.LabelField("事件 [" + _selectedEventId + "]", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                float time = EditorGUILayout.FloatField("时刻 (s)", evt.Time);
                string fn = EditorGUILayout.TextField("函数名", evt.Function);
                float fp = EditorGUILayout.FloatField("浮点参数", evt.FloatParam);
                int ip = EditorGUILayout.IntField("整型参数", evt.IntParam);
                string key = EditorGUILayout.TextField("引用键 (Fx/…、snd/…，仅校验展示)", evt.RefKey);
                bool enabled = EditorGUILayout.Toggle("启用", evt.Enabled);
                if (EditorGUI.EndChangeCheck())
                {
                    evt.Time = Mathf.Max(0f, time);
                    evt.Function = fn;
                    evt.FloatParam = fp;
                    evt.IntParam = ip;
                    evt.RefKey = key;
                    evt.Enabled = enabled;
                    _docDirty = true;
                    ValidateDoc();
                }
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ 事件点"))
            {
                _doc.Events.Add(new AnimEventDoc
                {
                    Time = _playhead,
                    Function = "PlayFx",
                    Enabled = true,
                });
                _selectedEventId = _doc.Events.Count - 1;
                _docDirty = true;
                ValidateDoc();
            }
            GUI.enabled = evt != null;
            if (GUILayout.Button("删除选中") && evt != null)
            {
                _doc.Events.RemoveAt(_selectedEventId);
                _selectedEventId = -1;
                _docDirty = true;
                ValidateDoc();
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawReport()
        {
            if (_report == null) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("校验报告", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(_report.ToString(),
                _report.HasErrors ? MessageType.Error
                    : (_report.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info));
        }

        // ============================================================
        //  加载 / 保存 / 校验
        // ============================================================

        private void LoadAnim(string name, bool forceReload = false)
        {
            if (_doc != null && _docDirty && !forceReload && !EditorUtility.DisplayDialog("未保存修改",
                    "动画「" + _selectedName + "」有未保存修改，切换将丢弃。继续？", "丢弃并切换", "取消"))
                return;

            _selectedEventId = -1;
            _selectedName = name;

            string path = OverrideDir + "/" + name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<AnimEventDocumentAsset>(path);
            if (asset != null && asset.Document != null && !forceReload)
            {
                _doc = asset.Document;
                _docDirty = false;
            }
            else
            {
                if (forceReload) OriginalResLoader.ClearAnimCache(name);
                OriginalResLoader.OAnim raw = OriginalResLoader.LoadAnim(name, applyOverrides: false);
                if (raw == null)
                {
                    _doc = null;
                    ShowNotification(new GUIContent("动画加载失败: " + name));
                    ValidateDoc();
                    return;
                }
                _doc = AnimEventDocumentBuilder.FromRaw(raw, name);
                _docDirty = true;
            }
            if (_previewInstance != null) RebuildPreview(); // 切换动画后按当前模型重建预览
            ValidateDoc();
            Repaint();
        }

        private void ValidateDoc()
        {
            System.Func<string, bool> fxExists = OriginalResLoader.FxExists;
            System.Func<string, bool> sndExists = null;
            var index = OriginalAudioClipLoader.LoadSoundIndex();
            if (index != null) sndExists = n => index.ContainsKey(n);
            _report = AnimEventValidator.Validate(_doc, fxExists, sndExists);
        }

        private void SaveDoc()
        {
            if (_doc == null) return;
            ValidateDoc();
            if (_report.HasErrors)
            {
                EditorUtility.DisplayDialog("保存被阻止",
                    "校验存在 " + _report.Errors.Count + " 个错误，请先修复（见校验报告）：\n" + _report.Errors[0], "好的");
                return;
            }

            if (!Directory.Exists(OverrideDir)) Directory.CreateDirectory(OverrideDir);
            string path = OverrideDir + "/" + _doc.AnimName + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<AnimEventDocumentAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<AnimEventDocumentAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.Document = _doc;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            _docDirty = false;
            Debug.Log("[AnimEvents] 已保存覆盖资产: " + path + " events=" + _doc.Events.Count + " " + _report);
        }

        // ============================================================
        //  预览（P8-5）：OriginalAnimPlayer 采样链路 + 播放头联动事件高亮
        // ============================================================

        private void DrawPreview()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("预览（OriginalAnimPlayer 采样链路，运行时同源）", EditorStyles.boldLabel);

            // 模型选择：models/index.json 下拉 + 按动画名前缀自动推导
            if (_modelNames == null || _modelNames.Length == 0)
                _modelNames = OriginalResLoader.ListModelNames();
            if (_modelNames != null && _modelNames.Length > 0)
            {
                int index = _previewModelIndex >= 0 && _previewModelIndex < _modelNames.Length
                    ? _previewModelIndex
                    : AutoModelIndex(_doc.AnimName);
                int next = EditorGUILayout.Popup("预览模型", index, _modelNames);
                if (next != _previewModelIndex)
                {
                    _previewModelIndex = next;
                    RebuildPreview();
                }
            }
            else
            {
                EditorGUILayout.HelpBox("models/index.json 缺失，无法构建预览模型。", MessageType.Warning);
            }

            EditorGUILayout.BeginHorizontal();
            GUI.enabled = _previewInstance != null || _modelNames != null && _modelNames.Length > 0;
            if (GUILayout.Button(_playing ? "暂停" : "播放", GUILayout.Width(60)))
                SetPlaying(!_playing);
            if (GUILayout.Button("回开头", GUILayout.Width(60)))
            {
                SetPlaying(false);
                _playhead = 0f;
                if (_previewPlayer != null) _previewPlayer.SetTime(0f);
                _selectedEventId = -1;
            }
            if (GUILayout.Button("清除预览", GUILayout.Width(70)))
            {
                StopPreview();
                _previewModelIndex = -1;
                _previewStatus = null;
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_previewStatus))
                EditorGUILayout.LabelField(_previewStatus, EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }

        /// <summary>动画名前两段（Monster_hopgoblin）与模型索引名前缀匹配自动选模型；无匹配回落第 0 个。</summary>
        private int AutoModelIndex(string animName)
        {
            if (_modelNames == null || _modelNames.Length == 0) return 0;
            string[] segs = animName.Split('_');
            string prefix = segs.Length >= 2
                ? (segs[0] + "_" + segs[1]).ToLowerInvariant()
                : animName.ToLowerInvariant();
            for (int i = 0; i < _modelNames.Length; i++)
                if (_modelNames[i] != null && _modelNames[i].ToLowerInvariant().StartsWith(prefix)) return i;
            return 0;
        }

        private void RebuildPreview()
        {
            StopPreview();
            _previewStatus = null;
            if (_doc == null) return;
            if (_modelNames == null || _modelNames.Length == 0)
                _modelNames = OriginalResLoader.ListModelNames();
            if (_modelNames == null || _modelNames.Length == 0)
            {
                _previewStatus = "models/index.json 缺失，无法构建预览模型";
                return;
            }
            if (_previewModelIndex < 0 || _previewModelIndex >= _modelNames.Length)
                _previewModelIndex = AutoModelIndex(_doc.AnimName);

            string modelName = _modelNames[_previewModelIndex];
            _previewInstance = OriginalResLoader.BuildModel(modelName);
            if (_previewInstance == null)
            {
                _previewStatus = "模型构建失败: " + modelName;
                _previewInstance = null;
                return;
            }
            _previewInstance.hideFlags = HideFlags.DontSave;
            _previewPlayer = _previewInstance.AddComponent<OriginalAnimPlayer>();
            bool started = _previewPlayer.Play(_doc.AnimName);
            _previewPlayer.Stop(); // 编辑态由窗口驱动 SetTime，不需要组件自身 Update（编辑态也不会跑）
            if (!started)
            {
                _previewStatus = "动画在模型「" + modelName + "」上无法播放: " + _doc.AnimName;
                StopPreview();
                return;
            }
            _previewPlayer.SetTime(_playhead);
            _previewStatus = "预览就绪：模型 " + modelName + "（拖播放头或点播放采样骨骼）";
        }

        private void SetPlaying(bool playing)
        {
            if (playing && _previewPlayer == null && _doc != null) RebuildPreview();
            if (playing && _previewPlayer == null) return;
            _playing = playing && _doc != null;
            if (_playing) _lastTick = EditorApplication.timeSinceStartup;
        }

        private void Tick()
        {
            if (!_playing || _previewPlayer == null || _doc == null) return;
            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Min(0.1f, (float)(now - _lastTick));
            _lastTick = now;
            float prev = _playhead;
            _playhead += dt;
            float total = _doc.Duration > 0f ? _doc.Duration : 1f;
            if (_playhead >= total)
            {
                if (_doc.Loop)
                {
                    _playhead %= total;
                }
                else
                {
                    _playhead = total;
                    SetPlaying(false);
                }
            }
            HighlightEventsAt(prev, _playhead);
            _previewPlayer.SetTime(_playhead);
            SceneView.RepaintAll(); // 骨骼姿态已写回，重绘场景视图
            Repaint();
        }

        /// <summary>播放头跨过启用事件 At 时联动选中事件块（循环回卷时从 0 重扫）。</summary>
        private void HighlightEventsAt(float prev, float now)
        {
            if (now < prev) prev = 0f; // 循环回卷
            for (int i = 0; i < _doc.Events.Count; i++)
            {
                AnimEventDoc e = _doc.Events[i];
                if (e == null || !e.Enabled) continue;
                if (e.Time > prev && e.Time <= now)
                {
                    _selectedEventId = i;
                    return;
                }
            }
        }

        private void StopPreview()
        {
            SetPlaying(false);
            if (_previewInstance != null)
            {
                DestroyImmediate(_previewInstance);
                _previewInstance = null;
            }
            _previewPlayer = null;
        }
    }
}
