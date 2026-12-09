using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.EditorTools.OriginalRes
{
    /// <summary>
    /// P10-3 特效原生化导入器：.ofx.json → Unity 可编辑 prefab（层级 + 材质 + 材质动画曲线）。
    ///
    /// 背景：原版 FX prefab 的 Mesh 顶点被剥离，运行时链（OriginalFxPlayer）用
    /// 「AABB 面片 + 原版贴图 + 材质通道近似动画」重建。本工具把同一套重建结果落成原生资产：
    ///   Assets/Generated/OriginalRes/FX/
    ///     textures/*.png          原版贴图（全局共享，只复制一次）
    ///     Shared/Quad.asset       1x1 单位面片（所有渲染节点共用）
    ///     Materials/&lt;fx&gt;/...      每个渲染节点一份材质（贴图 + tint，独立以便逐节点动画）
    ///     Anims/&lt;fx&gt;.anim         legacy clip：Material 类型 _TintColor.a / _MainTex_ST.zw
    ///     Prefabs/&lt;fx&gt;.prefab     节点层级 + 面片 + Animation 组件
    ///
    /// 空壳 FX（无 mat.tex 且无动画轨道）跳过，与运行时 FxHasNoPresentation 语义一致。
    /// 运行时 JSON 链不动。
    /// </summary>
    public static class OriginalFxImporter
    {
        private const string GenRoot = "Assets/Generated/OriginalRes/FX";
        private const string TexDir = GenRoot + "/textures";
        private const string SharedDir = GenRoot + "/Shared";
        private const string MatRoot = GenRoot + "/Materials";
        private const string AnimDir = GenRoot + "/Anims";
        private const string PrefabDir = GenRoot + "/Prefabs";

        private static Mesh _quad;
        private static readonly Dictionary<string, Texture2D> _texCache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Shader> _shaderCache = new Dictionary<string, Shader>();

        [MenuItem("Tools/OriginalRes/Import All FX")]
        public static void ImportAll()
        {
            string fxDir = Path.Combine(OriginalResLoader.Root, "fx");
            if (!Directory.Exists(fxDir))
            {
                Debug.LogError("[FxImporter] FX 目录不存在: " + fxDir);
                return;
            }
            EnsureFolders();
            int ok = 0, skip = 0, fail = 0;
            foreach (string f in Directory.GetFiles(fxDir, "*.ofx.json"))
            {
                string name = Path.GetFileName(f);
                name = name.Substring(0, name.Length - ".ofx.json".Length);
                try
                {
                    int r = ImportOne(name);
                    if (r == 1) ok++;
                    else if (r == 0) skip++;
                    else fail++;
                }
                catch (System.Exception ex)
                {
                    fail++;
                    Debug.LogError("[FxImporter] 异常 " + name + ": " + ex.Message);
                }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[FxImporter] 全量导入完成 ok=" + ok + " skip=" + skip + "（空壳）fail=" + fail);
        }

        [MenuItem("Tools/OriginalRes/Import Single FX")]
        public static void ImportSingle()
        {
            string name = "koboldwarrior_att";
            foreach (var obj in Selection.objects)
            {
                string p = AssetDatabase.GetAssetPath(obj);
                if (!string.IsNullOrEmpty(p) && p.Contains(".ofx.json"))
                {
                    name = Path.GetFileName(p);
                    name = name.Substring(0, name.Length - ".ofx.json".Length);
                }
            }
            EnsureFolders();
            int r = ImportOne(name);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[FxImporter] 单 FX 导入 " + name + " → " + (r == 1 ? "成功" : r == 0 ? "空壳跳过" : "失败"));
        }

        /// <summary>返回 1=成功 0=空壳跳过 -1=失败。</summary>
        public static int ImportOne(string name)
        {
            var fx = OriginalResLoader.LoadFx(name);
            if (fx == null || fx.nodes == null || fx.nodes.Length == 0) return -1;

            bool hasTex = false;
            foreach (var n in fx.nodes)
            {
                if (n != null && n.mat != null && !string.IsNullOrEmpty(n.mat.tex)) { hasTex = true; break; }
            }
            bool hasTracks = fx.anim != null && fx.anim.tracks != null && fx.anim.tracks.Length > 0;
            if (!hasTex && !hasTracks) return 0; // 空壳

            EnsureFolders();
            string safeName = Sanitize(name);
            var root = new GameObject(safeName);
            var map = new Dictionary<string, Transform>();
            var created = new List<OriginalResLoader.OFxNode>();
            var nodeTransforms = new List<Transform>();

            for (int i = 0; i < fx.nodes.Length; i++)
            {
                var n = fx.nodes[i];
                if (n == null) continue;
                string key = string.IsNullOrEmpty(n.n) ? "fx_node" + i : n.n;
                if (map.ContainsKey(key)) continue; // 重名节点：运行时不生效，跳过

                var go = new GameObject(key);
                var t = go.transform;
                t.localPosition = ToVec(n.pos);
                t.localRotation = ToQuat(n.rot);
                t.localScale = n.scale != null && n.scale.Length >= 3 ? new Vector3(n.scale[0], n.scale[1], n.scale[2]) : Vector3.one;
                map[key] = t;
                created.Add(n);
                nodeTransforms.Add(t);
            }
            for (int i = 0; i < created.Count; i++)
            {
                var n = created[i];
                var self = nodeTransforms[i];
                string parentKey = n.p ?? "";
                Transform papa;
                if (parentKey.Length > 0 && parentKey != (n.n ?? "") && map.TryGetValue(parentKey, out papa) && papa != self)
                    self.SetParent(papa, false);
                else
                    self.SetParent(root.transform, false);
            }

            // 渲染节点：共享单位面片 + 每节点材质 + 面片子物体（缩放/偏移还原 AABB）
            var rends = new List<RendInfo>();
            for (int i = 0; i < created.Count; i++)
            {
                var n = created[i];
                if (n.mat == null || string.IsNullOrEmpty(n.mat.tex)) continue;
                var nodeT = nodeTransforms[i];

                float ex = 0.5f, ey = 0.5f, cz = 0f;
                if (n.meshBounds != null && n.meshBounds.e != null && n.meshBounds.e.Length >= 3)
                {
                    ex = Mathf.Max(0.01f, n.meshBounds.e[0]);
                    ey = Mathf.Max(0.01f, n.meshBounds.e[1]);
                    cz = n.meshBounds.c != null && n.meshBounds.c.Length >= 3 ? n.meshBounds.c[2] : 0f;
                }
                float alphaBase = n.mat.tint != null && n.mat.tint.Length >= 4 ? n.mat.tint[3] : 1f;
                Material mat = CreateMaterial(safeName, nodeT.name, n.mat, alphaBase);

                var quadGo = new GameObject("quad");
                quadGo.transform.SetParent(nodeT, false);
                quadGo.transform.localPosition = new Vector3(0f, 0f, cz);
                quadGo.transform.localScale = new Vector3(ex * 2f, ey * 2f, 1f);
                quadGo.AddComponent<MeshFilter>().sharedMesh = Quad;
                var mr = quadGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                rends.Add(new RendInfo
                {
                    Path = nodeT.name,
                    BindingPath = HierarchyPath(root.transform, quadGo.transform),
                    Renderer = mr,
                    Mat = mat,
                    AlphaBase = alphaBase,
                });
            }

            // 材质动画：ch[1]/ch[2] → _MainTex_ST.zw（UV 偏移），ch[4] → _TintColor.a / _Color.a
            AnimationClip clip = BuildClip(safeName, fx, rends);

            if (clip != null)
            {
                var anim = root.AddComponent<Animation>();
                anim.playAutomatically = true;
                anim.clip = clip;
                anim.AddClip(clip, clip.name);
                anim.clip = clip;
            }

            string prefabPath = PrefabDir + "/" + safeName + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return 1;
        }

        private sealed class RendInfo
        {
            /// <summary>节点名（动画通道按节点名索引）。</summary>
            public string Path;

            /// <summary>曲线绑定路径（渲染器所在物体：节点/quad，相对 prefab 根）。</summary>
            public string BindingPath;

            public MeshRenderer Renderer;
            public Material Mat;
            public float AlphaBase = 1f;
        }

        private static Mesh _quadAsset;

        /// <summary>共享面片必须取资产引用，否则 prefab 落盘后丢 Mesh 引用。</summary>
        private static Mesh Quad
        {
            get
            {
                if (_quadAsset == null) _quadAsset = AssetDatabase.LoadAssetAtPath<Mesh>(SharedDir + "/Quad.asset");
                return _quadAsset;
            }
        }

        private static Mesh CreateQuad()
        {
            var mesh = new Mesh { name = "OriginalFxQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void EnsureFolders()
        {
            // 物理建目录（与 P10-1 一致）：同帧 AssetDatabase.CreateFolder + CreateAsset 会让
            // 新建资产在同帧解析为 null，导致 prefab 丢材质引用
            EnsurePhysicalFolder(GenRoot);
            EnsurePhysicalFolder(TexDir);
            EnsurePhysicalFolder(SharedDir);
            EnsurePhysicalFolder(MatRoot);
            EnsurePhysicalFolder(AnimDir);
            EnsurePhysicalFolder(PrefabDir);
            string quadPath = SharedDir + "/Quad.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(quadPath) == null)
            {
                AssetDatabase.CreateAsset(CreateQuad(), quadPath);
                _quadAsset = AssetDatabase.LoadAssetAtPath<Mesh>(quadPath);
                if (_quadAsset == null) _quadAsset = new Mesh();
            }
        }

        private static void EnsurePhysicalFolder(string assetFolder)
        {
            string abs = Path.Combine(Application.dataPath, assetFolder.Substring("Assets/".Length).Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(abs);
        }

        private static Material CreateMaterial(string fxName, string nodeName, OriginalResLoader.OFxMat m, float alphaBase)
        {
            string dir = MatRoot + "/" + fxName;
            EnsurePhysicalFolder(dir);
            string path = dir + "/" + Sanitize(nodeName) + "_mat.mat";

            var shader = ResolveShader(m.shader);
            // 复用已有资产（GUID 稳定）：同帧 Delete+Create 会让路径短暂解析为空，导致 prefab 丢材质引用
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = shader != null ? new Material(shader) : new Material(Shader.Find("Unlit/Transparent"));
                mat.name = fxName + "_" + nodeName;
                AssetDatabase.CreateAsset(mat, path);
                var loaded = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (loaded != null) mat = loaded;
                // 同帧仍可能为空：保留刚创建的资产对象本身（已带 GUID）
            }
            else if (shader != null)
            {
                mat.shader = shader;
            }
            mat.name = fxName + "_" + nodeName;

            var tex = LoadTexture(m.tex);
            if (tex != null && mat.HasProperty("_MainTex")) mat.mainTexture = tex;
            var tint = new Color(
                m.tint != null && m.tint.Length >= 4 ? m.tint[0] : 1f,
                m.tint != null && m.tint.Length >= 4 ? m.tint[1] : 1f,
                m.tint != null && m.tint.Length >= 4 ? m.tint[2] : 1f,
                alphaBase);
            if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", new Color(1f, 1f, 1f, alphaBase));
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static AnimationClip BuildClip(string fxName, OriginalResLoader.OFx fx, List<RendInfo> rends)
        {
            if (fx.anim == null || fx.anim.tracks == null || rends.Count == 0) return null;

            var byPath = new Dictionary<string, List<OriginalResLoader.OAnimChannel>>();
            foreach (var track in fx.anim.tracks)
            {
                if (track == null || track.ch == null || string.IsNullOrEmpty(track.p)) continue;
                if (!byPath.TryGetValue(track.p, out var list))
                {
                    list = new List<OriginalResLoader.OAnimChannel>();
                    byPath[track.p] = list;
                }
                list.AddRange(track.ch);
            }

            // 先算曲线，确认确实有可应用通道后再落资产；否则会留下空 clip 且不挂 Animation
            // （FX 有渲染器但通道数不足/节点名不匹配时，与运行时 ApplyAt 语义一致：不动画）
            var paths = new List<string>();
            var props = new List<string>();
            var curveList = new List<AnimationCurve>();
            foreach (var r in rends)
            {
                if (!byPath.TryGetValue(r.Path, out var chans) || chans.Count < 5) continue;

                // legacy Animation 的材质曲线绑定类型是 Material（classID 21），属性名不带 material. 前缀；
                // 实测 typeof(MeshRenderer)+"material.X" 在 2022.3 runtime 不生效
                AddCurve(paths, props, curveList, r.BindingPath, "_MainTex_ST.z", ScaledCurve(chans[1], 1f, false));
                AddCurve(paths, props, curveList, r.BindingPath, "_MainTex_ST.w", ScaledCurve(chans[2], 1f, false));
                // 运行时 ApplyAt 只对 _TintColor 应用 alpha；无该属性（如 Unlit/Cutout）不产生 alpha 曲线，
                // 否则会绑定到不存在的属性，既不生效也与运行时语义不符
                if (r.Mat != null && r.Mat.HasProperty("_TintColor"))
                {
                    // 运行时对 alpha 做 Clamp01；曲线需精确夹取（含 0/1 穿越点）以保持等价
                    AddCurve(paths, props, curveList, r.BindingPath, "_TintColor.a", ScaledCurve(chans[4], r.AlphaBase, true));
                }
            }
            if (curveList.Count == 0) return null;

            string animPath = AnimDir + "/" + fxName + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(animPath);
            bool isNew = clip == null;
            if (isNew) clip = new AnimationClip { name = fxName };
            clip.ClearCurves();
            clip.frameRate = fx.anim.sampleRate > 0f ? fx.anim.sampleRate : 30f;
            clip.wrapMode = fx.anim.loop ? WrapMode.Loop : WrapMode.ClampForever;
            clip.legacy = true;
            for (int i = 0; i < curveList.Count; i++)
                SetCurve(clip, paths[i], props[i], curveList[i]);
            EditorUtility.SetDirty(clip);
            // 新建时必须在设好全部状态后再 CreateAsset：先建资产再改内存对象不会落盘
            if (isNew) AssetDatabase.CreateAsset(clip, animPath);
            return clip;
        }

        private static void AddCurve(List<string> paths, List<string> props, List<AnimationCurve> curves,
            string path, string prop, AnimationCurve curve)
        {
            if (curve == null) return;
            paths.Add(path);
            props.Add(prop);
            curves.Add(curve);
        }

        private static int SetCurve(AnimationClip clip, string path, string prop, AnimationCurve curve)
        {
            if (curve == null) return 0;
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Material), prop), curve);
            return 1;
        }

        private static AnimationCurve ScaledCurve(OriginalResLoader.OAnimChannel ch, float scale, bool clamp01)
        {
            if (ch == null) return null;
            var k = ch.k;
            if (k == null || k.Length < 2)
            {
                float cv = ch.c * scale;
                if (clamp01) cv = Mathf.Clamp01(cv);
                return new AnimationCurve(new[] { new Keyframe(0f, cv) });
            }

            var pts = new List<Vector2>();
            for (int i = 0; i + 1 < k.Length; i += 2) pts.Add(new Vector2(k[i], k[i + 1] * scale));
            if (pts.Count == 0)
            {
                float cv0 = ch.c * scale;
                if (clamp01) cv0 = Mathf.Clamp01(cv0);
                return new AnimationCurve(new[] { new Keyframe(0f, cv0) });
            }

            var final = new List<Vector2>();
            if (!clamp01)
            {
                final.AddRange(pts);
            }
            else
            {
                // 精确夹取：线性段与 0/1 的穿越点必须显式落键，否则夹取后形状与运行时不同
                final.Add(new Vector2(pts[0].x, Mathf.Clamp01(pts[0].y)));
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    float t0 = pts[i].x, v0 = pts[i].y, t1 = pts[i + 1].x, v1 = pts[i + 1].y;
                    float dt = t1 - t0;
                    if (dt > 1e-6f)
                    {
                        var cross = new List<Vector2>();
                        if ((v0 - 1f) * (v1 - 1f) < 0f) cross.Add(new Vector2(t0 + (1f - v0) * dt / (v1 - v0), 1f));
                        if (v0 * v1 < 0f) cross.Add(new Vector2(t0 + (0f - v0) * dt / (v1 - v0), 0f));
                        cross.Sort((a, b) => a.x.CompareTo(b.x));
                        for (int c = 0; c < cross.Count; c++)
                            if (cross[c].x > t0 + 1e-6f && cross[c].x < t1 - 1e-6f) final.Add(cross[c]);
                    }
                    final.Add(new Vector2(t1, Mathf.Clamp01(v1)));
                }
            }

            // 时间单调去重
            var dedup = new List<Vector2>(final.Count);
            for (int i = 0; i < final.Count; i++)
            {
                if (dedup.Count > 0 && final[i].x <= dedup[dedup.Count - 1].x + 1e-6f) continue;
                dedup.Add(final[i]);
            }
            if (dedup.Count == 0) return null;
            if (dedup.Count == 1) return new AnimationCurve(new[] { new Keyframe(dedup[0].x, dedup[0].y) });

            // 显式线性斜率：手建 Keyframe 默认斜率为 0，仅设 tangentMode 不会变成线性，
            // 会导致曲线缓入缓出、与运行时 SampleChannel 的线性采样不一致
            int n = dedup.Count;
            var keys = new Keyframe[n];
            for (int i = 0; i < n; i++)
            {
                float t = dedup[i].x, v = dedup[i].y;
                float slopeOut = 0f, slopeIn = 0f;
                if (i < n - 1) { float dt = dedup[i + 1].x - t; slopeOut = dt > 1e-6f ? (dedup[i + 1].y - v) / dt : 0f; }
                if (i > 0) { float dt = t - dedup[i - 1].x; slopeIn = dt > 1e-6f ? (v - dedup[i - 1].y) / dt : 0f; }
                if (i == 0) slopeIn = slopeOut;
                if (i == n - 1) slopeOut = slopeIn;
                keys[i] = new Keyframe(t, v, slopeIn, slopeOut);
            }
            return new AnimationCurve(keys);
        }

        private static Texture2D LoadTexture(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            if (_texCache.TryGetValue(relativePath, out var cached)) return cached;

            string src = Path.Combine(OriginalResLoader.Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(src))
            {
                _texCache[relativePath] = null;
                return null;
            }
            string dst = TexDir + "/" + Path.GetFileName(relativePath);
            if (!File.Exists(dst))
            {
                File.Copy(src, dst, true);
                AssetDatabase.ImportAsset(dst);
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
            _texCache[relativePath] = tex;
            return tex;
        }

        private static Shader ResolveShader(string shaderName)
        {
            string key = (shaderName ?? "").ToLowerInvariant();
            if (_shaderCache.TryGetValue(key, out var cached) && cached != null) return cached;

            string[] candidates;
            if (key.Contains("add"))
                candidates = new[] { "Particles/Additive", "Legacy Shaders/Particles/Additive", "Mobile/Particles/Additive" };
            else if (key.Contains("alphatest") || key.Contains("cutout"))
                candidates = new[] { "Unlit/Transparent Cutout", "Legacy Shaders/Transparent/Cutout/VertexLit" };
            else
                candidates = new[] { "Particles/Alpha Blended", "Legacy Shaders/Particles/Alpha Blended", "Unlit/Transparent" };

            Shader shader = null;
            foreach (var c in candidates)
            {
                shader = Shader.Find(c);
                if (shader != null) break;
            }
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            _shaderCache[key] = shader;
            return shader;
        }

        private static Vector3 ToVec(float[] v)
        {
            return v != null && v.Length >= 3 ? new Vector3(v[0], v[1], v[2]) : Vector3.zero;
        }

        private static Quaternion ToQuat(float[] q)
        {
            return q != null && q.Length >= 4 ? new Quaternion(q[0], q[1], q[2], q[3]) : Quaternion.identity;
        }

        /// <summary>相对 prefab 根的层级路径（Unity 曲线绑定格式）。</summary>
        private static string HierarchyPath(Transform root, Transform t)
        {
            if (t == root) return "";
            var segs = new List<string>();
            var cur = t;
            while (cur != null && cur != root)
            {
                segs.Insert(0, cur.name);
                cur = cur.parent;
            }
            return string.Join("/", segs);
        }

        private static string Sanitize(string s)        {
            if (string.IsNullOrEmpty(s)) return "unnamed";
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace('/', '_').Replace('\\', '_').Replace(':', '_');
        }
    }
}
