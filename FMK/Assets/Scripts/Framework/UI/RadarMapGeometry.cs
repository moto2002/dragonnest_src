using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// 雷达图顶点几何（对应原版 src/XRadarMap.cs 的四角顶点调整算法，P10-G4a）。
    ///
    /// 原版：一个 1×1 四边形（四个角顶点），SetSite(pos, value) 按 value*0.25 外扩对应角的 x/y，
    /// pos 顺序固定 0=下 1=右 2=左 3=上。抽出纯函数便于单测。
    /// </summary>
    public static class RadarMapGeometry
    {
        /// <summary>初始四顶点（原版 Awake 的 m_vertices）。</summary>
        public static Vector3[] CreateBaseVertices()
        {
            return new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(1f, 0f, 0f),
                new Vector3(0f, 1f, 0f),
                new Vector3(1f, 1f, 0f),
            };
        }

        /// <summary>初始 UV（原版 Awake 的 m_uv）。</summary>
        public static Vector2[] CreateBaseUv()
        {
            return new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
            };
        }

        /// <summary>三角面索引（原版 Awake 的 m_triangles）。</summary>
        public static int[] CreateTriangles()
        {
            return new[] { 0, 1, 2, 1, 3, 2 };
        }

        /// <summary>
        /// 按角位调整顶点（原版 SetSite 语义）：0=下 1=右 2=左 3=上；value 先乘 0.25。
        /// 未知 pos 不做任何修改。返回是否命中已知角位。
        /// </summary>
        public static bool ApplySite(Vector3[] vertices, int pos, float value)
        {
            if (vertices == null || vertices.Length < 4) return false;
            value *= 0.25f;
            switch (pos)
            {
                case 0: // 下
                    vertices[0].x = 0.25f - value;
                    vertices[0].y = 0.25f - value;
                    return true;
                case 1: // 右
                    vertices[1].x = 0.75f + value;
                    vertices[1].y = 0.25f - value;
                    return true;
                case 2: // 左
                    vertices[2].x = 0.25f - value;
                    vertices[2].y = 0.75f + value;
                    return true;
                case 3: // 上
                    vertices[3].x = 0.75f + value;
                    vertices[3].y = 0.75f + value;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>把四个角位值一次性写入顶点（0=下 1=右 2=左 3=上）。</summary>
        public static void ApplyValues(Vector3[] vertices, float[] values)
        {
            if (values == null) return;
            for (int i = 0; i < values.Length && i < 4; i++)
                ApplySite(vertices, i, values[i]);
        }
    }
}
