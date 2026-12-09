using NewFramework.Content;
using NewFramework.Core;
using NewFramework.OriginalRes;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameUI.Battle
{
    /// <summary>
    /// 战斗表现装配与调度中枢（S7-2）：宿主（GameUIFlow）只保留业务入口，
    /// "怎么建模型/动画/播放器/量身高"等表现装配知识全部收在此类。
    ///
    ///   - <see cref="AttachEnemyViews"/>：副本目标逐槽位家族装配（唯一装配产物是视图）；
    ///   - <see cref="AttachPlayerModel"/>：玩家真版模型 + clip 播放器；
    ///   - 模型身高测量/缩放工具。
    /// </summary>
    public static class XBattlePresenter
    {
        /// <summary>玩家模型目标身高（米）：原版模型单位不是米，固定倍率会得到 0.9 米"小人"。</summary>
        public const float PlayerTargetHeight = 1.75f;

        /// <summary>玩家模型兜底缩放（实测身高不可用时）。</summary>
        public const float PlayerModelScale = 1.5f;

        /// <summary>
        /// 副本地面过曝修正（S5，P4-3 下沉）：Floor 用内置白色 Default-Material，被 1.5 强度点光照成纯白。
        /// 运行期实例化材质改成中性灰，并压低点光，不改场景资产与内置材质。
        /// </summary>
        public static void FixDungeonFloorLook(string sceneName)
        {
            Scene scene = SceneManager.GetSceneByName(sceneName);
            if (!scene.IsValid() || !scene.isLoaded) return;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                MeshRenderer[] renderers = roots[i].GetComponentsInChildren<MeshRenderer>(true);
                for (int k = 0; k < renderers.Length; k++)
                {
                    MeshRenderer r = renderers[k];
                    if (r == null || r.gameObject.name != "Floor") continue;
                    Material mat = r.material;          // 实例化，避免改到内置资产
                    mat.color = new Color(0.30f, 0.33f, 0.30f, 1f);
                    if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
                    if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
                }

                Light[] lights = roots[i].GetComponentsInChildren<Light>(true);
                for (int k = 0; k < lights.Length; k++)
                {
                    if (lights[k] != null && lights[k].gameObject.name == "DungeonLight")
                        lights[k].intensity = 1.0f;
                }
            }
        }

        /// <summary>
        /// 副本目标逐槽位装配：家族选择 → 模型构建/缩放/朝向 → 动画播放器 → 写视图。
        /// 资源缺失时保留占位（视图 ModelRoot/AnimPlayer 为 null，表现层程序化降级）。
        /// </summary>
        /// <param name="targets">副本目标槽位（Cube 占位节点）。</param>
        /// <param name="view">表现视图上下文（敌人视图由本方法创建）。</param>
        public static void AttachEnemyViews(GameObject[] targets, XBattleViewContext view)
        {
            int count = targets != null ? targets.Length : 0;

            for (int i = 0; i < count; i++)
            {
                GameObject target = targets[i];
                var actor = new XBattleActorView { SlotIndex = i, FamilyIdx = -1, Target = target };
                view.AddEnemy(actor);
                if (target == null) continue;

                var cubeRenderer = target.GetComponent<MeshRenderer>();
                // 目标节点本身在场景里就放在地面上（y=0）；占位 Cube 是以地面为球心的 1m 方块，
                // 其 bounds.min.y=-0.5 不是脚底，直接用它会把整只怪埋进地板半米。
                float feetY = target.transform.position.y;

                // P9-4.21/4.22：随机敌人家族（6 家族），模型与动画按家族配对。
                // S6 首领房：最后一个槽位固定精英家族（编成见 XBattleDungeonFlowDriver.BuildDefaultConfig）
                int famIdx = i == count - 1
                    ? XBattleDefLibrary.DungeonBossFamilyIdx
                    : Random.Range(0, XBattleDefLibrary.EnemyFamilies.Length);
                XEnemyFamilyDef fam = XBattleDefLibrary.EnemyFamilies[famIdx];

                // S7-2：家族静态配置写入视图（第 1 步双写的宿主数组改由宿主回填）
                actor.FamilyIdx = famIdx;
                actor.Ranged = fam.Ranged;
                actor.AttackRange = fam.AttackRange;
                actor.IdleAnim = fam.Idle;
                actor.RunAnim = fam.Run;
                actor.AttackAnim = fam.Attack;
                actor.HitFrontAnim = fam.Hit;
                actor.HitLeftAnim = fam.HitLeft;
                actor.HitRightAnim = fam.HitRight;
                actor.DeadAnim = fam.Dead;
                actor.AttackPool = fam.AttackPool;
                actor.SndAttack = fam.SndAttack;
                actor.SndDead = fam.SndDead;
                actor.SndHit = fam.SndHit;

                // P10-4：优先原生 prefab，缺失/关闭回退 JSON 链
                string enemyModel = fam.Models[Random.Range(0, fam.Models.Length)];
                GameObject model = NativeResProvider.TryBuildModel(enemyModel, target.transform);
                if (model == null) model = OriginalResLoader.BuildModel(enemyModel, target.transform);
                if (model == null) continue; // 无模型：播放器留空，占位 Cube 保持

                actor.ModelRoot = model;

                // 模型静止姿态朝 +Z，与副本目标节点同向；目标由 brain 每帧转向玩家，
                // 这里必须用 localRotation 继承目标朝向（写世界 180° 会让怪始终背对玩家）。
                model.transform.localRotation = Quaternion.identity;
                // 按目标身高反算缩放（不同家族模型原始尺寸不一）
                float rawHeight = MeasureModelHeight(model);
                float targetHeight = fam.Elite ? XBattleDefLibrary.EnemyEliteTargetHeight : XBattleDefLibrary.EnemyTargetHeight;
                float scale = rawHeight > 0.05f
                    ? targetHeight / rawHeight
                    : (fam.Elite ? XBattleDefLibrary.EnemyModelScale * 1.6f : XBattleDefLibrary.EnemyModelScale);
                model.transform.localScale = Vector3.one * scale;
                // 模型脚底在局部 y=0（实测包围盒 min.y≈0），对齐到占位方块底面。
                model.transform.position = new Vector3(target.transform.position.x, feetY, target.transform.position.z);

                // P10-5：原生骨骼动画优先（Animator + AnimationClip），缺失/关闭回退 JSON 轨道采样
                IXClipAnimPlayer animPlayer = NativeResProvider.CreateClipPlayer(enemyModel, model);
                if (animPlayer == null) animPlayer = model.AddComponent<OriginalAnimPlayer>();
                animPlayer.Play(fam.Idle, true); // 失败也保留播放器，后续攻击/受击仍可尝试
                actor.AnimPlayer = animPlayer;

                if (cubeRenderer != null) cubeRenderer.enabled = false;
                var cubeCollider = target.GetComponent<Collider>();
                if (cubeCollider != null) cubeCollider.enabled = false;
            }
        }

        /// <summary>
        /// 玩家真版模型装配（P9-4.33/P9-4.50/P11）：按职业选型，详细 rig 优先、失败回退 master。
        /// 构建失败返回 false（宿主保持程序化表现）。
        /// </summary>
        /// <param name="playerClass">职业（1 基，对应职业模型表）。</param>
        /// <param name="anchor">模型挂点（宿主 EnsurePlayerAnchor 创建）。</param>
        /// <param name="detailedModels">职业详细 rig 表（宿主常量组，缺失项 null）。</param>
        /// <param name="model">输出：模型根节点。</param>
        /// <param name="clipPlayer">输出：原版 clip 播放器。</param>
        public static bool AttachPlayerModel(int playerClass, Transform anchor, string[] detailedModels,
                                             out GameObject model, out IXClipAnimPlayer clipPlayer)
        {
            model = null;
            clipPlayer = null;
            string baseModelName = PlayerClassModels[Mathf.Clamp(playerClass, 1, PlayerClassModels.Length) - 1];
            if (string.IsNullOrEmpty(baseModelName)) return false;
            // P11 方案 A：优先用详细 rig（基础身体 + 装备部件，多 SMR 共享骨骼），
            // 详细模型缺失/构建失败时回退原 master 模型。
            string modelName = baseModelName;
            string detailed = detailedModels[Mathf.Clamp(playerClass, 1, detailedModels.Length) - 1];
            if (!string.IsNullOrEmpty(detailed) && OriginalResLoader.ModelExists(detailed))
                modelName = detailed;

            var built = NativeResProvider.TryBuildModel(modelName, anchor);
            if (built == null) built = OriginalResLoader.BuildModel(modelName, anchor);
            if (built == null && modelName != baseModelName)
            {
                XDebug.singleton.AddLog("[玩家模型] 详细 rig 构建失败，回退 ", baseModelName);
                modelName = baseModelName;
                built = NativeResProvider.TryBuildModel(modelName, anchor);
                if (built == null) built = OriginalResLoader.BuildModel(modelName, anchor);
            }
            if (built == null) return false;

            // 绑定姿态下解析求蒙皮真实身高并立即缩放（sharedMesh.bounds 只有约 0.23m，不能当身高）
            ApplyPlayerModelScale(built);
            model = built;
            // P10-5：原生骨骼动画优先（Animator + AnimationClip），缺失/关闭回退 JSON 轨道采样
            clipPlayer = NativeResProvider.CreateClipPlayer(modelName, built);
            if (clipPlayer == null) clipPlayer = built.AddComponent<OriginalAnimPlayer>();
            return true;
        }

        /// <summary>按绑定姿态实测身高把玩家模型缩到目标身高（1.75 米）。</summary>
        public static void ApplyPlayerModelScale(GameObject model)
        {
            if (model == null) return;

            float rawHeight = MeasureModelHeight(model);
            float scale = rawHeight > 0.05f ? PlayerTargetHeight / rawHeight : PlayerModelScale;
            model.transform.localScale = Vector3.one * scale;
            XDebug.singleton.AddLog("[玩家模型] ", model.name, " 实测高 ", rawHeight.ToString("0.00"),
                                    "m，缩放 ", scale.ToString("0.00"), "×");
        }

        /// <summary>
        /// 模型未缩放时的真实身高（米）：按当前骨骼姿态解析计算蒙皮后的顶点高度。
        ///
        /// 原版 omodel 的 bindpose 自带单位换算缩放，sharedMesh.bounds 只有约 0.23m，
        /// 直接拿它反算会得到 7.5× 巨型模型；SkinnedMeshRenderer.bounds 又要等渲染管线
        /// 刷新，首帧不可靠。这里用 bone.localToWorldMatrix × bindpose × vertex 精确求高度。
        /// </summary>
        public static float MeasureModelHeight(GameObject model)
        {
            if (model == null) return 0f;

            // 除以父级累计缩放，保证返回的是模型自身（未缩放）的高度
            float scaleY = Mathf.Max(0.0001f, model.transform.lossyScale.y);
            var skinned = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);

            // 多部件角色（基础身体 + 装备）每个 SMR 只覆盖身体的一段，
            // 必须取所有部件的并集（minY..maxY），不能取单个网格的最大高度。
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < skinned.Length; i++)
            {
                var smr = skinned[i];
                if (smr == null || smr.sharedMesh == null) continue;
                if (!TryGetSkinnedYRange(smr, smr.sharedMesh, out float partMin, out float partMax))
                    continue;
                if (partMin < minY) minY = partMin;
                if (partMax > maxY) maxY = partMax;
            }
            if (maxY > minY) return (maxY - minY) / scaleY;

            float maxHeight = 0f;
            var meshes = model.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < meshes.Length; i++)
            {
                if (meshes[i] == null || meshes[i].sharedMesh == null) continue;
                maxHeight = Mathf.Max(maxHeight, meshes[i].sharedMesh.bounds.size.y);
            }
            return maxHeight;
        }

        /// <summary>按当前骨骼姿态解析计算蒙皮网格的世界空间 Y 范围。</summary>
        private static bool TryGetSkinnedYRange(SkinnedMeshRenderer smr, Mesh mesh,
                                                out float minY, out float maxY)
        {
            minY = 0f;
            maxY = 0f;
            var verts = mesh.vertices;
            var weights = mesh.boneWeights;
            var bindposes = mesh.bindposes;
            var bones = smr.bones;
            if (verts == null || verts.Length == 0) return false;
            if (weights == null || weights.Length != verts.Length ||
                bindposes == null || bones == null || bones.Length == 0 ||
                bindposes.Length != bones.Length)
            {
                return false;
            }

            var mats = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                mats[b] = bones[b] != null ? bones[b].localToWorldMatrix * bindposes[b] : Matrix4x4.identity;
            }

            float mn = float.MaxValue;
            float mx = float.MinValue;
            for (int v = 0; v < verts.Length; v++)
            {
                BoneWeight w = weights[v];
                Vector3 p = verts[v];
                float y = 0f;
                float total = 0f;
                AddSkinnedY(mats, w.boneIndex0, w.weight0, p, ref y, ref total);
                AddSkinnedY(mats, w.boneIndex1, w.weight1, p, ref y, ref total);
                AddSkinnedY(mats, w.boneIndex2, w.weight2, p, ref y, ref total);
                AddSkinnedY(mats, w.boneIndex3, w.weight3, p, ref y, ref total);
                if (total <= 0f) continue;
                y /= total;
                if (y < mn) mn = y;
                if (y > mx) mx = y;
            }
            if (mx <= mn) return false;
            minY = mn;
            maxY = mx;
            return true;
        }

        private static void AddSkinnedY(Matrix4x4[] mats, int boneIndex, float weight, Vector3 v,
                                        ref float y, ref float total)
        {
            if (weight <= 0f || boneIndex < 0 || boneIndex >= mats.Length) return;
            y += weight * mats[boneIndex].MultiplyPoint3x4(v).y;
            total += weight;
        }

        // ============================================================
        //  玩家职业模型表（P9-4.50，原 GameUIFlow 静态组外置）
        // ============================================================

        /// <summary>P11 方案 A：各职业详细 rig（基础身体 + 装备部件多 SMR 共享骨骼）。
        /// 索引与 <see cref="PlayerClassModels"/> 一致；缺失时回退 master 模型。</summary>
        public static readonly string[] PlayerClassDetailedModels =
        {
            "player_warrior_detailed",
            "player_archer_detailed",
            "player_sorceress_detailed",
            "player_cleric_detailed",
            null,
        };

        /// <summary>P9-4.50 职业表（Tag 实测 1=warrior 2=archer 3=sorceress 4=cleric 5=academic）：
        /// 战斗模型（academic body mesh 未打包 → null 程序化兜底）。</summary>
        public static readonly string[] PlayerClassModels =
        {
            "player_warrior_blademaster_master",
            "player_archer_ranger_master",
            "player_sorceress_element_master",
            "player_cleric_priest_master",
            null,
        };
    }
}
