using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// 原版关卡场景加载（S5）：tools/extract_original_scene.py 导出的
    /// .oscene.json（static batch 合并网格 + 独立物件 + 材质/贴图）→ Unity 场景。
    ///
    /// 数据来源：Unity 4.7 关卡 level0（圣域斗兽场）。合并网格顶点已是世界坐标；
    /// 独立物件带各自 Transform；两者统一放在 root 下，root 平移到"竞技场中心对齐原点"。
    /// 合并网格本身缺中央地面（原版由运行时补），这里按导出的 arena 中心/半径补一块圆形地面。
    /// </summary>
    public static class OriginalSceneLoader
    {
        public const string Folder = "scenes";
        private static readonly Dictionary<string, GameObject> _cache = new Dictionary<string, GameObject>();

        public static string Root => Path.Combine(Application.streamingAssetsPath, "OriginalRes", Folder);

        public static string GetJsonPath(string name)
        {
            return Path.Combine(Root, name + ".oscene.json");
        }

        public static bool Exists(string name)
        {
            return !string.IsNullOrEmpty(name) && File.Exists(GetJsonPath(name));
        }

        /// <summary>构建场景（失败返回 null，不影响战斗）。</summary>
        public static GameObject BuildScene(string name, Transform parent = null)
        {
            if (!Exists(name)) return null;

            OScene scene;
            try
            {
                scene = JsonUtility.FromJson<OScene>(File.ReadAllText(GetJsonPath(name)));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[OriginalSceneLoader] 解析失败 " + name + ": " + e.Message);
                return null;
            }
            if (scene == null || scene.vertices == null || scene.indices == null) return null;

            var mesh = BuildMesh(scene);
            if (mesh == null) return null;

            var go = new GameObject("OriginalScene_" + name);
            if (parent != null) go.transform.SetParent(parent, false);

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            var matByName = new Dictionary<string, Material>();
            if (scene.materials != null)
            {
                for (int i = 0; i < scene.materials.Length; i++)
                {
                    OSceneMaterial src = scene.materials[i];
                    if (src == null) continue;
                    Material m = BuildMaterial(src);
                    if (!string.IsNullOrEmpty(src.name) && !matByName.ContainsKey(src.name)) matByName[src.name] = m;
                }
            }
            Material[] materials = BuildMaterials(scene, matByName);
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;

            // 竞技场中心对齐原点（缺 arena 时退回包围盒中心），地面在局部 y=0
            Vector3 origin = new Vector3(mesh.bounds.center.x, 0f, mesh.bounds.center.z);
            if (scene.arena != null && scene.arena.center != null && scene.arena.center.Length >= 3)
                origin = new Vector3(scene.arena.center[0], scene.arena.center[1], scene.arena.center[2]);
            go.transform.position = -origin;

            BuildFloor(go.transform, scene);
            int propCount = BuildProps(go.transform, scene, materials, matByName);

            Debug.Log("[地图] 加载 " + name + "：顶点 " + scene.vertexCount
                      + "，子网格 " + (scene.subMeshes != null ? scene.subMeshes.Length : 0)
                      + "，独立物件 " + propCount
                      + "，尺寸 " + mesh.bounds.size.ToString("0.0")
                      + "，中心 " + origin.ToString("0.0"));
            return go;
        }

        private static Mesh BuildMesh(OScene scene)
        {
            int vertexCount = scene.vertexCount > 0 ? scene.vertexCount : scene.vertices.Length / 3;
            if (vertexCount <= 0) return null;

            var vertices = new Vector3[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                int k = i * 3;
                vertices[i] = new Vector3(scene.vertices[k], scene.vertices[k + 1], scene.vertices[k + 2]);
            }

            var uvs = new Vector2[vertexCount];
            if (scene.uvs != null && scene.uvs.Length >= vertexCount * 2)
            {
                for (int i = 0; i < vertexCount; i++)
                {
                    int k = i * 2;
                    uvs[i] = new Vector2(scene.uvs[k], scene.uvs[k + 1]);
                }
            }

            var mesh = new Mesh { name = scene.name };
            if (vertexCount > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.uv = uvs;

            OSceneSubMesh[] subs = scene.subMeshes;
            if (subs != null && subs.Length > 0)
            {
                mesh.subMeshCount = subs.Length;
                for (int s = 0; s < subs.Length; s++)
                {
                    int start = Mathf.Max(0, subs[s].indexStart);
                    int count = Mathf.Max(0, subs[s].indexCount);
                    if (start + count > scene.indices.Length) count = Mathf.Max(0, scene.indices.Length - start);
                    count -= count % 3;   // 原版分块存在 1 个索引的填充，SetTriangles 要求 3 的倍数
                    var triangles = new int[count];
                    Array.Copy(scene.indices, start, triangles, 0, count);
                    mesh.SetTriangles(triangles, s, false);
                }
            }
            else
            {
                mesh.SetTriangles(scene.indices, 0, false);
            }

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material[] BuildMaterials(OScene scene, Dictionary<string, Material> matByName)
        {
            OSceneMaterial[] src = scene.materials;
            int subCount = scene.subMeshes != null && scene.subMeshes.Length > 0 ? scene.subMeshes.Length : 1;
            var result = new Material[subCount];

            // 导出脚本从 static batch 的 m_SubsetIndices 还原了子网格→材质，逐个子网格指回
            Material fallback = null;
            if (src != null && src.Length > 0 && src[0] != null && matByName.ContainsKey(src[0].name))
                fallback = matByName[src[0].name];
            for (int i = 0; i < subCount; i++)
            {
                int mi = scene.subMeshes != null && i < scene.subMeshes.Length ? scene.subMeshes[i].material : 0;
                Material mat = fallback;
                if (src != null && mi >= 0 && mi < src.Length && src[mi] != null &&
                    matByName.TryGetValue(src[mi].name, out Material found))
                    mat = found;
                if (mat == null) mat = BuildMaterial(null);
                result[i] = mat;
            }
            return result;
        }

        private static Material BuildMaterial(OSceneMaterial src)
        {
            var mat = new Material(Shader.Find("Standard"));
            mat.name = src != null && !string.IsNullOrEmpty(src.name) ? src.name : "scene_mat";

            if (src != null && src.color != null && src.color.Length >= 4)
                mat.color = new Color(src.color[0], src.color[1], src.color[2], src.color[3]);

            // 原版关卡材质是 Lambert 风格，Standard 默认 0.5 光滑度会显得像塑料
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);

            if (src != null && !string.IsNullOrEmpty(src.texture))
            {
                string path = ResolveTexturePath(src.texture);
                if (path != null)
                {
                    var tex = new Texture2D(2, 2);
                    if (tex.LoadImage(File.ReadAllBytes(path)))
                    {
                        tex.wrapMode = TextureWrapMode.Repeat;
                        mat.mainTexture = tex;
                    }
                }
                else if (!TryApplyGrassFallback(mat))
                {
                    // 贴图确实缺失（如 new_sh_bridge）：不要留纯白材质，压成中性暗灰避免"白板"
                    mat.color = new Color(0.40f, 0.40f, 0.36f, 1f);
                }
            }

            // 带 alpha 的美术资源（maincity_alpha 等）在 Standard 不透明下会变成纯白块，改 AlphaCutout
            if (mat.name.IndexOf("alpha", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mat.SetFloat("_Mode", 1f);
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                mat.SetInt("_ZWrite", 1);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = 2450;
            }
            return mat;
        }

        /// <summary>
        /// 草地贴图兜底：原版草丛是 alpha 测试面片（DN_grass05/07 未导出），
        /// 缺失时会渲染成一堆灰白"纸板"。用已导出的 DN_grass08（颜色）+ DN_grass08_A
        /// （红色通道=alpha 遮罩）合成带透明通道的贴图，恢复草丛轮廓。
        /// </summary>
        private static bool TryApplyGrassFallback(Material mat)
        {
            if (mat == null || mat.name.IndexOf("grass", StringComparison.OrdinalIgnoreCase) < 0) return false;

            Texture2D color = LoadTextureRaw("textures_lib/DN_grass08.png");
            Texture2D mask = LoadTextureRaw("textures_lib/DN_grass08_A.png");
            if (color == null || mask == null) return false;

            Color32[] rgb = color.GetPixels32();
            Color32[] alphaMask = mask.GetPixels32();
            int cw = color.width, ch = color.height;
            int mw = mask.width, mh = mask.height;
            var px = new Color32[rgb.Length];
            for (int y = 0; y < ch; y++)
            {
                int my = Mathf.Clamp(y * mh / ch, 0, mh - 1);
                for (int x = 0; x < cw; x++)
                {
                    int mx = Mathf.Clamp(x * mw / cw, 0, mw - 1);
                    Color32 c = rgb[y * cw + x];
                    // 遮罩图底色是青色（R≈0）、草叶纯白 → 红色通道即 alpha
                    c.a = alphaMask[my * mw + mx].r;
                    px[y * cw + x] = c;
                }
            }

            var tex = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
            tex.name = "DN_grass08_combined";
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels32(px);
            tex.Apply(false, false);

            mat.mainTexture = tex;
            mat.color = Color.white;
            mat.SetFloat("_Mode", 1f);
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            mat.SetInt("_ZWrite", 1);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cutoff", 0.5f);
            mat.renderQueue = 2450;
            return true;
        }

        /// <summary>直接按 OriginalRes 相对路径读贴图（不做寻址回退）。</summary>
        private static Texture2D LoadTextureRaw(string relativePath)
        {
            string path = Path.Combine(OriginalResLoader.Root,
                                       relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2);
            return tex.LoadImage(File.ReadAllBytes(path)) ? tex : null;
        }

        /// <summary>
        /// 关卡材质贴图寻址（P10-6）：导出 json 里的路径是 Unity 工程内路径（tex/xxx.png），
        /// 与导出的 OriginalRes 目录结构不一致；按 common 目录名依次回退查找。
        /// 个别原版贴图未导出（Lv_2_dead01）时用同族资源兜底，仍然没有则返回 null。
        /// </summary>
        private static string ResolveTexturePath(string textureField)
        {
            string rel = textureField.Replace('\\', '/');
            string fileName = Path.GetFileName(rel);
            string resRoot = OriginalResLoader.Root;

            string[] searchDirs = { string.Empty, "textures_lib", "textures" };
            for (int i = 0; i < searchDirs.Length; i++)
            {
                string dir = string.IsNullOrEmpty(searchDirs[i]) ? resRoot : Path.Combine(resRoot, searchDirs[i]);
                string direct = i == 0
                    ? Path.Combine(resRoot, rel.Replace('/', Path.DirectorySeparatorChar))
                    : Path.Combine(dir, fileName);
                if (File.Exists(direct)) return direct;
            }

            // 原版未导出 Lv_2_dead01 贴图，用同族的 02 兜底（仅这一张）
            if (fileName == "Lv_2_dead01.png")
            {
                for (int i = 0; i < searchDirs.Length; i++)
                {
                    string dir = string.IsNullOrEmpty(searchDirs[i]) ? resRoot : Path.Combine(resRoot, searchDirs[i]);
                    string alt = Path.Combine(dir, "Lv_2_dead02.png");
                    if (File.Exists(alt)) return alt;
                }
            }
            return null;
        }

        /// <summary>补竞技场中央圆形地面（原版关卡合并网格里缺失）。</summary>
        private static void BuildFloor(Transform root, OScene scene)
        {
            if (scene.arena == null || scene.arena.center == null || scene.arena.center.Length < 3) return;
            float radius = scene.arena.radius > 1f ? scene.arena.radius : 20f;

            const int segments = 72;
            var vertices = new Vector3[segments + 1];
            var uvs = new Vector2[segments + 1];
            vertices[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < segments; i++)
            {
                float a = Mathf.PI * 2f * i / segments;
                float x = Mathf.Cos(a) * radius;
                float z = Mathf.Sin(a) * radius;
                vertices[i + 1] = new Vector3(x, 0f, z);
                // 贴图按 8 米一个循环平铺（贴图内 4×4 石板 → 单块约 2 米）
                uvs[i + 1] = new Vector2(0.5f + x / 8f, 0.5f + z / 8f);
            }

            var triangles = new int[segments * 3];
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = next + 1;
                triangles[i * 3 + 2] = i + 1;
            }

            var mesh = new Mesh { name = "ArenaFloor" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.SetTriangles(triangles, 0, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject("ArenaFloor");
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(scene.arena.center[0], -0.02f, scene.arena.center[2]);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = BuildFloorMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        /// <summary>
        /// 竞技场中央地面材质：程序化石板（原版合并网格缺这块地面）。
        /// 不能复用场景材质——场景图集是建筑立面/城墙，铺到地面上会变成满屏房屋图案（色差问题）。
        /// </summary>
        private static Material BuildFloorMaterial()
        {
            const int size = 256;
            const int tiles = 4;
            const int cell = size / tiles;
            var pixels = new Color32[size * size];
            var rng = new System.Random(20261128);
            var shade = new float[tiles * tiles];
            for (int i = 0; i < shade.Length; i++) shade[i] = 0.52f + (float)rng.NextDouble() * 0.14f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int tx = x / cell;
                    int ty = y / cell;
                    bool grout = x % cell < 3 || y % cell < 3;   // 石板缝
                    float v = shade[ty * tiles + tx];
                    v *= grout ? 0.58f : 0.93f + (float)rng.NextDouble() * 0.07f;
                    byte c = (byte)(Mathf.Clamp01(v) * 255f);
                    // 略偏暖的石灰岩
                    pixels[y * size + x] = new Color32((byte)(c * 0.98f), (byte)(c * 0.97f), (byte)(c * 0.92f), 255);
                }
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            tex.name = "ArenaFloorStone";

            var mat = new Material(Shader.Find("Standard"));
            mat.name = "ArenaFloorStone";
            mat.mainTexture = tex;
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.06f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            return mat;
        }

        /// <summary>战斗区净空半径：中央雕像等大件会挡住第三人称视线，落在这里的道具不生成。</summary>
        private const float ArenaClearRadius = 7f;

        /// <summary>重建未参与 static batch 的独立物件（栅栏/箱子/树/房屋等）。</summary>
        private static int BuildProps(Transform root, OScene scene, Material[] materials,
                                      Dictionary<string, Material> matByName)
        {
            if (scene.propMeshes == null || scene.props == null || scene.props.Length == 0) return 0;

            var meshes = new Mesh[scene.propMeshes.Length];
            for (int i = 0; i < scene.propMeshes.Length; i++)
                meshes[i] = BuildPropMesh(scene.propMeshes[i]);

            var container = new GameObject("Props");
            container.transform.SetParent(root, false);

            Vector3 arena = scene.arena != null && scene.arena.center != null && scene.arena.center.Length >= 3
                ? new Vector3(scene.arena.center[0], 0f, scene.arena.center[2])
                : Vector3.zero;

            int built = 0;
            int cleared = 0;
            var clearedNames = new List<string>();
            for (int i = 0; i < scene.props.Length; i++)
            {
                OSceneProp p = scene.props[i];
                if (p == null || meshes[p.mesh] == null) continue;

                // 中央雕像挡住战斗视线（原版摆在竞技场正中），净空半径内不生成
                if (p.pos != null && p.pos.Length >= 3)
                {
                    float dx = p.pos[0] - arena.x;
                    float dz = p.pos[2] - arena.z;
                    if (dx * dx + dz * dz < ArenaClearRadius * ArenaClearRadius)
                    {
                        cleared++;
                        if (clearedNames.Count < 4) clearedNames.Add(p.name);
                        continue;
                    }
                }

                var go = new GameObject("Prop_" + i);
                go.transform.SetParent(container.transform, false);
                if (p.pos != null && p.pos.Length >= 3)
                    go.transform.localPosition = new Vector3(p.pos[0], p.pos[1], p.pos[2]);
                if (p.rot != null && p.rot.Length >= 4)
                    go.transform.localRotation = new Quaternion(p.rot[0], p.rot[1], p.rot[2], p.rot[3]);
                if (p.scale != null && p.scale.Length >= 3)
                    go.transform.localScale = new Vector3(p.scale[0], p.scale[1], p.scale[2]);

                go.AddComponent<MeshFilter>().sharedMesh = meshes[p.mesh];
                var renderer = go.AddComponent<MeshRenderer>();

                // 道具材质按源材质名取（索引在合并/依赖文件里不稳定）
                Material mat = null;
                if (!string.IsNullOrEmpty(p.materialName) && matByName != null)
                    matByName.TryGetValue(p.materialName, out mat);
                if (mat == null && materials != null && materials.Length > 0) mat = materials[0];
                if (mat == null) mat = BuildMaterial(null);

                int subCount = meshes[p.mesh].subMeshCount > 0 ? meshes[p.mesh].subMeshCount : 1;
                var arr = new Material[subCount];
                for (int s = 0; s < subCount; s++) arr[s] = mat;
                renderer.sharedMaterials = arr;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                built++;
            }
            if (cleared > 0)
            {
                Debug.Log("[地图] 竞技场中央净空：跳过 " + cleared + " 个道具（" + string.Join("、", clearedNames.ToArray()) + "）");
            }
            return built;
        }

        private static Mesh BuildPropMesh(OScenePropMesh pm)
        {
            if (pm == null || pm.vertices == null || pm.indices == null) return null;
            int vertexCount = pm.vertexCount > 0 ? pm.vertexCount : pm.vertices.Length / 3;
            if (vertexCount <= 0) return null;

            var vertices = new Vector3[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                int k = i * 3;
                vertices[i] = new Vector3(pm.vertices[k], pm.vertices[k + 1], pm.vertices[k + 2]);
            }

            var uvs = new Vector2[vertexCount];
            if (pm.uvs != null && pm.uvs.Length >= vertexCount * 2)
            {
                for (int i = 0; i < vertexCount; i++)
                {
                    int k = i * 2;
                    uvs[i] = new Vector2(pm.uvs[k], pm.uvs[k + 1]);
                }
            }

            var mesh = new Mesh { name = pm.name };
            if (vertexCount > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.uv = uvs;

            if (pm.subMeshes != null && pm.subMeshes.Length > 0)
            {
                mesh.subMeshCount = pm.subMeshes.Length;
                for (int s = 0; s < pm.subMeshes.Length; s++)
                {
                    int start = Mathf.Max(0, pm.subMeshes[s].indexStart);
                    int count = Mathf.Max(0, pm.subMeshes[s].indexCount);
                    if (start + count > pm.indices.Length) count = Mathf.Max(0, pm.indices.Length - start);
                    count -= count % 3;
                    var triangles = new int[count];
                    Array.Copy(pm.indices, start, triangles, 0, count);
                    mesh.SetTriangles(triangles, s, false);
                }
            }
            else
            {
                mesh.SetTriangles(pm.indices, 0, false);
            }

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ============================================================
        //  数据模型（与 extract_original_scene.py 输出一致）
        // ============================================================

        [Serializable]
        public class OScene
        {
            public string name;
            public string sourceLevel;
            public int vertexCount;
            public float[] vertices;
            public float[] uvs;
            public int[] indices;
            public OSceneSubMesh[] subMeshes;
            public OSceneMaterial[] materials;
            public OScenePropMesh[] propMeshes;
            public OSceneProp[] props;
            public OSceneArena arena;
        }

        [Serializable]
        public class OSceneSubMesh
        {
            public int indexStart;
            public int indexCount;
            public int material;
        }

        [Serializable]
        public class OSceneMaterial
        {
            public string name;
            public float[] color;
            public string texture;
        }

        [Serializable]
        public class OScenePropMesh
        {
            public string name;
            public int vertexCount;
            public float[] vertices;
            public float[] uvs;
            public int[] indices;
            public OSceneSubMesh[] subMeshes;
        }

        [Serializable]
        public class OSceneProp
        {
            public string name;
            public int mesh;
            public float[] pos;
            public float[] rot;
            public float[] scale;
            public int material;
            public string materialName;
        }

        [Serializable]
        public class OSceneArena
        {
            public float[] center;
            public float radius;
        }
    }
}
