using System;

namespace NewFramework.Platform
{
    /// <summary>
    /// 三维向量轻量结构，用于 IXFmod / IXFmodBus 的 3D 空间定位。
    /// 独立定义以避免对 UnityEngine.Vector3 的硬依赖。
    /// </summary>
    public struct Vector3 : IEquatable<Vector3>
    {
        public float x;
        public float y;
        public float z;

        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static readonly Vector3 Zero = new Vector3(0f, 0f, 0f);

        public bool Equals(Vector3 other)
        {
            return x == other.x && y == other.y && z == other.z;
        }

        public override bool Equals(object? obj)
        {
            return obj is Vector3 v && Equals(v);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int h = x.GetHashCode();
                h = (h * 397) ^ y.GetHashCode();
                h = (h * 397) ^ z.GetHashCode();
                return h;
            }
        }

        public override string ToString() => $"({x:F2}, {y:F2}, {z:F2})";

        public static bool operator ==(Vector3 a, Vector3 b) => a.Equals(b);
        public static bool operator !=(Vector3 a, Vector3 b) => !a.Equals(b);
    }
}
