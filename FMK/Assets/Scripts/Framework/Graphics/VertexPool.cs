using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Graphics
{
    /// <summary>
    /// 拖尾顶点池（对应原版 src/Xft/VertexPool.cs，P10-G5）。
    ///
    /// 用途：把「一条拖尾」的顶点/索引/UV/颜色批量写入一个大数组，
    /// 每帧 LateUpdate 一次性塞进 Mesh（原版 Xft 的批渲染策略，减少 SetVertices 次数）。
    ///
    /// 与 Vector3[] 序列的差异：数组中可能保留未使用的尾部槽位，
    /// Mesh.triangles 含这些槽位对应的退化三角形，原版亦如此（不影响可见结果）。
    /// </summary>
    public sealed class VertexPool
    {
        /// <summary>扩容按 108 对齐（原版 BlockSize）。</summary>
        public const int BlockSize = 108;

        public sealed class VertexSegment
        {
            public int VertStart;
            public int VertCount;
            public int IndexStart;
            public int IndexCount;
            public VertexPool Pool;

            public VertexSegment(int start, int count, int istart, int icount, VertexPool pool)
            {
                VertStart = start;
                VertCount = count;
                IndexStart = istart;
                IndexCount = icount;
                Pool = pool;
            }

            /// <summary>清空本段索引（原版 ClearIndices）。</summary>
            public void ClearIndices()
            {
                for (int i = IndexStart; i < IndexStart + IndexCount; i++)
                    Pool.Indices[i] = 0;
                Pool.IndiceChanged = true;
            }
        }

        public Vector3[] Vertices;
        public int[] Indices;
        public Vector2[] UVs;
        public Color[] Colors;
        public Vector2[] UVs2;

        public bool IndiceChanged;
        public bool ColorChanged;
        public bool UVChanged;
        public bool VertChanged;
        public bool UV2Changed;

        public Mesh Mesh;
        public Material Material;

        protected int VertexTotal;
        protected int VertexUsed;
        protected int IndexTotal;
        protected int IndexUsed;

        public bool FirstUpdate = true;

        protected bool VertCountChanged;

        public float BoundsScheduleTime = 1f;
        public float ElapsedTime;

        protected readonly List<VertexSegment> SegmentList = new List<VertexSegment>();

        public VertexPool(Mesh mesh, Material material)
        {
            VertexTotal = VertexUsed = 0;
            VertCountChanged = false;
            Mesh = mesh;
            Material = material;
            InitArrays();
            IndiceChanged = ColorChanged = UVChanged = UV2Changed = VertChanged = true;
        }

        public void RecalculateBounds()
        {
            if (Mesh != null) Mesh.RecalculateBounds();
        }

        /// <summary>绳索型拖尾（两点宽）取段（原版 GetRopeVertexSeg）。</summary>
        public VertexSegment GetRopeVertexSeg(int maxcount)
        {
            return GetVertices(maxcount * 2, (maxcount - 1) * 6);
        }

        public Material GetMaterial()
        {
            return Material;
        }

        /// <summary>
        /// 从池中划出一段顶点/索引（原版 GetVertices）：空间不足时按 108 对齐扩容。
        /// </summary>
        public VertexSegment GetVertices(int vcount, int icount)
        {
            int vertEnlarge = 0;
            int indexEnlarge = 0;

            if (VertexUsed + vcount >= VertexTotal)
                vertEnlarge = (vcount / BlockSize + 1) * BlockSize;
            if (IndexUsed + icount >= IndexTotal)
                indexEnlarge = (icount / BlockSize + 1) * BlockSize;

            VertexUsed += vcount;
            IndexUsed += icount;

            if (vertEnlarge != 0 || indexEnlarge != 0)
            {
                EnlargeArrays(vertEnlarge, indexEnlarge);
                VertexTotal += vertEnlarge;
                IndexTotal += indexEnlarge;
            }

            return new VertexSegment(VertexUsed - vcount, vcount, IndexUsed - icount, icount, this);
        }

        private void InitDefaultShaderParam(Vector2[] uv2)
        {
            for (int i = 0; i < uv2.Length; i++)
            {
                uv2[i].x = 1f;
                uv2[i].y = 0f;
            }
        }

        protected void InitArrays()
        {
            Vertices = new Vector3[4];
            UVs = new Vector2[4];
            UVs2 = new Vector2[4];
            Colors = new Color[4];
            Indices = new int[6];
            VertexTotal = 4;
            IndexTotal = 6;
            InitDefaultShaderParam(UVs2);
        }

        /// <summary>扩容数组（原版 EnlargeArrays：旧数据拷回，UV2 重置为默认）。</summary>
        public void EnlargeArrays(int count, int icount)
        {
            Vector3[] vertices = Vertices;
            Vertices = new Vector3[Vertices.Length + count];
            vertices.CopyTo(Vertices, 0);

            Vector2[] uvs = UVs;
            UVs = new Vector2[UVs.Length + count];
            uvs.CopyTo(UVs, 0);

            Vector2[] uvs2 = UVs2;
            UVs2 = new Vector2[UVs2.Length + count];
            uvs2.CopyTo(UVs2, 0);
            InitDefaultShaderParam(UVs2);

            Color[] colors = Colors;
            Colors = new Color[Colors.Length + count];
            colors.CopyTo(Colors, 0);

            int[] indices = Indices;
            Indices = new int[Indices.Length + icount];
            indices.CopyTo(Indices, 0);

            VertCountChanged = true;
            IndiceChanged = true;
            ColorChanged = true;
            UVChanged = true;
            VertChanged = true;
            UV2Changed = true;
        }

        /// <summary>每帧末同步数组到 Mesh（原版 LateUpdate）。</summary>
        public void LateUpdate()
        {
            if (Mesh == null) return;

            if (VertCountChanged) Mesh.Clear();

            Mesh.vertices = Vertices;
            if (UVChanged) Mesh.uv = UVs;
            if (UV2Changed) Mesh.uv2 = UVs2;
            if (ColorChanged) Mesh.colors = Colors;
            if (IndiceChanged) Mesh.triangles = Indices;

            ElapsedTime += Time.deltaTime;
            if (ElapsedTime > BoundsScheduleTime || FirstUpdate)
            {
                RecalculateBounds();
                ElapsedTime = 0f;
            }
            if (ElapsedTime > BoundsScheduleTime) FirstUpdate = false;

            VertCountChanged = false;
            IndiceChanged = false;
            ColorChanged = false;
            UVChanged = false;
            UV2Changed = false;
            VertChanged = false;
        }
    }
}
