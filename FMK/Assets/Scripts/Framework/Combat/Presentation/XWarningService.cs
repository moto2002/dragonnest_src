using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Effect;

namespace NewFramework.Combat.Presentation
{
    /// <summary>一条地面预警的运行时句柄。</summary>
    public sealed class XWarningHandle
    {
        public XWarningData Data;
        public GameObject Instance;
        public FxHandle Fx;
        public float EndTime;
        public bool Procedural;
        public bool IsValid => this.Instance != null || (this.Fx != null && this.Fx.IsValid);
    }

    /// <summary>
    /// 地面预警服务（P9-4.11）：圈 / 矩形 / 全屏。
    ///
    /// 资源优先级：XWarningData.Fx 非空时走 FxService；资源缺失或未配置时用
    /// 程序化半透明形状降级，保证 Play 中始终「可见」，且缺失资源只告警。
    /// </summary>
    public sealed class XWarningService : Singleton<XWarningService>
    {
        public UnityEngine.Camera TargetCamera;

        private readonly List<XWarningHandle> _active = new List<XWarningHandle>();
        private readonly List<Material> _materials = new List<Material>();
        private float _elapsed;
        private uint _tickId;

        public int ActiveCount => _active.Count;

        public XWarningHandle LastHandle { get; private set; }

        public override bool Init()
        {
            this.Initialize();
            return true;
        }

        public override void Uninit() => this.Shutdown();

        public void Initialize()
        {
            if (this.TargetCamera == null) this.TargetCamera = UnityEngine.Camera.main;
            if (_tickId == 0)
                _tickId = TickManager.singleton.Register(this.Tick, order: 150);
        }

        /// <summary>播放一条预警（At 已由技能时间轴触发，这里立即显示）。</summary>
        public XWarningHandle Play(XWarningData data, Vector3 origin, Vector3 forward)
        {
            if (data == null) return null;
            this.Initialize();

            float duration = data.FxDuration > 0f ? data.FxDuration : 0.5f;
            Vector3 pos = this.ResolvePosition(data, origin, forward);

            FxHandle fx = null;
            if (!string.IsNullOrEmpty(data.Fx))
                fx = FxService.singleton.PlayAt(data.Fx, pos, duration, data.Scale);

            var handle = new XWarningHandle
            {
                Data = data,
                Fx = fx,
                EndTime = _elapsed + duration,
            };

            if (fx == null)
            {
                handle.Instance = this.BuildFallback(data, pos, forward);
                handle.Procedural = true;
            }

            if (handle.Instance == null && fx == null) return null;

            _active.Add(handle);
            this.LastHandle = handle;
            return handle;
        }

        /// <summary>立即移除全部预警（技能取消/副本结束）。</summary>
        public void StopAll()
        {
            for (int i = _active.Count - 1; i >= 0; i--) this.Destroy(_active[i]);
            _active.Clear();
        }

        public void Tick(float deltaTime)
        {
            if (_active.Count == 0) return;
            _elapsed += Mathf.Max(0f, deltaTime);

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                XWarningHandle handle = _active[i];
                if (!handle.IsValid || _elapsed >= handle.EndTime)
                {
                    this.Destroy(handle);
                    _active.RemoveAt(i);
                }
            }
        }

        public void Shutdown()
        {
            this.StopAll();
            for (int i = 0; i < _materials.Count; i++)
                if (_materials[i] != null) DestroyNow(_materials[i]);
            _materials.Clear();

            if (_tickId != 0)
            {
                TickManager.singleton.Unregister(_tickId);
                _tickId = 0;
            }
            _elapsed = 0f;
        }

        // ============================================================
        //  内部
        // ============================================================

        private Vector3 ResolvePosition(XWarningData data, Vector3 origin, Vector3 forward)
        {
            Vector3 f = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, f);
            Vector3 pos = origin + right * data.OffsetX + f * data.OffsetZ + Vector3.up * data.OffsetY;
            if (data.UnderFeet) pos.y = origin.y + 0.02f;
            return pos;
        }

        private GameObject BuildFallback(XWarningData data, Vector3 pos, Vector3 forward)
        {
            float scale = data.Scale > 0f ? data.Scale : 1f;
            GameObject go;

            switch (data.Shape)
            {
                case XWarningShape.FullScreen:
                    go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    go.name = "Warning_FullScreen";
                    this.RemoveCollider(go);
                    if (this.TargetCamera != null)
                    {
                        go.transform.SetParent(this.TargetCamera.transform, false);
                        go.transform.localPosition = new Vector3(0f, 0f, 1.2f);
                        go.transform.localRotation = Quaternion.identity;
                        go.transform.localScale = new Vector3(scale * 8f, scale * 5f, 1f);
                    }
                    else
                    {
                        go.transform.position = pos + Vector3.up * 3f;
                        go.transform.rotation = Quaternion.LookRotation(-forward, Vector3.up);
                        go.transform.localScale = new Vector3(scale * 20f, scale * 10f, 1f);
                    }
                    break;

                case XWarningShape.Rect:
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = "Warning_Rect";
                    this.RemoveCollider(go);
                    go.transform.position = pos;
                    go.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                    go.transform.localScale = new Vector3(scale * 2f, 0.02f, scale * 1f);
                    break;

                default:
                    go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    go.name = "Warning_Circle";
                    this.RemoveCollider(go);
                    go.transform.position = pos;
                    go.transform.rotation = Quaternion.identity;
                    go.transform.localScale = new Vector3(scale * 2f, 0.01f, scale * 2f);
                    break;
            }

            this.ApplyMaterial(go);
            return go;
        }

        private void ApplyMaterial(GameObject go)
        {
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer == null) return;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
            {
                XDebug.singleton.AddWarningLog("[XWarningService] 找不到可用 Shader，预警无材质");
                return;
            }

            var mat = new Material(shader)
            {
                color = new Color(1f, 0.15f, 0.1f, 0.35f),
            };
            renderer.material = mat;
            _materials.Add(mat);
        }

        private void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) DestroyNow(collider);
        }

        private void Destroy(XWarningHandle handle)
        {
            if (handle == null) return;
            if (handle.Fx != null) FxService.singleton.Stop(handle.Fx);
            if (handle.Instance != null) DestroyNow(handle.Instance);
            handle.Instance = null;
            handle.Fx = null;
        }

        /// <summary>
        /// 编辑模式下 Object.Destroy 无效（只打警告不删对象）：测试在编辑模式跑完会残留
        /// 全屏预警 Quad 并跟着相机走，直接盖住整个画面；这里按运行状态选择销毁方式。
        /// </summary>
        public static void DestroyNow(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
