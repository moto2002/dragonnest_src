using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P9-4.46 过场播放运行时：按 XCutSceneData（CutSceneDataLoader 解析）驱动过场演出。
    ///
    /// 能力（数据驱动最小闭环）：
    ///   - 相机：按 FieldOfView 创建镜头，CameraClip 存在即挂 OriginalAnimPlayer
    ///     （镜头 rig 骨骼未入库时轨道绑定静默降级，镜头静止）；
    ///   - 角色：按出生点（AppearX/Y/Z）摆放——Tag 有真模型（warrior）时 BuildModel，
    ///     否则胶囊占位；出场动画 AnimExists 即循环播放（缺骨骼的静默不动）；
    ///   - 时间轴：按 TotalFrame/Length 换算 fps（默认 30），每帧 Step 推进，
    ///     Fxs 到帧播放原版粒子（ofx 命中且有表现时；BindIdx/骨骼/Scale/Follow 按原版语义），
    ///     Audios 到帧播 2D 音；
    ///   - 结束：Length 秒后触发 Finished（不自毁，调用方决定）。
    ///
    /// 用法：var p = XCutScenePlayer.Play("character_select_archer");
    ///       p.Finished += () =&gt; ...;  Play 中由 Update 自动 Step，测试可手动 Step(dt)。
    /// </summary>
    public sealed class XCutScenePlayer : MonoBehaviour
    {
        /// <summary>职业 Tag → 已入库真模型名（P9-4.49：1=warrior 2=archer 3=sorceress 4=cleric；
        /// 5=academic 真模型 body mesh 未打包（SMR 空壳），占位兜底）。</summary>
        private static readonly Dictionary<int, string> TagModels = new Dictionary<int, string>
        {
            { 1, "player_warrior_blademaster_master" },
            { 2, "player_archer_ranger_master" },
            { 3, "player_sorceress_element_master" },
            { 4, "player_cleric_priest_master" },
        };

        /// <summary>过场结束（Length 到时触发一次）。</summary>
        public event Action Finished;

        /// <summary>已推进秒数。</summary>
        public float Elapsed { get; private set; }

        /// <summary>已触发的特效数（含资源缺失时仅打点）。</summary>
        public int FxTriggered { get; private set; }

        /// <summary>实际播放的原版粒子特效数（ofx 命中且有表现）。</summary>
        public int FxPlayed { get; private set; }

        /// <summary>已触发的音效数（含资源缺失时仅打点）。</summary>
        public int AudioTriggered { get; private set; }

        /// <summary>出场角色数。</summary>
        public int ActorCount { get; private set; }

        /// <summary>相机 FOV（无相机配置为 0）。</summary>
        public float CameraFov { get; private set; }

        /// <summary>镜头挂点 Transform（镜头动画根曲线驱动其位移）。</summary>
        public Transform CameraRig => _camRig;

        private CutSceneDataLoader.XCutSceneData _data;
        private Transform _camRig;   // P9-4.48 镜头挂点（镜头动画根曲线驱动）
        private OriginalAnimPlayer _camAnim;  // 镜头动画播放器（Step 同步驱动）
        private float _fps = 30f;
        private float _length;
        private bool _finished;
        private readonly HashSet<int> _firedFxs = new HashSet<int>();
        private readonly HashSet<int> _firedAudios = new HashSet<int>();
        private readonly List<OriginalAnimPlayer> _actorAnims = new List<OriginalAnimPlayer>();
        private readonly List<Transform> _actorRoots = new List<Transform>();
        private readonly List<NewFramework.Effect.FxHandle> _fxHandles = new List<NewFramework.Effect.FxHandle>();

        /// <summary>
        /// 播放过场。数据缺失返回 null；成功返回 player（挂根 [CutScene:&lt;name&gt;]）。
        /// </summary>
        public static XCutScenePlayer Play(string name, Transform parent = null)
        {
            var data = CutSceneDataLoader.Load(name);
            if (data == null) return null;

            var root = new GameObject("[CutScene:" + (data.name ?? name) + "]");
            if (parent != null) root.transform.SetParent(parent, false);
            var player = root.AddComponent<XCutScenePlayer>();
            player._data = data;
            player._length = data.length > 0f
                ? data.length
                : (data.totalFrame > 0f ? data.totalFrame / player._fps : 0f);
            if (data.length > 0f && data.totalFrame > 0f)
                player._fps = data.totalFrame / data.length;

            // P9-4.48 相机结构：挂点 CameraRig 接收镜头动画根曲线（hash0：位移/旋转），
            // 子节点 "Main_Camera"（伪 TOS 路径）接收剩余曲线 + Camera 组件
            if (!string.IsNullOrEmpty(data.cameraClip))
            {
                var camRoot = new GameObject("CameraRig");
                camRoot.transform.SetParent(root.transform, false);
                var camGo = new GameObject("Main_Camera");
                camGo.transform.SetParent(camRoot.transform, false);
                var cam = camGo.AddComponent<Camera>();
                if (data.fieldOfView > 0)
                {
                    cam.fieldOfView = data.fieldOfView;
                    player.CameraFov = cam.fieldOfView;
                }
                var camAnim = camRoot.AddComponent<OriginalAnimPlayer>();
                // 镜头动画由 Step 同步驱动（禁用其帧 Update，测试/回放时序精确）
                camAnim.enabled = false;
                camAnim.Play(data.cameraClip, false);
                player._camRig = camRoot.transform;
                player._camAnim = camAnim;
            }

            // 角色出场：真模型优先（warrior），占位胶囊兜底；出场动画循环播放
            if (data.actors != null)
            {
                foreach (var a in data.actors)
                {
                    GameObject go = TryBuildActorModel(a);
                    if (go == null)
                    {
                        go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                        UnityEngine.Object.Destroy(go.GetComponent<Collider>());
                    }
                    go.name = "Actor_" + (string.IsNullOrEmpty(a.clip) ? ("tag" + a.tag) : a.clip);
                    go.transform.SetParent(root.transform, false);
                    go.transform.position = new Vector3(a.appearX, a.appearY, a.appearZ);
                    var ap = go.AddComponent<OriginalAnimPlayer>();
                    if (!string.IsNullOrEmpty(a.clip)) ap.Play(a.clip, true);
                    player._actorAnims.Add(ap);
                    player._actorRoots.Add(go.transform);
                }
                player.ActorCount = data.actors.Count;
            }

            // 过场音效按需预载（与技能/副本同一套 OriginalAudioClipLoader 链路）：
            // 只有预载完成（IsLoaded）才播，避免 AudioService 回落 AssetBundle 报错。
            if (Application.isPlaying && data.audios != null && data.audios.Count > 0)
            {
                var names = new List<string>();
                foreach (var au in data.audios)
                    if (au != null && !string.IsNullOrEmpty(au.clip)) names.Add(au.clip);
                OriginalAudioPreloader.StartPreload(names);
            }
            return player;
        }

        private static GameObject TryBuildActorModel(CutSceneDataLoader.ActorEntry a)
        {
            if (a == null) return null;
            return TagModels.TryGetValue(a.tag, out var model) &&
                   OriginalResLoader.ModelExists(model)
                ? OriginalResLoader.BuildModel(model)
                : null;
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        /// <summary>推进时间轴（Update 自动调用；测试可手动驱动）。结束只触发一次 Finished。</summary>
        public void Step(float dt)
        {
            if (_data == null || _finished) return;
            Elapsed += dt;
            float frame = Elapsed * _fps;
            if (_camAnim != null) _camAnim.ApplyAt(Elapsed);  // P9-4.48 镜头曲线同步驱动

            if (_data.fxs != null)
            {
                for (int i = 0; i < _data.fxs.Count; i++)
                {
                    var fx = _data.fxs[i];
                    if (_firedFxs.Contains(i) || frame < fx.timelineAt) continue;
                    _firedFxs.Add(i);
                    FxTriggered++;
                    this.PlayFx(fx);
                }
            }

            if (_data.audios != null)
            {
                for (int i = 0; i < _data.audios.Count; i++)
                {
                    var au = _data.audios[i];
                    if (_firedAudios.Contains(i) || frame < au.timelineAt) continue;
                    _firedAudios.Add(i);
                    AudioTriggered++;
                    if (!string.IsNullOrEmpty(au.clip) && OriginalAudioClipLoader.IsLoaded(au.clip))
                        NewFramework.Audio.AudioService.singleton.PlayOneShot2D("Original/" + au.clip);
                    else
                        XDebug.singleton.AddLog("[CutScene] 音效未就绪/缺资源，仅打点 ", au.clip);
                }
            }

            if (_length > 0f && Elapsed >= _length)
            {
                _finished = true;
                Finished?.Invoke();
            }
        }
        /// <summary>
        /// 按原版绑定语义播放粒子：BindIdx 指向出场角色（骨骼优先），-1 用世界坐标；
        /// Scale/Follow/Destroy_Delay 原样传入。ofx 缺失或空壳时仅打点（不播程序化发光球）。
        /// </summary>
        private void PlayFx(CutSceneDataLoader.FxEntry fx)
        {
            if (fx == null || string.IsNullOrEmpty(fx.key)) return;
            if (!OriginalResLoader.EnsureFxTemplate(fx.key))
            {
                XDebug.singleton.AddLog("[CutScene] FX 缺资源/空壳，仅打点 ", fx.key);
                return;
            }

            float duration = fx.destroyDelay > 0f ? fx.destroyDelay : 0f;
            NewFramework.Effect.FxHandle handle;
            if (fx.bindIdx >= 0 && fx.bindIdx < _actorRoots.Count && _actorRoots[fx.bindIdx] != null)
            {
                Transform parent = _actorRoots[fx.bindIdx];
                if (!string.IsNullOrEmpty(fx.bone))
                {
                    Transform bone = FindBone(parent, fx.bone);
                    if (bone != null) parent = bone;
                }
                Transform follow = fx.follow ? parent : null;
                handle = NewFramework.Effect.FxService.singleton.Play(
                    fx.key, parent, new Vector3(fx.x, fx.y, fx.z), fx.scale, duration, follow, fx.follow);
            }
            else
            {
                handle = NewFramework.Effect.FxService.singleton.PlayAt(
                    fx.key, new Vector3(fx.x, fx.y, fx.z), duration, fx.scale);
            }

            if (handle == null) return;
            if (handle.Instance != null)
            {
                Quaternion face = Quaternion.Euler(0f, fx.face, 0f);
                if (handle.Instance.transform.parent != null)
                    handle.Instance.transform.localRotation = face;
                else
                    handle.Instance.transform.rotation = face;
            }
            _fxHandles.Add(handle);
            FxPlayed++;
        }

        private static Transform FindBone(Transform root, string bone)
        {
            if (root == null || string.IsNullOrEmpty(bone)) return null;
            // 原版 Bone 可能是完整层级路径（Bip001_xxx/Bip001 Pelvis_xxx/...），取末段骨骼名
            int slash = bone.LastIndexOf('/');
            string leaf = slash >= 0 ? bone.Substring(slash + 1) : bone;
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].name, leaf, StringComparison.OrdinalIgnoreCase)) return all[i];
            return null;
        }

        private void OnDestroy()
        {
            // 回收本过场创建的特效实例（FX 挂在场景根/角色下，过场销毁时释放池引用）
            for (int i = 0; i < _fxHandles.Count; i++)
                NewFramework.Effect.FxService.singleton.Stop(_fxHandles[i]);
            _fxHandles.Clear();
        }
    }
}
