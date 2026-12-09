using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.EditorTools.OriginalRes
{
    /// <summary>
    /// P10-2 动画原生化导入器：.oanim.json → Unity AnimationClip（可编辑曲线）。
    ///
    /// 依赖 P10-1 生成的模型 prefab（Assets/Generated/OriginalRes/&lt;模型&gt;/&lt;模型&gt;.prefab）：
    /// 逐个动画用轨道 TOS 路径与各模型骨骼路径做命中率比较，选最匹配 rig，
    /// 再把轨道转成 Transform 曲线（m_LocalPosition/m_LocalRotation/m_LocalScale）。
    ///
    /// 输出：
    ///   Assets/Generated/OriginalRes/&lt;模型&gt;/anims/&lt;clip&gt;.anim
    ///   Assets/Generated/OriginalRes/&lt;模型&gt;/&lt;模型&gt;.controller（全部 clip 各一状态，便于预览）
    ///
    /// 曲线采用线性切线，与运行时 OriginalAnimPlayer 的通道线性采样一致；
    /// 四元数做符号连续处理（避免分量翻转导致自旋）。运行时 JSON 链不动。
    /// </summary>
    public static class OriginalAnimImporter
    {
        private const string GenRoot = "Assets/Generated/OriginalRes";

        /// <summary>轨道路径命中率阈值：低于此值判定不属于该 rig（如 Main_Camera_*）。</summary>
        private const float MinMatchRatio = 0.8f;

        private sealed class RigInfo
        {
            public string Model;
            public HashSet<string> TosPaths = new HashSet<string>();
            public Dictionary<string, string> TosToHierarchy = new Dictionary<string, string>();
        }

        [MenuItem("Tools/OriginalRes/Import All Anims")]
        public static void ImportAll()
        {
            var rigs = LoadRigs();
            if (rigs.Count == 0)
            {
                Debug.LogError("[AnimImporter] 未找到模型 prefab，请先执行 Tools/OriginalRes/Import All Models");
                return;
            }

            string animDir = Path.Combine(OriginalResLoader.Root, "anims");
            if (!Directory.Exists(animDir))
            {
                Debug.LogError("[AnimImporter] 动画目录不存在: " + animDir);
                return;
            }

            var byModel = new Dictionary<string, List<AnimationClip>>();
            var assigned = new Dictionary<string, int>();
            CleanupGenerated(rigs);
            int ok = 0, skipped = 0, fail = 0;
            foreach (string f in Directory.GetFiles(animDir, "*.oanim.json"))
            {
                string name = Path.GetFileName(f);
                name = name.Substring(0, name.Length - ".oanim.json".Length);
                try
                {
                    string model;
                    var clip = ImportOne(name, rigs, assigned, out model);
                    if (clip == null) { skipped++; continue; }
                    ok++;
                    assigned[model] = (assigned.TryGetValue(model, out var c0) ? c0 : 0) + 1;
                    if (!byModel.TryGetValue(model, out var list))
                    {
                        list = new List<AnimationClip>();
                        byModel[model] = list;
                    }
                    list.Add(clip);
                }
                catch (System.Exception ex)
                {
                    fail++;
                    Debug.LogError("[AnimImporter] 异常 " + name + ": " + ex.Message);
                }
            }

            AssetDatabase.SaveAssets();
            foreach (var kv in byModel) BuildController(kv.Key, kv.Value);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AnimImporter] 全量导入完成 anim=" + ok + " skip=" + skipped + " fail=" + fail
                      + "（skip=非角色 rig，如 Main_Camera_*）");
        }

        [MenuItem("Tools/OriginalRes/Import Single Anim")]
        public static void ImportSingle()
        {
            string name = "Monster_goblin_idle";
            foreach (var obj in Selection.objects)
            {
                string p = AssetDatabase.GetAssetPath(obj);
                if (!string.IsNullOrEmpty(p) && p.Contains(".oanim.json"))
                {
                    name = Path.GetFileName(p);
                    name = name.Substring(0, name.Length - ".oanim.json".Length);
                }
            }
            var rigs = LoadRigs();
            string model;
            var clip = ImportOne(name, rigs, new Dictionary<string, int>(), out model);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AnimImporter] 单动画导入 " + name + " → " + (clip != null ? model + "/anims/" : "跳过"));
        }

        /// <summary>清理上次生成物（所有模型目录的 anims + controller + 玩家共享控制器），保证全量导入幂等。</summary>
        private static void CleanupGenerated(List<RigInfo> rigs)
        {
            if (Directory.Exists(GenRoot))
            {
                foreach (string d in Directory.GetDirectories(GenRoot))
                {
                    string model = Path.GetFileName(d);
                    if (model == "FX") continue;
                    string anims = GenRoot + "/" + model + "/anims";
                    if (AssetDatabase.IsValidFolder(anims)) AssetDatabase.DeleteAsset(anims);
                    string ctrl = GenRoot + "/" + model + "/" + model + ".controller";
                    if (File.Exists(ctrl)) AssetDatabase.DeleteAsset(ctrl);
                }
            }
            string shared = GenRoot + "/_player.controller";
            if (File.Exists(shared)) AssetDatabase.DeleteAsset(shared);
        }

        private static List<RigInfo> LoadRigs()
        {
            var rigs = new List<RigInfo>();
            if (!Directory.Exists(GenRoot)) return rigs;
            foreach (string d in Directory.GetDirectories(GenRoot))
            {
                string model = Path.GetFileName(d);
                string prefabPath = GenRoot + "/" + model + "/" + model + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null) continue;

                var rig = new RigInfo { Model = model };
                var tags = prefab.GetComponentsInChildren<OriginalBonePath>(true);
                foreach (var tag in tags)
                {
                    string tos = tag.Path ?? "";
                    string hier = HierarchyPath(prefab.transform, tag.transform);
                    if (tos.Length > 0) rig.TosPaths.Add(tos);
                    if (!rig.TosToHierarchy.ContainsKey(tos)) rig.TosToHierarchy[tos] = hier;
                }
                rigs.Add(rig);
            }
            return rigs;
        }

        /// <summary>相对 prefab 根的层级路径（Unity 曲线绑定路径格式，根为空串）。</summary>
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

        private static AnimationClip ImportOne(string animName, List<RigInfo> rigs,
                                               Dictionary<string, int> assigned, out string model)
        {
            model = null;
            var anim = OriginalResLoader.LoadAnim(animName);
            if (anim == null || anim.tracks == null || anim.tracks.Length == 0) return null;

            RigInfo best = null;
            float bestRatio = 0f;
            int bestAssigned = -1;
            foreach (var rig in rigs)
            {
                int hit = 0, total = 0;
                foreach (var t in anim.tracks)
                {
                    if (t == null || t.ch == null || t.ch.Length == 0) continue;
                    total++;
                    string p = t.p ?? "";
                    if (p.Length == 0 || rig.TosPaths.Contains(p)) hit++;
                }
                if (total == 0) continue;
                float ratio = (float)hit / total;
                int ac = assigned.TryGetValue(rig.Model, out var c) ? c : 0;
                // P10-5：同命中率时优先「已分配 clip 更多」的 rig，使同一 rig 家族的动画
                // 全部落到同一个代表模型（避免 goblin_run 等按名字前缀漂移到其它变体目录，
                // 导致原生控制器缺状态）。仍然平票按模型名序数，保证幂等。
                bool better;
                if (best == null) better = true;
                else if (ratio > bestRatio + 1e-6f) better = true;
                else if (ratio < bestRatio - 1e-6f) better = false;
                else if (ac != bestAssigned) better = ac > bestAssigned;
                else better = string.CompareOrdinal(rig.Model, best.Model) < 0;
                if (better)
                {
                    bestRatio = ratio;
                    best = rig;
                    bestAssigned = ac;
                }
            }
            if (best == null || bestRatio < MinMatchRatio) return null;
            model = best.Model;

            var clip = new AnimationClip { name = anim.name != null ? anim.name : animName, frameRate = anim.sampleRate > 0f ? anim.sampleRate : 30f };
            clip.wrapMode = anim.loop ? WrapMode.Loop : WrapMode.ClampForever;

            int curves = 0;
            foreach (var t in anim.tracks)
            {
                if (t == null || t.ch == null || t.ch.Length == 0) continue;
                string tos = t.p ?? "";
                string path;
                if (tos.Length == 0) path = "";
                else if (!best.TosToHierarchy.TryGetValue(tos, out path)) continue;

                if (t.a == 2) curves += AddRotation(clip, path, t);
                else if (t.a == 1) curves += AddVector(clip, path, t, "m_LocalPosition", 3);
                else if (t.a == 3) curves += AddVector(clip, path, t, "m_LocalScale", 3);
            }
            if (curves == 0) return null;

            string dir = GenRoot + "/" + best.Model + "/anims";
            Directory.CreateDirectory(dir);
            string assetPath = dir + "/" + clip.name + ".anim";
            AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(clip, assetPath);
            var loaded = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (loaded != null)
            {
                // P10-5：Animator 的循环由 AnimationClipSettings.loopTime 决定
                // （clip.wrapMode 只对 legacy Animation 生效），这里按 .oanim loop 标记写入。
                var settings = AnimationUtility.GetAnimationClipSettings(loaded);
                settings.loopTime = anim.loop;
                AnimationUtility.SetAnimationClipSettings(loaded, settings);
                EditorUtility.SetDirty(loaded);
            }
            return loaded;
        }

        private static int AddVector(AnimationClip clip, string path, OriginalResLoader.OAnimTrack t, string prop, int chCount)
        {
            string[] suffix = { ".x", ".y", ".z" };
            int added = 0;
            for (int c = 0; c < chCount && c < t.ch.Length; c++)
            {
                var curve = BuildCurve(t.ch[c]);
                if (curve == null) continue;
                clip.SetCurve(path, typeof(Transform), prop + suffix[c], curve);
                added++;
            }
            return added;
        }

        /// <summary>四元数轨道：按时间并集采样 4 分量、归一化 + 符号连续，再写 4 条曲线。</summary>
        private static int AddRotation(AnimationClip clip, string path, OriginalResLoader.OAnimTrack t)
        {
            var times = new SortedSet<float>();
            for (int c = 0; c < 4 && c < t.ch.Length; c++)
            {
                var k = t.ch[c] != null ? t.ch[c].k : null;
                if (k == null) continue;
                for (int i = 0; i + 1 < k.Length; i += 2) times.Add(k[i]);
            }
            if (times.Count == 0)
            {
                // 常值旋转（无关键帧）
                var q0 = new Quaternion(
                    t.ch.Length > 0 && t.ch[0] != null ? t.ch[0].c : 0f,
                    t.ch.Length > 1 && t.ch[1] != null ? t.ch[1].c : 0f,
                    t.ch.Length > 2 && t.ch[2] != null ? t.ch[2].c : 0f,
                    t.ch.Length > 3 && t.ch[3] != null ? t.ch[3].c : 1f);
                if (!NormalizeQuat(ref q0)) return 0;
                string[] sfx0 = { ".x", ".y", ".z", ".w" };
                float[] v0 = { q0.x, q0.y, q0.z, q0.w };
                for (int c = 0; c < 4; c++)
                    clip.SetCurve(path, typeof(Transform), "m_LocalRotation" + sfx0[c], ConstantCurve(v0[c]));
                return 4;
            }

            var xs = new List<Keyframe>(); var ys = new List<Keyframe>(); var zs = new List<Keyframe>(); var ws = new List<Keyframe>();
            Quaternion prev = Quaternion.identity;
            bool hasPrev = false;
            foreach (float time in times)
            {
                var q = new Quaternion(
                    OriginalResLoader.SampleChannel(Ch(t, 0), time),
                    OriginalResLoader.SampleChannel(Ch(t, 1), time),
                    OriginalResLoader.SampleChannel(Ch(t, 2), time),
                    OriginalResLoader.SampleChannel(Ch(t, 3), time));
                if (!NormalizeQuat(ref q)) continue;
                if (hasPrev && Quaternion.Dot(prev, q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                prev = q; hasPrev = true;
                xs.Add(new Keyframe(time, q.x));
                ys.Add(new Keyframe(time, q.y));
                zs.Add(new Keyframe(time, q.z));
                ws.Add(new Keyframe(time, q.w));
            }
            if (xs.Count == 0) return 0;

            string[] sfx = { ".x", ".y", ".z", ".w" };
            var lists = new List<Keyframe>[] { xs, ys, zs, ws };
            for (int c = 0; c < 4; c++)
                clip.SetCurve(path, typeof(Transform), "m_LocalRotation" + sfx[c], LinearCurve(lists[c]));
            return 4;
        }

        private static OriginalResLoader.OAnimChannel Ch(OriginalResLoader.OAnimTrack t, int i)
        {
            return i < t.ch.Length ? t.ch[i] : null;
        }

        private static bool NormalizeQuat(ref Quaternion q)
        {
            float m = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (m < 1e-8f) return false;
            float inv = 1f / Mathf.Sqrt(m);
            q = new Quaternion(q.x * inv, q.y * inv, q.z * inv, q.w * inv);
            return true;
        }

        private static AnimationCurve BuildCurve(OriginalResLoader.OAnimChannel ch)
        {
            if (ch == null) return null;
            var k = ch.k;
            if (k == null || k.Length < 2) return ConstantCurve(ch.c);
            var keys = new List<Keyframe>();
            for (int i = 0; i + 1 < k.Length; i += 2) keys.Add(new Keyframe(k[i], k[i + 1]));
            if (keys.Count == 0) return ConstantCurve(ch.c);
            return LinearCurve(keys);
        }

        /// <summary>常值曲线：单关键帧（不能补 t=1 的第二帧，否则会把 clip 时长撑到 1s）。</summary>
        private static AnimationCurve ConstantCurve(float v)
        {
            return new AnimationCurve(new[] { new Keyframe(0f, v) });
        }

        private static AnimationCurve LinearCurve(List<Keyframe> keys)
        {
            var curve = new AnimationCurve(keys.ToArray());
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
            return curve;
        }

        /// <summary>为模型生成/刷新 AnimatorController：每个 clip 一个状态，便于直接拖到 prefab 预览。</summary>
        private static void BuildController(string model, List<AnimationClip> clips)
        {
            if (clips == null || clips.Count == 0) return;
            BuildControllerAtPath(GenRoot + "/" + model + "/" + model + ".controller", clips);
        }

        private static void BuildControllerAtPath(string path, List<AnimationClip> clips)
        {
            AssetDatabase.DeleteAsset(path);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = controller.layers.Length > 0 ? controller.layers[0].stateMachine : null;
            if (sm == null) return;
            foreach (var clip in clips)
            {
                if (clip == null) continue;
                var state = sm.AddState(clip.name);
                state.motion = clip;
            }
            EditorUtility.SetDirty(controller);
        }
    }
}
