using System.Collections.Generic;
using System.IO;
using NewFramework.Combat;
using NewFramework.Content;
using NewFramework.OriginalRes;
using NewFramework.Table;
using NewFramework.Table.Config;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// P7-3 Buff 编辑器：字段/叠层/状态位编辑 + 触发/光环参考校验 + 图标/FX 预览。
    ///
    /// 数据流（Strangler，运行时不动）：
    ///   bufflist.bytes → BuffTable/XBuffTableProvider（只读）→ BuffEditDocumentBuilder
    ///   → 编辑文档 → 保存为 Resources/Content/BuffEditOverrides/&lt;Id&gt;_&lt;Level&gt;.asset 覆盖资产。
    ///   不回写 bufflist.bytes；运行时接线（覆盖合并）留待后续阶段。
    ///
    /// 预览：
    ///   - 图标按运行时 XBattleFeedbackUI 的约定从 StreamingAssets/OriginalRes/textures_lib/&lt;Icon&gt;.png 加载；
    ///   - FX 按 NativeResProvider 的约定取 Assets/Generated/OriginalRes/FX/Prefabs/&lt;末段名&gt;.prefab，
    ///     实例化到场景原点并自动回收。
    ///
    /// 菜单：Tools/DN/Content/Buff Editor
    /// </summary>
    public sealed class BuffEditorWindow : EditorWindow
    {
        private const string OverrideDir = "Assets/Resources/Content/BuffEditOverrides";
        private const string FxPrefabDir = "Assets/Generated/OriginalRes/FX/Prefabs";
        /// <summary>FX 预览实例存活时长（秒）。</summary>
        private const float FxPreviewLife = 3f;

        private static readonly XBuffStateFlags[] StateFlagOrder =
        {
            XBuffStateFlags.Stun,
            XBuffStateFlags.Silence,
            XBuffStateFlags.Root,
            XBuffStateFlags.Disarm,
            XBuffStateFlags.Invincible,
            XBuffStateFlags.Unyielding,
            XBuffStateFlags.Taunt,
        };

        private BuffContentAsset _manifest;
        private string _search = string.Empty;
        private Vector2 _listScroll;
        private Vector2 _inspScroll;
        private string _loadError;

        private long _selectedKey;
        private BuffEditDocument _doc;
        private bool _docDirty;
        private ContentValidationReport _report;

        // Raw 表缓存（与 BuffContentImporter 同一解析链路）
        private XBuffTableProvider _provider;

        // 预览
        private readonly Dictionary<string, Texture2D> _iconCache = new Dictionary<string, Texture2D>();
        private GameObject _fxInstance;
        private double _fxSpawnTime;
        private string _previewStatus;

        // Inspector 折叠
        private bool _foldStates = true;
        private bool _foldModifiers = true;
        private bool _foldDots = true;
        private bool _foldTrigger;
        private bool _foldAura;
        private bool _foldDefense;

        [MenuItem("Tools/DN/Content/Buff Editor")]
        public static void Open()
        {
            var w = GetWindow<BuffEditorWindow>("Buff 编辑器");
            w.minSize = new Vector2(820f, 540f);
            w.Show();
        }

        private void OnEnable()
        {
            EditorApplication.update += Tick;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            StopFxPreview();
        }

        private void Tick()
        {
            if (_fxInstance != null && EditorApplication.timeSinceStartup - _fxSpawnTime > FxPreviewLife)
                StopFxPreview();
        }

        // ============================================================
        //  GUI
        // ============================================================

        private void OnGUI()
        {
            DrawToolbar();

            EditorGUILayout.BeginHorizontal();
            DrawBuffList();
            EditorGUILayout.BeginVertical();
            if (_doc == null)
            {
                EditorGUILayout.HelpBox("先从左侧 Buff 清单选择一个条目（BuffId + 等级）。", MessageType.Info);
                if (!string.IsNullOrEmpty(_loadError))
                    EditorGUILayout.HelpBox(_loadError, MessageType.Error);
            }
            else
            {
                DrawDocHeader();
                _inspScroll = EditorGUILayout.BeginScrollView(_inspScroll);
                DrawBasicFields();
                DrawStatesFoldout();
                DrawModifiersFoldout();
                DrawDotsFoldout();
                DrawTriggerFoldout();
                DrawAuraFoldout();
                DrawDefenseFoldout();
                DrawAssetPreviewFoldout();
                if (_report != null)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("校验报告", EditorStyles.boldLabel);
                    EditorGUILayout.HelpBox(_report.ToString(),
                        _report.HasErrors ? MessageType.Error : (_report.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info));
                }
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("刷新清单", EditorStyles.toolbarButton)) { _manifest = null; _provider = null; }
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

        private void DrawBuffList()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(230f));
            EditorGUILayout.LabelField("Buff 清单", EditorStyles.boldLabel);
            if (_manifest == null)
                _manifest = AssetDatabase.LoadAssetAtPath<BuffContentAsset>(BuffContentImporter.AssetPath);
            if (_manifest == null || _manifest.Buffs == null || _manifest.Buffs.Count == 0)
            {
                EditorGUILayout.HelpBox("清单未生成，请先执行 Tools/DN/Content/Import Buff Manifest。", MessageType.Warning);
                EditorGUILayout.EndVertical();
                return;
            }

            List<BuffManifestEntry> filtered = FilteredList();
            EditorGUILayout.LabelField("匹配 " + filtered.Count + " / " + _manifest.Buffs.Count);
            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            for (int i = 0; i < filtered.Count; i++)
            {
                BuffManifestEntry b = filtered[i];
                string title = b.Id + " Lv" + b.Level + (string.IsNullOrEmpty(b.Name) ? string.Empty : "  " + b.Name);
                var style = Key(b.Id, b.Level) == _selectedKey ? EditorStyles.boldLabel : EditorStyles.label;
                Rect r = EditorGUILayout.BeginHorizontal();
                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                    LoadBuff(b.Id, b.Level);
                GUILayout.Label(title, style);
                GUILayout.Label(b.Duration.ToString("0.#") + "s", EditorStyles.miniLabel, GUILayout.Width(44f));
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private List<BuffManifestEntry> FilteredList()
        {
            var list = new List<BuffManifestEntry>();
            bool empty = string.IsNullOrEmpty(_search);
            for (int i = 0; i < _manifest.Buffs.Count && list.Count < 400; i++)
            {
                BuffManifestEntry b = _manifest.Buffs[i];
                if (b == null) continue;
                if (!empty
                    && (b.Name == null || b.Name.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0)
                    && b.Id.ToString() != _search)
                    continue;
                list.Add(b);
            }
            return list;
        }

        private void DrawDocHeader()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Buff " + _doc.Id + "  Lv" + _doc.Level, EditorStyles.boldLabel, GUILayout.Width(160f));
            GUILayout.Label(_doc.Name + "  时长=" + _doc.Duration.ToString("0.###") + "s  层数=" + _doc.MaxStack
                + "  修正=" + _doc.Modifiers.Count + "  DoT=" + _doc.Dots.Count);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("重新导入原始表行"))
                ReloadFromRaw(true);
            EditorGUILayout.EndHorizontal();
        }

        // ============================================================
        //  字段编辑
        // ============================================================

        private void DrawBasicFields()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("基础 / 叠层", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.IntField("BuffId", _doc.Id);
            EditorGUILayout.IntField("等级", _doc.Level);
            EditorGUI.EndDisabledGroup();
            _doc.Name = EditorGUILayout.TextField("名称", _doc.Name);
            _doc.Duration = EditorGUILayout.FloatField("时长 (s)", _doc.Duration);
            _doc.MaxStack = EditorGUILayout.IntField("最大层数", _doc.MaxStack);
            _doc.StackRule = (XBuffStackRule)EditorGUILayout.EnumPopup("叠加规则", _doc.StackRule);
            _doc.IsDebuff = EditorGUILayout.Toggle("减益", _doc.IsDebuff);
            _doc.SubType = EditorGUILayout.IntField("子类型 (2=减益)", _doc.SubType);
            if (EditorGUI.EndChangeCheck())
            {
                _doc.Duration = Mathf.Max(0f, _doc.Duration);
                _doc.MaxStack = Mathf.Max(1, _doc.MaxStack);
                MarkDirty();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawStatesFoldout()
        {
            _foldStates = EditorGUILayout.Foldout(_foldStates, "控制状态位", true);
            if (!_foldStates) return;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUI.BeginChangeCheck();
            int flags = _doc.StateFlags;
            for (int i = 0; i < StateFlagOrder.Length; i++)
            {
                XBuffStateFlags flag = StateFlagOrder[i];
                bool on = (flags & (int)flag) != 0;
                on = EditorGUILayout.Toggle(flag.ToString(), on);
                if (on) flags |= (int)flag;
                else flags &= ~(int)flag;
            }
            if (EditorGUI.EndChangeCheck())
            {
                _doc.StateFlags = flags;
                MarkDirty();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawModifiersFoldout()
        {
            _foldModifiers = EditorGUILayout.Foldout(_foldModifiers, "属性修正 (" + _doc.Modifiers.Count + ")", true);
            if (!_foldModifiers) return;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            for (int i = _doc.Modifiers.Count - 1; i >= 0; i--)
            {
                EditorGUILayout.BeginHorizontal();
                XBuffModifier m = _doc.Modifiers[i];

                EditorGUI.BeginChangeCheck();
                AttributeType attribute = DrawAttributePopup("属性", m.Attribute);
                float value = EditorGUILayout.FloatField("数值", m.Value, GUILayout.Width(160f));
                bool percent = EditorGUILayout.Toggle("%", m.IsPercent, GUILayout.Width(60f));
                if (EditorGUI.EndChangeCheck())
                {
                    _doc.Modifiers[i] = new XBuffModifier(attribute, value, percent);
                    MarkDirty();
                }
                if (GUILayout.Button("×", GUILayout.Width(22f)))
                {
                    _doc.Modifiers.RemoveAt(i);
                    MarkDirty();
                }
                EditorGUILayout.EndHorizontal();
            }
            if (GUILayout.Button("+ 属性修正"))
            {
                _doc.Modifiers.Add(new XBuffModifier(AttributeType.PhysicalAttack, 0f, false));
                MarkDirty();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawDotsFoldout()
        {
            _foldDots = EditorGUILayout.Foldout(_foldDots, "持续伤害 (" + _doc.Dots.Count + ")", true);
            if (!_foldDots) return;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            for (int i = _doc.Dots.Count - 1; i >= 0; i--)
            {
                EditorGUILayout.BeginHorizontal();
                XBuffDot dot = _doc.Dots[i];
                EditorGUI.BeginChangeCheck();
                dot.Value = EditorGUILayout.FloatField("每跳伤害", dot.Value, GUILayout.Width(220f));
                dot.Interval = EditorGUILayout.FloatField("间隔", dot.Interval, GUILayout.Width(140f));
                dot.Ticks = EditorGUILayout.IntField("跳数(0=持续)", dot.Ticks, GUILayout.Width(140f));
                if (EditorGUI.EndChangeCheck())
                {
                    _doc.Dots[i] = dot;
                    MarkDirty();
                }
                if (GUILayout.Button("×", GUILayout.Width(22f)))
                {
                    _doc.Dots.RemoveAt(i);
                    MarkDirty();
                }
                EditorGUILayout.EndHorizontal();
            }
            if (GUILayout.Button("+ 持续伤害"))
            {
                _doc.Dots.Add(new XBuffDot { Value = 0f, Interval = 1f, Ticks = 0 });
                MarkDirty();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawTriggerFoldout()
        {
            _foldTrigger = EditorGUILayout.Foldout(_foldTrigger, "触发", true);
            if (!_foldTrigger) return;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUI.BeginChangeCheck();
            _doc.TriggerCondition = (int)(XBuffTriggerCondition)EditorGUILayout.EnumPopup(
                "触发条件", (XBuffTriggerCondition)_doc.TriggerCondition);
            _doc.TriggerRate = EditorGUILayout.Slider("触发概率", _doc.TriggerRate, 0f, 1f);
            _doc.TriggerCooldown = EditorGUILayout.FloatField("触发冷却 (s)", _doc.TriggerCooldown);
            _doc.TriggerMaxCount = EditorGUILayout.IntField("最大触发次数(0=不限)", _doc.TriggerMaxCount);
            _doc.TriggerBuffId = EditorGUILayout.IntField("触发目标 BuffId", _doc.TriggerBuffId);
            _doc.TriggerBuffLevel = EditorGUILayout.IntField("触发目标等级", _doc.TriggerBuffLevel);
            _doc.TriggerSkillId = EditorGUILayout.IntField("触发技能 Id", _doc.TriggerSkillId);
            if (EditorGUI.EndChangeCheck())
            {
                _doc.TriggerCooldown = Mathf.Max(0f, _doc.TriggerCooldown);
                _doc.TriggerMaxCount = Mathf.Max(0, _doc.TriggerMaxCount);
                MarkDirty();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawAuraFoldout()
        {
            _foldAura = EditorGUILayout.Foldout(_foldAura, "光环", true);
            if (!_foldAura) return;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUI.BeginChangeCheck();
            _doc.AuraBuffId = EditorGUILayout.IntField("光环 BuffId", _doc.AuraBuffId);
            _doc.AuraBuffLevel = EditorGUILayout.IntField("光环等级", _doc.AuraBuffLevel);
            _doc.AuraInterval = EditorGUILayout.FloatField("间隔 (s)", _doc.AuraInterval);
            _doc.AuraRange = EditorGUILayout.FloatField("范围 (m)", _doc.AuraRange);
            _doc.TargetType = EditorGUILayout.Popup("目标类型", _doc.TargetType, new[] { "自身", "同阵营", "敌对" });
            if (EditorGUI.EndChangeCheck())
            {
                _doc.AuraInterval = Mathf.Max(0f, _doc.AuraInterval);
                _doc.AuraRange = Mathf.Max(0f, _doc.AuraRange);
                MarkDirty();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawDefenseFoldout()
        {
            _foldDefense = EditorGUILayout.Foldout(_foldDefense, "防御 / 特殊", true);
            if (!_foldDefense) return;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUI.BeginChangeCheck();
            _doc.DamageReduce = EditorGUILayout.Slider("减伤", _doc.DamageReduce, 0f, 1f);
            _doc.DamageReflection = EditorGUILayout.Slider("伤害反射", _doc.DamageReflection, 0f, 1f);
            _doc.LifeSteal = EditorGUILayout.Slider("吸血", _doc.LifeSteal, 0f, 1f);
            _doc.ClearType = EditorGUILayout.IntField("驱散类型", _doc.ClearType);
            _doc.ReduceSkillCdSeconds = EditorGUILayout.FloatField("减 CD (s)", _doc.ReduceSkillCdSeconds);
            _doc.ReduceSkillCdId = EditorGUILayout.IntField("限定技能 Id (0=全部)", _doc.ReduceSkillCdId);
            if (EditorGUI.EndChangeCheck())
            {
                _doc.ReduceSkillCdSeconds = Mathf.Max(0f, _doc.ReduceSkillCdSeconds);
                MarkDirty();
            }
            EditorGUILayout.LabelField("附加驱散: " + JoinArray(_doc.ClearTypes), EditorStyles.miniLabel);
            EditorGUILayout.LabelField("标签: " + JoinArray(_doc.Tags), EditorStyles.miniLabel);
            EditorGUILayout.LabelField("触发参数: " + JoinArray(_doc.TriggerParams), EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }

        private static string JoinArray<T>(T[] array)
        {
            if (array == null || array.Length == 0) return "-";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < array.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(array[i]);
            }
            return sb.ToString();
        }

        /// <summary>属性枚举弹出（排除 None 与 Count 哨兵值）。</summary>
        private static AttributeType DrawAttributePopup(string label, AttributeType current)
        {
            var names = new List<string>();
            var values = new List<int>();
            int[] all = (int[])System.Enum.GetValues(typeof(AttributeType));
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] <= 0 || all[i] >= (int)AttributeType.Count) continue;
                values.Add(all[i]);
                names.Add(((AttributeType)all[i]).ToString());
            }
            return (AttributeType)EditorGUILayout.IntPopup(label, (int)current, names.ToArray(), values.ToArray());
        }

        // ============================================================
        //  图标 / FX 预览
        // ============================================================

        private void DrawAssetPreviewFoldout()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("图标 / 特效预览", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _doc.IconPath = EditorGUILayout.TextField("图标键 (textures_lib)", _doc.IconPath);
            _doc.FxPath = EditorGUILayout.TextField("特效路径", _doc.FxPath);
            if (EditorGUI.EndChangeCheck()) MarkDirty();

            EditorGUILayout.BeginHorizontal(GUILayout.Height(64f));
            Texture2D icon = LoadIcon(_doc.IconPath);
            if (icon != null)
            {
                GUILayout.Label(icon, GUILayout.Width(64f), GUILayout.Height(64f));
            }
            else
            {
                EditorGUILayout.HelpBox(
                    string.IsNullOrEmpty(_doc.IconPath) ? "未配置图标。" : "图标文件缺失：textures_lib/" + _doc.IconPath + ".png",
                    MessageType.None);
            }
            GUILayout.FlexibleSpace();
            if (_fxInstance == null)
            {
                GUI.enabled = !string.IsNullOrEmpty(_doc.FxPath);
                if (GUILayout.Button("预览 FX", GUILayout.Width(90f), GUILayout.Height(40f))) PreviewFx();
                GUI.enabled = true;
            }
            else if (GUILayout.Button("停止预览", GUILayout.Width(90f), GUILayout.Height(40f))) StopFxPreview();
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_previewStatus))
                EditorGUILayout.LabelField(_previewStatus, EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }

        /// <summary>按运行时 XBattleFeedbackUI.LoadBuffIcon 的约定加载贴图（textures_lib/&lt;key&gt;.png）。</summary>
        private Texture2D LoadIcon(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Texture2D cached;
            if (_iconCache.TryGetValue(key, out cached)) return cached;

            Texture2D tex = null;
            string path = Path.Combine(OriginalResLoader.Root, "textures_lib", key + ".png");
            if (File.Exists(path))
            {
                try
                {
                    tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    tex.LoadImage(File.ReadAllBytes(path));
                }
                catch (System.Exception e)
                {
                    tex = null;
                    _previewStatus = "图标加载失败: " + path + " (" + e.Message + ")";
                }
            }
            _iconCache[key] = tex;
            return tex;
        }

        /// <summary>按 NativeResProvider 的约定实例化 FX prefab（末段名），场景原点展示并自动回收。</summary>
        private void PreviewFx()
        {
            StopFxPreview();
            string prefabName = SkillTimelineDocumentBuilder.LastSegment(_doc.FxPath);
            string path = FxPrefabDir + "/" + prefabName + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                _previewStatus = "FX 缺失: " + _doc.FxPath + "（" + path + "）";
                return;
            }
            _fxInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            _fxInstance.hideFlags = HideFlags.DontSave;
            _fxInstance.transform.position = new Vector3(0f, 1f, 0f);
            _fxSpawnTime = EditorApplication.timeSinceStartup;
            _previewStatus = "FX 预览中: " + prefabName + "（" + FxPreviewLife + "s 后自动回收）";
            Selection.activeGameObject = _fxInstance;
            SceneView.RepaintAll();
        }

        private void StopFxPreview()
        {
            if (_fxInstance != null)
            {
                DestroyImmediate(_fxInstance);
                _fxInstance = null;
                SceneView.RepaintAll();
            }
        }

        // ============================================================
        //  加载 / 保存 / 校验
        // ============================================================

        private static long Key(int id, int level)
        {
            return ((long)id << 32) | (uint)System.Math.Max(0, level);
        }

        private void LoadBuff(int id, int level)
        {
            if (_doc != null && _docDirty && !EditorUtility.DisplayDialog("未保存修改",
                    "Buff「" + _doc.Id + "/" + _doc.Level + "」有未保存修改，切换将丢弃。继续？", "丢弃并切换", "取消"))
                return;

            StopFxPreview();
            _selectedKey = Key(id, level);

            string path = OverrideDir + "/" + id + "_" + level + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<BuffEditDocumentAsset>(path);
            if (asset != null && asset.Document != null)
            {
                _doc = asset.Document;
                _docDirty = false;
                _previewStatus = "已加载覆盖资产（编辑过的版本）。";
            }
            else
            {
                XBuffData raw = LoadRawBuff(id, level);
                if (raw == null)
                {
                    _doc = null;
                    ShowNotification(new GUIContent("表行加载失败: " + id + "/" + level));
                    ValidateDoc();
                    return;
                }
                _doc = BuffEditDocumentBuilder.FromRaw(raw, level);
                _docDirty = true;
                _previewStatus = "从原始表行导入（尚未保存覆盖资产）。";
            }
            ValidateDoc();
            Repaint();
        }

        private void ReloadFromRaw(bool confirm)
        {
            if (confirm && !EditorUtility.DisplayDialog("重新导入",
                    "将从原始表行重建文档，丢弃当前编辑（含已保存覆盖）。继续？", "重建", "取消"))
                return;
            XBuffData raw = LoadRawBuff(_doc.Id, _doc.Level);
            _doc = raw != null ? BuffEditDocumentBuilder.FromRaw(raw, _doc.Level) : null;
            _docDirty = true;
            StopFxPreview();
            ValidateDoc();
            Repaint();
        }

        /// <summary>与 BuffContentImporter 同一解析链路读取原始表行（只读，不回写）。</summary>
        private XBuffData LoadRawBuff(int id, int level)
        {
            if (_provider == null)
            {
                var table = new BuffTable();
                int rows;
                string error;
                if (!OriginalTableLoader.TryLoad(BuffContentImporter.TableName, table, out rows, out error))
                {
                    _loadError = "[Buff 编辑器] 表加载失败: " + error;
                    return null;
                }
                _provider = new XBuffTableProvider();
                _provider.Load(table);
            }
            return _provider.Create(id, level, applyOverrides: false);
        }

        private void MarkDirty()
        {
            _docDirty = true;
            ValidateDoc();
            Repaint();
        }

        private HashSet<int> KnownBuffIds()
        {
            if (_manifest == null)
                _manifest = AssetDatabase.LoadAssetAtPath<BuffContentAsset>(BuffContentImporter.AssetPath);
            if (_manifest == null || _manifest.Buffs == null) return null;
            var ids = new HashSet<int>();
            for (int i = 0; i < _manifest.Buffs.Count; i++)
            {
                BuffManifestEntry b = _manifest.Buffs[i];
                if (b != null) ids.Add(b.Id);
            }
            return ids;
        }

        private void ValidateDoc()
        {
            _report = BuffEditValidator.Validate(_doc, KnownBuffIds());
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
            string path = OverrideDir + "/" + _doc.Id + "_" + _doc.Level + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<BuffEditDocumentAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<BuffEditDocumentAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.Document = _doc;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            _docDirty = false;
            Debug.Log("[BuffEditor] 已保存覆盖资产: " + path + " " + _report);
        }
    }
}
