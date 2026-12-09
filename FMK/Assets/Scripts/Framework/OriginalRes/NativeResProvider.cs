using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P10-4/P10-5 原生资源接线（可选，默认关闭）。
    ///
    /// 背景：P10-1/2/3 已把 .omodel/.oanim/.ofx 转成 Unity 原生资产（Assets/Generated/OriginalRes）。
    /// 本类在表现层提供一个可选开关：开启后战斗优先实例化原生 prefab 与原生骨骼动画
    /// （Animator + AnimationClip），失败或关闭时自动回退到运行时 JSON 链
    /// （OriginalResLoader / OriginalAnimPlayer / OriginalFxPlayer），保证运行时链零改动。
    ///
    /// 加载来源：
    ///   - 编辑器（含 Play）：AssetDatabase 直接读 Assets/Generated；
    ///   - 打包运行时：Resources.Load&lt;NativeResManifest&gt;("NativeResManifest") 取引用
    ///     （见 Tools/OriginalRes/Build Native Res Manifest）。
    /// </summary>
    public static class NativeResProvider
    {
        private const string PrefKey = "OriginalRes.Native.Enabled";
        private const string ModelRoot = "Assets/Generated/OriginalRes";
        private const string FxRoot = "Assets/Generated/OriginalRes/FX/Prefabs";
        private const string ManifestPath = "Assets/Resources/NativeResManifest.asset";
        private const string ManifestResource = "NativeResManifest";

        /// <summary>是否启用原生资源接线（PlayerPrefs 持久化，默认关闭）。改变后需重进战斗生效。</summary>
        public static bool Enabled
        {
            get { return PlayerPrefs.GetInt(PrefKey, 0) == 1; }
            set { PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        // ============================================================
        //  模型 / FX
        // ============================================================

        public static GameObject TryBuildModel(string modelName, Transform parent)
        {
            if (!Enabled || string.IsNullOrEmpty(modelName)) return null;
#if UNITY_EDITOR
            if (TryBuildEditorModel(modelName, parent, out var inst)) return inst;
            return null;
#else
            BuildManifestIndex();
            if (_modelMap.TryGetValue(modelName, out var prefab) && prefab != null)
            {
                var inst = Object.Instantiate(prefab, parent, false);
                inst.name = prefab.name;
                return inst;
            }
            return null;
#endif
        }

        public static GameObject TryBuildFx(string fxKey)
        {
            if (!Enabled || string.IsNullOrEmpty(fxKey)) return null;
#if UNITY_EDITOR
            string path = FxRoot + "/" + fxKey + ".prefab";
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) return null;
            var inst = Object.Instantiate(prefab);
            inst.name = prefab.name;
            return inst;
#else
            BuildManifestIndex();
            if (_fxMap.TryGetValue(fxKey, out var prefab) && prefab != null)
            {
                var inst = Object.Instantiate(prefab);
                inst.name = prefab.name;
                return inst;
            }
            return null;
#endif
        }

        public static bool ModelExists(string modelName)
        {
            if (string.IsNullOrEmpty(modelName)) return false;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                ModelRoot + "/" + modelName + "/" + modelName + ".prefab") != null;
#else
            BuildManifestIndex();
            return _modelMap.ContainsKey(modelName);
#endif
        }

        public static bool FxExists(string fxKey)
        {
            if (string.IsNullOrEmpty(fxKey)) return false;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(FxRoot + "/" + fxKey + ".prefab") != null;
#else
            BuildManifestIndex();
            return _fxMap.ContainsKey(fxKey);
#endif
        }

        // ============================================================
        //  P10-5 原生骨骼动画
        // ============================================================

        /// <summary>
        /// 为已实例化的模型挂载原生 Animator + <see cref="NativeClipAnimPlayer"/>。
        /// 关闭 / 无控制器时返回 null（上层回退 JSON 链）。
        /// </summary>
        public static IXClipAnimPlayer CreateClipPlayer(string modelName, GameObject root)
        {
            if (!Enabled || root == null) return null;
            RuntimeAnimatorController ctrl = GetController(modelName);
            if (ctrl == null) return null;

            var anim = root.GetComponent<Animator>();
            if (anim == null) anim = root.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var player = root.GetComponent<NativeClipAnimPlayer>();
            if (player == null) player = root.AddComponent<NativeClipAnimPlayer>();
            player.Animator = anim;
            player.BuildIndex();
            return player;
        }

        /// <summary>模型对应的原生控制器（玩家=共享控制器；敌人=自身或同 rig 代表）。</summary>
        public static RuntimeAnimatorController GetController(string modelName)
        {
            if (string.IsNullOrEmpty(modelName)) return null;
#if UNITY_EDITOR
            RuntimeAnimatorController cached;
            if (_ctrlCache.TryGetValue(modelName, out cached)) return cached;
            var resolved = ResolveEditorController(modelName);
            _ctrlCache[modelName] = resolved;
            return resolved;
#else
            BuildManifestIndex();
            RuntimeAnimatorController ctrl;
            return _ctrlMap.TryGetValue(modelName, out ctrl) ? ctrl : null;
#endif
        }

#if UNITY_EDITOR
        private static readonly Dictionary<string, RuntimeAnimatorController> _ctrlCache =
            new Dictionary<string, RuntimeAnimatorController>();
        private static readonly Dictionary<string, HashSet<string>> _tosPathCache =
            new Dictionary<string, HashSet<string>>();

        private static bool TryBuildEditorModel(string modelName, Transform parent, out GameObject inst)
        {
            inst = null;
            string path = ModelRoot + "/" + modelName + "/" + modelName + ".prefab";
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) return false;
            inst = Object.Instantiate(prefab, parent, false);
            inst.name = prefab.name;
            return true;
        }

        /// <summary>
        /// 编辑器控制器解析：
        ///   1) 自身 &lt;模型&gt;/&lt;模型&gt;.controller（玩家各职业技能/状态 clip 路径不同，必须用自身）；
        ///   2) 同 rig 家族：按 TOS 骨骼路径集合命中率挑代表控制器（goblin 变体→black 等）。
        /// </summary>
        private static RuntimeAnimatorController ResolveEditorController(string modelName)
        {
            var own = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                ModelRoot + "/" + modelName + "/" + modelName + ".controller");
            if (own != null) return own;

            var target = GetTosPaths(modelName);
            if (target == null || target.Count == 0) return null;

            string bestModel = null;
            float bestScore = 0f;
            if (Directory.Exists(ModelRoot))
            {
                foreach (string d in Directory.GetDirectories(ModelRoot))
                {
                    string m = Path.GetFileName(d);
                    if (m == "FX" || m.StartsWith("_")) continue;
                    if (!File.Exists(ModelRoot + "/" + m + "/" + m + ".controller")) continue;
                    var set = GetTosPaths(m);
                    if (set == null || set.Count == 0) continue;
                    int inter = 0;
                    foreach (string p in target) if (set.Contains(p)) inter++;
                    float score = (float)inter / target.Count;
                    if (score > bestScore + 1e-4f
                        || (Mathf.Abs(score - bestScore) <= 1e-4f && bestModel != null
                            && string.CompareOrdinal(m, bestModel) < 0))
                    {
                        bestScore = score;
                        bestModel = m;
                    }
                }
            }
            if (bestModel == null || bestScore < 0.5f) return null;
            return UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                ModelRoot + "/" + bestModel + "/" + bestModel + ".controller");
        }

        private static HashSet<string> GetTosPaths(string modelName)
        {
            HashSet<string> cached;
            if (_tosPathCache.TryGetValue(modelName, out cached)) return cached;
            HashSet<string> set = null;
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                ModelRoot + "/" + modelName + "/" + modelName + ".prefab");
            if (prefab != null)
            {
                set = new HashSet<string>();
                var tags = prefab.GetComponentsInChildren<OriginalBonePath>(true);
                for (int i = 0; i < tags.Length; i++) set.Add(tags[i].Path ?? "");
            }
            _tosPathCache[modelName] = set;
            return set;
        }

        /// <summary>Generated 下全部模型名（供 manifest 构建）。</summary>
        public static string[] ListGeneratedModels()
        {
            var list = new List<string>();
            if (!Directory.Exists(ModelRoot)) return list.ToArray();
            foreach (string d in Directory.GetDirectories(ModelRoot))
            {
                string m = Path.GetFileName(d);
                if (m == "FX" || m.StartsWith("_")) continue;
                if (File.Exists(ModelRoot + "/" + m + "/" + m + ".prefab")) list.Add(m);
            }
            list.Sort(System.StringComparer.Ordinal);
            return list.ToArray();
        }

        /// <summary>Generated FX 下全部 FX key（供 manifest 构建）。</summary>
        public static string[] ListGeneratedFx()
        {
            var list = new List<string>();
            if (!Directory.Exists(FxRoot)) return list.ToArray();
            foreach (string f in Directory.GetFiles(FxRoot, "*.prefab"))
                list.Add(Path.GetFileNameWithoutExtension(f));
            list.Sort(System.StringComparer.Ordinal);
            return list.ToArray();
        }
#endif

        // ============================================================
        //  运行时 manifest 索引（非编辑器）
        // ============================================================

        private static NativeResManifest _manifest;
        private static bool _manifestLoaded;
        private static Dictionary<string, GameObject> _modelMap;
        private static Dictionary<string, GameObject> _fxMap;
        private static Dictionary<string, RuntimeAnimatorController> _ctrlMap;

        private static NativeResManifest EnsureManifest()
        {
            if (_manifestLoaded) return _manifest;
            _manifestLoaded = true;
            _manifest = Resources.Load<NativeResManifest>(ManifestResource);
            return _manifest;
        }

        private static void BuildManifestIndex()
        {
            if (_modelMap != null) return;
            _modelMap = new Dictionary<string, GameObject>();
            _fxMap = new Dictionary<string, GameObject>();
            _ctrlMap = new Dictionary<string, RuntimeAnimatorController>();
            var m = EnsureManifest();
            if (m == null) return;
            if (m.Models != null)
            {
                for (int i = 0; i < m.Models.Length; i++)
                {
                    var e = m.Models[i];
                    if (e == null || string.IsNullOrEmpty(e.Key)) continue;
                    _modelMap[e.Key] = e.Prefab;
                    _ctrlMap[e.Key] = e.Controller;
                }
            }
            if (m.Fx != null)
            {
                for (int i = 0; i < m.Fx.Length; i++)
                {
                    var e = m.Fx[i];
                    if (e == null || string.IsNullOrEmpty(e.Key)) continue;
                    _fxMap[e.Key] = e.Prefab;
                }
            }
        }

        // ============================================================
        //  编辑器菜单
        // ============================================================

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/OriginalRes/Toggle Native Res In Battle")]
        private static void ToggleMenu()
        {
            bool v = !Enabled;
            Enabled = v;
            UnityEditor.EditorUtility.DisplayDialog("原生资源接线",
                v ? "已开启：重进战斗后模型/FX/骨骼动画使用原生资产（失败自动回退 JSON）。"
                  : "已关闭：使用运行时 JSON 链。", "OK");
        }

        /// <summary>P10-5：扫描 Generated 生成进包用 Resources/NativeResManifest.asset（引用模型/FX/控制器）。</summary>
        [UnityEditor.MenuItem("Tools/OriginalRes/Build Native Res Manifest")]
        private static void BuildManifestMenu()
        {
            var manifest = ScriptableObject.CreateInstance<NativeResManifest>();

            string[] models = ListGeneratedModels();
            var modelEntries = new List<NativeResManifest.ModelEntry>(models.Length);
            for (int i = 0; i < models.Length; i++)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    ModelRoot + "/" + models[i] + "/" + models[i] + ".prefab");
                if (prefab == null) continue;
                modelEntries.Add(new NativeResManifest.ModelEntry
                {
                    Key = models[i],
                    Prefab = prefab,
                    Controller = GetController(models[i]),
                });
            }
            manifest.Models = modelEntries.ToArray();

            string[] fxKeys = ListGeneratedFx();
            var fxEntries = new List<NativeResManifest.FxEntry>(fxKeys.Length);
            for (int i = 0; i < fxKeys.Length; i++)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    FxRoot + "/" + fxKeys[i] + ".prefab");
                if (prefab == null) continue;
                fxEntries.Add(new NativeResManifest.FxEntry { Key = fxKeys[i], Prefab = prefab });
            }
            manifest.Fx = fxEntries.ToArray();

            if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/Resources"))
                UnityEditor.AssetDatabase.CreateFolder("Assets", "Resources");
            UnityEditor.AssetDatabase.DeleteAsset(ManifestPath);
            UnityEditor.AssetDatabase.CreateAsset(manifest, ManifestPath);
            UnityEditor.EditorUtility.SetDirty(manifest);
            UnityEditor.AssetDatabase.SaveAssets();
            UnityEditor.AssetDatabase.Refresh();

            int withCtrl = 0;
            foreach (var e in manifest.Models) if (e.Controller != null) withCtrl++;
            Debug.Log("[NativeRes] manifest 生成完成 models=" + manifest.Models.Length
                      + "（含控制器 " + withCtrl + "） fx=" + manifest.Fx.Length
                      + " → " + ManifestPath);
        }
#endif
    }
}
