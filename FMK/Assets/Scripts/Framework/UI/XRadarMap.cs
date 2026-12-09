using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// 雷达图控件（原版 src/XRadarMap.cs 的框架化实现，P10-G4a）。
    ///
    /// 原版 = MonoBehaviour + MeshFilter：四个角顶点构成 1×1 四边形，
    /// SetSite(pos, value)（0=下 1=右 2=左 3=上）按 value*0.25 外扩对应角，
    /// 下一帧 Update 重建 Mesh（m_reposition 脏标记）。
    ///
    /// 本工程保持同样结构（不依赖 NGUI，UGUI Canvas 下挂在 UI 相机可见的节点同样可用）：
    ///   radar.SetValue(0.8f, 1f, 0.5f, 0.9f); // 下/右/左/上
    ///   radar.SetSite(3, 1f);                 // 单独改某个角
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    public sealed class XRadarMap : MonoBehaviour
    {
        private Vector3[] _vertices;
        private Vector2[] _uv;
        private int[] _triangles;
        private Mesh _mesh;
        private MeshFilter _meshFilter;
        private bool _dirty = true;

        private void Awake()
        {
            _mesh = new Mesh { name = "RadarMap" };
            _meshFilter = GetComponent<MeshFilter>();
            _vertices = RadarMapGeometry.CreateBaseVertices();
            _uv = RadarMapGeometry.CreateBaseUv();
            _triangles = RadarMapGeometry.CreateTriangles();
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        private void Update()
        {
            if (!_dirty) return;
            Reposition();
        }

        /// <summary>设置某个角位值（0=下 1=右 2=左 3=上；原版 SetSite）。</summary>
        public void SetSite(int pos, float value)
        {
            if (_vertices == null) _vertices = RadarMapGeometry.CreateBaseVertices();
            RadarMapGeometry.ApplySite(_vertices, pos, value);
            _dirty = true;
        }

        /// <summary>一次性设置四个角位值（顺序 下/右/左/上）。</summary>
        public void SetValues(float[] values)
        {
            if (_vertices == null) _vertices = RadarMapGeometry.CreateBaseVertices();
            RadarMapGeometry.ApplyValues(_vertices, values);
            _dirty = true;
        }

        /// <summary>标记重建（原版 Refresh/repositionNow）。</summary>
        public void Refresh()
        {
            _dirty = true;
        }

        /// <summary>立即重建 Mesh（原版 Reposition；Update 也会在脏时调用）。</summary>
        public void Reposition()
        {
            if (_mesh == null || _meshFilter == null) return;
            _dirty = false;
            _mesh.Clear();
            _mesh.vertices = _vertices;
            _mesh.uv = _uv;
            _mesh.triangles = _triangles;
            _mesh.RecalculateNormals();
            _meshFilter.mesh = _mesh;
        }
    }
}
