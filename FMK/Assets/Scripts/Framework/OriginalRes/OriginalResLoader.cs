using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// 原版（Unity 4.7 APK）资源重建加载器。
    ///
    /// 背景：APK 的资源是 Unity 4.7 的 UnityRaw bundle / 序列化文件，Unity 2022 的
    /// AssetBundle.LoadFromFile 直接返回 null（已实测）。因此由
    /// tools/extract_original_assets.py 在离线阶段导出为：
    ///   StreamingAssets/OriginalRes/models/&lt;name&gt;.omodel.json   骨骼 + 网格 + 贴图引用
    ///   StreamingAssets/OriginalRes/textures/&lt;name&gt;.png         贴图
    /// 运行期在本类中用 UnityEngine.Mesh / SkinnedMeshRenderer 重建。
    ///
    /// 对应原版：XResourceLoaderMgr + XEntityPresentation 的模型加载链路（精简版）。
    /// 找不到资源时返回 null，由上层保留程序化降级（P9-4.11）。
    /// </summary>
    public static class OriginalResLoader
    {
        public const string ModelFolder = "models";
        public const string TextureFolder = "textures";
        public const string AnimFolder = "anims";
        public const string FxFolder = "fx";
        public const string CurveFolder = "curves";
        public const string ModelIndexFile = "index";

        private static readonly Dictionary<string, OModel> _modelCache =
            new Dictionary<string, OModel>(StringComparer.OrdinalIgnoreCase);
        private static OModelIndex _indexCache;
        private static readonly Dictionary<string, Texture2D> _textureCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, OAnim> _animCache =
            new Dictionary<string, OAnim>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, OFx> _fxCache =
            new Dictionary<string, OFx>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, OCurve> _curveCache =
            new Dictionary<string, OCurve>(StringComparer.OrdinalIgnoreCase);

        public static string Root => Path.Combine(Application.streamingAssetsPath, "OriginalRes");

        public static bool ModelExists(string name)
        {
            return File.Exists(ModelPath(name));
        }

        public static string ModelIndexPath()
        {
            return Path.Combine(Root, ModelFolder, ModelIndexFile + ".json");
        }

        /// <summary>
        /// 加载离线生成的模型清单（models/index.json，P9-4.17 批量导出索引）。
        /// 缺失或解析失败返回 null。
        /// </summary>
        public static OModelIndex LoadModelIndex()
        {
            if (_indexCache != null) return _indexCache;
            string path = ModelIndexPath();
            if (!File.Exists(path))
            {
                Debug.LogWarning("[OriginalRes] 模型索引缺失: " + path);
                return null;
            }
            try
            {
                var index = JsonUtility.FromJson<OModelIndex>(File.ReadAllText(path));
                if (index != null && (index.models == null || index.models.Length == 0)) index = null;
                _indexCache = index;
                return index;
            }
            catch (Exception e)
            {
                Debug.LogError("[OriginalRes] 解析模型索引失败: " + e.Message);
                return null;
            }
        }

        /// <summary>索引内的全部模型名（无索引返回空数组）。</summary>
        public static string[] ListModelNames()
        {
            var index = LoadModelIndex();
            if (index == null || index.models == null) return new string[0];
            var names = new string[index.models.Length];
            for (int i = 0; i < index.models.Length; i++) names[i] = index.models[i].name;
            return names;
        }

        public static string ModelPath(string name)
        {
            return Path.Combine(Root, ModelFolder, name + ".omodel.json");
        }

        public static string AnimPath(string name)
        {
            return Path.Combine(Root, AnimFolder, name + ".oanim.json");
        }

        public static bool AnimExists(string name)
        {
            return !string.IsNullOrEmpty(name) && File.Exists(AnimPath(name));
        }

        public static string FxPath(string name)
        {
            return Path.Combine(Root, FxFolder, name + ".ofx.json");
        }

        public static bool FxExists(string name)
        {
            return !string.IsNullOrEmpty(name) && File.Exists(FxPath(name));
        }

        public static string CurvePath(string name)
        {
            return Path.Combine(Root, CurveFolder, name + ".ocurve.json");
        }

        public static bool CurveExists(string name)
        {
            return !string.IsNullOrEmpty(name) && File.Exists(CurvePath(name));
        }

        /// <summary>曲线名 → 末段名（原版脚本里是 "Curve/Rig/Name"，导出文件名只用 Name）。</summary>
        public static string CurveKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int i = path.LastIndexOf('/');
            return i >= 0 ? path.Substring(i + 1) : path;
        }

        /// <summary>加载离线导出的技能曲线（.ocurve.json）。失败返回 null。</summary>
        public static OCurve LoadCurve(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string key = CurveKey(name);
            if (_curveCache.TryGetValue(key, out var cached)) return cached;
            string path = CurvePath(key);
            if (!File.Exists(path))
            {
                _curveCache[key] = null;
                return null;
            }
            try
            {
                var curve = JsonUtility.FromJson<OCurve>(File.ReadAllText(path));
                if (curve != null && (curve.keys == null || curve.keys.Length < 8)) curve = null;
                _curveCache[key] = curve;
                return curve;
            }
            catch (Exception e)
            {
                Debug.LogError("[OriginalRes] 解析曲线失败 " + key + ": " + e.Message);
                _curveCache[key] = null;
                return null;
            }
        }

        /// <summary>加载离线导出的特效（.ofx.json）。失败返回 null。</summary>
        public static OFx LoadFx(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (_fxCache.TryGetValue(name, out var cached)) return cached;
            string path = FxPath(name);
            if (!File.Exists(path))
            {
                Debug.LogWarning("[OriginalRes] 特效缺失: " + path);
                _fxCache[name] = null;
                return null;
            }
            try
            {
                var fx = JsonUtility.FromJson<OFx>(File.ReadAllText(path));
                if (fx != null && fx.nodes == null) fx = null;
                _fxCache[name] = fx;
                return fx;
            }
            catch (Exception e)
            {
                Debug.LogError("[OriginalRes] 解析特效失败 " + name + ": " + e.Message);
                _fxCache[name] = null;
                return null;
            }
        }

        /// <summary>
        /// 真版 FX 模板懒注册（FxService）：离线导出命中且**有表现**（有材质节点或动画轨道）
        /// 才 Build + RegisterTemplate（幂等）。空壳真版（引用子 prefab 未打包）返回 false，
        /// 由调用方决定是否降级，避免播空覆盖原有表现。
        /// </summary>
        public static bool EnsureFxTemplate(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (NewFramework.Effect.FxService.singleton.HasTemplate(key)) return true;
            // key 可能是原版完整路径（Effects/FX_Particle/.../Name）或裸名；
            // ofx 导出文件只按末段命名，注册仍用原 key（与 FxService.Play 查询一致）
            string file = FxFileKey(key);
            if (!FxExists(file)) return false;
            OFx data = LoadFx(file);
            if (data != null && FxHasNoPresentation(data)) return false;
            GameObject prefab = NativeResProvider.TryBuildFx(file);
            if (prefab == null) prefab = OriginalFxPlayer.Build(file);
            if (prefab == null) return false;
            prefab.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(prefab);
            NewFramework.Effect.FxService.singleton.RegisterTemplate(key, prefab);
            return true;
        }

        /// <summary>原版 FX 路径 → ofx 导出文件名（末段）。"Effects/FX_Particle/NPC/x/Name" → "Name"。</summary>
        public static string FxFileKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return key;
            int i = key.LastIndexOf('/');
            return i >= 0 ? key.Substring(i + 1) : key;
        }

        /// <summary>空壳判定：全节点无材质（tex 为空）且无动画轨道。</summary>
        public static bool FxHasNoPresentation(OFx fx)
        {
            if (fx == null || fx.nodes == null || fx.nodes.Length == 0) return true;
            bool hasMat = false;
            foreach (var n in fx.nodes)
                // JsonUtility 把 null mat 反序列化为空对象 → 用 tex 判真材质
                if (n != null && n.mat != null && !string.IsNullOrEmpty(n.mat.tex)) hasMat = true;
            bool hasAnim = fx.anim != null && fx.anim.tracks != null && fx.anim.tracks.Length > 0;
            return !hasMat && !hasAnim;
        }

        /// <summary>加载离线导出的动画 clip（.oanim.json）。失败返回 null。
        /// applyOverrides=false 供编辑器取原始产物（绕过覆盖合并）。</summary>
        public static OAnim LoadAnim(string name, bool applyOverrides = true)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (_animCache.TryGetValue(name, out var cached)) return cached;
            string path = AnimPath(name);
            if (!File.Exists(path))
            {
                Debug.LogWarning("[OriginalRes] 动画缺失: " + path);
                _animCache[name] = null;
                return null;
            }
            try
            {
                var anim = JsonUtility.FromJson<OAnim>(File.ReadAllText(path));
                if (anim != null)
                {
                    if (anim.duration <= 0f) anim.duration = 0.01f;

                    // P7-5 接线（Strangler）：AnimEventOverrides 覆盖原始事件表（无覆盖资产时零行为变化）
                    if (applyOverrides) ApplyAnimEventOverride(anim, name);
                }
                _animCache[name] = anim;
                return anim;
            }
            catch (Exception e)
            {
                Debug.LogError("[OriginalRes] 解析动画失败 " + name + ": " + e.Message);
                _animCache[name] = null;
                return null;
            }
        }

        /// <summary>P7-5 接线（Strangler）：Resources/Content/AnimEventOverrides/&lt;AnimName&gt;.asset
        /// 命中时用 ToRawEvents 把文档事件写回 anim.events（全停用返回 null = 无事件）。</summary>
        private static void ApplyAnimEventOverride(OAnim anim, string name)
        {
            var asset = Resources.Load<NewFramework.Content.AnimEventDocumentAsset>(
                "Content/AnimEventOverrides/" + name);
            if (asset == null || asset.Document == null) return;
            anim.events = NewFramework.Content.AnimEventDocumentBuilder.ToRawEvents(asset.Document);
        }

        /// <summary>清除单个动画缓存（P7-5 编辑器「重新导入」用；编辑态产物被外部替换时刷新）。</summary>
        public static void ClearAnimCache(string name)
        {
            if (!string.IsNullOrEmpty(name)) _animCache.Remove(name);
        }

        /// <summary>清空全部动画缓存（P8-2）：覆盖资产批量变更后主动失效用。</summary>
        public static void ClearAllAnimCache()
        {
            _animCache.Clear();
        }

        public static OModel LoadModel(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (_modelCache.TryGetValue(name, out var cached)) return cached;
            string path = ModelPath(name);
            if (!File.Exists(path))
            {
                Debug.LogWarning("[OriginalRes] 模型缺失: " + path);
                _modelCache[name] = null;
                return null;
            }
            try
            {
                var model = JsonUtility.FromJson<OModel>(File.ReadAllText(path));
                _modelCache[name] = model;
                return model;
            }
            catch (Exception e)
            {
                Debug.LogError("[OriginalRes] 解析模型失败 " + name + ": " + e.Message);
                _modelCache[name] = null;
                return null;
            }
        }

        public static Texture2D LoadTexture(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            // 上一次 Play 创建的贴图会随退出 Play 销毁，命中残留引用时必须重建
            if (_textureCache.TryGetValue(relativePath, out var cached) && cached != null) return cached;
            string path = Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                Debug.LogWarning("[OriginalRes] 贴图缺失: " + path);
                _textureCache[relativePath] = null;
                return null;
            }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path)))
            {
                UnityEngine.Object.Destroy(tex);
                _textureCache[relativePath] = null;
                return null;
            }
            tex.name = Path.GetFileNameWithoutExtension(path);
            tex.wrapMode = TextureWrapMode.Clamp;
            _textureCache[relativePath] = tex;
            return tex;
        }

        /// <summary>构建完整模型（骨骼层级 + 蒙皮网格）。失败返回 null。</summary>
        public static GameObject BuildModel(string name, Transform parent = null)
        {
            var model = LoadModel(name);
            if (model == null || model.bones == null || model.bones.Length == 0)
            {
                return null;
            }

            var root = new GameObject("OriginalModel_" + name);
            if (parent != null) root.transform.SetParent(parent, false);

            var boneTransforms = new Transform[model.bones.Length];
            // 第一遍：建节点并写入静止姿态；第二遍再挂父级。
            // Avatar 的骨骼列表顺序不保证父级在子级之前（实测 Clavicle 在 Bip001 之前），
            // 单趟建树会把子骨骼挂到 root，导致蒙皮拉伸。
            for (int i = 0; i < model.bones.Length; i++)
            {
                var b = model.bones[i];
                var go = new GameObject(string.IsNullOrEmpty(b.name) ? ("bone_" + i) : b.name);
                var t = go.transform;
                t.localPosition = ToVector3(b.t);
                t.localRotation = ToQuaternion(b.q);
                t.localScale = ToVector3(b.s, 1f);
                // TOS 路径标记（P9-4.14 动画绑定解析用）：路径相对 Avatar 根，根骨骼为空串
                var bp = go.AddComponent<OriginalBonePath>();
                bp.Path = b.path ?? "";
                boneTransforms[i] = t;
            }
            for (int i = 0; i < model.bones.Length; i++)
            {
                int p = model.bones[i].parent;
                var t = boneTransforms[i];
                if (p >= 0 && p < boneTransforms.Length && boneTransforms[p] != null && p != i)
                {
                    t.SetParent(boneTransforms[p], false);
                }
                else
                {
                    t.SetParent(root.transform, false);
                }
            }

            if (model.meshes != null)
            {
                // 蒙皮 rootBone 必须是骨架根：取第一个无父级骨骼（原版 Bip01_xxx）。
                // 用 bones[0]（boneMap 首位，可能是小腿等子骨骼）会把模型蒙皮算歪。
                Transform skeletonRoot = root.transform;
                for (int i = 0; i < model.bones.Length; i++)
                {
                    if (model.bones[i].parent < 0 && boneTransforms[i] != null)
                    {
                        skeletonRoot = boneTransforms[i];
                        break;
                    }
                }

                // 骨骼 TOS 路径 → Transform：静态挂件（武器等）按路径挂回对应骨骼
                var bonePathMap = new Dictionary<string, Transform>();
                for (int i = 0; i < model.bones.Length; i++)
                {
                    string path = model.bones[i].path;
                    if (!string.IsNullOrEmpty(path) && boneTransforms[i] != null && !bonePathMap.ContainsKey(path))
                    {
                        bonePathMap[path] = boneTransforms[i];
                    }
                }

                foreach (var m in model.meshes)
                {
                    BuildMeshObject(root.transform, m, boneTransforms, skeletonRoot, bonePathMap);
                }
            }
            return root;
        }

        private static void BuildMeshObject(Transform parent, OMesh m, Transform[] boneTransforms,
                                            Transform skeletonRoot, Dictionary<string, Transform> bonePathMap)
        {
            // 静态挂件（武器/披风等）：导出时记录了所属骨骼路径，挂回同名骨骼
            Transform attach = parent;
            bool isSkinned = m.boneMap != null && m.boneMap.Length > 0 &&
                             m.bindposes != null && m.bindposes.Length > 0;
            if (!isSkinned && !string.IsNullOrEmpty(m.bone) && bonePathMap != null &&
                bonePathMap.TryGetValue(m.bone, out Transform boneTarget))
            {
                attach = boneTarget;
            }

            var go = new GameObject(string.IsNullOrEmpty(m.name) ? "mesh" : m.name);
            go.transform.SetParent(attach, false);
            if (m.node != null)
            {
                go.transform.localPosition = ToVector3(m.node.t);
                go.transform.localRotation = ToQuaternion(m.node.q);
                go.transform.localScale = ToVector3(m.node.s, 1f);
            }

            var mesh = BuildMesh(m);
            if (mesh == null) return;

            var tex = LoadTexture(m.texture);
            var mat = new Material(Shader.Find("Standard"));
            mat.name = (m.name ?? "mesh") + "_mat";
            mat.color = Color.white;
            if (tex != null) mat.mainTexture = tex;

            // 原版模型材质是 Lambert 风格：Standard 默认 0.5 光滑度会泛塑料高光，
            // 披风/布片类薄面片尤其像纸板；压成哑光并对薄面片双面渲染
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Cull"))
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);

            if (m.boneMap != null && m.boneMap.Length > 0 && m.bindposes != null && m.bindposes.Length > 0)
            {
                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = mesh;
                smr.sharedMaterial = mat;
                var bones = new Transform[m.boneMap.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    int bi = m.boneMap[i];
                    bones[i] = (bi >= 0 && bi < boneTransforms.Length && boneTransforms[bi] != null)
                        ? boneTransforms[bi] : parent;
                }
                smr.bones = bones;
                smr.rootBone = skeletonRoot != null ? skeletonRoot : parent;
                smr.updateWhenOffscreen = true;
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }
        }

        public static Mesh BuildMesh(OMesh m)
        {
            int vcount = m.vertexCount > 0 ? m.vertexCount : (m.vertices != null ? m.vertices.Length / 3 : 0);
            if (vcount <= 0 || m.vertices == null || m.vertices.Length < vcount * 3)
            {
                return null;
            }

            var mesh = new Mesh { name = m.name ?? "original_mesh" };
            var verts = new Vector3[vcount];
            for (int i = 0; i < vcount; i++)
            {
                verts[i] = new Vector3(m.vertices[i * 3], m.vertices[i * 3 + 1], m.vertices[i * 3 + 2]);
            }
            mesh.vertices = verts;

            if (m.normals != null && m.normals.Length >= vcount * 3)
            {
                var normals = new Vector3[vcount];
                for (int i = 0; i < vcount; i++)
                {
                    normals[i] = new Vector3(m.normals[i * 3], m.normals[i * 3 + 1], m.normals[i * 3 + 2]);
                }
                mesh.normals = normals;
            }
            if (m.uv != null && m.uv.Length >= vcount * 2)
            {
                var uv = new Vector2[vcount];
                for (int i = 0; i < vcount; i++)
                {
                    uv[i] = new Vector2(m.uv[i * 2], m.uv[i * 2 + 1]);
                }
                mesh.uv = uv;
            }
            if (m.triangles != null && m.triangles.Length > 0)
            {
                mesh.triangles = m.triangles;
            }

            if (m.boneWeights != null && m.boneIndices != null &&
                m.boneWeights.Length >= vcount * 4 && m.boneIndices.Length >= vcount * 4)
            {
                var weights = new BoneWeight[vcount];
                for (int i = 0; i < vcount; i++)
                {
                    weights[i] = new BoneWeight
                    {
                        weight0 = m.boneWeights[i * 4],
                        weight1 = m.boneWeights[i * 4 + 1],
                        weight2 = m.boneWeights[i * 4 + 2],
                        weight3 = m.boneWeights[i * 4 + 3],
                        boneIndex0 = m.boneIndices[i * 4],
                        boneIndex1 = m.boneIndices[i * 4 + 1],
                        boneIndex2 = m.boneIndices[i * 4 + 2],
                        boneIndex3 = m.boneIndices[i * 4 + 3],
                    };
                }
                mesh.boneWeights = weights;
            }
            if (m.bindposes != null && m.bindposes.Length > 0 && m.bindposes.Length % 16 == 0)
            {
                int n = m.bindposes.Length / 16;
                var bps = new Matrix4x4[n];
                for (int i = 0; i < n; i++)
                {
                    var mm = new Matrix4x4();
                    for (int r = 0; r < 4; r++)
                        for (int c = 0; c < 4; c++)
                            mm[r, c] = m.bindposes[i * 16 + r * 4 + c];
                    bps[i] = mm;
                }
                mesh.bindposes = bps;
            }

            mesh.RecalculateBounds();
            if (mesh.normals == null || mesh.normals.Length == 0) mesh.RecalculateNormals();
            return mesh;
        }

        private static Vector3 ToVector3(float[] v, float defaultOne = 0f)
        {
            if (v == null || v.Length < 3) return new Vector3(defaultOne, defaultOne, defaultOne);
            return new Vector3(v[0], v[1], v[2]);
        }

        private static Quaternion ToQuaternion(float[] q)
        {
            if (q == null || q.Length < 4) return Quaternion.identity;
            return new Quaternion(q[0], q[1], q[2], q[3]);
        }

        public static void ClearCache()
        {
            _modelCache.Clear();
            _indexCache = null;
            _textureCache.Clear();
            _animCache.Clear();
            _fxCache.Clear();
        }

        /// <summary>模型清单（models/index.json，P9-4.17）。</summary>
        [Serializable]
        public class OModelIndex
        {
            public int version;
            public int count;
            public OModelEntry[] models;
        }

        [Serializable]
        public class OModelEntry
        {
            public string name;
            public string source;
            public int bones;
            public int vertexCount;
            public int triangles;
            public string texture;
            public string file;
        }

        [Serializable]
        public class OFx
        {
            public string name;
            public string key;
            public OFxNode[] nodes;
            public OAnim anim;
        }

        /// <summary>FX 节点：n=名字 p=父名字；pos/rot/scale 局部变换；mat 渲染信息。</summary>
        [Serializable]
        public class OFxNode
        {
            public string n;
            public string p;
            public float[] pos;
            public float[] rot;
            public float[] scale;
            public OFxBounds meshBounds;
            public OFxMat mat;
        }

        [Serializable]
        public class OFxBounds
        {
            public float[] c;
            public float[] e;
        }

        /// <summary>FX 材质：shader 原版名（提示用）；tint[r,g,b,a]；tex 贴图相对路径。</summary>
        [Serializable]
        public class OFxMat
        {
            public string shader;
            public float[] tint;
            public string tex;
        }

        [Serializable]
        public class OAnim
        {
            public string name;
            public float duration;
            public bool loop;
            public float sampleRate;
            public OAnimTrack[] tracks;

            /// <summary>
            /// 原版动画事件（P7-5，Unity AnimationClip.m_Events 离线导出）。
            /// 旧版 oanim.json 无此字段 → 缺省 null（向后兼容，无消费方不影响行为）。
            /// </summary>
            public OAnimEvent[] events;
        }

        /// <summary>原版动画事件点（P7-5）：函数名 + 时刻 + float/int 参数。</summary>
        [Serializable]
        public class OAnimEvent
        {
            public float t;
            public string fn;
            public float f;
            public int i;
        }

        /// <summary>
        /// 单条绑定轨道。a: 1=pos(3通道) 2=rot(4通道 xyzw) 3=scale(3通道)。
        /// 通道：k = [t0,v0,t1,v1,...] 关键帧；k 为空时用 c 常值。
        /// </summary>
        [Serializable]
        public class OAnimTrack
        {
            public int h;
            public string p;
            public int a;
            public OAnimChannel[] ch;
        }

        [Serializable]
        public class OAnimChannel
        {
            public float[] k;
            public float c;
        }

        /// <summary>通道取值：给定时间采样一条曲线。</summary>
        public static float SampleChannel(OAnimChannel ch, float time)
        {
            if (ch == null) return 0f;
            var k = ch.k;
            if (k == null || k.Length < 2) return ch.c;
            int n = k.Length / 2;
            if (time <= k[0]) return k[1];
            if (time >= k[(n - 1) * 2]) return k[(n - 1) * 2 + 1];
            int lo = 0, hi = n - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (k[mid * 2] <= time) lo = mid; else hi = mid;
            }
            float t0 = k[lo * 2], v0 = k[lo * 2 + 1];
            float t1 = k[hi * 2], v1 = k[hi * 2 + 1];
            float d = t1 - t0;
            return d > 1e-6f ? v0 + (v1 - v0) * (time - t0) / d : v1;
        }

        [Serializable]
        public class OModel
        {
            public string name;
            public string source;
            public OBone[] bones;
            public OMesh[] meshes;
            public OTransform node;
        }

        [Serializable]
        public class OBone
        {
            public string name;
            public string path;
            public int parent;
            public float[] t;
            public float[] q;
            public float[] s;
        }

        [Serializable]
        public class OTransform
        {
            public float[] t;
            public float[] q;
            public float[] s;
        }

        [Serializable]
        public class OMesh
        {
            public string name;
            public int vertexCount;
            public float[] vertices;
            public float[] normals;
            public float[] uv;
            public int[] triangles;
            public OSubMesh[] subMeshes;
            public int[] boneMap;
            public float[] bindposes;
            public float[] boneWeights;
            public int[] boneIndices;
            public string texture;

            /// <summary>静态挂件所属骨骼的 TOS 路径（武器等；空表示按无骨骼网格处理）。</summary>
            public string bone;

            /// <summary>静态挂件相对所属骨骼的局部 TRS（缺省单位变换）。</summary>
            public OTransform node;
        }

        [Serializable]
        public class OSubMesh
        {
            public int first;
            public int count;
            public int topology;
        }
    }
}
