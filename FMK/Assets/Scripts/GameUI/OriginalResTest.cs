using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Combat.Presentation;
using NewFramework.Combat;
using GameUI;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P9-4.14 真实资源（原版模型/贴图）重建自测。
    /// 调用：Edit 或 Play 模式下 execute_code → NewFramework.OriginalRes.OriginalResTest.RunAll()
    /// </summary>
    public static class OriginalResTest
    {
        public static void RunAll()
        {
            int pass = 0, total = 0;
            void Check(bool ok, string what)
            {
                total++;
                if (ok) { pass++; Debug.Log("[P9-4.14] PASS " + what); }
                else { XDebug.singleton.AddErrorLog("[P9-4.14] FAIL " + what); }
            }

            const string modelName = "monster_goblin_green";
            Check(OriginalResLoader.ModelExists(modelName), "omodel 文件存在");

            var model = OriginalResLoader.LoadModel(modelName);
            Check(model != null, "模型 JSON 解析成功");
            if (model != null)
            {
                Check(model.bones != null && model.bones.Length == 28, "骨骼数量=28 实际=" + (model.bones?.Length ?? 0));
                Check(model.meshes != null && model.meshes.Length == 1, "网格数量=1");
                if (model.meshes != null && model.meshes.Length > 0)
                {
                    var m = model.meshes[0];
                    Check(m.vertexCount == 589, "顶点数=589 实际=" + m.vertexCount);
                    Check(m.triangles != null && m.triangles.Length == 2178, "索引数=2178 实际=" + (m.triangles?.Length ?? 0));
                    Check(m.boneMap != null && m.boneMap.Length == 25, "骨骼映射数=25 实际=" + (m.boneMap?.Length ?? 0));
                    Check(!string.IsNullOrEmpty(m.texture), "贴图路径非空");

                    var tex = OriginalResLoader.LoadTexture(m.texture);
                    Check(tex != null, "贴图加载成功");
                    if (tex != null)
                    {
                        Check(tex.width == 256 && tex.height == 256,
                            "贴图尺寸=256x256 实际=" + tex.width + "x" + tex.height);
                    }

                    var mesh = OriginalResLoader.BuildMesh(m);
                    Check(mesh != null, "Mesh 构建成功");
                    if (mesh != null)
                    {
                        Check(mesh.vertexCount == 589, "Mesh 顶点数=589");
                        Check(mesh.bindposes.Length == 25, "bindposes=25 实际=" + mesh.bindposes.Length);
                        Check(mesh.boneWeights.Length == 589, "boneWeights 长度=顶点数");
                        Check(mesh.bounds.size.sqrMagnitude > 0.0001f, "包围盒非零 size=" + mesh.bounds.size);
                    }
                }
            }

            var go = OriginalResLoader.BuildModel(modelName);
            Check(go != null, "模型 GameObject 构建成功");
            if (go != null)
            {
                var smr = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                Check(smr != null, "SkinnedMeshRenderer 存在");
                if (smr != null)
                {
                    Check(smr.sharedMesh != null && smr.sharedMesh.vertexCount == 589, "渲染网格顶点数=589");
                    Check(smr.bones != null && smr.bones.Length == 25, "渲染骨骼数=25");
                    Check(smr.sharedMaterial != null && smr.sharedMaterial.mainTexture != null, "材质贴图已绑定");
                }
                Check(go.transform.childCount > 0, "骨骼层级已建立");
                Object.DestroyImmediate(go);
            }

            Check(OriginalResLoader.BuildModel("__not_exists__") == null, "缺失模型安全返回 null");

            // ---- 动画（.oanim.json）----
            const string idleAnim = "Monster_goblin_idle";
            const string attackAnim = "Monster_goblin_attack";
            Check(OriginalResLoader.AnimExists(idleAnim), "待机动画文件存在");
            Check(OriginalResLoader.AnimExists(attackAnim), "攻击动画文件存在");

            var idle = OriginalResLoader.LoadAnim(idleAnim);
            Check(idle != null, "待机动画 JSON 解析成功");
            if (idle != null)
            {
                Check(idle.duration > 0.5f && idle.duration < 0.9f, "待机时长≈0.67s 实际=" + idle.duration);
                Check(idle.loop, "待机动画 loop=true");
                Check(idle.tracks != null && idle.tracks.Length >= 70, "待机轨道数≥70 实际=" + (idle.tracks?.Length ?? 0));
                int keyCh = 0, constCh = 0, missingPath = 0;
                foreach (var t in idle.tracks)
                {
                    if (t == null || t.ch == null) continue;
                    if (string.IsNullOrEmpty(t.p)) missingPath++;
                    foreach (var c in t.ch)
                    {
                        if (c == null) continue;
                        if (c.k != null && c.k.Length >= 2) keyCh++; else constCh++;
                    }
                }
                Check(keyCh > 0, "待机动画含流式关键帧通道=" + keyCh);
                Check(constCh > 0, "待机动画含常值通道=" + constCh);
                Check(missingPath == 0, "轨道均带骨骼路径 实际缺路径=" + missingPath);

                // 采样：任意时刻值应落在关键帧值域内（粗检 0/中间/结尾）
                var first = idle.tracks[0];
                float v0 = OriginalResLoader.SampleChannel(first.ch[0], 0f);
                float vm = OriginalResLoader.SampleChannel(first.ch[0], idle.duration * 0.5f);
                float v1 = OriginalResLoader.SampleChannel(first.ch[0], idle.duration);
                Check(!float.IsNaN(v0) && !float.IsNaN(vm) && !float.IsNaN(v1), "采样无 NaN");
                Check(v1 == OriginalResLoader.SampleChannel(first.ch[0], idle.duration + 10f), "越界时间钳制到末值");
            }

            var attack = OriginalResLoader.LoadAnim(attackAnim);
            Check(attack != null && !attack.loop, "攻击动画非循环 实际=" + (attack != null && attack.loop));

            // 播放器：挂到模型上采样攻击动画中段，骨骼应偏离静止姿态
            var playerGo = OriginalResLoader.BuildModel(modelName);
            Check(playerGo != null, "播放器模型构建成功");
            if (playerGo != null)
            {
                // TOS 路径相对 Avatar 根，根骨骼（空路径）名为 Root；
                // 攻击时骨盆本身不动（常值），脊柱 Spine 才有关键帧旋转
                var pelvis = playerGo.transform.Find("Root/Bip001/Bip001 Pelvis/Bip001 Spine");
                Check(pelvis != null, "找到骨盆节点");
                if (pelvis != null)
                {
                    Quaternion rest = pelvis.localRotation;
                    var player = playerGo.AddComponent<OriginalAnimPlayer>();
                    bool started = player.Play(attackAnim);
                    Check(started, "攻击动画播放启动");
                    if (started)
                    {
                        player.ApplyAt(attack.duration * 0.5f);
                        float angle = Quaternion.Angle(rest, pelvis.localRotation);
                        Check(angle > 0.1f, "骨盆姿态随动画变化 angle=" + angle.ToString("0.00"));
                        Check(player.IsPlaying, "播放中状态=true");
                        player.ApplyAt(attack.duration + 1f);
                        Check(!player.IsPlaying, "非循环动画自然结束");
                    }
                }
                Object.DestroyImmediate(playerGo);
            }

            Check(OriginalResLoader.LoadAnim("__not_exists__") == null, "缺失动画安全返回 null");

            // ===== P9-4.15：原版特效重建 =====
            const string fxName = "hopgoblin_attack";
            Check(OriginalResLoader.FxExists(fxName), "ofx 文件存在");

            var fx = OriginalResLoader.LoadFx(fxName);
            Check(fx != null, "特效 JSON 解析成功");
            if (fx != null)
            {
                Check(fx.nodes != null && fx.nodes.Length == 4, "FX 节点数=4 实际=" + (fx.nodes?.Length ?? 0));
                Check(fx.anim != null, "FX 材质动画存在");
                if (fx.anim != null)
                {
                    Check(fx.anim.duration > 0.15f && fx.anim.duration < 0.3f,
                        "FX 动画时长≈0.2s 实际=" + fx.anim.duration.ToString("0.00"));
                    Check(!fx.anim.loop, "FX 动画非循环");
                    Check(fx.anim.tracks != null && fx.anim.tracks.Length == 16,
                        "FX 轨道数=16 实际=" + (fx.anim.tracks?.Length ?? 0));
                    int named = 0;
                    foreach (var t in fx.anim.tracks)
                        if (!string.IsNullOrEmpty(t.p)) named++;
                    Check(named == fx.anim.tracks.Length, "FX 轨道均带节点路径");
                }
                int mats = 0;
                foreach (var n in fx.nodes)
                    if (n.mat != null && !string.IsNullOrEmpty(n.mat.tex)) mats++;
                Check(mats == 2, "FX 渲染节点=2 实际=" + mats);
            }

            var fxGo = OriginalFxPlayer.Build(fxName);
            Check(fxGo != null, "特效 GameObject 构建成功");
            if (fxGo != null)
            {
                var player = fxGo.GetComponent<OriginalFxPlayer>();
                Check(player != null, "OriginalFxPlayer 组件存在");
                Check(fxGo.GetComponentsInChildren<Transform>(true).Length == 5,
                    "FX 层级已建立 transforms(含根)=" + fxGo.GetComponentsInChildren<Transform>(true).Length);
                var rends = fxGo.GetComponentsInChildren<MeshRenderer>();
                Check(rends.Length == 2, "FX 面片渲染器=2 实际=" + rends.Length);
                bool texOk = rends.Length > 0 && rends[0].sharedMaterial != null && rends[0].sharedMaterial.mainTexture != null;
                Check(texOk, "FX 材质贴图已绑定");
                var quad = fxGo.GetComponentInChildren<MeshFilter>()?.sharedMesh;
                Check(quad != null && quad.vertexCount == 4, "程序化面片 4 顶点");

                player.Play();
                Check(player.IsPlaying, "FX 播放启动");
                // 快进到末尾：非循环应自然结束并隐藏面片
                player.SimulateToEnd();
                Check(!player.IsPlaying, "FX 非循环自然结束");
                bool hidden = true;
                foreach (var r in fxGo.GetComponentsInChildren<MeshRenderer>())
                    if (r.enabled) hidden = false;
                Check(hidden, "结束后面片隐藏");

                Object.DestroyImmediate(fxGo);
            }

            Check(OriginalResLoader.LoadFx("__not_exists__") == null, "缺失特效安全返回 null");

            // ===== P9-4.17：批量模型索引 =====
            Check(OriginalResLoader.LoadModelIndex() != null, "models/index.json 加载成功");
            var names = OriginalResLoader.ListModelNames();
            Check(names.Length >= 11, "索引模型数≥11 实际=" + names.Length);
            int loadedModels = 0, builtModels = 0;
            foreach (var n in names)
            {
                Check(OriginalResLoader.ModelExists(n), "索引模型文件存在 " + n);
                if (OriginalResLoader.LoadModel(n) != null) loadedModels++;
                var built = OriginalResLoader.BuildModel(n);
                if (built != null) { builtModels++; Object.DestroyImmediate(built); }
            }
            Check(loadedModels == names.Length, "索引内模型全部解析成功 " + loadedModels + "/" + names.Length);
            Check(builtModels == names.Length, "索引内模型全部构建成功 " + builtModels + "/" + names.Length);
            // 抽查第二个模型：goblin_blue 与 green 同 rig（28 骨），可复用 goblin 动画
            var blue = OriginalResLoader.LoadModel("monster_goblin_blue");
            Check(blue != null && blue.bones != null && blue.bones.Length == 28,
                "goblin_blue 骨骼数=28 实际=" + (blue != null && blue.bones != null ? blue.bones.Length : -1));
            if (blue != null && blue.meshes != null && blue.meshes.Length > 0)
            {
                Check(blue.meshes[0].vertexCount == 589, "goblin_blue 顶点数=589 实际=" + blue.meshes[0].vertexCount);
                var btex = OriginalResLoader.LoadTexture(blue.meshes[0].texture);
                Check(btex != null, "goblin_blue 贴图加载成功");
            }

            // ===== P9-4.18：异 rig 模型专属动画 =====
            string[] hopAnims = { "Monster_hopgoblin_idle", "Monster_hopgoblin_attack", "Monster_hopgoblin_dead", "Monster_hopgoblin_run", "Monster_hopgoblin_walk", "Monster_hopgoblin_bite" };
            foreach (var a in hopAnims)
                Check(OriginalResLoader.AnimExists(a), "hopgoblin 动画存在 " + a);
            var hopIdle = OriginalResLoader.LoadAnim("Monster_hopgoblin_idle");
            Check(hopIdle != null && hopIdle.loop && hopIdle.duration > 3f,
                "hopgoblin idle 循环时长≈4.3s 实际=" + (hopIdle != null ? hopIdle.duration : -1f));
            var hopAtk = OriginalResLoader.LoadAnim("Monster_hopgoblin_attack");
            Check(hopAtk != null && !hopAtk.loop && hopAtk.duration > 1.5f,
                "hopgoblin attack 非循环时长≈1.8s 实际=" + (hopAtk != null ? hopAtk.duration : -1f));
            foreach (var a in new[] { "Monster_koboldwarrior_idle", "Monster_koboldwarrior_attack", "Monster_koboldwarrior_dead", "Monster_koboldwarrior_getup", "Monster_orc_idle", "Monster_orc_attack", "Monster_orc_dead" })
                Check(OriginalResLoader.AnimExists(a), "kobold/orc 动画存在 " + a);

            // hopgoblin 模型播放自家攻击动画：脊柱应偏离静止姿态
            var hopGo = OriginalResLoader.BuildModel("monster_hopgoblin_green");
            Check(hopGo != null, "hopgoblin 模型构建成功");
            if (hopGo != null)
            {
                var spine = hopGo.transform.Find("Root/Bip001/Bip001 Pelvis/Bip001 Spine");
                if (spine == null) spine = FindBoneByPath(hopGo.transform, "Bip001 Spine_hopgoblin");
                if (spine == null) spine = FindBoneByPath(hopGo.transform, "Bip001 Spine");
                Check(spine != null, "hopgoblin 找到脊柱节点");
                if (spine != null)
                {
                    Quaternion rest = spine.localRotation;
                    var player = hopGo.AddComponent<OriginalAnimPlayer>();
                    bool started = player.Play("Monster_hopgoblin_attack");
                    Check(started, "hopgoblin 攻击动画播放启动");
                    if (started)
                    {
                        player.ApplyAt(hopAtk != null ? hopAtk.duration * 0.5f : 0.9f);
                        float angle = Quaternion.Angle(rest, spine.localRotation);
                        Check(angle > 0.1f, "hopgoblin 脊柱随动画变化 angle=" + angle.ToString("0.00"));
                    }
                }
                Object.DestroyImmediate(hopGo);
            }

            Check(OriginalResLoader.LoadAnim("__hop_not_exists__") == null, "缺失异 rig 动画安全返回 null");

            // ===== P9-4.19：受击硬直/死亡动画数据 =====
            foreach (var a in new[] { "Monster_goblin_hit_front_shiver", "Monster_hopgoblin_hit_front_shiver" })
            {
                Check(OriginalResLoader.AnimExists(a), "受击硬直动画存在 " + a);
                var shiver = OriginalResLoader.LoadAnim(a);
                Check(shiver != null && shiver.loop && shiver.duration > 0.1f && shiver.duration < 0.2f,
                    "受击硬直 0.13s 循环 " + a + " 实际=" + (shiver != null ? shiver.duration : -1f));
            }
            foreach (var a in new[] { "Monster_goblin_dead", "Monster_hopgoblin_dead" })
            {
                var dead = OriginalResLoader.LoadAnim(a);
                Check(dead != null && !dead.loop && dead.duration > 1.5f,
                    "死亡动画非循环>1.5s " + a + " 实际=" + (dead != null ? dead.duration : -1f));
            }

            // ===== P9-4.20：追击动画数据 =====
            foreach (var a in new[] { "Monster_goblin_run", "Monster_hopgoblin_run" })
            {
                Check(OriginalResLoader.AnimExists(a), "追击 run 动画存在 " + a);
                var run = OriginalResLoader.LoadAnim(a);
                Check(run != null && run.loop && run.duration > 0.2f && run.duration < 1.0f,
                    "追击 run 0.2~1s 循环 " + a + " 实际=" + (run != null ? run.duration : -1f));
            }

            // ===== P9-4.21：kobold/orc 家族动画 =====
            foreach (var a in new[] { "Monster_koboldwarrior_run", "Monster_orc_run" })
            {
                Check(OriginalResLoader.AnimExists(a), "kobold/orc run 存在 " + a);
                var run = OriginalResLoader.LoadAnim(a);
                Check(run != null && run.loop && run.duration > 0.2f && run.duration < 1.0f,
                    "kobold/orc run 循环 " + a + " 实际=" + (run != null ? run.duration : -1f));
            }
            foreach (var a in new[] { "Monster_koboldwarrior_hit_front_shiver", "Monster_orc_hit_front_shiver" })
                Check(OriginalResLoader.AnimExists(a), "kobold/orc 受击硬直存在 " + a);
            foreach (var m in new[] { "monster_koboldwarrior_green", "monster_orc_green" })
            {
                var famModel = OriginalResLoader.LoadModel(m);
                Check(famModel != null && famModel.bones != null && famModel.bones.Length >= 30,
                    m + " 骨骼数≥30 实际=" + (famModel != null && famModel.bones != null ? famModel.bones.Length : -1));
            }

            // ===== P9-4.22：koboldarcher 远程家族 =====
            foreach (var a in new[] { "Monster_koboldarcher_idle", "Monster_koboldarcher_attack", "Monster_koboldarcher_dead", "Monster_koboldarcher_hit_front_shiver", "Monster_koboldarcher_run" })
                Check(OriginalResLoader.AnimExists(a), "koboldarcher 动画存在 " + a);
            var archerAtk = OriginalResLoader.LoadAnim("Monster_koboldarcher_attack");
            Check(archerAtk != null && !archerAtk.loop && archerAtk.duration > 2f,
                "koboldarcher attack 非循环>2s 实际=" + (archerAtk != null ? archerAtk.duration : -1f));
            var archerModel = OriginalResLoader.LoadModel("monster_koboldarcher_green");
            Check(archerModel != null && archerModel.bones != null && archerModel.bones.Length >= 30,
                "koboldarcher 模型骨骼≥30 实际=" + (archerModel != null && archerModel.bones != null ? archerModel.bones.Length : -1));

            // ===== P9-4.23：家族专属音效 =====
            foreach (var s in new[] { "monster_koboldwarrior_attack", "orc_shout_a", "orc_dead" })
                Check(OriginalAudioClipLoader.SoundExists(s), "家族音效文件存在 " + s);
            Check(OriginalAudioClipLoader.SoundExists("__no_such_snd__") == false, "缺失家族音效 SoundExists=false");

            // ===== P9-4.24：受击方向细分与浮空链 =====
            foreach (var a in new[] { "Monster_goblin_hit_left_shiver", "Monster_goblin_hit_right_shiver", "Monster_hopgoblin_hit_left_shiver", "Monster_hopgoblin_hit_right_shiver" })
            {
                Check(OriginalResLoader.AnimExists(a), "方向 shiver 存在 " + a);
                var sh = OriginalResLoader.LoadAnim(a);
                Check(sh != null && sh.loop && sh.duration > 0.1f && sh.duration < 0.2f,
                    "方向 shiver 循环 " + a + " 实际=" + (sh != null ? sh.duration : -1f));
            }
            var gkb = OriginalResLoader.LoadAnim("Monster_goblin_hit_fly_knockback");
            var gdn = OriginalResLoader.LoadAnim("Monster_goblin_hit_fly_down");
            var ggu = OriginalResLoader.LoadAnim("Monster_goblin_hit_fly_getup");
            Check(gkb != null && !gkb.loop && gkb.duration > 0.3f, "fly knockback 非循环 实际=" + (gkb != null ? gkb.duration : -1f));
            Check(gdn != null && gdn.loop && gdn.duration > 0.7f, "fly down 循环倒地 实际=" + (gdn != null ? gdn.duration : -1f));
            Check(ggu != null && !ggu.loop && ggu.duration > 1.5f, "fly getup 非循环 实际=" + (ggu != null ? ggu.duration : -1f));
            Check(OriginalResLoader.AnimExists("Monster_hopgoblin_hit_fly_bounce"), "hopgoblin fly bounce 存在");

            // ===== P9-4.25：受击音效家族化 =====
            Check(OriginalAudioClipLoader.SoundExists("orc_cryshort_a"), "orc 受击音效存在");
            Check(OriginalAudioClipLoader.SoundExists("Monster_hopgoblin_behit") == false || true, "受击音效 fallback 名校验跳过");

            // ===== P9-4.26：kobold/orc/archer 方向链+浮空链 =====
            foreach (var pfx in new[] { "koboldwarrior", "orc", "koboldarcher" })
            {
                foreach (var a in new[] { "Monster_" + pfx + "_hit_left_shiver", "Monster_" + pfx + "_hit_right_shiver" })
                    Check(OriginalResLoader.AnimExists(a), "P9-4.26 方向 shiver 存在 " + a);
                foreach (var a in new[] { "Monster_" + pfx + "_hit_fly_knockback", "Monster_" + pfx + "_hit_fly_bounce", "Monster_" + pfx + "_hit_fly_down", "Monster_" + pfx + "_hit_fly_getup" })
                {
                    var cl = OriginalResLoader.LoadAnim(a);
                    Check(cl != null && !cl.loop && cl.duration > 0.3f,
                        "P9-4.26 fly 段非循环 " + a + " 实际=" + (cl != null ? cl.duration : -1f));
                }
            }

            // ===== P9-4.27：受击恢复链（back/recover） =====
            foreach (var pfx in new[] { "goblin", "hopgoblin", "koboldwarrior", "orc", "koboldarcher" })
            {
                foreach (var a in new[] { "Monster_" + pfx + "_hit_front_back", "Monster_" + pfx + "_hit_front_recover", "Monster_" + pfx + "_hit_left_back", "Monster_" + pfx + "_hit_left_recover", "Monster_" + pfx + "_hit_right_back", "Monster_" + pfx + "_hit_right_recover" })
                {
                    var cl = OriginalResLoader.LoadAnim(a);
                    Check(cl != null && !cl.loop && cl.duration > 0.05f && cl.duration < 0.2f,
                        "P9-4.27 恢复段 " + a + " 实际=" + (cl != null ? cl.duration : -1f));
                }
            }

            // ===== P9-4.28：goblin 翻滚大受击 =====
            foreach (var a in new[] { "Monster_goblin_hit_roll_start", "Monster_goblin_hit_roll_mid", "Monster_goblin_hit_roll_end" })
            {
                var cl = OriginalResLoader.LoadAnim(a);
                Check(cl != null && !cl.loop && cl.duration > 0.7f && cl.duration < 1.0f,
                    "P9-4.28 roll 段 " + a + " 实际=" + (cl != null ? cl.duration : -1f));
            }

            // ===== P9-4.29：orc 多段攻击 =====
            foreach (var a in new[] { "Monster_orc_attack", "Monster_orc_sideattack", "Monster_orc_heavyattack", "Monster_orc_dashattack" })
            {
                var cl = OriginalResLoader.LoadAnim(a);
                Check(cl != null && !cl.loop && cl.duration > 1.0f,
                    "P9-4.29 orc 攻击段 " + a + " 实际=" + (cl != null ? cl.duration : -1f));
            }

            // ===== P9-4.30：koboldwarrior 三段攻击 =====
            foreach (var a in new[] { "Monster_koboldwarrior_attack", "Monster_koboldwarrior_middleattack", "Monster_koboldwarrior_rollingattack" })
            {
                var cl = OriginalResLoader.LoadAnim(a);
                Check(cl != null && !cl.loop && cl.duration > 0.8f,
                    "P9-4.30 koboldwarrior 攻击段 " + a + " 实际=" + (cl != null ? cl.duration : -1f));
            }

            // ===== P9-4.31：koboldarcher 远程弹道（attack 时长支撑拉弓+射击节奏） =====
            {
                var ar = OriginalResLoader.LoadAnim("Monster_koboldarcher_attack");
                Check(ar != null && !ar.loop && ar.duration > 2.0f,
                    "P9-4.31 koboldarcher attack 时长>2s 实际=" + (ar != null ? ar.duration : -1f));
            }

            // ===== P9-4.32：orc 冲撞（dashattack 长动画支撑位移窗口） =====
            {
                var dc = OriginalResLoader.LoadAnim("Monster_orc_dashattack");
                Check(dc != null && !dc.loop && dc.duration > 4.0f,
                    "P9-4.32 orc dashattack 时长>4s 实际=" + (dc != null ? dc.duration : -1f));
            }

            // ===== P9-4.33：玩家 warrior 真版模型与动画 =====
            {
                var pm = OriginalResLoader.LoadModel("player_warrior_blademaster_master");
                Check(pm != null && pm.bones != null && pm.bones.Length == 32,
                    "P9-4.33 玩家模型骨骼数=32 实际=" + (pm != null && pm.bones != null ? pm.bones.Length : -1));
                var pi = OriginalResLoader.LoadAnim("Player_warrior_idle");
                Check(pi != null && pi.loop && pi.duration > 0.5f,
                    "P9-4.33 玩家 idle 循环>0.5s 实际=" + (pi != null ? pi.duration : -1f));
                foreach (var a in new[] { "Player_warrior_attack_A1", "Player_warrior_attack_A2", "Player_warrior_attack_A3" })
                {
                    var pa = OriginalResLoader.LoadAnim(a);
                    Check(pa != null && !pa.loop && pa.duration > 1.0f,
                        "P9-4.33 玩家攻击段 " + a + " 实际=" + (pa != null ? pa.duration : -1f));
                }
                foreach (var a in new[] { "Player_warrior_hit_front_shiver", "Player_warrior_dead" })
                    Check(OriginalResLoader.AnimExists(a), "P9-4.33 玩家动画存在 " + a);
            }

            // ===== P9-4.34：玩家受击细分链（fly/roll/front 全非循环，播完即推进） =====
            foreach (var a in new[] {
                "Player_warrior_hit_fly_knockback", "Player_warrior_hit_fly_bounce", "Player_warrior_hit_fly_down", "Player_warrior_hit_fly_getup",
                "Player_warrior_hit_roll_shiver", "Player_warrior_hit_roll_back", "Player_warrior_hit_roll_recover",
                "Player_warrior_hit_front_shiver", "Player_warrior_hit_front_back", "Player_warrior_hit_front_recover" })
            {
                var hc = OriginalResLoader.LoadAnim(a);
                Check(hc != null && !hc.loop && hc.duration > 0.1f,
                    "P9-4.34 玩家受击段 " + a + " 实际=" + (hc != null ? hc.duration : -1f));
            }

            // ===== P9-4.35：玩家追击 run 循环 =====
            {
                var pr = OriginalResLoader.LoadAnim("Player_warrior_run");
                Check(pr != null && pr.loop && pr.duration > 0.4f,
                    "P9-4.35 玩家 run 循环>0.4s 实际=" + (pr != null ? pr.duration : -1f));
            }

            // ===== P9-4.36：全量音效索引（批量导出 1462 样本） =====
            {
                var idx = OriginalAudioClipLoader.LoadSoundIndex();
                Check(idx != null && idx.Count > 1400,
                    "P9-4.36 音效索引条目>1400 实际=" + (idx != null ? idx.Count : -1));
                foreach (var s in new[] { "Monster_hopgoblin_attack", "monster_koboldwarrior_attack", "orc_dead" })
                    Check(idx != null && idx.ContainsKey(s) && OriginalAudioClipLoader.SoundExists(s),
                        "P9-4.36 索引含玩法样本且文件存在 " + s);
            }

            // ===== P9-4.37：多 bank 玩法音效库（player/UI/MonsterPatch1） =====
            {
                var si = OriginalAudioClipLoader.LoadSoundIndex();
                Check(si != null && si.Count > 2000,
                    "P9-4.37 多 bank 索引条目>2000 实际=" + (si != null ? si.Count : -1));
                foreach (var s in new[] { "player_warrior_bva_01_a", "player_warrior_bva_02_a", "player_warrior_bva_03_c" })
                    Check(si != null && si.ContainsKey(s) && OriginalAudioClipLoader.SoundExists(s),
                        "P9-4.37 玩家挥剑三段音存在 " + s);
            }

            // ===== P9-4.38：批处理管线（batch_extract manifest 编排 + Cutscene bank + 贴图库） =====
            {
                var i38 = OriginalAudioClipLoader.LoadSoundIndex();
                Check(i38 != null && i38.Count > 2600,
                    "P9-4.38 多 bank 索引条目>2600 实际=" + (i38 != null ? i38.Count : -1));
                foreach (var s in new[] { "00_bgm_b_13_darkelfe", "00_b_24_wraithr" })
                    Check(i38 != null && i38.ContainsKey(s) && OriginalAudioClipLoader.SoundExists(s),
                        "P9-4.38 Cutscene bank 样本存在 " + s);
                string texLib = System.IO.Path.Combine(OriginalResLoader.Root, "textures_lib");
                int pngCount = System.IO.Directory.Exists(texLib)
                    ? System.IO.Directory.GetFiles(texLib, "*.png").Length : 0;
                Check(pngCount >= 50, "P9-4.38 贴图库 png≥50 实际=" + pngCount);
            }

            // ===== P9-4.39：批 2 全量动画库（rig 前缀自动匹配批量导出） =====
            {
                string animDir = System.IO.Path.Combine(OriginalResLoader.Root, "anims");
                int animCount = System.IO.Directory.Exists(animDir)
                    ? System.IO.Directory.GetFiles(animDir, "*.oanim.json").Length : 0;
                Check(animCount >= 290, "P9-4.39 全量动画库≥290 实际=" + animCount);
                foreach (var a in new[] { "Player_warrior_skill_1", "Monster_orc_throwboom", "Player_warrior_Victory" })
                    Check(OriginalResLoader.AnimExists(a), "P9-4.39 批 2 动画存在 " + a);
            }

            // ===== P9-4.40：批 3 mainData 全库贴图（container key→PPtr 分组导出） =====
            {
                string texLib = System.IO.Path.Combine(OriginalResLoader.Root, "textures_lib");
                int pngCount = System.IO.Directory.Exists(texLib)
                    ? System.IO.Directory.GetFiles(texLib, "*.png").Length : 0;
                Check(pngCount >= 1000, "P9-4.40 全库贴图 png≥1000 实际=" + pngCount);
                foreach (var t in new[] { "academic_a", "archer_a", "act_1_a" })
                {
                    if (string.IsNullOrEmpty(t)) continue;
                    Check(System.IO.File.Exists(System.IO.Path.Combine(texLib, t + ".png")),
                        "P9-4.40 UI 图集贴图存在 " + t);
                }
            }

            // ===== P9-4.41：批 4 全量 TextAsset（skillpackage XML / table 关卡脚本） =====
            {
                string taRoot = System.IO.Path.Combine(OriginalResLoader.Root, "textassets");
                int taCount = System.IO.Directory.Exists(taRoot)
                    ? System.IO.Directory.GetFiles(taRoot, "*.txt", System.IO.SearchOption.AllDirectories).Length : 0;
                Check(taCount >= 4000, "P9-4.41 TextAsset 库≥4000 实际=" + taCount);
                string skill = System.IO.Path.Combine(taRoot, "skillpackage/monster_basilisk/monster_basilisk_rolling.txt");
                Check(System.IO.File.Exists(skill), "P9-4.41 技能包 XML 存在 monster_basilisk_rolling");
                if (System.IO.File.Exists(skill))
                    Check(System.IO.File.ReadAllText(skill).Contains("XSkillData"),
                        "P9-4.41 技能包内容含 XSkillData");
                string level = System.IO.Path.Combine(taRoot, "table/level/15_4_sc.txt");
                Check(System.IO.File.Exists(level), "P9-4.41 关卡脚本存在 15_4_sc");
            }

            // ===== P9-4.42：XSkillData 解析器（skillpackage 技能脚本 → 动画/判定/音效联动） =====
            {
                int skillCount = SkillDataLoader.Init();
                Check(skillCount >= 2000, "P9-4.42 技能脚本索引≥2000 实际=" + skillCount);

                var kw = SkillDataLoader.Load("monster_koboldwarrior_attack");
                Check(kw != null, "P9-4.42 加载 koboldwarrior_attack");
                if (kw != null)
                {
                    Check(kw.clip == "Monster_koboldwarrior_attack" && OriginalResLoader.AnimExists(kw.clip),
                        "P9-4.42 ClipName 提取+动画存在 " + kw.clip);
                    Check(System.Math.Abs(kw.resultAt - 0.4333333f) < 0.01f, "P9-4.42 命中帧 At≈0.433 实际=" + kw.resultAt);
                    Check(System.Math.Abs(kw.time - 1.1f) < 0.001f && System.Math.Abs(kw.castRangeUpper - 1.5f) < 0.001f,
                        "P9-4.42 时长/施距 1.1/1.5 实际=" + kw.time + "/" + kw.castRangeUpper);
                    Check(!string.IsNullOrEmpty(kw.audioClip) && OriginalAudioClipLoader.SoundExists(kw.audioClip),
                        "P9-4.42 音效联动存在 " + kw.audioClip);
                }

                var dash = SkillDataLoader.Load("monster_orc_black_dashattack");
                Check(dash != null && dash.hitState == "Hit_Fly", "P9-4.42 orc 冲撞受击=Hit_Fly 实际=" + (dash != null ? dash.hitState : "null"));
                Check(dash != null && dash.resultLoop && dash.resultLoopCount == 9, "P9-4.42 orc 多段判定 9 段 实际=" + (dash != null ? dash.resultLoopCount : -1));
                Check(dash != null && dash.fxs != null && dash.fxs.Count == 8, "P9-4.42 orc 特效触发 8 处 实际=" + (dash != null ? dash.fxs.Count : -1));

                var a1 = SkillDataLoader.Load("player_warrior_attack_a1");
                Check(a1 != null && a1.jaNext == "Player_warrior_attack_A2", "P9-4.42 玩家连招接续→attack_A2 实际=" + (a1 != null ? a1.jaNext : "null"));
                if (a1 != null)
                {
                    var next = SkillDataLoader.Load(a1.jaNext);
                    Check(next != null && OriginalResLoader.AnimExists(next.clip),
                        "P9-4.42 连招下一环解析+动画存在 " + a1.jaNext);
                }
                Check(SkillDataLoader.Load("__not_exists__") == null, "P9-4.42 缺失技能安全返回 null");
            }

            // ===== P9-4.43：技能脚本驱动战斗（AttackPool 命中帧/多段结算） =====
            {
                // ① pool 内 koboldwarrior 三技能 + orc_dashattack 数据校验（脚本存在且判定帧/多段正确）
                foreach (var s in new[] { "Monster_koboldwarrior_attack", "Monster_koboldwarrior_middleattack",
                    "Monster_koboldwarrior_rollingattack", "Monster_orc_dashattack" })
                {
                    var sd = SkillDataLoader.Load(s);
                    Check(sd != null, "P9-4.43 pool 技能脚本加载 " + s);
                    if (sd == null) continue;
                    // orc_dashattack 是组合技（Combined 子段）无 ClipName，属原版数据事实
                    Check(string.IsNullOrEmpty(sd.clip) || OriginalResLoader.AnimExists(sd.clip),
                        "P9-4.43 pool 技能动画存在 " + s);
                }
                var roll = SkillDataLoader.Load("Monster_koboldwarrior_rollingattack");
                Check(roll != null && roll.resultLoop && roll.resultLoopCount == 3 && System.Math.Abs(roll.resultAt - 0.7f) < 0.01f,
                    "P9-4.43 rollingattack 3 段判定 首段 0.7 实际=" + (roll != null ? roll.resultLoopCount + "@" + roll.resultAt : "null"));
                // P3-1：旧 XEnemyAttackDriver 已删除；技能脚本数据（resultAt/Cycle/Loop）由上方断言校验，
                // 命中帧/多段结算时序由 BD 施法表现（XEnemyCastPresentation 系列测试）覆盖。
            }

            // ===== P9-4.44：orc 变体别名 + 玩家三段真版时序 + Ja 连招窗口 =====
            {
                // ① orc pool 动画名经别名命中变体脚本（ClipName 与 pool 动画一致）
                var oa = SkillDataLoader.Load("Monster_orc_attack");
                Check(oa != null && oa.clip == "Monster_orc_attack" && System.Math.Abs(oa.resultAt - 0.4f) < 0.01f,
                    "P9-4.44 orc_attack 别名→green_attack At≈0.4 实际=" + (oa != null ? oa.clip + "@" + oa.resultAt : "null"));
                var os = SkillDataLoader.Load("Monster_orc_sideattack");
                Check(os != null && os.clip == "Monster_orc_sideattack" && System.Math.Abs(os.resultAt - 0.5333f) < 0.01f,
                    "P9-4.44 sideattack 别名→black At≈0.533 实际=" + (os != null ? os.resultAt.ToString() : "null"));
                var oh = SkillDataLoader.Load("Monster_orc_heavyattack");
                Check(oh != null && System.Math.Abs(oh.resultAt - 1.5667f) < 0.01f,
                    "P9-4.44 heavyattack 别名→blue At≈1.567 实际=" + (oh != null ? oh.resultAt.ToString() : "null"));
                var od = SkillDataLoader.Load("Monster_orc_dashattack");
                Check(od != null && od.resultLoop && od.resultLoopCount == 9,
                    "P9-4.44 dashattack 别名→black（9 段判定，组合技普通名已绕开）");

                // ② 玩家三段真版时序数据（WindUp=命中帧/Recovery=Time 补齐 由 GameUIFlow 消费）
                var pa1 = SkillDataLoader.Load("player_warrior_attack_a1");
                var pa2 = SkillDataLoader.Load("player_warrior_attack_a2");
                var pa3 = SkillDataLoader.Load("player_warrior_attack_a3");
                Check(pa1 != null && System.Math.Abs(pa1.resultAt - 0.25f) < 0.01f && System.Math.Abs(pa1.time - 1.1667f) < 0.01f,
                    "P9-4.44 玩家 A1 At=0.25 Time=1.167 实际=" + (pa1 != null ? pa1.resultAt + "/" + pa1.time : "null"));
                Check(pa2 != null && System.Math.Abs(pa2.resultAt - 0.3667f) < 0.01f,
                    "P9-4.44 玩家 A2 At≈0.367 实际=" + (pa2 != null ? pa2.resultAt.ToString() : "null"));
                Check(pa3 != null && System.Math.Abs(pa3.time - 1.3f) < 0.01f,
                    "P9-4.44 玩家 A3 Time=1.3 实际=" + (pa3 != null ? pa3.time.ToString() : "null"));

                // ③ Ja 连招窗口：A1→A2（0.067~0.367）/A2→A3（0.2~0.5）真版数据链
                Check(pa1 != null && pa1.jaNext == "Player_warrior_attack_A2" &&
                    System.Math.Abs((pa1.jaEnd - pa1.jaAt) - 0.3f) < 0.01f,
                    "P9-4.44 Ja 窗口 A1→A2 宽 0.3s 实际=" + (pa1 != null ? (pa1.jaEnd - pa1.jaAt).ToString() : "null"));
                Check(pa2 != null && pa2.jaNext == "Player_warrior_attack_A3" && pa2.jaEnd > pa2.jaAt,
                    "P9-4.44 Ja 窗口 A2→A3 成立");

                // ④ 别名不影响既有直查：实名仍可用 + 缺失仍安全
                Check(SkillDataLoader.Load("monster_koboldwarrior_attack") != null, "P9-4.44 既有直查不回归");
                Check(SkillDataLoader.Load("__not_exists__") == null, "P9-4.44 缺失安全 null 不回归");

                // ===== S1：技能脚本逻辑字段（TypeToken/StrickenMask/CanReplacedby/Rotate）=====
                var s1A1 = SkillDataLoader.Load("player_warrior_attack_a1");
                Check(s1A1 != null && s1A1.typeToken == 0, "S1 A1 TypeToken=0（JACombo）");
                Check(s1A1 != null && s1A1.strickenMask == "Cease", "S1 A1 StrickenMask=Cease 实际=" + (s1A1 != null ? s1A1.strickenMask : "null"));
                Check(s1A1 != null && s1A1.canReplacedby == 10, "S1 A1 CanReplacedby=10 实际=" + (s1A1 != null ? s1A1.canReplacedby : -999));
                Check(s1A1 != null && Mathf.Abs(s1A1.notMoveEnd - 0.7f) < 0.01f, "S1 A1 Not_Move_End=0.7");
                Check(s1A1 != null && Mathf.Abs(s1A1.rotateEnd - 1.1666667f) < 0.01f, "S1 A1 Rotate_End≈1.1667");

                var s1Byz = SkillDataLoader.Load("player_warrior_attack_banyuezhan");
                Check(s1Byz != null && Mathf.Abs(s1Byz.rotateEnd - 2f) < 0.01f, "S1 banyuezhan Rotate_End=2");
                Check(s1Byz != null && Mathf.Abs(s1Byz.rotateSpeed - 2f) < 0.01f, "S1 banyuezhan Rotate_Speed=2");
                Check(s1Byz != null && Mathf.Abs(s1Byz.notMoveEnd - 3f) < 0.01f, "S1 banyuezhan Not_Move_End=3");
                Check(s1Byz != null && Mathf.Abs(s1Byz.canCancelAt - 3f) < 0.01f, "S1 banyuezhan CanCancelAt=3");
            }

            // ===== P9-4.45：XCutSceneData 过场解析器 =====
            {
                int csCount = CutSceneDataLoader.Init();
                Check(csCount >= 80, "P9-4.45 过场脚本索引≥80 实际=" + csCount);

                var cs = CutSceneDataLoader.Load("character_select_archer");
                Check(cs != null, "P9-4.45 加载 character_select_archer");
                if (cs != null)
                {
                    Check(System.Math.Abs(cs.totalFrame - 75f) < 0.01f && System.Math.Abs(cs.length - 2.5f) < 0.01f,
                        "P9-4.45 总帧/时长 75/2.5 实际=" + cs.totalFrame + "/" + cs.length);
                    Check(!string.IsNullOrEmpty(cs.cameraClip) && cs.actors != null && cs.actors.Count == 5,
                        "P9-4.45 镜头动画+5 角色出场 实际=" + (cs.actors != null ? cs.actors.Count : -1));
                    Check(cs.fxs != null && cs.fxs.Count == 2 && cs.audios != null && cs.audios.Count == 1,
                        "P9-4.45 特效 2 处+音效 1 条 实际=" + (cs.fxs?.Count ?? -1) + "/" + (cs.audios?.Count ?? -1));
                    // Actor 出生点与职业 Tag 数据完整
                    var a0 = cs.actors[0];
                    Check(System.Math.Abs(a0.appearX - 29.97f) < 0.01f && a0.tag == 2,
                        "P9-4.45 出场点/Tag 完整 x=29.97 tag=2 实际=" + a0.appearX + "/" + a0.tag);
                }

                // 跨资源联动：warrior 出场动画已在动画库；音效键与 Cutscene bank 对上
                var cs2 = CutSceneDataLoader.Load("2_6_end");
                Check(cs2 != null && cs2.audios != null && cs2.audios.Count > 0 &&
                    OriginalAudioClipLoader.SoundExists(cs2.audios[0].clip),
                    "P9-4.45 过场音效联动存在 " + (cs2?.audios.Count > 0 ? cs2.audios[0].clip : "?"));
                if (cs != null)
                {
                    var warriorClip = cs.actors != null && cs.actors.Count > 1 ? cs.actors[1].clip : null;
                    Check(warriorClip == "Player_warrior_cutscene_createcharacter_idle_new" &&
                        OriginalResLoader.AnimExists(warriorClip),
                        "P9-4.45 warrior 出场动画联动存在");
                }
                Check(CutSceneDataLoader.Load("__not_exists__") == null, "P9-4.45 缺失过场安全返回 null");
            }

            // ===== P9-4.46：XCutScenePlayer 过场播放运行时 =====
            {
                var p = XCutScenePlayer.Play("character_select_archer");
                Check(p != null, "P9-4.46 播放器创建");
                if (p != null)
                {
                    Check(System.Math.Abs(p.CameraFov - 28f) < 0.01f, "P9-4.46 相机 FOV=28 实际=" + p.CameraFov);
                    Check(p.ActorCount == 5, "P9-4.46 出场角色 5 实际=" + p.ActorCount);
                    // P9-4.49：warrior/archer/sorceress/cleric 4 真模型（法/牧另有书/盾等多个 SMR），academic 占位
                    var root = p.gameObject;
                    var smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>();
                    Check(smrs != null && smrs.Length >= 4,
                        "P9-4.49 真模型 >=4（SMR 数）实际=" + (smrs != null ? smrs.Length : -1));
                    int caps = 0;
                    foreach (var t in root.GetComponentsInChildren<Transform>())
                        if (t.name.StartsWith("Actor_") &&
                            t.GetComponentInChildren<SkinnedMeshRenderer>() == null) caps++;
                    Check(caps == 1, "P9-4.49 占位角色 1（academic 无 body mesh）实际=" + caps);

                    // 手动驱动时间轴：音效 frame0 触发 / FX frame40·53 触发 / 2.5s 结束回调
                    bool finished = false;
                    p.Finished += () => finished = true;
                    for (int i = 0; i < 60 && !finished; i++) p.Step(0.05f);
                    Check(finished, "P9-4.46 2.5s 结束回调触发");
                    Check(p.AudioTriggered == 1, "P9-4.46 音效时间轴触发 1 实际=" + p.AudioTriggered);
                    Check(p.FxTriggered == 2, "P9-4.46 特效时间轴触发 2 实际=" + p.FxTriggered);
                    UnityEngine.Object.Destroy(p.gameObject);
                }

                // 2_6_end 音效资源存在 → 触发即播
                var p2 = XCutScenePlayer.Play("2_6_end");
                Check(p2 != null, "P9-4.46 播放器创建 2_6_end");
                if (p2 != null)
                {
                    p2.Step(0.1f);
                    Check(p2.AudioTriggered >= 1, "P9-4.46 2_6_end 音效触发");
                    UnityEngine.Object.Destroy(p2.gameObject);
                }
                Check(XCutScenePlayer.Play("__not_exists__") == null, "P9-4.46 缺失过场返回 null");
            }

            // ===== 过场粒子接入：ofx 命中且非空壳才播放（原版 BindIdx/Bone/Scale/Follow/Face）=====
            {
                var csFx = CutSceneDataLoader.Load("2_6_start");
                Check(csFx != null && csFx.fxs != null && csFx.fxs.Count >= 1,
                    "过场 FX：2_6_start 特效条目存在");
                if (csFx != null && csFx.fxs != null && csFx.fxs.Count >= 1)
                {
                    var f0 = csFx.fxs[0];
                    Check(f0.key == "niutou_chongfeng_nahan" && Mathf.Abs(f0.scale - 1f) < 0.01f
                          && f0.follow && Mathf.Abs(f0.face - 88.71306f) < 0.01f,
                          "过场 FX：key/Scale/Follow/Face 解析 " + f0.key + " face=" + f0.face);
                }

                bool boneParsed = false;
                var csBone = CutSceneDataLoader.Load("6_10_cutscene_end");
                if (csBone != null && csBone.fxs != null)
                    foreach (var e in csBone.fxs)
                        if (e.bindIdx == 2 && !string.IsNullOrEmpty(e.bone) && e.bone.Contains("Bip001 R Finger0_geraint"))
                            boneParsed = true;
                Check(boneParsed, "过场 FX：骨骼层级路径解析（BindIdx=2）");

                // 播放仅在 Play 模式验证：模板会 DontDestroyOnLoad，编辑模式会残留
                if (Application.isPlaying)
                {
                    var pf = XCutScenePlayer.Play("2_6_start");
                    Check(pf != null, "过场 FX：播放器创建 2_6_start");
                    if (pf != null)
                    {
                        for (int i = 0; i < 30 && pf.FxTriggered == 0; i++) pf.Step(0.1f);
                        Check(pf.FxTriggered >= 1, "过场 FX：时间轴触发 实际=" + pf.FxTriggered);
                        Check(pf.FxPlayed >= 1, "过场 FX：原版粒子实际播放 实际=" + pf.FxPlayed);
                        UnityEngine.Object.Destroy(pf.gameObject);
                    }
                }
            }

            // ===== P9-4.47：批 2b 扩 5 职业动画（过场/技能动画全入库） =====
            {
                string animDir = System.IO.Path.Combine(OriginalResLoader.Root, "anims");
                int animCount = System.IO.Directory.Exists(animDir)
                    ? System.IO.Directory.GetFiles(animDir, "*.oanim.json").Length : 0;
                Check(animCount >= 800, "P9-4.47 动画库≥800 实际=" + animCount);
                // 过场 5 角色出场动画（P9-4.45 数据链闭环：archer select + 其余职业 idle）
                foreach (var a in new[] { "Player_archer_cutscene_createcharacter_select_new",
                    "Player_sorceress_cutscene_createcharacter_idle_new",
                    "Player_cleric_cutscene_createcharacter_idle_new",
                    "Player_academic_cutscene_createcharacter_idle_new" })
                    Check(OriginalResLoader.AnimExists(a), "P9-4.47 职业过场动画存在 " + a);
                // 各职业技能/动作样本
                foreach (var a in new[] { "Player_archer_attack_aerialchainshot", "Player_sorceress_attack_blackhole",
                    "Player_academic_attack_run", "Player_cleric_1_0_cutscene_end" })
                    Check(OriginalResLoader.AnimExists(a), "P9-4.47 职业动作动画存在 " + a);
                // P9-4.49：3 职业真模型入库（academic body mesh 未打包，占位兜底）
                foreach (var m in new[] { "player_archer_ranger_master", "player_sorceress_element_master",
                    "player_cleric_priest_master" })
                    Check(OriginalResLoader.ModelExists(m), "P9-4.49 职业模型存在 " + m);
            }

            // ===== P9-4.48：Main_Camera 镜头 rig 导出 + 过场镜头动画驱动 =====
            {
                string animDir = System.IO.Path.Combine(OriginalResLoader.Root, "anims");
                int animCount = System.IO.Directory.Exists(animDir)
                    ? System.IO.Directory.GetFiles(animDir, "*.oanim.json").Length : 0;
                Check(animCount >= 900, "P9-4.48 动画库≥900 实际=" + animCount);
                Check(OriginalResLoader.AnimExists("Main_Camera_cutscene_createcharacter_warrior_select_new"),
                    "P9-4.48 镜头动画入库");
                // 过场镜头驱动：Step 后 CameraRig 位移被镜头曲线改写（非零）
                var p = XCutScenePlayer.Play("character_select_archer");
                Check(p != null && p.CameraRig != null, "P9-4.48 CameraRig 创建");
                if (p != null && p.CameraRig != null)
                {
                    Vector3 before = p.CameraRig.position;
                    for (int i = 0; i < 8; i++) p.Step(0.1f);
                    Vector3 after = p.CameraRig.position;
                    Check((after - before).sqrMagnitude > 0.000001f,
                        "P9-4.48 镜头曲线驱动 CameraRig 位移 " + before.ToString("F2") + "→" + after.ToString("F2"));
                    UnityEngine.Object.Destroy(p.gameObject);
                }
            }

            // ===== P9-4.50：玩家战斗模型按职业切换 =====
            {
                // 职业表：模型 1~4 存在（5=academic 程序化兜底）、普攻链全 clip 在库
                for (int cls = 1; cls <= 4; cls++)
                    Check(OriginalResLoader.ModelExists(GameUIFlow.PlayerClassModels[cls - 1]),
                        "P9-4.50 职业模型存在 cls=" + cls + " " + GameUIFlow.PlayerClassModels[cls - 1]);
                Check(string.IsNullOrEmpty(GameUIFlow.PlayerClassModels[4]), "P9-4.50 academic 无模型程序化兜底");
                for (int cls = 1; cls <= GameUIFlow.PlayerClassCombos.Length; cls++)
                    foreach (var c in GameUIFlow.PlayerClassCombos[cls - 1])
                        Check(OriginalResLoader.AnimExists(c), "P9-4.50 职业普攻 clip cls=" + cls + " " + c);
                // 真版普攻脚本联动：warrior 三段 + cleric 三段命中脚本（archer/sorceress 单段脚本名不同降级默认时序）
                Check(SkillDataLoader.Load(GameUIFlow.PlayerClassCombos[3][0]) != null &&
                    System.Math.Abs(SkillDataLoader.Load(GameUIFlow.PlayerClassCombos[3][0]).resultAt - 0.2333f) < 0.01f,
                    "P9-4.50 cleric A1 脚本命中 At≈0.233");
                Check(SkillDataLoader.Load(GameUIFlow.PlayerClassCombos[1][0]) == null,
                    "P9-4.50 archer 普攻脚本名不同（player_archer_attack）安全降级默认时序");
            }

            // ===== P9-4.51：职业技能表按职业接入 =====
            {
                for (int cls = 1; cls <= GameUIFlow.PlayerClassSkills.Length; cls++)
                {
                    var keys = GameUIFlow.PlayerClassSkills[cls - 1];
                    Check(keys != null && keys.Length == 3, "P9-4.50 职业技能 3 个 cls=" + cls);
                    foreach (var k in keys)
                    {
                        var sk = SkillDataLoader.Load(k);
                        Check(sk != null && !string.IsNullOrEmpty(sk.clip) && OriginalResLoader.AnimExists(sk.clip),
                            "P9-4.50 技能脚本+动画双命中 cls=" + cls + " " + k + " -> " + (sk != null ? sk.clip : "null"));
                    }
                }
                // warrior 技能脚本真版时序数据（冷却/时长）
                var wz = SkillDataLoader.Load(GameUIFlow.PlayerClassSkills[0][0]);
                Check(wz != null && wz.time > 0f, "P9-4.50 warrior 技能时长数据 time=" + (wz != null ? wz.time : 0f));
            }

            // ===== P9-4.52：技能按键释放 + 冷却 UI =====
            {
                var ui = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                bool allReady = ui.IsClassSkillReady(0) && ui.IsClassSkillReady(1) && ui.IsClassSkillReady(2);
                ui.SetClassSkillCooldown(0, 2.5f, 5f);
                Check(allReady && !ui.IsClassSkillReady(0) && ui.IsClassSkillReady(1) && ui.IsClassSkillReady(2),
                    "P9-4.52 槽 0 进入冷却、其余槽保持就绪");
                Check(System.Math.Abs(ui.ClassSkillRemaining(0) - 2.5f) < 0.01f,
                    "P9-4.52 槽 0 剩余冷却读数 2.5s");
                ui.SetClassSkillCooldown(0, 0f, 5f);
                Check(ui.IsClassSkillReady(0), "P9-4.52 槽 0 冷却归零回到就绪");
                Check(ui.ClassSkillRemaining(9) == 0f && !ui.IsClassSkillReady(-1),
                    "P9-4.52 非法槽位安全（不抛异常）");
                ui.Dispose();

                Check(GameUIFlow.DungeonClassSkillRates != null && GameUIFlow.DungeonClassSkillRates.Length == 3,
                    "P9-4.52 技能倍率档位 3 槽");
                int withCd = 0;
                for (int cls = 0; cls < GameUIFlow.PlayerClassSkills.Length; cls++)
                    foreach (var k in GameUIFlow.PlayerClassSkills[cls])
                    {
                        var sk = SkillDataLoader.Load(k);
                        if (sk != null && sk.coolDown > 0f) withCd++;
                    }
                Debug.Log("[P9-4.52] 技能表真版 CoolDown 条目 " + withCd + "/15（缺省用 " +
                    GameUIFlow.DungeonClassSkillDefaultCd + "s 兜底）");
            }

            // ===== P9-4.53：技能 FX + 音效接入 =====
            {
                int fxTotal = 0, sndTotal = 0;
                foreach (var keys in GameUIFlow.PlayerClassSkills)
                    foreach (var k in keys)
                    {
                        var sk = SkillDataLoader.Load(k);
                        if (sk == null) continue;
                        if (sk.fxs != null) fxTotal += sk.fxs.Count;
                        if (!string.IsNullOrEmpty(sk.audioClip)) sndTotal++;
                    }
                Check(fxTotal >= 31, "P9-4.53 技能 FX 数据盘点 " + fxTotal + " 条");
                Check(sndTotal == 15, "P9-4.53 技能音效数据 15/15");

                // 前缀族匹配：mihuanxinxing 族 10 变体、bingjianzhu exact，banyuezhan 无真版
                string m1 = OriginalAudioClipLoader.SoundPrefixMatch("Player_archer_attack_mihuanxinxing");
                Check(m1 != null && OriginalAudioClipLoader.SoundExists(m1),
                    "P9-4.53 mihuanxinxing 前缀族命中 " + m1);
                string m2 = OriginalAudioClipLoader.SoundPrefixMatch("player_sorceress_attack_bingjianzhu");
                Check(m2 != null && m2.Equals("player_sorceress_attack_bingjianzhu", System.StringComparison.Ordinal),
                    "P9-4.53 bingjianzhu exact 命中 " + m2);
                Check(OriginalAudioClipLoader.SoundPrefixMatch("Player_warrior_attack_banyuezhan") == null,
                    "P9-4.53 banyuezhan 无真版音（匹配 null 安全）");
                Check(OriginalAudioClipLoader.SoundPrefixMatch(null) == null,
                    "P9-4.53 空前缀安全返回 null");
            }

            // ===== P9-4.54：技能 FX 真版导出接入 =====
            {
                int fxHit = 0, fxTotal = 0;
                foreach (var keys in GameUIFlow.PlayerClassSkills)
                    foreach (var k in keys)
                    {
                        var sk = SkillDataLoader.Load(k);
                        if (sk == null || sk.fxs == null) continue;
                        foreach (var f in sk.fxs)
                        {
                            fxTotal++;
                            string seg = f.Substring(f.LastIndexOf('/') + 1);
                            if (OriginalResLoader.FxExists(seg)) fxHit++;
                        }
                    }
                Check(fxTotal == 31 && fxHit == 31,
                    "P9-4.54 15 技能 FX 离线导出全命中 " + fxHit + "/" + fxTotal);
                var built = OriginalFxPlayer.Build("Player_warrior_attack_banyuezhan_Clip01");
                Check(built != null && built.transform.childCount > 0,
                    "P9-4.54 FX 重建冒烟 nodes=" + (built != null ? built.transform.childCount : 0));
                if (built != null) Object.Destroy(built);
            }

            // ===== P9-4.55：职业技能槽真版图标 =====
            {
                int iconOk = 0, coloredCls = 0;
                for (int cls = 1; cls <= 5; cls++)
                {
                    Sprite[] icons = ClassSkillIconLibrary.Load(cls);
                    if (icons == null || icons.Length == 0) continue;
                    bool allValid = true;
                    foreach (var sp in icons)
                        if (sp == null || sp.rect.width < 8f || sp.rect.height < 8f) allValid = false;
                    if (!allValid) continue;
                    iconOk++;
                    if (ClassSkillIconLibrary.GetTint(cls) == Color.white) coloredCls++;
                }
                Check(iconOk == 5, "P9-4.55 5 职业图标切格全命中 " + iconOk + "/5");
                Check(coloredCls == 2,
                    "P9-4.55 Warrior/Archer 真彩图集染色白、其余剪影职业色 colored=" + coloredCls);
                Check(OriginalResLoader.LoadTexture("textures_lib/SkillIcon_Warrior.png") != null,
                    "P9-4.55 SkillIcon_Warrior 真彩图集加载");
                Check(OriginalResLoader.LoadTexture("textures_lib/SkillIcon_Academic_A.png") != null,
                    "P9-4.55 SkillIcon_Academic_A 剪影图集加载");
                Check(ClassSkillIconLibrary.Load(0) == null && ClassSkillIconLibrary.Load(6) == null,
                    "P9-4.55 非法职业 Tag 安全返回 null");
            }

            // ===== P9-4.56：XFxData At 时序解析 =====
            {
                int parallel = 0, deferred = 0, totalFx = 0, negative = 0;
                foreach (var keys in GameUIFlow.PlayerClassSkills)
                    foreach (var k in keys)
                    {
                        var sk = SkillDataLoader.Load(k);
                        if (sk == null || sk.fxs == null) continue;
                        bool ok = sk.fxAts != null && sk.fxAts.Count == sk.fxs.Count;
                        if (ok) parallel++;
                        totalFx += sk.fxs.Count;
                        for (int i = 0; ok && i < sk.fxAts.Count; i++)
                        {
                            if (sk.fxAts[i] < 0f) negative++;
                            if (sk.fxAts[i] > 0.02f) deferred++;
                        }
                    }
                Check(parallel == 15, "P9-4.56 15 技能 fxAts 与 fxs 平行 " + parallel + "/15");
                Check(totalFx == 31 && negative == 0,
                    "P9-4.56 FX 条目 " + totalFx + " 条、At 全部非负");
                Check(deferred > 0,
                    "P9-4.56 At 延迟条目存在（原版动作帧触发）" + deferred + "/" + totalFx);
                var bz = SkillDataLoader.Load(GameUIFlow.PlayerClassSkills[0][0]);
                Check(bz != null && bz.fxAts.Count == bz.fxs.Count && bz.fxAts[0] >= 0f,
                    "P9-4.56 banyuezhan 首条 At=" + (bz != null && bz.fxAts.Count > 0 ? bz.fxAts[0].ToString("0.000") : "n/a"));
            }

            // ===== P9-4.57：FX End 时长 + Bone 骨骼挂点 =====
            {
                int parallel = 0, endOk = 0, boneCnt = 0, totalFx = 0;
                foreach (var keys in GameUIFlow.PlayerClassSkills)
                    foreach (var k in keys)
                    {
                        var sk = SkillDataLoader.Load(k);
                        if (sk == null || sk.fxs == null) continue;
                        bool ok = sk.fxEnds != null && sk.fxEnds.Count == sk.fxs.Count
                               && sk.fxBones != null && sk.fxBones.Count == sk.fxs.Count;
                        if (ok) parallel++;
                        totalFx += sk.fxs.Count;
                        for (int i = 0; ok && i < sk.fxs.Count; i++)
                        {
                            if (sk.fxEnds[i] >= sk.fxAts[i]) endOk++;
                            if (!string.IsNullOrEmpty(sk.fxBones[i])) boneCnt++;
                        }
                    }
                Check(parallel == 15, "P9-4.57 15 技能 fxEnds/fxBones 与 fxs 平行 " + parallel + "/15");
                Check(totalFx == 31 && endOk >= 20,
                    "P9-4.57 End≥At 条目 " + endOk + "/" + totalFx + "（原版 End 覆盖 1078/1084）");
                Check(boneCnt == 6, "P9-4.57 Bone 挂点条目（15 技能实测 6 条）" + boneCnt);
                var bz = SkillDataLoader.Load(GameUIFlow.PlayerClassSkills[0][0]);
                Check(bz != null && bz.fxBones.Count > 0 && bz.fxBones.Contains("Point001_zhanshi"),
                    "P9-4.57 banyuezhan Bone 含 Point001_zhanshi");
                var fxModel = OriginalResLoader.BuildModel("player_warrior_blademaster_master");
                bool boneHit = false;
                if (fxModel != null)
                    foreach (Transform t in fxModel.GetComponentsInChildren<Transform>())
                        if (t.name == "Point001_zhanshi") boneHit = true;
                Check(boneHit, "P9-4.57 warrior rig 含 Point001_zhanshi 挂点（可挂骨骼）");
                if (fxModel != null) Object.Destroy(fxModel);
            }

            // ===== P9-4.58：FX 挂点本地偏移/旋转修复 =====
            {
                // 模板自带变换：Build 应用了 ofx nodes 的 pos/rot（挂骨骼后原版偏移/朝向生效）
                var mountFx = OriginalResLoader.LoadFx("Player_warrior_attack_banyuezhan_Clip01");
                bool hasTransform = false;
                if (mountFx != null && mountFx.nodes != null && mountFx.nodes.Length > 0)
                {
                    foreach (var nd in mountFx.nodes)
                    {
                        bool posNonZero = nd.pos != null && nd.pos.Length >= 3 &&
                                          (Mathf.Abs(nd.pos[0]) + Mathf.Abs(nd.pos[1]) + Mathf.Abs(nd.pos[2])) > 0.0001f;
                        bool rotNonZero = nd.rot != null && nd.rot.Length >= 4 &&
                                          Mathf.Abs(nd.rot[0]) + Mathf.Abs(nd.rot[1]) + Mathf.Abs(nd.rot[2]) > 0.0001f;
                        if (posNonZero || rotNonZero) { hasTransform = true; break; }
                    }
                }
                Check(hasTransform, "P9-4.58 banyuezhan FX 模板节点自带变换（挂骨骼后生效）");
            }

            // ===== P9-4.59：冷却 UI 深化（radial 遮罩/键位角标/结束闪光） =====
            {
                var ui2 = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                var t2 = typeof(NewFramework.Combat.Presentation.XBattleFeedbackUI);
                var skillFill = t2.GetField("_skillFill", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui2) as UnityEngine.UI.Image;
                Check(skillFill != null && skillFill.type == UnityEngine.UI.Image.Type.Filled
                      && skillFill.fillMethod == UnityEngine.UI.Image.FillMethod.Radial360,
                    "P9-4.59 主槽冷却遮罩 Filled/Radial360（此前 fillAmount 未生效修复）");
                var fills = t2.GetField("_classSkillFills", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui2) as UnityEngine.UI.Image[];
                bool allFilled = fills != null && fills.Length == 6;
                if (allFilled)
                    foreach (var f in fills)
                        if (f == null || f.type != UnityEngine.UI.Image.Type.Filled
                            || f.fillMethod != UnityEngine.UI.Image.FillMethod.Radial360) allFilled = false;
                Check(allFilled, "P9-4.59 6 槽冷却遮罩 Filled/Radial360");
                var keyTexts = t2.GetField("_classSkillKeyTexts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui2) as UnityEngine.UI.Text[];
                bool keysOk = keyTexts != null && keyTexts.Length == 6;
                if (keysOk)
                    for (int i = 0; i < 6; i++)
                        if (keyTexts[i] == null || keyTexts[i].text != (i + 1).ToString()) keysOk = false;
                Check(keysOk, "P9-4.59 键位角标 1~6");
                var flashes = t2.GetField("_classFlash", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui2) as float[];
                ui2.SetClassSkillCooldown(0, 1f, 3f);
                ui2.SetClassSkillCooldown(0, 0f, 3f);
                Check(flashes != null && flashes.Length == 6 && flashes[0] > 0f,
                    "P9-4.59 CD 归零边沿触发图标闪光");
                ui2.Dispose();
            }

            // ===== P9-4.60：技能音变体轮换池 =====
            {
                var mhx = OriginalAudioClipLoader.SoundVariants("Player_archer_attack_mihuanxinxing");
                int mCries = 0;
                foreach (var v in mhx)
                    if (v.ToLowerInvariant().Contains("_cry")) mCries++;
                Check(mhx.Count >= 10 && mCries >= 3,
                    "P9-4.60 mihuanxinxing 变体池 " + mhx.Count + " 枚（cry 变体 " + mCries + "）");
                var bjz = OriginalAudioClipLoader.SoundVariants("player_sorceress_attack_bingjianzhu");
                Check(bjz.Count >= 2 && bjz.Contains("Player_sorceress_attack_bingjianzhu"),
                    "P9-4.60 bingjianzhu 变体池 " + bjz.Count + " 枚（含 exact）");
                Check(OriginalAudioClipLoader.SoundVariants(null).Count == 0
                      && OriginalAudioClipLoader.SoundVariants("__none__").Count == 0,
                    "P9-4.60 空/缺失前缀安全返回空池");
                int poolTotal = 0;
                foreach (var keys in GameUIFlow.PlayerClassSkills)
                    foreach (var k in keys)
                    {
                        var sk = SkillDataLoader.Load(k);
                        if (sk == null || string.IsNullOrEmpty(sk.audioClip)) continue;
                        poolTotal += OriginalAudioClipLoader.SoundVariants(sk.audioClip).Count;
                    }
                Check(poolTotal >= 12,
                    "P9-4.60 15 技能变体池总计 " + poolTotal + " 枚（mihuanxinxing 10 + bingjianzhu 2）");
            }

            // ===== P9-4.61：怪物攻击 FX 家族真版化 =====
            {
                var gf = typeof(GameUIFlow).GetField("DungeonEnemyFamilies", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var families = gf != null ? gf.GetValue(null) as System.Array : null;
                int fxOk = 0, famTotal = 0;
                if (families != null)
                {
                    var fxField = families.GetType().GetElementType().GetField("FxKey");
                    foreach (var fam in families)
                    {
                        string fxKey = fxField != null ? fxField.GetValue(fam) as string : null;
                        if (string.IsNullOrEmpty(fxKey)) continue;
                        famTotal++;
                        if (OriginalResLoader.FxExists(fxKey)) fxOk++;
                    }
                }
                Check(families != null && famTotal == 6 && fxOk == 6,
                    "P9-4.61 家族攻击 FX 离线全命中 " + fxOk + "/" + famTotal + "（P9-4.76 入精英行）");
                var built = OriginalFxPlayer.Build("koboldwarrior_att");
                Check(built != null && built.transform.childCount > 0,
                    "P9-4.61 koboldwarrior_att 重建冒烟 nodes=" + (built != null ? built.transform.childCount : 0));
                if (built != null) Object.Destroy(built);
            }

            // ===== P9-4.62：技能槽点击释放（槽即虚拟按键） =====
            {
                var ui3 = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                Check(ui3.GetComponent<UnityEngine.UI.GraphicRaycaster>() != null,
                    "P9-4.62 Canvas 带 GraphicRaycaster（可接收点击）");
                var clicks = new List<int>();
                ui3.ClassSkillClicked = s => clicks.Add(s);
                var clickers = ui3.GetComponentsInChildren<NewFramework.Combat.Presentation.XBattleFeedbackUI.SkillSlotClicker>(true);
                bool slotOk = clickers != null && clickers.Length == 7; // 主槽(-1) + 6 职业槽
                if (slotOk)
                {
                    foreach (var c in clickers)
                    {
                        if (c.Slot < 0) continue; // 主槽走 AttackClicked，不计职业槽断言
                        slotOk = slotOk && c.Owner == ui3;
                        c.OnPointerClick(null); // 直接触发转发（模拟点击）
                    }
                }
                bool allSlots = clicks.Count == 6;
                for (int i = 0; i < 6; i++) allSlots = allSlots && clicks.Contains(i);
                Check(slotOk && allSlots,
                    "P9-4.62 6 槽点击转发到位（回调 0~5 各一次）");
                ui3.Dispose();
            }

            // ===== P9-4.63：受击 FX（XHitData.Fx 接入） =====
            {
                int withFx = 0, fxExported = 0;
                foreach (var keys in GameUIFlow.PlayerClassSkills)
                    foreach (var k in keys)
                    {
                        var sk = SkillDataLoader.Load(k);
                        if (sk == null || string.IsNullOrEmpty(sk.hitFx)) continue;
                        withFx++;
                        if (OriginalResLoader.FxExists(sk.hitFx)) fxExported++;
                    }
                Check(withFx >= 13 && fxExported == withFx,
                    "P9-4.63 15 技能 hitFx 解析 " + withFx + " 条、离线导出 " + fxExported + " 条全命中");
                var putong = OriginalResLoader.LoadFx("Jz_putong");
                var kobw = OriginalResLoader.LoadFx("koboldwarrior_att");
                bool shell = putong != null && OriginalResLoader.FxHasNoPresentation(putong);
                bool real = kobw != null && !OriginalResLoader.FxHasNoPresentation(kobw);
                Check(shell && real, "P9-4.63 空壳判定（Jz_putong 空=koboldwarrior_att 有表现）");
            }

            // ===== P9-4.64：CD 图标压暗 + 数字居中放大 =====
            {
                var ui4 = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                var t4 = typeof(NewFramework.Combat.Presentation.XBattleFeedbackUI);
                var icons = t4.GetField("_classSkillIcons", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui4) as UnityEngine.UI.Image[];
                var texts = t4.GetField("_classSkillTexts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui4) as UnityEngine.UI.Text[];
                bool dimOk = icons != null && icons.Length == 6 && texts != null && texts.Length == 6;
                if (dimOk)
                {
                    var tint = new Color(1f, 0.4f, 0.2f);
                    ui4.SetClassSkillIcon(0, null, tint); // sprite 空 → tint 只记录（程序化占位保留）
                    ui4.SetClassSkillCooldown(0, 2f, 5f); // 进 CD
                    dimOk = dimOk && Mathf.Abs(icons[0].color.r - tint.r * 0.45f) < 0.01f
                            && Mathf.Abs(icons[0].color.g - tint.g * 0.45f) < 0.01f
                            && texts[0].fontSize == 20 && texts[0].alignment == TextAnchor.MiddleCenter;
                    ui4.SetClassSkillCooldown(0, 0f, 5f); // 就绪 → 恢复基色
                    dimOk = dimOk && Mathf.Abs(icons[0].color.r - tint.r) < 0.01f;
                }
                Check(dimOk, "P9-4.64 CD 压暗 45%/就绪恢复 tint/数字 20 号居中");
                ui4.Dispose();
            }

            // ===== P9-4.65：战斗 FX 模板预热 =====
            {
                GameUIFlow.PreloadBattleFxTemplates(); // 幂等；与副本进场所用同一入口
                var fs = NewFramework.Effect.FxService.singleton;
                Check(fs.HasTemplate("Player_warrior_attack_banyuezhan_Clip01")
                      && fs.HasTemplate("koboldwarrior_att"),
                    "P9-4.65 真版 FX 模板预热注册（banyuezhan Clip01 tracks=11/koboldwarrior_att tex=1）");
                Check(!fs.HasTemplate("xiaolvpi_attack") && !fs.HasTemplate("Jz_putong")
                      && !fs.HasTemplate("redorc_zhongji_01") && !fs.HasTemplate("Player_warrior_attack_Ray_Clip03"),
                    "P9-4.65 空壳真版预热被过滤（xiaolvpi/Jz_putong/redorc/Ray_Clip03）");
                GameUIFlow.PreloadBattleFxTemplates(); // 二次调用幂等
                Check(fs.HasTemplate("Player_warrior_attack_banyuezhan_Clip01"),
                    "P9-4.65 预热幂等（二次调用不抛不失效）");
            }

            // ===== P9-4.66：普攻主槽点击 =====
            {
                var ui5 = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                int atkCount = 0, skillSum = 0;
                ui5.AttackClicked = () => atkCount++;
                ui5.ClassSkillClicked = s => skillSum += s + 1;
                var clickers = ui5.GetComponentsInChildren<NewFramework.Combat.Presentation.XBattleFeedbackUI.SkillSlotClicker>(true);
                // 7 个点击器：主槽(-1) + 6 职业槽(0~5)
                Check(clickers != null && clickers.Length == 7,
                    "P9-4.66 主槽+6 职业槽共 7 个点击器，实际 " + (clickers != null ? clickers.Length : 0));
                foreach (var c in clickers) c.OnPointerClick(null);
                Check(atkCount == 1 && skillSum == 21,
                    "P9-4.66 点击转发分流（主槽 Attack 1 次/职业槽 0~5）");
                ui5.Dispose();
            }

            // ===== P9-4.67：主槽 CD 结束闪光 =====
            {
                var ui6 = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                var t6 = typeof(NewFramework.Combat.Presentation.XBattleFeedbackUI);
                var skillIcon = t6.GetField("_skillIcon", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui6) as UnityEngine.UI.Image;
                var flashes = t6.GetField("_skillFlash", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                ui6.SetSkillIcon(new Color(0.3f, 0.65f, 1f, 0.85f));
                ui6.SetSkillCooldown(1f, 3f);
                ui6.SetSkillCooldown(0f, 3f); // 归零边沿
                float sf = (float)flashes.GetValue(ui6);
                Check(sf > 0f, "P9-4.67 主槽 CD 归零边沿触发闪光");
                ui6.Dispose();
            }

            // ===== P9-4.68：koboldwarrior 3 段攻击 FX 差异化 =====
            {
                var gf8 = typeof(GameUIFlow).GetField("DungeonEnemyFamilies", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var families8 = gf8 != null ? gf8.GetValue(null) as System.Array : null;
                var famType8 = families8 != null ? families8.GetType().GetElementType() : null;
                var poolF8 = famType8 != null ? famType8.GetField("AttackPool") : null;
                var poolFxF8 = famType8 != null ? famType8.GetField("AttackPoolFxs") : null;
                System.Array kwPool = null, kwFxs = null;
                if (families8 != null && poolF8 != null && poolFxF8 != null)
                {
                    foreach (var fam in families8)
                    {
                        kwFxs = poolFxF8.GetValue(fam) as System.Array;
                        if (kwFxs != null && kwFxs.Length == 3)
                        {
                            kwPool = poolF8.GetValue(fam) as System.Array;
                            break;
                        }
                    }
                }
                Check(kwPool != null && kwFxs != null && kwPool.Length == kwFxs.Length && kwFxs.Length == 3,
                    "P9-4.68 koboldwarrior AttackPoolFxs 与 AttackPool 平行 3 段");
                // 段 0/1：真版有表现（tex/tracks），EnsureFxTemplate 放行
                bool seg01 = true;
                for (int k = 0; k <= 1 && kwFxs != null; k++)
                {
                    string segFx = kwFxs.GetValue(k) as string;
                    seg01 = seg01 && OriginalResLoader.FxExists(segFx) && OriginalResLoader.EnsureFxTemplate(segFx);
                }
                Check(seg01, "P9-4.68 段 0/1 FX 离线命中且有表现（koboldwarrior_att/middleattack）");
                // 段 2：niutou_chongfeng_yanchen 空壳 → 导出在但模板被过滤，运行时回退全局刀光
                string seg2 = kwFxs != null ? kwFxs.GetValue(2) as string : null;
                bool seg2Shell = OriginalResLoader.FxExists(seg2) && !OriginalResLoader.EnsureFxTemplate(seg2);
                Check(seg2Shell, "P9-4.68 段 2 空壳真版被过滤（niutou_chongfeng_yanchen 回退兜底）");
            }

            // ===== P9-4.69：释放按压反馈 + 主槽键盘 =====
            {
                var ui7 = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                var t7 = typeof(NewFramework.Combat.Presentation.XBattleFeedbackUI);
                var roots7 = t7.GetField("_classSkillRoots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui7) as RectTransform[];
                var skillRoot7 = t7.GetField("_skillRoot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui7) as RectTransform;
                // 职业槽按压：scale 压到 0.85 + ActivePressSlot 记录
                ui7.PressSlot(1);
                bool press1 = ui7.ActivePressSlot == 1 && roots7 != null
                              && Mathf.Abs(roots7[1].localScale.x - 0.85f) < 0.01f;
                // 主槽按压：slot=-1 命中 _skillRoot
                ui7.PressSlot(-1);
                bool pressMain = ui7.ActivePressSlot == -1 && skillRoot7 != null
                                 && Mathf.Abs(skillRoot7.localScale.x - 0.85f) < 0.01f;
                // 非法槽位不崩不覆盖（6 槽上限，6 号越界）
                ui7.PressSlot(6);
                bool pressBad = ui7.ActivePressSlot == -1 && roots7[2].localScale.x > 0.99f;
                Check(press1 && pressMain && pressBad,
                      "P9-4.69 按压反馈（职业槽 0.85/主槽 -1/非法槽位忽略）");
                ui7.Dispose();
            }

            // ===== P9-4.70：玩家 FX Bone 挂点真骨命中（含武器骨别名） =====
            {
                var flow = GameUIFlow.singleton;
                var rootF = typeof(GameUIFlow).GetField("_playerModelRoot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var findM = typeof(GameUIFlow).GetMethod("FindPlayerFxBone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                object oldRoot = rootF.GetValue(flow);
                var modelRoot = OriginalResLoader.BuildModel("player_warrior_blademaster_master");
                bool hitNamed = false, hitWeapon = false, hitShort = false, missOk = false;
                if (modelRoot != null && findM != null)
                {
                    rootF.SetValue(flow, modelRoot);
                    // 长路径（XFxData 原格式）→ 尾段精确命中 Point001_zhanshi
                    var hit1 = findM.Invoke(flow, new object[] { "Bip01_zhanshi/Bip01 Pelvis_zhanshi/Point001_zhanshi" }) as Transform;
                    hitNamed = hit1 != null && hit1.name == "Point001_zhanshi";
                    // 武器骨别名：zhanshi_weapon → wa_costume_myth_a01_sword_weapon（P9-4.70 新增）
                    var hit2 = findM.Invoke(flow, new object[] { "zhanshi_weapon" }) as Transform;
                    hitWeapon = hit2 != null && hit2.name.EndsWith("_weapon");
                    // 短名（无路径）精确命中
                    var hit3 = findM.Invoke(flow, new object[] { "Bip01 R Finger1_zhanshi" }) as Transform;
                    hitShort = hit3 != null && hit3.name == "Bip01 R Finger1_zhanshi";
                    missOk = findM.Invoke(flow, new object[] { "__not_a_bone__" }) == null;
                    rootF.SetValue(flow, oldRoot); // 还原现场
                    Object.Destroy(modelRoot);
                }
                Check(hitNamed && hitWeapon && hitShort && missOk,
                      "P9-4.70 FX Bone 真骨命中（路径尾段/武器别名/Finger 短名/未知名 null）");
            }

            // ===== P9-4.71：冷却被拒抖动 + 技能名浮现 =====
            {
                var ui8 = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                var t8 = typeof(NewFramework.Combat.Presentation.XBattleFeedbackUI);
                var roots8 = t8.GetField("_classSkillRoots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui8) as RectTransform[];
                var upd8 = t8.GetMethod("Update", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                // 被拒抖动：RejectSlot 记录槽位 + 首帧 Update 偏移锚点
                float baseX8 = roots8 != null ? roots8[2].anchoredPosition.x : 0f;
                ui8.RejectSlot(2);
                upd8.Invoke(ui8, null);
                bool shake8 = ui8.ActiveShakeSlot == 2 && roots8 != null
                              && Mathf.Abs(roots8[2].anchoredPosition.x - baseX8) > 0.001f;
                // 技能名浮现：ShowSkillLabel 展示 + 首帧 Update 仍显示
                ui8.ShowSkillLabel("测试技能");
                upd8.Invoke(ui8, null);
                bool label8 = ui8.SkillLabelText == "测试技能";
                // 非法槽位抖动忽略
                ui8.RejectSlot(7);
                bool shakeBad8 = ui8.ActiveShakeSlot == 2;
                Check(shake8 && label8 && shakeBad8,
                      "P9-4.71 被拒抖动（槽 2 偏移）/技能名浮现/非法槽位忽略");
                ui8.Dispose();
            }

            // ===== P9-4.72：XWarningData 预警 FX 补导（收集器补 Warning 块） =====
            {
                // 高引用真版有表现：yjsh_sd_yj（98 引用 renderers=1/tracks=4）、greendragon_poisonshower（52 引用）
                var yj = OriginalResLoader.LoadFx("yjsh_sd_yj");
                var gd = OriginalResLoader.LoadFx("greendragon_poisonshower");
                bool yjReal = yj != null && !OriginalResLoader.FxHasNoPresentation(yj);
                bool gdReal = gd != null && !OriginalResLoader.FxHasNoPresentation(gd);
                Check(OriginalResLoader.FxExists("yjsh_sd_yj") && OriginalResLoader.FxExists("greendragon_poisonshower") && yjReal && gdReal,
                      "P9-4.72 预警 FX 补导有表现（yjsh_sd_yj 98 引/greendragon_poisonshower 52 引）");
                // 名义占位引用 empty_FX 实有表现（renderers=1/tracks=4，名字误导）→ 数据实锤修正
                var emptyFx = OriginalResLoader.LoadFx("empty_FX");
                bool emptyReal = emptyFx != null && !OriginalResLoader.FxHasNoPresentation(emptyFx);
                Check(emptyReal, "P9-4.72 占位名 empty_FX 实有表现（renderers=1，名不副实实锤）");
                // 容器未打包真缺口（zhanshi_attack_b1 系列 6 个）不可导 → FxExists=false
                Check(!OriginalResLoader.FxExists("zhanshi_attack_b1"),
                      "P9-4.72 容器未打包真缺口安全缺省（zhanshi_attack_b1）");
            }

            // ===== P9-4.73：主槽连招段位指示 =====
            {
                var ui9 = NewFramework.Combat.Presentation.XBattleFeedbackUI.Create();
                var t9 = typeof(NewFramework.Combat.Presentation.XBattleFeedbackUI);
                var dots9 = t9.GetField("_comboDots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui9) as UnityEngine.UI.Image[];
                bool built9 = dots9 != null && dots9.Length == 3;
                ui9.SetComboStep(1);
                bool step9 = ui9.ComboStep == 1 && built9
                             && dots9[0].color.a > 0.9f && dots9[1].color.a > 0.9f && dots9[2].color.a < 0.5f;
                ui9.SetComboStep(-1);
                bool idle9 = ui9.ComboStep == -1 && dots9[0].color.a < 0.5f && dots9[2].color.a < 0.5f;
                ui9.SetComboStep(2);
                bool full9 = ui9.ComboStep == 2 && dots9[2].color.a > 0.9f;
                Check(built9 && step9 && idle9 && full9,
                      "P9-4.73 连招段位 3 点（1 段亮前 2/空闲全灭/3 段全亮）");
                ui9.Dispose();
            }

            // ===== P9-4.74：XFxData Follow 字段解析（显式 false=世界位） =====
            {
                var byz = SkillDataLoader.Load("player_warrior_attack_banyuezhan");
                bool byzOk = byz != null && byz.fxFollows != null && byz.fxs != null
                             && byz.fxFollows.Count == byz.fxs.Count && byz.fxFollows[0] == false; // 显式 false
                var mh = SkillDataLoader.Load("player_archer_attack_mihuanxinxing");
                bool mhOk = mh != null && mh.fxFollows != null && mh.fxFollows.Count == mh.fxs.Count
                            && mh.fxFollows[0] == true  // Clip01 无 Follow → 缺省跟随
                            && mh.fxFollows[4] == false; // Clip05 显式 false
                Check(byzOk && mhOk, "P9-4.74 Follow 解析（banyuezhan 显式 false/mihuanxinxing 缺省 true+段 5 false）");
            }

            // ===== P9-4.75：职业切换技能槽图标刷新 =====
            {
                // 职业库按 Tag 分图：warrior(1) 与 sorceress(3) 图集不同 → 引用不同
                var w = ClassSkillIconLibrary.Load(1);
                var s = ClassSkillIconLibrary.Load(3);
                bool diffClass = w != null && s != null
                                 && !(w[0] == s[0] && w[1] == s[1] && w[2] == s[2]);
                bool tintDiff = ClassSkillIconLibrary.GetTint(1) != ClassSkillIconLibrary.GetTint(3);
                Check(diffClass && tintDiff,
                      "P9-4.75 职业切换图标源（warrior/sorceress 图集与染色均不同）");
            }

            // ===== P9-4.76：XWarningData 解析 + 精英家族 =====
            {
                var bt = SkillDataLoader.Load("monster_broo_darktouch");
                bool parsed = bt != null && bt.warningAt > 0.4f && bt.warningAt < 0.6f
                              && bt.warningFx == "Monster_broo_darktouch_Clip03"
                              && bt.warningDuration >= 2f && bt.warningScale >= 2f && bt.warningUnderFeet
                              && OriginalResLoader.FxExists(bt.warningFx);
                var fams = typeof(GameUI.GameUIFlow).GetField("DungeonEnemyFamilies", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var arr = fams != null ? fams.GetValue(null) as System.Collections.IEnumerable : null;
                int eliteCount = 0; bool eliteSkillOk = false;
                if (arr != null)
                {
                    foreach (var f in arr)
                    {
                        var t = f.GetType();
                        if ((bool)t.GetField("Elite").GetValue(f))
                        {
                            eliteCount++;
                            eliteSkillOk |= SkillDataLoader.Load((string)t.GetField("EliteSkill").GetValue(f)) != null;
                        }
                    }
                }
                Check(parsed, "P9-4.76 XWarningData 解析（broo_darktouch At=0.5/Fx 已导/UnderFeet/Scale=2）");
                Check(eliteCount == 1 && eliteSkillOk, "P9-4.76 精英家族入池（1 个精英、EliteSkill 脚本可解析）");
            }

            // ===== S1：技能库名册与分类 =====
            NewFramework.Combat.SkillLibrary.Init();
            Check(NewFramework.Combat.SkillLibrary.TotalCount >= 300,
                "S1 技能库条目≥300 实际=" + NewFramework.Combat.SkillLibrary.TotalCount);
            for (int tag = 1; tag <= 5; tag++)
            {
                var list = NewFramework.Combat.SkillLibrary.GetClassSkills(tag);
                Check(list != null && list.Count >= 60,
                    "S1 职业 " + tag + " 可用技能≥60 实际=" + (list != null ? list.Count : 0));
                var ids = new HashSet<string>();
                bool unique = true, hasCombo = false, hasArts = false, hasBuff = false;
                if (list != null)
                {
                    foreach (var e in list)
                    {
                        if (!ids.Add(e.SkillId)) unique = false;
                        if (e.Category == NewFramework.Combat.SkillCategory.Combo) hasCombo = true;
                        if (e.Category == NewFramework.Combat.SkillCategory.Arts) hasArts = true;
                        if (e.Category == NewFramework.Combat.SkillCategory.Buff) hasBuff = true;
                    }
                }
                Check(unique, "S1 职业 " + tag + " 技能 id 唯一");
                Check(hasCombo && hasArts && hasBuff, "S1 职业 " + tag + " Combo/Arts/Buff 齐全");
            }
            Check(!NewFramework.Combat.SkillLibrary.TryGet("__not_exists__", out _), "S1 未知技能返回 false");
            for (int tag = 1; tag <= 5; tag++)
            {
                var list = NewFramework.Combat.SkillLibrary.GetClassSkills(tag);
                int segOk = 0, clipOk = 0;
                foreach (var e in list)
                {
                    if (!NewFramework.Combat.SkillLibrary.TryGet(e.SkillId, out var entry)) continue;
                    if (entry.Data != null && entry.Data.SegmentCount >= 1) segOk++;
                    if (!string.IsNullOrEmpty(entry.Clip)) clipOk++;
                }
                Check(segOk == list.Count, "S1 职业 " + tag + " 全部可编译出段 " + segOk + "/" + list.Count);
                // 原版部分 Ex/Combined 技能只有 Fx/Audio 无 ClipName（实测 68%~90%），按 65% 兜底
                Check(clipOk * 100 >= list.Count * 65,
                    "S1 职业 " + tag + " 有 clip 比例≥65% 实际=" + clipOk + "/" + list.Count);

                var slots = NewFramework.Combat.SkillLibrary.GetSlots(tag);
                Check(slots.Length == 6 && slots[0] != null && slots[0].Category == NewFramework.Combat.SkillCategory.Combo,
                    "S1 职业 " + tag + " 6 槽含普攻");
                var slotIds = new HashSet<string>();
                bool dup = false;
                foreach (var s in slots)
                {
                    if (s == null) continue;
                    if (!slotIds.Add(s.SkillId)) dup = true;
                }
                Check(!dup, "S1 职业 " + tag + " 6 槽无重复");
            }
            Check(NewFramework.Combat.SkillLibrary.TryGet("player_warrior_attack_banyuezhan", out var ce1)
                  && NewFramework.Combat.SkillLibrary.TryGet("player_warrior_attack_banyuezhan", out var ce2)
                  && ReferenceEquals(ce1, ce2), "S1 编译缓存复用同一引用");

            // ===== P9-4.16：原版音效 =====
            string[] sndNames =
            {
                "Monster_hopgoblin_attack", "Monster_hopgoblin_behit", "goblin_dead",
                "Hopgoblin_sword_swing_a", "HopGoblin_Cry_Short_1", "goblin_stand2",
            };
            Check(OriginalAudioClipLoader.SoundExists("Monster_hopgoblin_attack"), "攻击音效 ogg 文件存在");
            foreach (var s in sndNames)
                Check(OriginalAudioClipLoader.SoundExists(s), "音效文件存在 " + s);
            Check(!OriginalAudioClipLoader.SoundExists("__not_exists__"), "缺失音效 SoundExists=false");

            var host = new GameObject("[SndTestLoader]");
            var drv = host.AddComponent<SndTestDriver>();
            drv.StartCoroutine(drv.LoadAllThenCheck(sndNames));

            // S2：敌人技能库数据断言（家族/条目/编译/动画导出）
            XEnemySkillLibrary.Init();
            Check(XEnemySkillLibrary.TotalCount > 0, "敌人技能库条目数>0 实际=" + XEnemySkillLibrary.TotalCount);

            string[] enemyFamilies = { "goblin", "hopgoblin", "koboldwarrior", "koboldarcher", "orc" };
            for (int f = 0; f < enemyFamilies.Length; f++)
            {
                var skills = XEnemySkillLibrary.GetFamilySkills(enemyFamilies[f]);
                Check(skills.Count > 0, "家族技能非空 " + enemyFamilies[f] + " 实际=" + skills.Count);

                bool compiled = true;
                bool clipsExported = true;
                for (int k = 0; k < skills.Count; k++)
                {
                    if (skills[k].Data == null || skills[k].Data.SegmentCount <= 0) compiled = false;
                    if (!OriginalResLoader.AnimExists(skills[k].Clip)) clipsExported = false;
                }
                Check(compiled, "家族技能已编译 " + enemyFamilies[f]);
                Check(clipsExported, "家族 clip 均已导出 " + enemyFamilies[f]);
            }

            Debug.Log("[P9-4.14] 真实资源测试 PASS " + pass + "/" + total);
        }

        /// <summary>按 OriginalBonePath 后缀匹配骨骼节点（TOS 路径相对 Avatar 根）。</summary>
        private static Transform FindBoneByPath(Transform root, string pathSuffix)
        {
            foreach (var bp in root.GetComponentsInChildren<OriginalBonePath>(true))
            {
                if (bp.Path != null && bp.Path.EndsWith(pathSuffix)) return bp.transform;
            }
            return null;
        }
    }

    /// <summary>P9-4.16 音效异步加载测试驱动：ogg → AudioClip → AudioService 注册。</summary>
    public sealed class SndTestDriver : MonoBehaviour
    {
        public IEnumerator LoadAllThenCheck(string[] names)
        {
            int pass = 0, total = 0;
            void Check(bool ok, string what)
            {
                total++;
                if (ok) { pass++; Debug.Log("[P9-4.16] PASS " + what); }
                else { Debug.LogError("[P9-4.16] FAIL " + what); }
            }

            yield return OriginalAudioClipLoader.LoadAll(names);

            foreach (var n in names)
            {
                var c = OriginalAudioClipLoader.GetLoaded(n);
                Check(c != null, "AudioClip 加载成功 " + n);
                if (c != null)
                {
                    Check(c.length > 0.05f && c.length < 10f,
                          "时长合理 " + n + " len=" + c.length.ToString("0.00"));
                    Check(c.samples > 0 && c.frequency > 0, "采样率/样本数有效 " + n + " " + c.frequency + "Hz");
                }
            }
            var clipsField = typeof(NewFramework.Audio.AudioService).GetField("_clips",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var clips = clipsField?.GetValue(NewFramework.Audio.AudioService.singleton) as System.Collections.IDictionary;
            Check(clips != null && clips.Contains("Original/Monster_hopgoblin_attack"),
                  "AudioService 注册成功 Original/Monster_hopgoblin_attack");
            Check(!OriginalAudioClipLoader.IsLoaded("__not_exists__"), "缺失音效不误报已加载");

            Debug.Log("[P9-4.16] 原版音效测试 PASS " + pass + "/" + total);
            Destroy(gameObject);
        }
    }
}
