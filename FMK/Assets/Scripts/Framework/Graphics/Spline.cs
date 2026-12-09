using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Graphics
{
    /// <summary>
    /// 样条控制点（对应原版 src/Xft/SplineControlPoint.cs，P10-G5）。
    ///
    /// 每个控制点保存位置与法线（法线决定拖尾带宽方向），并提供
    /// 「前一点 / 后一点 / 后两点」的访问，用于 Catmull-Rom 四次插值。
    /// </summary>
    public sealed class SplineControlPoint
    {
        public Vector3 Position;
        public Vector3 Normal;
        public int ControlPointIndex = -1;
        public int SegmentIndex = -1;
        public float Dist;

        private Spline _spline;

        public SplineControlPoint NextControlPoint
        {
            get { return _spline != null ? _spline.NextControlPoint(this) : null; }
        }

        public SplineControlPoint PreviousControlPoint
        {
            get { return _spline != null ? _spline.PreviousControlPoint(this) : null; }
        }

        public Vector3 NextPosition
        {
            get { return _spline != null ? _spline.NextPosition(this) : Position; }
        }

        public Vector3 PreviousPosition
        {
            get { return _spline != null ? _spline.PreviousPosition(this) : Position; }
        }

        public Vector3 NextNormal
        {
            get { return _spline != null ? _spline.NextNormal(this) : Normal; }
        }

        public Vector3 PreviousNormal
        {
            get { return _spline != null ? _spline.PreviousNormal(this) : Normal; }
        }

        /// <summary>有效 = 存在后一控制点（最后一个控制点不构成线段）。</summary>
        public bool IsValid
        {
            get { return NextControlPoint != null; }
        }

        private Vector3 GetNext2Position()
        {
            SplineControlPoint next = NextControlPoint;
            return next != null ? next.NextPosition : NextPosition;
        }

        private Vector3 GetNext2Normal()
        {
            SplineControlPoint next = NextControlPoint;
            return next != null ? next.NextNormal : Normal;
        }

        /// <summary>沿线段按局部参数插值位置（原版 Interpolate）。</summary>
        public Vector3 Interpolate(float localF)
        {
            localF = Mathf.Clamp01(localF);
            return Spline.CatmulRom(PreviousPosition, Position, NextPosition, GetNext2Position(), localF);
        }

        /// <summary>沿线段按局部参数插值法线（原版 InterpolateNormal）。</summary>
        public Vector3 InterpolateNormal(float localF)
        {
            localF = Mathf.Clamp01(localF);
            return Spline.CatmulRom(PreviousNormal, Normal, NextNormal, GetNext2Normal(), localF);
        }

        public void Init(Spline owner)
        {
            _spline = owner;
            SegmentIndex = -1;
        }
    }

    /// <summary>
    /// 拖尾样条（对应原版 src/Xft/Spline.cs，P10-G5）。
    ///
    /// 控制点按时间从头部插入；RefreshSpline 过滤出「有后继」的有效控制点组成线段，
    /// 并累计弧长（Dist）。采样接口按「长度归一化参数 tl ∈ [0,1]」定位到线段 + 局部参数，
    /// 再用 Catmull-Rom 插值位置/法线，从而得到等弧长的拖尾网格。
    /// </summary>
    public sealed class Spline
    {
        private readonly List<SplineControlPoint> _controlPoints = new List<SplineControlPoint>();
        private readonly List<SplineControlPoint> _segments = new List<SplineControlPoint>();

        /// <summary>采样粒度（落点网格顶点段数由 XWeaponTrail.Granularity 决定，此处仅保留原版字段）。</summary>
        public int Granularity = 20;

        public SplineControlPoint this[int index]
        {
            get { return index > -1 && index < _segments.Count ? _segments[index] : null; }
        }

        public List<SplineControlPoint> Segments
        {
            get { return _segments; }
        }

        public List<SplineControlPoint> ControlPoints
        {
            get { return _controlPoints; }
        }

        public SplineControlPoint NextControlPoint(SplineControlPoint controlPoint)
        {
            if (_controlPoints.Count == 0 || controlPoint == null) return null;
            int next = controlPoint.ControlPointIndex + 1;
            return next >= _controlPoints.Count ? null : _controlPoints[next];
        }

        public SplineControlPoint PreviousControlPoint(SplineControlPoint controlPoint)
        {
            if (_controlPoints.Count == 0 || controlPoint == null) return null;
            int prev = controlPoint.ControlPointIndex - 1;
            return prev < 0 ? null : _controlPoints[prev];
        }

        public Vector3 NextPosition(SplineControlPoint controlPoint)
        {
            SplineControlPoint next = NextControlPoint(controlPoint);
            return next != null ? next.Position : controlPoint.Position;
        }

        public Vector3 PreviousPosition(SplineControlPoint controlPoint)
        {
            SplineControlPoint prev = PreviousControlPoint(controlPoint);
            return prev != null ? prev.Position : controlPoint.Position;
        }

        public Vector3 NextNormal(SplineControlPoint controlPoint)
        {
            SplineControlPoint next = NextControlPoint(controlPoint);
            return next != null ? next.Normal : controlPoint.Normal;
        }

        public Vector3 PreviousNormal(SplineControlPoint controlPoint)
        {
            SplineControlPoint prev = PreviousControlPoint(controlPoint);
            return prev != null ? prev.Normal : controlPoint.Normal;
        }

        /// <summary>
        /// 按长度参数定位线段（原版 LenToSegment）：返回线段起点控制点，localF 为其内部局部参数。
        /// 无线段时返回 null。
        /// </summary>
        public SplineControlPoint LenToSegment(float t, out float localF)
        {
            localF = 0f;
            if (_segments.Count == 0) return null;

            t = Mathf.Clamp01(t);
            float dist = t * _segments[_segments.Count - 1].Dist;

            SplineControlPoint found = null;
            int i;
            for (i = 0; i < _segments.Count; i++)
            {
                if (_segments[i].Dist >= dist)
                {
                    found = _segments[i];
                    break;
                }
            }
            if (found == null) found = _segments[_segments.Count - 1];

            if (i == 0)
            {
                localF = 0f;
                return found;
            }

            int index = found.SegmentIndex - 1;
            SplineControlPoint prev = _segments[index];
            float segmentLen = found.Dist - prev.Dist;
            localF = segmentLen > 0f ? (dist - prev.Dist) / segmentLen : 0f;
            return prev;
        }

        /// <summary>Catmull-Rom 三次插值（原版 CatmulRom，端点严格过 P0/P1）。</summary>
        public static Vector3 CatmulRom(Vector3 T0, Vector3 P0, Vector3 P1, Vector3 T1, float f)
        {
            float a10 = -0.5f * T0.x + 1.5f * P0.x - 1.5f * P1.x + 0.5f * T1.x;
            float a11 = T0.x - 2.5f * P0.x + 2f * P1.x - 0.5f * T1.x;
            float a12 = -0.5f * T0.x + 0.5f * P1.x;
            float a13 = P0.x;

            float a14 = -0.5f * T0.y + 1.5f * P0.y - 1.5f * P1.y + 0.5f * T1.y;
            float a15 = T0.y - 2.5f * P0.y + 2f * P1.y - 0.5f * T1.y;
            float a16 = -0.5f * T0.y + 0.5f * P1.y;
            float a17 = P0.y;

            float a18 = -0.5f * T0.z + 1.5f * P0.z - 1.5f * P1.z + 0.5f * T1.z;
            float a19 = T0.z - 2.5f * P0.z + 2f * P1.z - 0.5f * T1.z;
            float a20 = -0.5f * T0.z + 0.5f * P1.z;
            float a21 = P0.z;

            float x = ((a10 * f + a11) * f + a12) * f + a13;
            float y = ((a14 * f + a15) * f + a16) * f + a17;
            float z = ((a18 * f + a19) * f + a20) * f + a21;
            return new Vector3(x, y, z);
        }

        public Vector3 InterpolateByLen(float tl)
        {
            float localF;
            SplineControlPoint cp = LenToSegment(tl, out localF);
            return cp != null ? cp.Interpolate(localF) : Vector3.zero;
        }

        public Vector3 InterpolateNormalByLen(float tl)
        {
            float localF;
            SplineControlPoint cp = LenToSegment(tl, out localF);
            return cp != null ? cp.InterpolateNormal(localF) : Vector3.zero;
        }

        public SplineControlPoint AddControlPoint(Vector3 pos, Vector3 up)
        {
            SplineControlPoint cp = new SplineControlPoint();
            cp.Init(this);
            cp.Position = pos;
            cp.Normal = up;
            _controlPoints.Add(cp);
            cp.ControlPointIndex = _controlPoints.Count - 1;
            return cp;
        }

        /// <summary>清空控制点（原版语义：线段在下一次 RefreshSpline 时重建）。</summary>
        public void Clear()
        {
            _controlPoints.Clear();
        }

        private void RefreshDistance()
        {
            if (_segments.Count < 1) return;
            _segments[0].Dist = 0f;
            for (int i = 1; i < _segments.Count; i++)
            {
                _segments[i].Dist = _segments[i - 1].Dist +
                                    (_segments[i].Position - _segments[i - 1].Position).magnitude;
            }
        }

        /// <summary>重建有效线段与累计弧长（原版 RefreshSpline）。</summary>
        public void RefreshSpline()
        {
            _segments.Clear();
            for (int i = 0; i < _controlPoints.Count; i++)
            {
                if (_controlPoints[i].IsValid)
                {
                    _segments.Add(_controlPoints[i]);
                    _controlPoints[i].SegmentIndex = _segments.Count - 1;
                }
            }
            RefreshDistance();
        }
    }
}
