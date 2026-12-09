using System.Text;
using UnityEngine;

namespace NewFramework.Graphics
{
    /// <summary>
    /// P10-G5：武器拖尾纯逻辑自测（Spline 采样 / VertexPool 增长 / 索引清零）。
    /// 对应原版 src/Xft/Spline.cs、SplineControlPoint.cs、VertexPool.cs。
    /// 调用：NewFramework.Graphics.WeaponTrailTest.RunAll()
    /// </summary>
    public static class WeaponTrailTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        private static bool Near(float a, float b, float eps = 1e-3f)
        {
            return Mathf.Abs(a - b) <= eps;
        }

        private static bool Near(Vector3 a, Vector3 b, float eps = 1e-3f)
        {
            return Near(a.x, b.x, eps) && Near(a.y, b.y, eps) && Near(a.z, b.z, eps);
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            TestCatmulRom();
            TestSplineStructure();
            TestSplineInterpolate();
            TestLenToSegment();
            TestSplineSinglePoint();
            TestVertexPoolGrowth();
            TestVertexSegmentClear();
            TestRopeSegment();

            string result = "[P10-G5] 武器拖尾测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  样条
        // ============================================================

        private static Spline BuildSpline()
        {
            var spline = new Spline();
            spline.AddControlPoint(new Vector3(0f, 0f, 0f), new Vector3(0f, 1f, 0f));
            spline.AddControlPoint(new Vector3(10f, 0f, 0f), new Vector3(0f, 1f, 0f));
            spline.AddControlPoint(new Vector3(20f, 0f, 0f), new Vector3(0f, 1f, 0f));
            spline.RefreshSpline();
            return spline;
        }

        private static void TestCatmulRom()
        {
            Vector3 p0 = new Vector3(1f, 2f, 3f);
            Vector3 p1 = new Vector3(4f, 5f, 6f);
            Vector3 t0 = new Vector3(9f, 9f, 9f);
            Vector3 t1 = new Vector3(-9f, -9f, -9f);

            Check(Near(Spline.CatmulRom(t0, p0, p1, t1, 0f), p0), "CatmulRom f=0 严格过 P0");
            Check(Near(Spline.CatmulRom(t0, p0, p1, t1, 1f), p1), "CatmulRom f=1 严格过 P1");
            Check(Spline.CatmulRom(t0, p0, p1, t1, 0.5f).x > 1f &&
                  Spline.CatmulRom(t0, p0, p1, t1, 0.5f).x < 4f, "CatmulRom 中点位于两端之间");
        }

        private static void TestSplineStructure()
        {
            Spline spline = BuildSpline();
            Check(spline.ControlPoints.Count == 3, "控制点 3 个");
            Check(spline.Segments.Count == 2, "有效线段 2 段（末点无后继）");
            Check(!spline.ControlPoints[2].IsValid, "末控制点 IsValid=false");
            Check(spline.ControlPoints[0].NextControlPoint == spline.ControlPoints[1], "NextControlPoint 链路");
            Check(spline.ControlPoints[0].PreviousControlPoint == null, "首控制点无前驱");
            Check(spline.ControlPoints[2].NextControlPoint == null, "末控制点无后继");
            Check(spline[0] == spline.Segments[0] && spline[2] == null, "索引器越界返回 null");
            Check(Near(spline.Segments[1].Dist, 10f), "累计弧长 = 2 段 × 10");
        }

        private static void TestSplineInterpolate()
        {
            Spline spline = BuildSpline();

            // 原版 LenToSegment 语义：末控制点只作切向，t=1 落在「最后一个有效线段」的终点（= 倒数第二个控制点）
            Check(Near(spline.InterpolateByLen(0f), new Vector3(0f, 0f, 0f)), "tl=0 采样首点");
            Check(Near(spline.InterpolateByLen(1f), new Vector3(10f, 0f, 0f)), "tl=1 采样末有效线段终点");
            Check(Near(spline.InterpolateByLen(-1f), new Vector3(0f, 0f, 0f)), "tl<0 钳制到首点");
            Check(Near(spline.InterpolateByLen(2f), new Vector3(10f, 0f, 0f)), "tl>1 钳制到末有效线段终点");

            Vector3 mid = spline.InterpolateByLen(0.5f);
            Check(mid.x > 0f && mid.x < 20f && Near(mid.y, 0f), "tl=0.5 采样落在中段");

            Check(Near(spline.InterpolateNormalByLen(0f), new Vector3(0f, 1f, 0f)), "法线采样首点");
            Check(Near(spline.InterpolateNormalByLen(1f), new Vector3(0f, 1f, 0f)), "法线采样末点");
        }

        private static void TestLenToSegment()
        {
            Spline spline = BuildSpline();

            float localF;
            SplineControlPoint cp = spline.LenToSegment(0f, out localF);
            Check(cp == spline.Segments[0] && Near(localF, 0f), "LenToSegment t=0 → 首段 localF=0");

            cp = spline.LenToSegment(0.25f, out localF);
            Check(cp == spline.Segments[0] && Near(localF, 0.25f), "LenToSegment t=0.25 → 首段 localF=0.25");

            cp = spline.LenToSegment(0.75f, out localF);
            Check(cp == spline.Segments[0] && Near(localF, 0.75f), "LenToSegment t=0.75 → 首段 localF=0.75");

            cp = spline.LenToSegment(1f, out localF);
            Check(cp == spline.Segments[0] && Near(localF, 1f), "LenToSegment t=1 → 末段局部参数 localF=1");
        }

        private static void TestSplineSinglePoint()
        {
            var spline = new Spline();
            spline.AddControlPoint(Vector3.one, Vector3.up);
            spline.RefreshSpline();

            Check(spline.Segments.Count == 0, "单控制点无线段");
            float localF;
            Check(spline.LenToSegment(0.5f, out localF) == null, "无线段 LenToSegment 返回 null");
            Check(Near(spline.InterpolateByLen(0.5f), Vector3.zero), "无线段采样返回零向量");
        }

        // ============================================================
        //  顶点池
        // ============================================================

        private static void TestVertexPoolGrowth()
        {
            var pool = new VertexPool(null, null);
            Check(pool.Vertices.Length == 4 && pool.Indices.Length == 6, "顶点池初始数组 4/6");
            Check(pool.Vertices.Length == pool.Colors.Length && pool.Vertices.Length == pool.UVs.Length,
                  "顶点池各通道数组等长");

            VertexPool.VertexSegment seg1 = pool.GetVertices(180, 708);
            Check(seg1.VertStart == 0 && seg1.VertCount == 180, "首段顶点区间 0..180");
            Check(seg1.IndexStart == 0 && seg1.IndexCount == 708, "首段索引区间 0..708");
            Check(pool.Vertices.Length == 220, "顶点数组按 108 对齐扩容 4+216");
            Check(pool.Indices.Length == 762, "索引数组按 108 对齐扩容 6+756");

            VertexPool.VertexSegment seg2 = pool.GetVertices(180, 708);
            Check(seg2.VertStart == 180, "第二段顶点起点接续 180");
            Check(seg2.IndexStart == 708, "第二段索引起点接续 708");
            Check(pool.Vertices.Length == 436, "第二次扩容累计 436");
            Check(pool.Indices.Length == 1518, "第二次索引扩容累计 1518");
        }

        private static void TestVertexSegmentClear()
        {
            var pool = new VertexPool(null, null);
            VertexPool.VertexSegment seg = pool.GetVertices(3, 12);

            for (int i = 0; i < pool.Indices.Length; i++) pool.Indices[i] = 7;
            pool.IndiceChanged = false;
            seg.ClearIndices();

            bool allZero = true;
            for (int i = seg.IndexStart; i < seg.IndexStart + seg.IndexCount; i++)
                if (pool.Indices[i] != 0) allZero = false;

            Check(allZero, "ClearIndices 清零本段索引");
            Check(pool.IndiceChanged, "ClearIndices 置脏标记");
        }

        private static void TestRopeSegment()
        {
            var pool = new VertexPool(null, null);
            VertexPool.VertexSegment seg = pool.GetRopeVertexSeg(5);
            Check(seg.VertCount == 10, "绳索段顶点数 = maxcount×2");
            Check(seg.IndexCount == 24, "绳索段索引数 = (maxcount-1)×6");
        }
    }
}
