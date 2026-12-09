using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.AssetBundle;
using NewFramework.Core;
using NewFramework.Pool;

namespace NewFramework.Effect
{
    /// <summary>
    /// 一个正在播放的特效实例句柄。
    /// </summary>
    public sealed class FxHandle
    {
        public string Key;
        public GameObject Instance;
        public Transform FollowTarget;
        public Vector3 Offset;
        public bool Follow;
        public bool FollowRotation;

        /// <summary>到期回收时间（FxService 内部时钟）；&lt;=0 表示不自动回收。</summary>
        public float EndTime = -1f;

        /// <summary>资源缺失时由服务动态生成的程序化特效（无池）。</summary>
        public bool Procedural { get; internal set; }

        internal GameObjectPool Pool;
        internal bool Stopped;

        internal float ProceduralStartTime;
        internal float ProceduralLife;
        internal Vector3 ProceduralBaseScale = Vector3.one;
        internal Material ProceduralMaterial;

        public bool IsValid => !Stopped && Instance != null;
    }

    /// <summary>
    /// 特效服务（原版 XFxMgr 的框架化子集）：
    ///   1. 按 location 加载预制体并实例化（同 key 走 GameObjectPool 复用，避免频繁 Instantiate/Destroy）；
    ///   2. 支持挂父节点 + 本地偏移/缩放（对应 XFxData 的 Bone/Offset/Scale）；
    ///   3. 支持跟随目标（位置，可选朝向）——对应 XFxData.Follow；
    ///   4. duration 到期自动回收（对应 XFxData.Destroy_Delay）。
    ///
    /// 更新走 TickManager，Order=100（表现层排在逻辑之后）。
    /// </summary>
    public sealed class FxService : Singleton<FxService>
    {
        private readonly Dictionary<string, GameObject> _templates = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, GameObjectPool> _pools = new Dictionary<string, GameObjectPool>();
        private readonly List<FxHandle> _active = new List<FxHandle>();
        private readonly HashSet<string> _missingWarned = new HashSet<string>();

        /// <summary>
        /// 模板解析失败负缓存：key 无 ofx（或空壳）且 Bundle/Resources 都无资源时，
        /// 记住结果避免同一次运行内对每个 key 反复做 Bundle 加载与错误日志（资源缺失是稳定状态）。
        /// </summary>
        private readonly HashSet<string> _resolveFailed = new HashSet<string>();

        private uint _tickId;
        private float _elapsed;

        public int ActiveCount => _active.Count;

        public override bool Init()
        {
            Initialize();
            return true;
        }

        public void Initialize()
        {
            if (_tickId != 0) return;
            _tickId = TickManager.singleton.Register(Update, order: 100);
        }

        public override void Uninit() => Shutdown();

        // ============================================================
        //  模板
        // ============================================================

        /// <summary>注册内置/动态预制体（优先于资源加载）。</summary>
        public void RegisterTemplate(string key, GameObject prefab)
        {
            if (string.IsNullOrEmpty(key) || prefab == null) return;

            if (_pools.TryGetValue(key, out GameObjectPool old))
            {
                old.Dispose();
                _pools.Remove(key);
            }
            _templates[key] = prefab;
        }

        /// <summary>是否已注册模板（资源预加载判定用，P9-4.12）。</summary>
        public bool HasTemplate(string key)
        {
            return !string.IsNullOrEmpty(key) && _templates.ContainsKey(key);
        }

        private GameObject ResolveTemplate(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;

            if (_templates.TryGetValue(key, out GameObject prefab) && prefab != null) return prefab;

            // 解析失败的 key 直接走程序化降级（不再重复 Bundle 加载与错误日志）
            if (_resolveFailed.Contains(key))
            {
                if (_missingWarned.Add(key))
                    XDebug.singleton.AddWarningLog("[FxService] 找不到特效资源，使用程序化特效降级: ", key);
                return null;
            }

            // 原版 FX 优先：key 命中离线导出的 ofx 时按原版数据重建模板并注册
            // （如 "Effects/FX_Particle/..." → OriginalFxPlayer 重建；Bundle/程序化降级作为兜底）
            if (OriginalRes.OriginalResLoader.EnsureFxTemplate(key))
            {
                prefab = _templates[key];
                if (prefab != null) return prefab;
            }

            prefab = XResourceLoaderMgr.GetData<GameObject>(key);
            if (prefab != null)
            {
                _templates[key] = prefab;
                return prefab;
            }

            // 资源缺失记入负缓存并只告警一次，随后由 Play 走程序化特效降级（保证可见）
            _resolveFailed.Add(key);
            if (_missingWarned.Add(key))
                XDebug.singleton.AddWarningLog("[FxService] 找不到特效资源，使用程序化特效降级: ", key);
            return null;
        }

        private GameObjectPool GetPool(string key, GameObject prefab)
        {
            if (_pools.TryGetValue(key, out GameObjectPool pool)) return pool;
            pool = new GameObjectPool(prefab, null, 0, autoExpand: true);
            _pools[key] = pool;
            return pool;
        }

        // ============================================================
        //  播放
        // ============================================================

        /// <summary>
        /// 播放特效。
        /// </summary>
        /// <param name="key">模板 key（注册表或资源 location）。</param>
        /// <param name="parent">挂点（骨骼/节点），为空则挂在场景根。</param>
        /// <param name="localOffset">相对挂点的本地偏移。</param>
        /// <param name="scale">统一缩放。</param>
        /// <param name="duration">自动回收时间（秒），&lt;=0 需手动 Stop。</param>
        /// <param name="followTarget">跟随目标（与 parent 二选一，适合飞行道具）。</param>
        /// <param name="followRotation">跟随目标朝向。</param>
        public FxHandle Play(string key,
                             Transform parent = null,
                             Vector3 localOffset = default,
                             float scale = 1f,
                             float duration = 0f,
                             Transform followTarget = null,
                             bool followRotation = false)
        {
            return this.Play(key, parent, localOffset, Vector3.one * (scale > 0f ? scale : 1f),
                             duration, followTarget, followRotation);
        }

        /// <summary>播放特效（非等比缩放，对应 XFxData.ScaleX/Y/Z）。</summary>
        public FxHandle Play(string key,
                             Transform parent,
                             Vector3 localOffset,
                             Vector3 scale,
                             float duration,
                             Transform followTarget,
                             bool followRotation)
        {
            GameObject prefab = ResolveTemplate(key);
            if (prefab == null)
                return this.PlayProcedural(key, parent, localOffset, scale, duration, followTarget, followRotation);

            GameObjectPool pool = GetPool(key, prefab);
            GameObject instance = pool.Get(parent);
            if (instance == null) return null;

            Transform t = instance.transform;
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(
                scale.x > 0f ? scale.x : 1f,
                scale.y > 0f ? scale.y : 1f,
                scale.z > 0f ? scale.z : 1f);
            t.localPosition = localOffset;

            var handle = new FxHandle
            {
                Key = key,
                Instance = instance,
                Pool = pool,
                Offset = localOffset,
                FollowTarget = followTarget,
                Follow = followTarget != null,
                FollowRotation = followRotation,
                EndTime = duration > 0f ? _elapsed + duration : -1f,
            };

            if (handle.Follow) ApplyFollow(handle, t);
            _active.Add(handle);
            return handle;
        }

        /// <summary>在世界坐标播放（无跟随）。</summary>
        public FxHandle PlayAt(string key, Vector3 worldPosition, float duration = 0f, float scale = 1f)
        {
            FxHandle handle = Play(key, null, Vector3.zero, scale, duration);
            if (handle?.Instance != null) handle.Instance.transform.position = worldPosition;
            return handle;
        }

        // ============================================================
        //  程序化特效降级
        // ============================================================

        /// <summary>
        /// 资源缺失时的可见降级：动态生成发光球并做缩放脉冲/旋转，
        /// 颜色由 key 稳定散列决定；duration 到期自动回收。
        /// </summary>
        private FxHandle PlayProcedural(string key, Transform parent, Vector3 localOffset,
                                        Vector3 scale, float duration,
                                        Transform followTarget, bool followRotation)
        {
            var root = new GameObject("ProceduralFx_" +
                (string.IsNullOrEmpty(key) ? "Fx" : key.Replace('/', '_')));
            Transform t = root.transform;
            t.SetParent(parent, false);
            t.localPosition = localOffset;
            t.localRotation = Quaternion.identity;

            Vector3 baseScale = new Vector3(
                scale.x > 0f ? scale.x : 1f,
                scale.y > 0f ? scale.y : 1f,
                scale.z > 0f ? scale.z : 1f);
            t.localScale = baseScale;

            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "Glow";
            Collider collider = core.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
            core.transform.SetParent(t, false);
            core.transform.localPosition = Vector3.zero;
            core.transform.localScale = Vector3.one * 0.45f;

            Material material = CreateProceduralMaterial(ProceduralColor(key));
            Renderer renderer = core.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;

            var handle = new FxHandle
            {
                Key = key,
                Instance = root,
                Offset = localOffset,
                FollowTarget = followTarget,
                Follow = followTarget != null,
                FollowRotation = followRotation,
                EndTime = duration > 0f ? _elapsed + duration : -1f,
                Procedural = true,
                ProceduralStartTime = _elapsed,
                ProceduralLife = duration > 0f ? duration : 0f,
                ProceduralBaseScale = baseScale,
                ProceduralMaterial = material,
            };

            if (handle.Follow) ApplyFollow(handle, t);
            _active.Add(handle);
            return handle;
        }

        private void UpdateProcedural(FxHandle handle)
        {
            if (handle.Instance == null) return;

            float age = _elapsed - handle.ProceduralStartTime;
            float p = handle.ProceduralLife > 0.01f
                ? Mathf.Clamp01(age / handle.ProceduralLife)
                : Mathf.Repeat(age, 0.6f) / 0.6f;

            float factor;
            if (p < 0.35f) factor = Mathf.Lerp(0.45f, 1.25f, p / 0.35f);
            else factor = Mathf.Lerp(1.25f, 0.15f, (p - 0.35f) / 0.65f);

            Transform t = handle.Instance.transform;
            t.localScale = handle.ProceduralBaseScale * factor;
            if (!handle.FollowRotation)
                t.localRotation = Quaternion.Euler(0f, age * 240f, 0f);
        }

        private static Color ProceduralColor(string key)
        {
            int hash = 0;
            if (!string.IsNullOrEmpty(key))
            {
                for (int i = 0; i < key.Length; i++) hash = hash * 31 + key[i];
            }

            float hue = Mathf.Abs(hash % 360) / 360f;
            return Color.HSVToRGB(hue, 0.55f, 1f);
        }

        private static Material CreateProceduralMaterial(Color color)
        {
            Shader shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            var material = new Material(shader);
            if (material.HasProperty("_Color")) material.color = color;
            return material;
        }

        public void Stop(FxHandle handle)
        {
            if (handle == null || handle.Stopped) return;

            handle.Stopped = true;
            _active.Remove(handle);
            if (handle.Procedural)
            {
                if (handle.Instance != null) UnityEngine.Object.Destroy(handle.Instance);
                if (handle.ProceduralMaterial != null) UnityEngine.Object.Destroy(handle.ProceduralMaterial);
                handle.ProceduralMaterial = null;
            }
            else if (handle.Pool != null)
            {
                handle.Pool.Release(handle.Instance);
            }
            handle.Instance = null;
        }

        public void StopAll()
        {
            for (int i = _active.Count - 1; i >= 0; i--) Stop(_active[i]);
            _active.Clear();
        }

        public void StopByKey(string key)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                if (_active[i].Key == key) Stop(_active[i]);
            }
        }

        // ============================================================
        //  每帧（TickManager）
        // ============================================================

        public void Update(float deltaTime)
        {
            if (_active.Count == 0) return;
            _elapsed += deltaTime;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                FxHandle handle = _active[i];

                if (handle.Instance == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                if (handle.Follow) ApplyFollow(handle, handle.Instance.transform);
                if (handle.Procedural) this.UpdateProcedural(handle);

                if (handle.EndTime > 0f && _elapsed >= handle.EndTime) Stop(handle);
            }
        }

        private void ApplyFollow(FxHandle handle, Transform t)
        {
            if (handle.FollowTarget == null) return;

            t.position = handle.FollowTarget.position + handle.Offset;
            if (handle.FollowRotation) t.rotation = handle.FollowTarget.rotation;
        }

        // ============================================================
        //  清理
        // ============================================================

        public void Shutdown()
        {
            StopAll();

            foreach (var kv in _pools) kv.Value.Dispose();
            _pools.Clear();
            _templates.Clear();

            if (_tickId != 0)
            {
                TickManager.singleton.Unregister(_tickId);
                _tickId = 0;
            }
            _elapsed = 0f;
        }
    }
}
