using System.Collections.Generic;
using System.Reflection;
using NewFramework.Content;
using NewFramework.OriginalRes;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// P7-2 技能时间轴编辑器：段 + 绝对事件轨道的可视化编辑。
    ///
    /// 数据流（Strangler，运行时不动）：
    ///   skillpackage txt → SkillDataLoader.Load（只读）→ SkillTimelineDocumentBuilder
    ///   → 编辑文档 → 保存为 Resources/Content/SkillTimelineOverrides/&lt;ScriptKey&gt;.asset 覆盖资产。
    ///   不回写 OriginalRes 源数据；运行时接线（覆盖合并）留待后续阶段。
    ///
    /// 预览（联动）：复用 OriginalFxPreviewWindow 的 AnimationMode 采样配方
    /// （StartAnimationMode → 反射 InitializePropertyModificationForGameObject → 逐帧 Sample），
    /// 播放头推进时同步采样技能动画，并在经过 Fx 事件时刻生成 FX prefab 幽灵体、到达 End 销毁。
    ///
    /// 菜单：Tools/DN/Content/Skill Timeline
    /// </summary>
    public sealed class SkillTimelineEditorWindow : EditorWindow
    {
        private const string OverrideDir = "Assets/Resources/Content/SkillTimelineOverrides";
        private const string FxPrefabDir = "Assets/Generated/OriginalRes/FX/Prefabs";
        private const float RowHeight = 22f;
        private const float RulerHeight = 22f;

        private SkillContentAsset _manifest;
        private string _search = string.Empty;
        private Vector2 _listScroll;

        private string _selectedKey;
        private SkillTimelineDocument _doc;
        private bool _docDirty;
        private ContentValidationReport _report;

        private int _selectedEventId = -1;

        // 时间轴视图
        private float _timeScale = 220f;
        private Vector2 _timelineScroll;
        private float _playhead;
        private bool _playing;
        private double _lastTick;
        private int _dragEventId = -1;
        private float _dragStartMouseX;
        private float _dragStartAt;
        private float _dragStartEnd;

        // 预览（动画 + FX 联动）
        private GameObject _previewPrefab;
        private GameObject _previewInstance;
        private AnimationClip _previewClip;
        private bool _inAnimMode;
        private string _previewStatus;
        private readonly List<FxGhost> _ghosts = new List<FxGhost>();

        private sealed class FxGhost
        {
            public int EventId;
            public GameObject Go;
            public float EndTime;
        }

        private static readonly Color SegmentColor = new Color(0.30f, 0.55f, 0.95f);
        private static readonly Color ResultColor = new Color(0.95f, 0.45f, 0.30f);
        private static readonly Color FxColor = new Color(0.95f, 0.78f, 0.25f);
        private static readonly Color AudioColor = new Color(0.45f, 0.80f, 0.50f);
        private static readonly Color WarningColor = new Color(0.90f, 0.30f, 0.60f);
        private static readonly Color JaColor = new Color(0.55f, 0.55f, 0.95f);
        private static readonly Color CameraColor = new Color(0.40f, 0.70f, 0.85f);
        private static readonly Color OtherColor = new Color(0.55f, 0.55f, 0.58f);

        [MenuItem("Tools/DN/Content/Skill Timeline")]
        public static void Open()
        {
            var w = GetWindow<SkillTimelineEditorWindow>("技能时间轴");
            w.minSize = new Vector2(860f, 560f);
            w.Show();
        }

        private void OnEnable()
        {
            EditorApplication.update += Tick;
            _lastTick = EditorApplication.timeSinceStartup;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            StopPreview();
        }

        // ============================================================
        //  GUI
        // ============================================================

        private void OnGUI()
        {
            DrawToolbar();

            EditorGUILayout.BeginHorizontal();
            DrawSkillList();
            EditorGUILayout.BeginVertical();
            if (_doc == null)
            {
                EditorGUILayout.HelpBox("先从左侧技能清单选择一个技能脚本（ScriptKey）。", MessageType.Info);
            }
            else
            {
                DrawDocHeader();
                DrawTimeline();
                DrawEventInspector();
                DrawPreviewPanel();
            }
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("刷新清单", EditorStyles.toolbarButton)) _manifest = null;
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

        private void DrawSkillList()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(240f));
            EditorGUILayout.LabelField("技能清单", EditorStyles.boldLabel);
            if (_manifest == null)
                _manifest = AssetDatabase.LoadAssetAtPath<SkillContentAsset>(SkillContentImporter.AssetPath);
            if (_manifest == null || _manifest.Skills == null || _manifest.Skills.Count == 0)
            {
                EditorGUILayout.HelpBox("清单未生成，请先执行 Tools/DN/Content/Import Skill Manifest。", MessageType.Warning);
                EditorGUILayout.EndVertical();
                return;
            }

            List<SkillManifestEntry> filtered = FilteredList();
            EditorGUILayout.LabelField("匹配 " + filtered.Count + " / " + _manifest.Skills.Count);
            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            for (int i = 0; i < filtered.Count; i++)
            {
                SkillManifestEntry s = filtered[i];
                string title = s.ScriptKey + (string.IsNullOrEmpty(s.Name) || s.Name == s.ScriptKey ? string.Empty : "  (" + s.Name + ")");
                var style = s.ScriptKey == _selectedKey ? EditorStyles.boldLabel : EditorStyles.label;
                Rect r = EditorGUILayout.BeginHorizontal();
                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                    LoadSkill(s.ScriptKey);
                GUILayout.Label(title, style);
                GUILayout.Label(s.Time.ToString("0.##") + "s", EditorStyles.miniLabel, GUILayout.Width(44f));
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private List<SkillManifestEntry> FilteredList()
        {
            var list = new List<SkillManifestEntry>();
            bool empty = string.IsNullOrEmpty(_search);
            for (int i = 0; i < _manifest.Skills.Count && list.Count < 300; i++)
            {
                SkillManifestEntry s = _manifest.Skills[i];
                if (s == null) continue;
                if (!empty
                    && (s.ScriptKey == null || s.ScriptKey.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0)
                    && (s.Name == null || s.Name.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0))
                    continue;
                list.Add(s);
            }
            return list;
        }

        private void DrawDocHeader()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField(_doc.ScriptKey, EditorStyles.boldLabel, GUILayout.Width(260f));
            GUILayout.Label("Clip=" + (_doc.Clip ?? "-") + "  时长=" + _doc.TotalTime.ToString("0.###") + "s  CD=" + _doc.CoolDown.ToString("0.###") + "s  事件=" + _doc.Events.Count);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("重新导入原始脚本"))
                ReloadFromRaw(true);
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_doc.Exstring))
                EditorGUILayout.LabelField("Exstring（扩展脚本标签，无引擎消费）: " + _doc.Exstring, EditorStyles.miniLabel);
        }

        // ============================================================
        //  时间轴
        // ============================================================

        private static readonly SkillTimelineTrack[] TrackOrder =
        {
            SkillTimelineTrack.Result,
            SkillTimelineTrack.Fx,
            SkillTimelineTrack.Audio,
            SkillTimelineTrack.Warning,
            SkillTimelineTrack.Ja,
            SkillTimelineTrack.Camera,
            SkillTimelineTrack.Other,
        };

        private void DrawTimeline()
        {
            float total = _doc.TotalTime > 0f ? _doc.TotalTime : 0.6f;
            float contentWidth = Mathf.Max(200f, total * _timeScale + 16f);
            float contentHeight = RulerHeight + TrackOrder.Length * RowHeight;

            // 播放控制
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(_playing ? "⏸ 暂停" : "▶ 播放", GUILayout.Width(70f)))
                SetPlaying(!_playing);
            if (GUILayout.Button("⏮ 回零", GUILayout.Width(60f))) ScrubTo(0f);
            _timeScale = EditorGUILayout.Slider("缩放", _timeScale, 60f, 800f);
            GUILayout.Label("播放头 " + _playhead.ToString("0.###") + "s", GUILayout.Width(110f));
            EditorGUILayout.EndHorizontal();

            Rect area = EditorGUILayout.GetControlRect(GUILayout.Height(contentHeight + 4f));
            GUI.Box(area, GUIContent.none, EditorStyles.textArea);
            Rect view = new Rect(area.x + 2f, area.y + 2f, area.width - 4f, area.height - 4f);
            Rect content = new Rect(0f, 0f, contentWidth, contentHeight);
            _timelineScroll = GUI.BeginScrollView(view, _timelineScroll, content, false, true);

            DrawRuler(content, total);
            DrawSegmentRow(content, total);
            for (int i = 0; i < TrackOrder.Length; i++)
                DrawTrackRow(content, TrackOrder[i], RulerHeight + i * RowHeight);
            DrawPlayhead(content, contentHeight);

            GUI.EndScrollView();
            HandleTimelineInput(view, content, total);
        }

        /// <summary>内容区左列留给轨道名，时间原点从 70px 起。</summary>
        private float TimeToX(float t)
        {
            return 70f + t * _timeScale;
        }

        private float XToTime(float x)
        {
            return Mathf.Max(0f, (x - 70f) / _timeScale);
        }

        private void DrawRuler(Rect content, float total)
        {
            Rect r = new Rect(0f, 0f, content.width, RulerHeight);
            EditorGUI.DrawRect(r, new Color(0f, 0f, 0f, 0.12f));
            // 刻度：按缩放自适应 0.1/0.25/0.5/1s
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

        private void DrawSegmentRow(Rect content, float total)
        {
            for (int i = 0; i < _doc.Segments.Count; i++)
            {
                SkillTimelineSegmentDoc seg = _doc.Segments[i];
                if (seg == null) continue;
                Rect r = new Rect(TimeToX(seg.Start), 0f, Mathf.Max(2f, (seg.End - seg.Start) * _timeScale), RulerHeight);
                // 起手/生效/收招三色阶
                float recovery = Mathf.Max(0f, seg.End - seg.WindUp - seg.Active);
                EditorGUI.DrawRect(new Rect(TimeToX(seg.WindUp + seg.Active), r.y,
                    recovery * _timeScale, r.height), new Color(SegmentColor.r, SegmentColor.g, SegmentColor.b, 0.30f));
                EditorGUI.DrawRect(new Rect(TimeToX(seg.WindUp), r.y, seg.Active * _timeScale, r.height),
                    new Color(SegmentColor.r, SegmentColor.g, SegmentColor.b, 0.60f));
                EditorGUI.DrawRect(new Rect(r.x, r.y, seg.WindUp * _timeScale, r.height),
                    new Color(SegmentColor.r, SegmentColor.g, SegmentColor.b, 0.42f));
                GUI.Label(new Rect(r.x + 4f, r.y, r.width - 8f, r.height),
                    seg.Command + "  起手 " + seg.WindUp.ToString("0.###") + "s", EditorStyles.miniLabel);
            }
        }

        private void DrawTrackRow(Rect content, SkillTimelineTrack track, float y)
        {
            Rect bg = new Rect(0f, y, content.width, RowHeight);
            EditorGUI.DrawRect(bg, new Color(1f, 1f, 1f, y % (RowHeight * 2f) < RowHeight ? 0.03f : 0.0f));
            // 轨道名（随滚动固定不便，直接画在内容区左侧，横滚时随内容走）
            GUI.Label(new Rect(4f, y + 2f, 62f, RowHeight), track.ToString(), EditorStyles.miniLabel);

            Color color = TrackColor(track);
            for (int i = 0; i < _doc.Events.Count; i++)
            {
                SkillTimelineEventDoc evt = _doc.Events[i];
                if (evt == null || evt.Track != track) continue;
                float w = evt.End > evt.At ? (evt.End - evt.At) * _timeScale : 8f;
                Rect r = new Rect(TimeToX(evt.At), y + 3f, Mathf.Max(6f, w), RowHeight - 6f);
                bool selected = evt.Id == _selectedEventId;
                Color c = evt.Enabled ? color : new Color(0.4f, 0.4f, 0.4f, 0.6f);
                EditorGUI.DrawRect(r, selected ? Color.Lerp(c, Color.white, 0.45f) : c);
                if (selected) EditorGUI.DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f),
                    new Color(1f, 1f, 1f, 0.8f));
                string label = evt.Label;
                if (!string.IsNullOrEmpty(evt.Key) && string.IsNullOrEmpty(label)) label = evt.Key;
                if (!string.IsNullOrEmpty(label) && r.width > 40f)
                    GUI.Label(new Rect(r.x + 2f, r.y, r.width - 4f, r.height), label, EditorStyles.miniLabel);
            }
        }

        private static Color TrackColor(SkillTimelineTrack track)
        {
            switch (track)
            {
                case SkillTimelineTrack.Result: return ResultColor;
                case SkillTimelineTrack.Fx: return FxColor;
                case SkillTimelineTrack.Audio: return AudioColor;
                case SkillTimelineTrack.Warning: return WarningColor;
                case SkillTimelineTrack.Ja: return JaColor;
                case SkillTimelineTrack.Camera: return CameraColor;
                default: return OtherColor;
            }
        }

        private void DrawPlayhead(Rect content, float height)
        {
            float x = TimeToX(_playhead);
            EditorGUI.DrawRect(new Rect(x - 1f, 0f, 2f, height), new Color(1f, 0.9f, 0.3f, 0.95f));
        }

        /// <summary>时间轴输入：标尺点击/拖动 = 移动播放头；事件块点击 = 选中，拖动 = 平移 At/End。</summary>
        private void HandleTimelineInput(Rect view, Rect content, float total)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && view.Contains(e.mousePosition)
                && e.mousePosition.y - view.y < content.height
                && e.mousePosition.x - view.x < content.width)
            {
                // 视图外坐标 → 滚动内容坐标
                Vector2 m = e.mousePosition - new Vector2(view.x, view.y) + _timelineScroll;
                if (m.y < RulerHeight)
                {
                    ScrubTo(Mathf.Min(XToTime(m.x), total));
                    e.Use();
                    return;
                }

                int hitId = HitTestEvent(m);
                _selectedEventId = hitId;
                if (hitId >= 0)
                {
                    SkillTimelineEventDoc evt = FindEvent(hitId);
                    if (evt != null)
                    {
                        _dragEventId = hitId;
                        _dragStartMouseX = m.x;
                        _dragStartAt = evt.At;
                        _dragStartEnd = evt.End;
                    }
                }
                e.Use();
                Repaint();
            }
            else if (e.type == EventType.MouseDrag && _dragEventId >= 0)
            {
                Vector2 m = e.mousePosition - new Vector2(view.x, view.y) + _timelineScroll;
                float deltaT = (m.x - _dragStartMouseX) / _timeScale;
                SkillTimelineEventDoc evt = FindEvent(_dragEventId);
                if (evt != null)
                {
                    evt.At = Mathf.Max(0f, _dragStartAt + deltaT);
                    if (_dragStartEnd > _dragStartAt) evt.End = Mathf.Max(0f, _dragStartEnd + deltaT);
                    _docDirty = true;
                    Repaint();
                }
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _dragEventId >= 0)
            {
                _dragEventId = -1;
                ValidateDoc();
                e.Use();
            }
        }

        private int HitTestEvent(Vector2 contentMouse)
        {
            for (int row = 0; row < TrackOrder.Length; row++)
            {
                float y = RulerHeight + row * RowHeight;
                if (contentMouse.y < y || contentMouse.y > y + RowHeight) continue;
                SkillTimelineTrack track = TrackOrder[row];
                int best = -1;
                float bestX = float.MaxValue;
                for (int i = 0; i < _doc.Events.Count; i++)
                {
                    SkillTimelineEventDoc evt = _doc.Events[i];
                    if (evt == null || evt.Track != track) continue;
                    float w = evt.End > evt.At ? (evt.End - evt.At) * _timeScale : 8f;
                    float x0 = TimeToX(evt.At);
                    if (contentMouse.x >= x0 && contentMouse.x <= x0 + Mathf.Max(6f, w) && x0 < bestX)
                    {
                        best = evt.Id;
                        bestX = x0;
                    }
                }
                return best;
            }
            return -1;
        }

        // ============================================================
        //  事件 Inspector
        // ============================================================

        private void DrawEventInspector()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            SkillTimelineEventDoc evt = FindEvent(_selectedEventId);
            if (evt == null)
            {
                EditorGUILayout.LabelField("选中轨道上的事件块进行编辑；拖动块可平移时刻。");
                DrawAddRemoveButtons(null);
                EditorGUILayout.EndVertical();
                return;
            }

            EditorGUILayout.LabelField("事件 [" + evt.Track + "#" + evt.Id + "]", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            float at = EditorGUILayout.FloatField("At (s)", evt.At);
            float end = EditorGUILayout.FloatField("End (s, 0=瞬时)", evt.End);
            string key = EditorGUILayout.TextField("引用键", evt.Key);
            string label = EditorGUILayout.TextField("标签", evt.Label);
            bool enabled = EditorGUILayout.Toggle("启用", evt.Enabled);
            if (EditorGUI.EndChangeCheck())
            {
                evt.At = Mathf.Max(0f, at);
                evt.End = end < 0f ? 0f : end;
                evt.Key = key;
                evt.Label = label;
                evt.Enabled = enabled;
                _docDirty = true;
                ValidateDoc();
            }
            DrawAddRemoveButtons(evt);
            EditorGUILayout.EndVertical();
        }

        private void DrawAddRemoveButtons(SkillTimelineEventDoc selected)
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Fx 事件"))
            {
                _doc.Events.Add(new SkillTimelineEventDoc
                {
                    Track = SkillTimelineTrack.Fx,
                    At = Mathf.Min(_playhead, EffectiveTotal()),
                    Key = "",
                    Label = "新特效",
                    Id = NextEventId(),
                });
                _selectedEventId = _doc.Events[_doc.Events.Count - 1].Id;
                _docDirty = true;
                ValidateDoc();
            }
            if (GUILayout.Button("+ 判定事件"))
            {
                _doc.Events.Add(new SkillTimelineEventDoc
                {
                    Track = SkillTimelineTrack.Result,
                    At = Mathf.Min(_playhead, EffectiveTotal()),
                    Label = "Result#新",
                    Id = NextEventId(),
                });
                _selectedEventId = _doc.Events[_doc.Events.Count - 1].Id;
                _docDirty = true;
                ValidateDoc();
            }
            GUI.enabled = selected != null;
            if (GUILayout.Button("删除选中") && selected != null)
            {
                _doc.Events.Remove(selected);
                _selectedEventId = -1;
                _docDirty = true;
                ValidateDoc();
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
        }

        // ============================================================
        //  预览（动画 + FX 联动）
        // ============================================================

        private void DrawPreviewPanel()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("联动预览（AnimationMode 采样 + FX 生成）", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            var picked = (GameObject)EditorGUILayout.ObjectField("预览模型", _previewPrefab, typeof(GameObject), false);
            if (picked != _previewPrefab)
            {
                _previewPrefab = picked;
                RebuildPreview();
            }
            GUI.enabled = _previewInstance != null;
            if (GUILayout.Button("清除预览", GUILayout.Width(70f))) { StopPreview(); _previewPrefab = null; }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            if (_previewPrefab == null)
            {
                EditorGUILayout.HelpBox("拖入带 Animation 组件的角色/怪物 prefab（如 Assets/Generated/OriginalRes 下的模型），播放时按技能 Clip 采样动画。", MessageType.Info);
            }
            if (!string.IsNullOrEmpty(_previewStatus))
                EditorGUILayout.LabelField(_previewStatus, EditorStyles.miniLabel);

            EditorGUILayout.EndVertical();
        }

        private void RebuildPreview()
        {
            StopPreview();
            _previewStatus = null;
            if (_previewPrefab == null) return;
            if (!AssetDatabase.Contains(_previewPrefab))
            {
                _previewStatus = "请选择 Project 中的 prefab 资产（不是场景实例）。";
                return;
            }

            _previewInstance = (GameObject)PrefabUtility.InstantiatePrefab(_previewPrefab);
            _previewInstance.hideFlags = HideFlags.DontSave;

            _previewClip = ResolveSkillClip();
            if (_previewClip == null)
            {
                _previewStatus = "未在预览模型上找到技能 Clip「" + _doc.Clip + "」（可确认模型是否为对应 rig）。仍可预览 FX 时序。";
                return;
            }

            // 复用 OriginalFxPreviewWindow 的采样配方：登记属性原始值后逐帧采样
            _inAnimMode = true;
            AnimationMode.StartAnimationMode();
            InitPropertyModifications(_previewInstance, _previewClip);
            SampleAnimation(_playhead);
            _previewStatus = "预览就绪：Clip=" + _previewClip.name + " 时长 " + _previewClip.length.ToString("0.###") + "s";
        }

        /// <summary>从预览模型的 Animation 组件按技能 Clip 名解析动画；失败再按名字精确搜索生成动画。</summary>
        private AnimationClip ResolveSkillClip()
        {
            string clipName = _doc != null ? _doc.Clip : null;
            if (string.IsNullOrEmpty(clipName)) return null;
            if (_previewInstance != null)
            {
                Animation anim = _previewInstance.GetComponent<Animation>();
                AnimationClip clip = anim != null ? anim.GetClip(clipName) : null;
                if (clip != null) return clip;
            }
            string[] guids = AssetDatabase.FindAssets(clipName + " t:AnimationClip");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (clip != null && clip.name == clipName) return clip;
            }
            return null;
        }

        private void Tick()
        {
            if (!_playing || _doc == null) return;
            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Min(0.1f, (float)(now - _lastTick));
            _lastTick = now;
            float prev = _playhead;
            _playhead += dt;
            float total = EffectiveTotal();
            if (_playhead >= total)
            {
                _playhead = total;
                _playing = false;
            }
            UpdatePreview(prev, _playhead);
            Repaint();
        }

        private float EffectiveTotal()
        {
            float total = _doc != null && _doc.TotalTime > 0f ? _doc.TotalTime : 0.6f;
            // 播放头至少走到最大事件时刻，保证尾部事件可预览
            for (int i = 0; i < _doc.Events.Count; i++)
            {
                SkillTimelineEventDoc evt = _doc.Events[i];
                if (evt == null || !evt.Enabled) continue;
                float t = evt.End > evt.At ? evt.End : evt.At;
                if (t > total) total = t;
            }
            return total;
        }

        /// <summary>推进预览：动画采样到播放头；跨过 Fx 事件 At 生成幽灵体、越过 End 销毁。</summary>
        private void UpdatePreview(float prev, float now)
        {
            if (_inAnimMode && _previewInstance != null && _previewClip != null)
                SampleAnimation(now);

            bool backwards = now < prev;
            if (backwards) ClearGhosts();

            for (int i = 0; i < _doc.Events.Count; i++)
            {
                SkillTimelineEventDoc evt = _doc.Events[i];
                if (evt == null || !evt.Enabled || evt.Track != SkillTimelineTrack.Fx) continue;
                if (!backwards && evt.At > prev && evt.At <= now) SpawnFxGhost(evt, now);
            }

            for (int i = _ghosts.Count - 1; i >= 0; i--)
            {
                if (now >= _ghosts[i].EndTime)
                {
                    DestroyImmediate(_ghosts[i].Go);
                    _ghosts.RemoveAt(i);
                }
            }
            SceneView.RepaintAll();
        }

        private void SpawnFxGhost(SkillTimelineEventDoc evt, float now)
        {
            string prefabName = SkillTimelineDocumentBuilder.LastSegment(evt.Key);
            string path = FxPrefabDir + "/" + prefabName + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                _previewStatus = "FX 缺失: " + evt.Key + "（" + path + "）";
                return;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.hideFlags = HideFlags.DontSave;
            Vector3 origin = _previewInstance != null
                ? _previewInstance.transform.position + Vector3.up * 1f
                : new Vector3(0f, 1f, 0f);
            go.transform.position = origin;
            float life = evt.End > evt.At ? evt.End - evt.At : 0.6f;
            _ghosts.Add(new FxGhost { EventId = evt.Id, Go = go, EndTime = now + life });
        }

        private void ClearGhosts()
        {
            for (int i = 0; i < _ghosts.Count; i++)
                if (_ghosts[i].Go != null) DestroyImmediate(_ghosts[i].Go);
            _ghosts.Clear();
        }

        private void SampleAnimation(float t)
        {
            if (!_inAnimMode || _previewInstance == null || _previewClip == null) return;
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(_previewInstance, _previewClip, t);
            AnimationMode.EndSampling();
        }

        private void StopPreview()
        {
            SetPlaying(false);
            ClearGhosts();
            if (_inAnimMode)
            {
                AnimationMode.StopAnimationMode();
                _inAnimMode = false;
            }
            if (_previewInstance != null)
            {
                DestroyImmediate(_previewInstance);
                _previewInstance = null;
            }
            _previewClip = null;
        }

        private void SetPlaying(bool playing)
        {
            if (playing == _playing) return;
            _playing = playing;
            if (playing)
            {
                if (_previewPrefab == null && _doc != null && _doc.Events.Count > 0)
                    _previewStatus = "未设置预览模型：仅推进播放头与 FX 时序（无动画采样）。";
                _lastTick = EditorApplication.timeSinceStartup;
            }
        }

        private void ScrubTo(float t)
        {
            _playhead = Mathf.Max(0f, t);
            SetPlaying(false);
            ClearGhosts();
            SampleAnimation(_playhead);
            Repaint();
        }

        /// <summary>登记材质等属性的原始值（缺少此步材质曲线不会被采样写入）。</summary>
        private static void InitPropertyModifications(GameObject go, AnimationClip clip)
        {
            var m = typeof(AnimationMode).GetMethod("InitializePropertyModificationForGameObject",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (m != null) m.Invoke(null, new object[] { go, clip });
        }

        // ============================================================
        //  加载 / 保存 / 校验
        // ============================================================

        private void LoadSkill(string key)
        {
            if (_doc != null && _docDirty && !EditorUtility.DisplayDialog("未保存修改",
                    "技能「" + _selectedKey + "」有未保存修改，切换将丢弃。继续？", "丢弃并切换", "取消"))
                return;

            StopPreview();
            _selectedEventId = -1;
            _selectedKey = key;

            string path = OverrideDir + "/" + key + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<SkillTimelineDocumentAsset>(path);
            if (asset != null && asset.Document != null)
            {
                _doc = asset.Document;
                _docDirty = false;
                _previewStatus = "已加载覆盖资产（编辑过的版本）。";
            }
            else
            {
                SkillDataLoader.Init();
                SkillDataLoader.XSkillData raw = SkillDataLoader.Load(key, applyOverrides: false);
                if (raw == null)
                {
                    _doc = null;
                    ShowNotification(new GUIContent("脚本加载失败: " + key));
                    ValidateDoc();
                    return;
                }
                _doc = SkillTimelineDocumentBuilder.FromRaw(raw, key);
                _docDirty = true;
                _previewStatus = "从原始脚本导入（尚未保存覆盖资产）。";
            }
            ValidateDoc();
            Repaint();
        }

        private void ReloadFromRaw(bool confirm)
        {
            if (confirm && !EditorUtility.DisplayDialog("重新导入",
                    "将从原始脚本重建时间轴，丢弃当前编辑（含已保存覆盖）。继续？", "重建", "取消"))
                return;
            SkillDataLoader.Init();
            SkillDataLoader.XSkillData raw = SkillDataLoader.Load(_selectedKey, applyOverrides: false);
            _doc = raw != null ? SkillTimelineDocumentBuilder.FromRaw(raw, _selectedKey) : null;
            _docDirty = true;
            _selectedEventId = -1;
            StopPreview();
            ValidateDoc();
            Repaint();
        }

        private void ValidateDoc()
        {
            _report = SkillTimelineValidator.Validate(_doc, KnownScriptKeys());
        }

        private HashSet<string> KnownScriptKeys()
        {
            if (_manifest == null)
                _manifest = AssetDatabase.LoadAssetAtPath<SkillContentAsset>(SkillContentImporter.AssetPath);
            if (_manifest == null || _manifest.Skills == null) return null;
            var keys = new HashSet<string>();
            for (int i = 0; i < _manifest.Skills.Count; i++)
            {
                SkillManifestEntry s = _manifest.Skills[i];
                if (s != null && !string.IsNullOrEmpty(s.ScriptKey)) keys.Add(s.ScriptKey);
            }
            return keys;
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

            if (!System.IO.Directory.Exists(OverrideDir)) System.IO.Directory.CreateDirectory(OverrideDir);
            string path = OverrideDir + "/" + _doc.ScriptKey + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<SkillTimelineDocumentAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<SkillTimelineDocumentAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.Document = _doc;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            _docDirty = false;
            Debug.Log("[SkillTimeline] 已保存覆盖资产: " + path + " events=" + _doc.Events.Count + " " + _report);
        }

        private SkillTimelineEventDoc FindEvent(int id)
        {
            if (_doc == null || id < 0) return null;
            for (int i = 0; i < _doc.Events.Count; i++)
            {
                SkillTimelineEventDoc e = _doc.Events[i];
                if (e != null && e.Id == id) return e;
            }
            return null;
        }

        private int NextEventId()
        {
            int max = 0;
            for (int i = 0; i < _doc.Events.Count; i++)
                if (_doc.Events[i] != null && _doc.Events[i].Id > max) max = _doc.Events[i].Id;
            return max + 1;
        }
    }
}
