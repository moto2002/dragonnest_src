using UnityEngine;
using NewFramework.Core;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P10-4/P10-5 原生资源接线自测。
    /// 调用：Play 模式下 execute_code → NewFramework.OriginalRes.NativeResIntegrationTest.RunAll()
    ///
    /// 覆盖：
    ///   P10-4：原生模型 prefab 实例化（SMR / 骨骼路径标记）、运行时 OriginalAnimPlayer
    ///          驱动原生骨骼、原生 FX prefab（legacy Animation + clip）、关闭开关后回退 null；
    ///   P10-5：原生 Animator + AnimationClip 骨骼动画（敌人 rig 归位 / 玩家职业映射 / 循环）、
    ///          Resources 进包清单（NativeResManifest）。
    /// </summary>
    public static class NativeResIntegrationTest
    {
        public static void RunAll()
        {
            int pass = 0, total = 0;
            void Check(bool ok, string what)
            {
                total++;
                if (ok) { pass++; Debug.Log("[P10-5] PASS " + what); }
                else { XDebug.singleton.AddErrorLog("[P10-5] FAIL " + what); }
            }
            void Kill(GameObject go)
            {
                if (go == null) return;
                if (Application.isPlaying) Object.Destroy(go);
                else Object.DestroyImmediate(go);
            }

            bool prev = NativeResProvider.Enabled;
            NativeResProvider.Enabled = true;

            const string modelName = "monster_goblin_green";
            GameObject root = NativeResProvider.TryBuildModel(modelName, null);
            Check(root != null, "原生模型 prefab 实例化：" + modelName);
            if (root != null)
            {
                var smr = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                Check(smr != null, "原生模型含 SkinnedMeshRenderer");
                if (smr != null)
                {
                    Check(smr.sharedMesh != null, "SMR.sharedMesh 非空");
                    Check(smr.bones != null && smr.bones.Length >= 20, "SMR.bones 数量=" + (smr.bones != null ? smr.bones.Length : 0));
                }
                var tags = root.GetComponentsInChildren<OriginalBonePath>(true);
                Check(tags != null && tags.Length >= 20, "OriginalBonePath 数量=" + (tags != null ? tags.Length : 0));

                var ap = root.AddComponent<OriginalAnimPlayer>();
                bool played = ap.Play("Monster_goblin_idle", true);
                Check(played, "OriginalAnimPlayer 在原版骨骼上绑定 idle");
                if (played && smr != null && smr.bones != null && smr.bones.Length > 0)
                {
                    Transform[] bones = smr.bones;
                    int n = bones.Length;
                    var q0 = new Quaternion[n];
                    var p0 = new Vector3[n];
                    ap.ApplyAt(0f);
                    for (int i = 0; i < n; i++) { q0[i] = bones[i].localRotation; p0[i] = bones[i].localPosition; }
                    ap.ApplyAt(ap.Duration * 0.5f);
                    int changed = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (Quaternion.Angle(q0[i], bones[i].localRotation) > 0.1f
                            || (p0[i] - bones[i].localPosition).sqrMagnitude > 1e-8f) changed++;
                    }
                    Check(changed > 0, "原生骨骼随运行时轨道变化 骨骼数=" + changed + "/" + n);
                }

                // ---------- P10-5 原生骨骼动画 ----------
                var nativePlayer = NativeResProvider.CreateClipPlayer(modelName, root);
                Check(nativePlayer != null, "原生 clip 播放器创建（同 rig 控制器解析）");
                if (nativePlayer != null)
                {
                    Check(nativePlayer.HasClip("Monster_goblin_idle"), "原生控制器含 idle 状态");
                    Check(nativePlayer.HasClip("Monster_goblin_run"), "goblin run 已归位到代表控制器");
                    var animator = root.GetComponent<Animator>();
                    Check(animator != null && animator.runtimeAnimatorController != null, "模型挂载 Animator + 控制器");
                    if (animator != null && smr != null && smr.bones != null && smr.bones.Length > 0)
                    {
                        ap.Stop();
                        bool nativePlayed = nativePlayer.Play("Monster_goblin_idle", true);
                        Check(nativePlayed, "原生 Animator 播放 idle");
                        Transform[] bones = smr.bones;
                        var qn = new Quaternion[bones.Length];
                        for (int i = 0; i < bones.Length; i++) qn[i] = bones[i].localRotation;
                        for (int k = 0; k < 6; k++) animator.Update(0.1f);
                        int changed = 0;
                        for (int i = 0; i < bones.Length; i++)
                            if (Quaternion.Angle(qn[i], bones[i].localRotation) > 0.1f) changed++;
                        Check(changed > 0, "原生骨骼随 Animator 变化 骨骼数=" + changed + "/" + bones.Length);
                        Check(animator.GetCurrentAnimatorStateInfo(0).loop, "idle 状态为循环（loopTime）");
                        bool atk = nativePlayer.Play("Monster_goblin_attack", false);
                        Check(atk, "原生 Animator 播放 attack");
                        animator.Update(0.01f); // 让 Animator 刷新到新状态再读 loop 标记
                        Check(!animator.GetCurrentAnimatorStateInfo(0).loop, "attack 状态非循环");
                        nativePlayer.Stop();
                    }
                }
            }

            // 玩家：各职业技能骨骼名不同，需映射到本职业 clip（warrior 命名 → 职业真版）
            const string playerModel = "player_archer_ranger_master";
            GameObject proot = NativeResProvider.TryBuildModel(playerModel, null);
            Check(proot != null, "玩家原生模型：" + playerModel);
            if (proot != null)
            {
                var pc = NativeResProvider.CreateClipPlayer(playerModel, proot);
                Check(pc != null, "玩家原生 clip 播放器（职业控制器）");
                if (pc != null)
                {
                    Check(pc.HasClip("Player_archer_idle"), "玩家控制器含职业 idle 状态");
                    Check(pc.HasClip("Player_archer_hit_fly_knockback"), "玩家控制器含职业受击链状态");
                    var pa = proot.GetComponent<Animator>();
                    Transform[] all = proot.GetComponentsInChildren<Transform>(true);
                    var pq = new Quaternion[all.Length];
                    for (int i = 0; i < all.Length; i++) pq[i] = all[i].localRotation;
                    bool pok = pc.Play("Player_archer_idle", true);
                    Check(pok, "玩家原生 Animator 播放职业 idle");
                    if (pa != null)
                    {
                        for (int k = 0; k < 6; k++) pa.Update(0.1f);
                    }
                    int changed = 0;
                    for (int i = 0; i < all.Length; i++)
                        if (Quaternion.Angle(pq[i], all[i].localRotation) > 0.1f) changed++;
                    Check(changed > 0, "玩家原生骨骼随 Animator 变化 骨骼数=" + changed + "/" + all.Length);
                    pc.Stop();
                }
            }

            const string fxKey = "koboldwarrior_att";
            GameObject fx = NativeResProvider.TryBuildFx(fxKey);
            Check(fx != null, "原生 FX prefab 实例化：" + fxKey);
            if (fx != null)
            {
                var an = fx.GetComponent<Animation>();
                Check(an != null && an.clip != null, "FX 含 Animation + clip");
                Check(an != null && an.clip != null && an.clip.legacy, "FX clip 为 legacy");
                var mr = fx.GetComponentInChildren<MeshRenderer>(true);
                Check(mr != null && mr.sharedMaterial != null, "FX 含 MeshRenderer + 材质");
            }

            // ---------- P10-5 进包清单 ----------
            var manifest = Resources.Load<NativeResManifest>("NativeResManifest");
            Check(manifest != null, "Resources 进包清单存在");
            if (manifest != null)
            {
                int modelCount = manifest.Models != null ? manifest.Models.Length : 0;
                int withCtrl = 0;
                if (manifest.Models != null)
                    for (int i = 0; i < manifest.Models.Length; i++)
                        if (manifest.Models[i] != null && manifest.Models[i].Controller != null) withCtrl++;
                Check(modelCount >= 16, "清单模型数=" + modelCount);
                Check(withCtrl == modelCount, "清单全部模型含控制器 " + withCtrl + "/" + modelCount);
                Check(manifest.Fx != null && manifest.Fx.Length > 0, "清单 FX 数=" + (manifest.Fx != null ? manifest.Fx.Length : 0));
            }

            NativeResProvider.Enabled = false;
            Check(NativeResProvider.TryBuildModel(modelName, null) == null, "关闭后模型返回 null");
            Check(NativeResProvider.TryBuildFx(fxKey) == null, "关闭后 FX 返回 null");
            NativeResProvider.Enabled = prev;

            Kill(root);
            Kill(proot);
            Kill(fx);
            Debug.Log("[P10-5] 原生资源接线测试 PASS " + pass + "/" + total);
        }
    }
}
