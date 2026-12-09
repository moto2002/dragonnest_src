using UnityEngine;
using UnityEditor;
using System.IO;
using NewFramework.OriginalRes;

namespace NewFramework.EditorTools.OriginalRes
{
    /// <summary>
    /// P10-1 离线资源原生化导入器（Editor 工具）：.omodel.json → Unity 可编辑原生资产。
    ///
    /// 输出 Assets/Generated/OriginalRes/&lt;模型名&gt;/：
    ///   textures/*.png   贴图原文件复制（走 Unity TextureImporter）
    ///   meshes/*.asset   Mesh 资产（顶点/法线/UV/蒙皮权重/bindposes）
    ///   mats/*.mat       Standard 材质（引用导入贴图）
    ///   &lt;模型名&gt;.prefab   骨骼层级 + SkinnedMeshRenderer/MeshRenderer
    ///
    /// 运行时 JSON 链（OriginalResLoader）不动，双轨并存；原生 prefab 供可视化编辑/预览。
    /// </summary>
    public static class OriginalModelImporter
    {
        private const string OutRoot = "Assets/Generated/OriginalRes";

        [MenuItem("Tools/OriginalRes/Import All Models")]
        public static void ImportAll()
        {
            string modelsDir = Path.Combine(OriginalResLoader.Root, "models");
            if (!Directory.Exists(modelsDir))
            {
                Debug.LogError("[ModelImporter] 模型目录不存在: " + modelsDir);
                return;
            }

            int ok = 0, fail = 0;
            foreach (string f in Directory.GetFiles(modelsDir, "*.omodel.json"))
            {
                string fileName = Path.GetFileName(f);
                string name = fileName.Substring(0, fileName.Length - ".omodel.json".Length);
                try
                {
                    if (ImportOne(name)) ok++;
                    else { fail++; Debug.LogError("[ModelImporter] 导入失败: " + name); }
                }
                catch (System.Exception ex)
                {
                    fail++;
                    Debug.LogError("[ModelImporter] 异常 " + name + ": " + ex.Message);
                }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ModelImporter] 全量导入完成 ok=" + ok + " fail=" + fail);
        }

        [MenuItem("Tools/OriginalRes/Import Single Model")]
        public static void ImportSingle()
        {
            // 用选中资源路径或默认 goblin 演示单模型导入
            string name = "monster_goblin_green";
            foreach (var obj in Selection.objects)
            {
                string p = AssetDatabase.GetAssetPath(obj);
                if (!string.IsNullOrEmpty(p) && p.Contains(".omodel.json"))
                {
                    name = Path.GetFileName(p);
                    name = name.Substring(0, name.Length - ".omodel.json".Length);
                }
            }
            bool ok = ImportOne(name);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ModelImporter] 单模型导入 " + name + " → " + (ok ? "成功" : "失败"));
        }

        public static bool ImportOne(string name)
        {
            OriginalResLoader.OModel model = OriginalResLoader.LoadModel(name);
            if (model == null || model.bones == null || model.bones.Length == 0) return false;

            string dir = (OutRoot + "/" + name).Replace('\\', '/');
            string texDir = dir + "/textures";
            string meshDir = dir + "/meshes";
            string matDir = dir + "/mats";
            Directory.CreateDirectory(texDir);
            Directory.CreateDirectory(meshDir);
            Directory.CreateDirectory(matDir);

            // 1) 贴图：原文件复制进工程（Unity 原生导入管线，可编辑 sRGB/mip/压缩）
            var texCache = new System.Collections.Generic.Dictionary<string, Texture2D>();
            if (model.meshes != null)
            {
                foreach (var m in model.meshes)
                {
                    if (string.IsNullOrEmpty(m.texture)) continue;
                    if (texCache.ContainsKey(m.texture)) continue;
                    string src = Path.Combine(OriginalResLoader.Root, m.texture.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(src))
                    {
                        Debug.LogWarning("[ModelImporter] 贴图缺失 " + src);
                        continue;
                    }
                    string dst = texDir + "/" + Path.GetFileName(m.texture);
                    File.Copy(src, dst, true);
                    AssetDatabase.ImportAsset(dst);
                    texCache[m.texture] = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
                }
            }

            // 2) 骨骼层级（两遍建树，同运行时 BuildModel：骨骼列表不保证父级在前）
            var rootGo = new GameObject("OriginalModel_" + name);
            var boneTransforms = new Transform[model.bones.Length];
            for (int i = 0; i < model.bones.Length; i++)
            {
                var b = model.bones[i];
                var go = new GameObject(string.IsNullOrEmpty(b.name) ? "bone_" + i : b.name);
                var t = go.transform;
                t.localPosition = ToVector3(b.t);
                t.localRotation = ToQuaternion(b.q);
                t.localScale = ToVector3(b.s, 1f);
                var bp = go.AddComponent<OriginalBonePath>();
                bp.Path = b.path ?? "";
                boneTransforms[i] = t;
            }
            for (int i = 0; i < model.bones.Length; i++)
            {
                int p = model.bones[i].parent;
                var t = boneTransforms[i];
                if (p >= 0 && p < boneTransforms.Length && boneTransforms[p] != null && p != i)
                    t.SetParent(boneTransforms[p], false);
                else
                    t.SetParent(rootGo.transform, false);
            }

            // 3) 网格 → Mesh 资产 + 材质 → .mat（引用导入贴图）+ 渲染器
            if (model.meshes != null)
            {
                foreach (var m in model.meshes)
                {
                    string meshName = string.IsNullOrEmpty(m.name) ? "mesh" : m.name;
                    Mesh mesh = OriginalResLoader.BuildMesh(m);
                    if (mesh == null)
                    {
                        Debug.LogWarning("[ModelImporter] 网格构建失败 " + name + "/" + meshName);
                        continue;
                    }
                    string meshPath = meshDir + "/" + meshName + ".asset";
                    AssetDatabase.CreateAsset(mesh, meshPath);
                    Mesh meshAsset = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);

                    Material mat = new Material(Shader.Find("Standard"));
                    mat.name = meshName + "_mat";
                    if (!string.IsNullOrEmpty(m.texture) && texCache.TryGetValue(m.texture, out var tex) && tex != null)
                        mat.mainTexture = tex;
                    string matPath = matDir + "/" + meshName + "_mat.mat";
                    AssetDatabase.CreateAsset(mat, matPath);
                    Material matAsset = AssetDatabase.LoadAssetAtPath<Material>(matPath);

                    var go = new GameObject(meshName);
                    go.transform.SetParent(rootGo.transform, false);

                    if (m.boneMap != null && m.boneMap.Length > 0 && m.bindposes != null && m.bindposes.Length > 0)
                    {
                        var smr = go.AddComponent<SkinnedMeshRenderer>();
                        smr.sharedMesh = meshAsset;
                        smr.sharedMaterial = matAsset;
                        var bones = new Transform[m.boneMap.Length];
                        for (int i = 0; i < bones.Length; i++)
                        {
                            int bi = m.boneMap[i];
                            bones[i] = (bi >= 0 && bi < boneTransforms.Length && boneTransforms[bi] != null)
                                ? boneTransforms[bi] : rootGo.transform;
                        }
                        smr.bones = bones;
                        smr.rootBone = bones.Length > 0 ? bones[0] : rootGo.transform;
                        smr.updateWhenOffscreen = true;
                    }
                    else
                    {
                        go.AddComponent<MeshFilter>().sharedMesh = meshAsset;
                        go.AddComponent<MeshRenderer>().sharedMaterial = matAsset;
                    }
                }
            }

            // 4) prefab 落盘
            string prefabPath = dir + "/" + name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(rootGo, prefabPath);
            Object.DestroyImmediate(rootGo);
            Debug.Log("[ModelImporter] " + name + " → " + prefabPath
                      + "（bones=" + model.bones.Length + ", meshes=" + (model.meshes?.Length ?? 0) + "）");
            return true;
        }

        private static Vector3 ToVector3(float[] v)
        {
            return v != null && v.Length >= 3 ? new Vector3(v[0], v[1], v[2]) : Vector3.zero;
        }

        private static Vector3 ToVector3(float[] v, float defW)
        {
            return v != null && v.Length >= 3 ? new Vector3(v[0], v[1], v[2]) : new Vector3(defW, defW, defW);
        }

        private static Quaternion ToQuaternion(float[] q)
        {
            return q != null && q.Length >= 4 ? new Quaternion(q[0], q[1], q[2], q[3]) : Quaternion.identity;
        }
    }
}
