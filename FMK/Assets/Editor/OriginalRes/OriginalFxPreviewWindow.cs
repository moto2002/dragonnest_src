using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools.OriginalRes
{
    /// <summary>
    /// P10-3 编辑器预览：在编辑模式（不进 Play）下播放 FX prefab 的材质动画。
    ///
    /// 关键：Early 版本用 AnimationMode.SampleAnimationClip 采样材质曲线不生效，
    /// 因为缺少 Animation 窗口内部会调用的
    /// AnimationMode.InitializePropertyModificationForGameObject(go, clip)。
    /// 它负责登记材质的原始值/驱动，缺少它时材质属性不会被采样写入。
    /// 本窗口按「StartAnimationMode → InitializePropertyModification → 逐帧 Sample」的正确配方预览。
    ///
    /// 菜单：Tools/OriginalRes/FX Preview Window
    /// 选中的 prefab（需带 Animation 组件 + clip）即可在 Scene 视图看到贴图滚动/透明度变化。
    /// </summary>
    public sealed class OriginalFxPreviewWindow : EditorWindow
    {
        private const string MenuPath = "Tools/OriginalRes/FX Preview Window";

        private GameObject _prefab;
        private GameObject _instance;
        private AnimationClip _clip;
        private float _time;
        private bool _playing = true;
        private bool _inAnimationMode;
        private double _lastTick;

        [MenuItem(MenuPath)]
        public static void Open()
        {
            var w = GetWindow<OriginalFxPreviewWindow>("FX Preview");
            w.minSize = new Vector2(320f, 140f);
            // 打开时自动带上当前选中的 prefab / 场景实例对应的 prefab
            var selected = Selection.activeObject as GameObject;
            if (selected != null)
            {
                var path = AssetDatabase.GetAssetPath(selected);
                var pf = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (pf != null) { w._prefab = pf; w.Rebuild(); }
            }
            w.Show();
        }

        private void OnEnable()
        {
            EditorApplication.update += Tick;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            Stop();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(4f);
            var picked = (GameObject)EditorGUILayout.ObjectField("FX Prefab", _prefab, typeof(GameObject), false);
            if (picked != _prefab) { _prefab = picked; Rebuild(); }

            bool hasClip = _clip != null;
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = hasClip;
            if (GUILayout.Button(_playing ? "Pause" : "Play")) _playing = !_playing;
            if (GUILayout.Button("Restart")) { _time = 0f; _playing = true; Sample(_time); }
            if (GUILayout.Button("Stop")) Stop();
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            if (hasClip)
            {
                float len = Mathf.Max(0.01f, _clip.length);
                float nt = EditorGUILayout.Slider("Time", _time, 0f, len);
                if (!Mathf.Approximately(nt, _time))
                {
                    _time = nt;
                    _playing = false;
                    Sample(_time);
                }
                EditorGUILayout.LabelField("Clip", _clip.name);
                EditorGUILayout.LabelField("时长", _clip.length.ToString("0.000") + "s / wrap=" + _clip.wrapMode);
            }
            else if (_prefab != null)
            {
                EditorGUILayout.HelpBox("该 prefab 没有 Animation 组件或 clip，无法预览。", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox("拖入 FX prefab 或选中 Project 里的 prefab 打开本窗口。", MessageType.Info);
            }
        }

        private void Tick()
        {
            if (!_inAnimationMode || _instance == null || _clip == null) return;

            double now = EditorApplication.timeSinceStartup;
            float dt = (float)(now - _lastTick);
            _lastTick = now;

            if (_playing)
            {
                _time += dt;
                if (_clip.wrapMode == WrapMode.Loop)
                {
                    if (_time > _clip.length && _clip.length > 0f) _time %= _clip.length;
                }
                else if (_time > _clip.length)
                {
                    _time = _clip.length;
                    _playing = false;
                }
                Sample(_time);
                Repaint();
            }
        }

        /// <summary>按当前 prefab 重建预览实例并进入 AnimationMode。</summary>
        private void Rebuild()
        {
            Stop();
            _clip = null;
            if (_prefab == null) return;
            if (!AssetDatabase.Contains(_prefab))
            {
                Debug.LogWarning("[FxPreview] 请选择 Project 中的 prefab 资产（不是场景实例）。");
                return;
            }

            _instance = (GameObject)PrefabUtility.InstantiatePrefab(_prefab);
            _instance.hideFlags = HideFlags.DontSave;
            var anim = _instance.GetComponent<Animation>();
            _clip = anim != null ? anim.clip : null;
            if (_clip == null)
            {
                DestroyImmediate(_instance);
                _instance = null;
                return;
            }

            _inAnimationMode = true;
            AnimationMode.StartAnimationMode();
            InitPropertyModifications(_instance, _clip);
            _time = 0f;
            _playing = true;
            _lastTick = EditorApplication.timeSinceStartup;
            Sample(0f);
        }

        private void Sample(float t)
        {
            if (!_inAnimationMode || _instance == null || _clip == null) return;
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(_instance, _clip, t);
            AnimationMode.EndSampling();
            SceneView.RepaintAll();
        }

        private void Stop()
        {
            if (_inAnimationMode)
            {
                AnimationMode.StopAnimationMode();
                _inAnimationMode = false;
            }
            if (_instance != null)
            {
                DestroyImmediate(_instance);
                _instance = null;
            }
            _clip = null;
        }

        /// <summary>
        /// 登记材质等属性的原始值。缺少此步时材质曲线不会被采样写入（Animation 窗口内部会调用）。
        /// </summary>
        private static void InitPropertyModifications(GameObject go, AnimationClip clip)
        {
            var t = typeof(AnimationMode);
            var m = t.GetMethod("InitializePropertyModificationForGameObject",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (m != null) m.Invoke(null, new object[] { go, clip });
            else Debug.LogWarning("[FxPreview] 未找到 InitializePropertyModificationForGameObject，材质预览可能不生效。");
        }
    }
}
