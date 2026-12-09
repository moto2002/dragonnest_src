using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Effect;
using AudioChannel = NewFramework.Platform.AudioChannel;

namespace NewFramework.Combat.Presentation
{
    /// <summary>特效播放委托（由组合根注入，测试可替换）。</summary>
    public delegate FxHandle XFxPlayDelegate(string key, Transform parent, Vector3 offset,
                                             Vector3 scale, float duration,
                                             Transform followTarget, bool followRotation);

    /// <summary>音效播放委托（由组合根注入，测试可替换）。</summary>
    public delegate void XAudioPlayDelegate(string key, AudioChannel channel, Vector3 worldPos, bool spatial);

    /// <summary>预警播放委托（由组合根注入，测试可替换）。</summary>
    public delegate void XWarningPlayDelegate(XWarningData data, Vector3 origin, Vector3 forward);

    /// <summary>镜头效果播放委托（由组合根注入，测试可替换）。</summary>
    public delegate void XCameraEffectPlayDelegate(XCameraEffectData data, Vector3 origin, Vector3 forward);

    /// <summary>
    /// 技能表现后端集合（P1-4）：Fx/Audio/Camera/Warning 全部由外部注入，
    /// 表现层不再直连 FxService/AudioService/XCameraEffectService/XWarningService 单例。
    /// 组合根（GameUIFlow）负责用真实服务装配，测试注入假实现即可脱离资源。
    /// </summary>
    public sealed class XSkillPresentationBackends
    {
        public XFxPlayDelegate FxPlay;

        /// <summary>停止一个持续特效（Dispose / 事件 End）；为空则跳过。</summary>
        public Action<FxHandle> FxStop;

        public XAudioPlayDelegate AudioPlay;

        public XWarningPlayDelegate WarningPlay;

        public XCameraEffectPlayDelegate CameraPlay;

        /// <summary>镜头后处理（RadialBlur 等）播放。</summary>
        public Action<XCameraPostEffectData> PostProcessPlay;

        /// <summary>大招黑幕播放（参数为持续秒数）。</summary>
        public Action<float> SolidCurtainPlay;
    }

    /// <summary>
    /// 技能表现层接收者（P9-4.11）：实现 ISkillEventSink 的
    /// Fx / Audio / CameraEffect / Warning / Mob / Manipulation / Combined。
    ///
    /// 设计约束：
    ///   - 只消费事件数据，不产生任何伤害/判定，不会反向驱动战斗；
    ///   - 表现后端全部通过 <see cref="XSkillPresentationBackends"/> 注入，不依赖单例；
    ///   - Mob 随技能生命周期创建/销毁；Manipulation 与目标实体位移同步。
    /// </summary>
    public sealed class XSkillPresentationSink : XSkillEventSinkBase
    {
        private sealed class FxEntry
        {
            public XSkillTimelineEvent Event;
            public FxHandle Handle;
        }

        private sealed class MobEntry
        {
            public XSkillTimelineEvent Event;
            public XMobUnitData Data;
            public GameObject Visual;
        }

        private sealed class ManipulationEntry
        {
            public XSkillTimelineEvent Event;
            public XManipulationRuntime Runtime;
        }

        private readonly XCombatEntity _attacker;
        private readonly Func<Transform> _attackerRoot;
        private readonly Func<int, Transform> _targetRoot;
        private readonly Func<XCombatEntity> _primaryTarget;
        private readonly Func<Vector3, float> _terrainHeight;

        private readonly List<FxEntry> _fx = new List<FxEntry>();
        private readonly List<MobEntry> _mobs = new List<MobEntry>();
        private readonly List<ManipulationEntry> _manipulations = new List<ManipulationEntry>();

        private int _combinedDepth;

        private readonly XSkillPresentationBackends _backends;

        // —— 后端（转发到注入集合；测试可直接赋值）——
        public XFxPlayDelegate FxPlay { get { return _backends.FxPlay; } set { _backends.FxPlay = value; } }
        public XAudioPlayDelegate AudioPlay { get { return _backends.AudioPlay; } set { _backends.AudioPlay = value; } }
        public XWarningPlayDelegate WarningPlay { get { return _backends.WarningPlay; } set { _backends.WarningPlay = value; } }
        public XCameraEffectPlayDelegate CameraPlay { get { return _backends.CameraPlay; } set { _backends.CameraPlay = value; } }
        public Action<XCameraPostEffectData> PostProcessPlay { get { return _backends.PostProcessPlay; } set { _backends.PostProcessPlay = value; } }
        public Action<float> SolidCurtainPlay { get { return _backends.SolidCurtainPlay; } set { _backends.SolidCurtainPlay = value; } }

        public Func<Transform, string, Transform> BoneResolver;

        /// <summary>是否为召唤物创建程序化占位体（测试可关闭）。</summary>
        public bool CreateMobVisual = true;

        /// <summary>技能动作控制器（可选；为空时不做动画切换）。</summary>
        public XAnimationStateController Animation;

        // —— 观测数据 ——
        public int FxPlayCount { get; private set; }
        public int SkippedCombinedFxCount { get; private set; }
        /// <summary>阶段外被跳过的蓄力阶段震屏次数（XCameraEffectData.Combined）。</summary>
        public int SkippedCombinedCameraCount { get; private set; }
        public int AudioPlayCount { get; private set; }
        public int WarningPlayCount { get; private set; }
        public int CameraPlayCount { get; private set; }
        public int PostProcessPlayCount { get; private set; }
        /// <summary>大招黑幕派发次数（XCameraPostEffectData.Solid_End>0）。</summary>
        public int SolidCurtainPlayCount { get; private set; }
        public int MobsSpawned { get; private set; }
        public int ManipulationsStarted { get; private set; }
        public int CombinedPhaseCount { get; private set; }

        public int AliveMobCount => _mobs.Count;
        public int ActiveManipulationCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _manipulations.Count; i++)
                    if (_manipulations[i].Runtime.IsActive) n++;
                return n;
            }
        }

        public string LastFxKey { get; private set; }
        public string LastFxParent { get; private set; }
        public Vector3 LastFxOffset { get; private set; }
        public Vector3 LastFxScale { get; private set; }
        public float LastFxDuration { get; private set; }
        public bool LastFxFollow { get; private set; }
        public bool LastFxStickToGround { get; private set; }

        public string LastAudioKey { get; private set; }
        public AudioChannel LastAudioChannel { get; private set; }
        public XWarningData LastWarning { get; private set; }
        public XCameraEffectData LastCamera { get; private set; }
        public XCameraPostEffectData LastPostEffect { get; private set; }
        public int LastMobTemplate { get; private set; }
        public XManipulationRuntime LastManipulation { get; private set; }

        /// <summary>是否位于组合技阶段内（Combined 特效只在此期间播放）。</summary>
        public bool IsCombinedActive => _combinedDepth > 0;

        public XSkillPresentationSink(XCombatEntity attacker,
                                      Func<Transform> attackerRoot,
                                      Func<int, Transform> targetRoot = null,
                                      Func<XCombatEntity> primaryTarget = null,
                                      Func<Vector3, float> terrainHeight = null)
            : this(attacker, attackerRoot, targetRoot, primaryTarget, terrainHeight, null)
        {
        }

        public XSkillPresentationSink(XCombatEntity attacker,
                                      Func<Transform> attackerRoot,
                                      Func<int, Transform> targetRoot,
                                      Func<XCombatEntity> primaryTarget,
                                      Func<Vector3, float> terrainHeight,
                                      XSkillPresentationBackends backends)
        {
            this._attacker = attacker;
            this._attackerRoot = attackerRoot;
            this._targetRoot = targetRoot;
            this._primaryTarget = primaryTarget;
            this._terrainHeight = terrainHeight;
            this._backends = backends ?? new XSkillPresentationBackends();
            this.BoneResolver = FindBone;
        }

        // ============================================================
        //  事件
        // ============================================================

        public override void OnFx(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null) return;

            if (isEnd)
            {
                this.StopFx(e);
                return;
            }

            XFxData data = e.Fx;
            if (data == null) return;

            if (data.Combined && !this.IsCombinedActive)
            {
                this.SkippedCombinedFxCount++;
                return;
            }

            Transform firer = this.AttackerRoot();
            Transform parent = data.Type == XSkillFxType.TargetBased ? this.TargetRoot() : firer;
            if (parent == null) parent = firer;

            Transform bone = null;
            if (!string.IsNullOrEmpty(data.Bone))
            {
                bone = this.BoneResolver != null ? this.BoneResolver(parent, data.Bone) : FindBone(parent, data.Bone);
                if (bone != null) parent = bone;
                else XDebug.singleton.AddWarningLog("[XSkillPresentationSink] 骨骼挂点缺失: ", data.Bone);
            }

            Vector3 offset = data.ResolveOffset();
            Vector3 scale = data.ResolveScale();
            float duration = data.Destroy_Delay > 0f
                ? data.Destroy_Delay
                : Mathf.Max(0f, data.End - data.At);
            Transform follow = data.Follow ? parent : null;

            FxHandle handle = this.FxPlay != null ? this.FxPlay(data.Fx, parent, offset, scale, duration, follow, data.Follow) : null;

            this.FxPlayCount++;
            this.LastFxKey = data.Fx;
            this.LastFxParent = parent != null ? parent.name : null;
            this.LastFxOffset = offset;
            this.LastFxScale = scale;
            this.LastFxDuration = duration;
            this.LastFxFollow = data.Follow;
            this.LastFxStickToGround = data.StickToGround;

            if (data.StickToGround && handle != null && handle.Instance != null)
            {
                Vector3 p = handle.Instance.transform.position;
                p.y = this.TerrainHeight(p);
                handle.Instance.transform.position = p;
            }

            if (e.HasEnd && handle != null)
                _fx.Add(new FxEntry { Event = e, Handle = handle });
        }

        public override void OnAudio(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null || isEnd) return;

            XAudioData data = e.Audio;
            if (data == null || string.IsNullOrEmpty(data.Clip)) return;

            Vector3 pos = this.AttackerPosition();
            if (this.AudioPlay != null) this.AudioPlay(data.Clip, data.Channel, pos, true);

            this.AudioPlayCount++;
            this.LastAudioKey = data.Clip;
            this.LastAudioChannel = data.Channel;
        }

        public override void OnCameraEffect(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null || isEnd) return;

            XCameraEffectData data = e.CameraEffect;
            if (data == null) return;

            // 原版 XCameraEffectData.Combined：蓄力阶段震屏，与 XFxData.Combined 同规则——
            // 只在组合技阶段内播放，阶段外跳过
            if (data.Combined && !this.IsCombinedActive)
            {
                this.SkippedCombinedCameraCount++;
                return;
            }

            if (this.CameraPlay != null) this.CameraPlay(data, this.AttackerPosition(), this.AttackerForward());

            this.CameraPlayCount++;
            this.LastCamera = data;
        }

        /// <summary>原版 CameraPostEffect（实测 RadialBlur）：按 At~End 窗口交给后处理层。</summary>
        public override void OnCameraPostEffect(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null || isEnd) return;

            XCameraPostEffectData data = e.CameraPostEffect;
            if (data == null) return;

            if (this.PostProcessPlay != null && !string.IsNullOrEmpty(data.Effect)) this.PostProcessPlay(data);

            // 原版大招黑幕（Solid_At~Solid_End）：演出期间全屏遮罩，交 UI 层实现
            if (data.Solid_End > 0f)
            {
                this.SolidCurtainPlayCount++;
                if (this.SolidCurtainPlay != null) this.SolidCurtainPlay(data.SolidDuration);
            }

            if (!string.IsNullOrEmpty(data.Effect))
            {
                this.PostProcessPlayCount++;
                this.LastPostEffect = data;
            }
        }

        public override void OnWarning(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null || isEnd) return;

            XWarningData data = e.Warning;
            if (data == null) return;

            if (this.WarningPlay != null) this.WarningPlay(data, this.AttackerPosition(), this.AttackerForward());

            this.WarningPlayCount++;
            this.LastWarning = data;
        }

        public override void OnMob(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null) return;

            if (isEnd)
            {
                this.DespawnMob(e);
                return;
            }

            XMobUnitData data = e.Mob;
            if (data == null) return;

            Vector3 forward = this.AttackerForward();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 pos = this.AttackerPosition()
                          + right * data.Offset_At_X
                          + forward * data.Offset_At_Z
                          + Vector3.up * data.Offset_At_Y;

            var entry = new MobEntry { Event = e, Data = data };
            if (this.CreateMobVisual) entry.Visual = this.CreateMobObject(data.TemplateID, pos, forward);

            _mobs.Add(entry);
            this.MobsSpawned++;
            this.LastMobTemplate = data.TemplateID;
        }

        public override void OnManipulation(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null) return;

            if (isEnd)
            {
                this.FinishManipulation(e);
                return;
            }

            XManipulationData data = e.Manipulation;
            if (data == null) return;

            XCombatEntity target = this._primaryTarget != null ? this._primaryTarget() : null;
            if (target == null) return;

            Transform visual = this._targetRoot != null ? this._targetRoot(target.Id) : null;
            var runtime = new XManipulationRuntime(target, data, this.AttackerForward(), visual);

            _manipulations.Add(new ManipulationEntry { Event = e, Runtime = runtime });
            this.ManipulationsStarted++;
            this.LastManipulation = runtime;
        }

        public override void OnCombined(XSkillTimelineEvent e, bool isEnd)
        {
            if (e == null) return;

            if (isEnd)
            {
                if (_combinedDepth > 0) _combinedDepth--;
                return;
            }

            _combinedDepth++;
            this.CombinedPhaseCount++;
        }

        // ============================================================
        //  生命周期
        // ============================================================

        /// <summary>每帧推进操控位移（由业务 Tick 调用）。</summary>
        public void Tick(float deltaTime)
        {
            for (int i = _manipulations.Count - 1; i >= 0; i--)
            {
                XManipulationRuntime runtime = _manipulations[i].Runtime;
                runtime.Tick(deltaTime);
                if (!runtime.IsActive) _manipulations.RemoveAt(i);
            }
        }

        /// <summary>技能结束：销毁 LifewithinSkill 召唤物、结束操控。</summary>
        public void OnSkillFinished()
        {
            for (int i = _mobs.Count - 1; i >= 0; i--)
            {
                MobEntry entry = _mobs[i];
                if (entry.Data != null && entry.Data.LifewithinSkill)
                {
                    this.DestroyMob(entry);
                    _mobs.RemoveAt(i);
                }
            }

            for (int i = 0; i < _manipulations.Count; i++)
                _manipulations[i].Runtime.Finish();
            _manipulations.Clear();
        }

        /// <summary>释放全部表现对象（战斗结束/返回主城）。</summary>
        public void Dispose()
        {
            for (int i = 0; i < _fx.Count; i++)
                if (_fx[i].Handle != null && this._backends.FxStop != null) this._backends.FxStop(_fx[i].Handle);
            _fx.Clear();

            for (int i = _mobs.Count - 1; i >= 0; i--) this.DestroyMob(_mobs[i]);
            _mobs.Clear();

            for (int i = 0; i < _manipulations.Count; i++) _manipulations[i].Runtime.Finish();
            _manipulations.Clear();

            _combinedDepth = 0;
            this.Animation?.Stop();
        }

        // ============================================================
        //  内部
        // ============================================================

        private Vector3 AttackerPosition()
        {
            if (this._attacker != null) return this._attacker.Position;
            Transform root = this.AttackerRoot();
            return root != null ? root.position : Vector3.zero;
        }

        private Vector3 AttackerForward()
        {
            if (this._attacker != null)
            {
                Vector3 f = this._attacker.Forward;
                if (f.sqrMagnitude > 0.0001f) return f.normalized;
            }
            Transform root = this.AttackerRoot();
            return root != null ? root.forward : Vector3.forward;
        }

        private Transform AttackerRoot()
        {
            return this._attackerRoot != null ? this._attackerRoot() : null;
        }

        private Transform TargetRoot()
        {
            XCombatEntity target = this._primaryTarget != null ? this._primaryTarget() : null;
            if (target == null || this._targetRoot == null) return null;
            return this._targetRoot(target.Id);
        }

        private float TerrainHeight(Vector3 worldPosition)
        {
            if (this._terrainHeight != null) return this._terrainHeight(worldPosition);
            return worldPosition.y;
        }

        private void StopFx(XSkillTimelineEvent e)
        {
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_fx[i].Event, e)) continue;
                if (_fx[i].Handle != null && this._backends.FxStop != null) this._backends.FxStop(_fx[i].Handle);
                _fx.RemoveAt(i);
            }
        }

        private void DespawnMob(XSkillTimelineEvent e)
        {
            for (int i = _mobs.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_mobs[i].Event, e)) continue;
                this.DestroyMob(_mobs[i]);
                _mobs.RemoveAt(i);
            }
        }

        private void FinishManipulation(XSkillTimelineEvent e)
        {
            for (int i = _manipulations.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_manipulations[i].Event, e)) continue;
                _manipulations[i].Runtime.Finish();
                _manipulations.RemoveAt(i);
            }
        }

        private GameObject CreateMobObject(int templateId, Vector3 position, Vector3 forward)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "Mob_" + templateId;
            go.transform.position = position;
            go.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            go.transform.localScale = new Vector3(0.5f, 0.75f, 0.5f);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
            return go;
        }

        private void DestroyMob(MobEntry entry)
        {
            if (entry == null) return;
            if (entry.Visual != null) UnityEngine.Object.Destroy(entry.Visual);
            entry.Visual = null;
        }

        private static Transform FindBone(Transform root, string bone)
        {
            if (root == null || string.IsNullOrEmpty(bone)) return null;
            if (root.name == bone) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindBone(root.GetChild(i), bone);
                if (found != null) return found;
            }
            return null;
        }

    }
}
