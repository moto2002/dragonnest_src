using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Graphics
{
    /// <summary>
    /// 武器拖尾（对应原版 src/Xft/XWeaponTrail.cs，P10-G5）。
    ///
    /// 原理：
    ///   1. PointStart / PointEnd 是武器上的两个挂点（如刀尖与刀根），每帧记录一个快照 Element，
    ///      新快照插入头部、超过 MaxFrame 从尾部丢弃；
    ///   2. 用快照的中心点位置与两点方向作为 Catmull-Rom 样条的控制点/法线，
    ///      按弧长等距采样 Granularity 段，每段生成 3 个顶点（上沿 / 中线 / 下沿）；
    ///   3. 索引固定，顶点逐帧写入 VertexPool，LateUpdate 一次性提交给 Mesh。
    ///
    /// 挂点来源由调用方决定（P9-4.57 FX 骨骼挂点链路，或直接 Bind(刀尖骨, 刀根骨)）；
    /// 本组件不依赖具体骨架命名，避免与既有表现链路耦合。
    ///
    /// 用法：
    ///   var trail = weaponGo.AddComponent<XWeaponTrail>();
    ///   trail.Bind(tipBone, rootBone);
    ///   trail.Activate();
    /// </summary>
    public sealed class XWeaponTrail : MonoBehaviour
    {
        /// <summary>拖尾快照（原版 Element）：某一帧的两端点。</summary>
        public sealed class Element
        {
            public Vector3 PointStart;
            public Vector3 PointEnd;

            public Vector3 Pos
            {
                get { return (PointStart + PointEnd) / 2f; }
            }

            public Element() { }

            public Element(Vector3 start, Vector3 end)
            {
                PointStart = start;
                PointEnd = end;
            }
        }

        [Header("拖尾两端挂点")]
        public Transform PointStart;
        public Transform PointEnd;

        [Header("快照帧数与采样段数")]
        public int MaxFrame = 14;
        public int Granularity = 60;

        [Header("采样频率 / 颜色 / 材质")]
        public float Fps = 60f;
        public Color MyColor = Color.white;
        public Material MyMaterial;

        private float _trailWidth;
        private readonly List<Element> _snapshotList = new List<Element>();
        private readonly Spline _spline = new Spline();

        private float _fadeT = 1f;
        private bool _isFading;
        private float _fadeTime = 1f;
        private float _elapsedTime;
        private float _fadeElapsedTime;

        private GameObject _meshObj;
        private Mesh _mesh;
        private MeshRenderer _cachedMeshRenderer;
        private VertexPool _vertexPool;
        private VertexPool.VertexSegment _vertexSegment;
        private bool _inited;

        /// <summary>采样间隔（原版 UpdateInterval）。</summary>
        public float UpdateInterval
        {
            get { return Fps > 0f ? 1f / Fps : 0f; }
        }

        public Vector3 CurHeadPos
        {
            get { return (PointStart.position + PointEnd.position) / 2f; }
        }

        public float TrailWidth
        {
            get { return _trailWidth; }
        }

        public bool Inited
        {
            get { return _inited; }
        }

        /// <summary>绑定拖尾两端挂点（可替代 Inspector 赋值）。</summary>
        public void Bind(Transform pointStart, Transform pointEnd)
        {
            PointStart = pointStart;
            PointEnd = pointEnd;
        }

        /// <summary>初始化（原版 Init）：计算刀宽、创建网格对象、快照与样条。</summary>
        public void Init()
        {
            if (_inited) return;
            if (PointStart == null || PointEnd == null)
            {
                Debug.LogWarning("[XWeaponTrail] PointStart/PointEnd 未绑定，拖尾不初始化: " + name);
                return;
            }

            _trailWidth = (PointStart.position - PointEnd.position).magnitude;
            InitMeshObj();
            InitOriginalElements();
            InitSpline();
            _inited = true;
        }

        /// <summary>激活（原版 Activate）：刷新快照/样条并重算顶点。</summary>
        public void Activate()
        {
            Init();
            if (_meshObj == null) return;

            gameObject.SetActive(true);
            _meshObj.SetActive(true);

            _fadeT = 1f;
            _isFading = false;
            _fadeTime = 1f;
            _fadeElapsedTime = 0f;
            _elapsedTime = 0f;

            for (int i = 0; i < _snapshotList.Count && i < _spline.ControlPoints.Count; i++)
            {
                _snapshotList[i].PointStart = PointStart.position;
                _snapshotList[i].PointEnd = PointEnd.position;
                _spline.ControlPoints[i].Position = _snapshotList[i].Pos;
                _spline.ControlPoints[i].Normal = _snapshotList[i].PointEnd - _snapshotList[i].PointStart;
            }

            RefreshSpline();
            UpdateVertex();
        }

        /// <summary>停用（原版 Deactivate）。</summary>
        public void Deactivate()
        {
            gameObject.SetActive(false);
            if (_meshObj != null) _meshObj.SetActive(false);
        }

        /// <summary>渐隐后停用（原版 StopSmoothly）。</summary>
        public void StopSmoothly(float fadeTime)
        {
            _isFading = true;
            _fadeTime = fadeTime;
        }

        private void Start()
        {
            Init();
        }

        private void Update()
        {
            if (!_inited) return;
            if (_meshObj == null)
            {
                InitMeshObj();
                return;
            }
            if (PointStart == null || PointEnd == null) return; // 挂点被销毁时安全退出

            UpdateHeadElem();

            _elapsedTime += Time.deltaTime;
            float interval = UpdateInterval;
            if (_elapsedTime < interval) return;
            _elapsedTime -= interval;

            RecordCurElem();
            RefreshSpline();
            UpdateFade();
            UpdateVertex();
        }

        private void LateUpdate()
        {
            if (!_inited || _vertexPool == null) return;
            _vertexPool.LateUpdate();
        }

        private void OnDrawGizmos()
        {
            if (PointStart == null || PointEnd == null) return;
            float magnitude = (PointStart.position - PointEnd.position).magnitude;
            if (magnitude < 1.401298E-45f) return;

            Gizmos.color = Color.red;
            Gizmos.DrawSphere(PointStart.position, magnitude * 0.04f);
            Gizmos.color = Color.blue;
            Gizmos.DrawSphere(PointEnd.position, magnitude * 0.04f);
        }

        private void OnDestroy()
        {
            if (_meshObj != null)
            {
                Destroy(_meshObj);
                _meshObj = null;
            }
            if (_mesh != null)
            {
                Destroy(_mesh);
                _mesh = null;
            }
        }

        private void InitSpline()
        {
            _spline.Granularity = Granularity;
            _spline.Clear();
            for (int i = 0; i < MaxFrame; i++)
                _spline.AddControlPoint(CurHeadPos, PointStart.position - PointEnd.position);
        }

        private void RefreshSpline()
        {
            int count = Mathf.Min(_snapshotList.Count, _spline.ControlPoints.Count);
            for (int i = 0; i < count; i++)
            {
                _spline.ControlPoints[i].Position = _snapshotList[i].Pos;
                _spline.ControlPoints[i].Normal = _snapshotList[i].PointEnd - _snapshotList[i].PointStart;
            }
            _spline.RefreshSpline();
        }

        private void UpdateVertex()
        {
            if (_vertexSegment == null || _vertexPool == null) return;

            VertexPool pool = _vertexSegment.Pool;
            for (int i = 0; i < Granularity; i++)
            {
                int num = _vertexSegment.VertStart + i * 3;
                float num2 = (float)i / Granularity;
                float tl = num2 * _fadeT;

                Vector3 center = _spline.InterpolateByLen(tl);
                Vector3 normal = _spline.InterpolateNormalByLen(tl);
                Vector3 up = center + normal.normalized * _trailWidth * 0.5f;
                Vector3 down = center - normal.normalized * _trailWidth * 0.5f;

                pool.Vertices[num] = up;
                pool.Colors[num] = MyColor;
                pool.UVs[num] = new Vector2(0f, num2);

                pool.Vertices[num + 1] = center;
                pool.Colors[num + 1] = MyColor;
                pool.UVs[num + 1] = new Vector2(0.5f, num2);

                pool.Vertices[num + 2] = down;
                pool.Colors[num + 2] = MyColor;
                pool.UVs[num + 2] = new Vector2(1f, num2);
            }

            pool.UVChanged = true;
            pool.VertChanged = true;
            pool.ColorChanged = true;
        }

        private void UpdateIndices()
        {
            VertexPool pool = _vertexSegment.Pool;
            for (int i = 0; i < Granularity - 1; i++)
            {
                int num = _vertexSegment.VertStart + i * 3;
                int num2 = _vertexSegment.VertStart + (i + 1) * 3;
                int num3 = _vertexSegment.IndexStart + i * 12;

                pool.Indices[num3] = num2;
                pool.Indices[num3 + 1] = num2 + 1;
                pool.Indices[num3 + 2] = num;
                pool.Indices[num3 + 3] = num2 + 1;
                pool.Indices[num3 + 4] = num + 1;
                pool.Indices[num3 + 5] = num;
                pool.Indices[num3 + 6] = num2 + 1;
                pool.Indices[num3 + 7] = num2 + 2;
                pool.Indices[num3 + 8] = num + 1;
                pool.Indices[num3 + 9] = num2 + 2;
                pool.Indices[num3 + 10] = num + 2;
                pool.Indices[num3 + 11] = num + 1;
            }
            pool.IndiceChanged = true;
        }

        private void UpdateHeadElem()
        {
            if (_cachedMeshRenderer != null) _cachedMeshRenderer.enabled = true;
            if (_snapshotList.Count == 0) return;
            _snapshotList[0].PointStart = PointStart.position;
            _snapshotList[0].PointEnd = PointEnd.position;
        }

        private void UpdateFade()
        {
            if (!_isFading) return;

            _fadeElapsedTime += Time.deltaTime;
            float ratio = _fadeElapsedTime / Mathf.Max(1e-6f, _fadeTime);
            _fadeT = 1f - ratio;
            if (_fadeT < 0f) Deactivate();
        }

        private void RecordCurElem()
        {
            Element item = new Element(PointStart.position, PointEnd.position);
            if (_snapshotList.Count < MaxFrame)
                _snapshotList.Insert(1, item);
            else
            {
                _snapshotList.RemoveAt(_snapshotList.Count - 1);
                _snapshotList.Insert(1, item);
            }
        }

        private void InitOriginalElements()
        {
            _snapshotList.Clear();
            _snapshotList.Add(new Element(PointStart.position, PointEnd.position));
            _snapshotList.Add(new Element(PointStart.position, PointEnd.position));
        }

        private void InitMeshObj()
        {
            _meshObj = new GameObject("_XWeaponTrailMesh: " + gameObject.name);
            _meshObj.layer = gameObject.layer;
            _meshObj.SetActive(true);

            MeshFilter meshFilter = _meshObj.AddComponent<MeshFilter>();
            MeshRenderer meshRenderer = _meshObj.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.sharedMaterial = MyMaterial;

            _mesh = new Mesh();
            meshFilter.sharedMesh = _mesh;
            _cachedMeshRenderer = meshRenderer;

            _vertexPool = new VertexPool(_mesh, MyMaterial);
            _vertexSegment = _vertexPool.GetVertices(Granularity * 3, (Granularity - 1) * 12);
            UpdateIndices();
        }
    }
}
