using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>命中形状（水平面判定即可覆盖本框架的副本战斗）。</summary>
    public enum XHitShape
    {
        /// <summary>圆形：以 Origin 为圆心、Radius 为半径。</summary>
        Circle = 0,

        /// <summary>扇形：以 Origin 为顶点、Forward 为中线、AngleDegrees 为张角。</summary>
        Sector = 1,

        /// <summary>胶囊：从 Origin 沿 Forward 延伸 Length 的线段，加 Radius 粗度。</summary>
        Capsule = 2,

        /// <summary>矩形（P9-4.10）：从 Origin 沿 Forward 延伸 Length，半宽为 Radius。</summary>
        Rect = 3,
    }

    /// <summary>
    /// 一次命中查询的参数（值类型，避免每次技能判定产生 GC）。
    /// Radius 会叠加目标实体的受击半径；Forward 长度无关，内部会归一化。
    /// </summary>
    public struct XHitQuery
    {
        public XHitShape Shape;
        public Vector3 Origin;
        public Vector3 Forward;

        /// <summary>查询半径（米）。</summary>
        public float Radius;

        /// <summary>扇形张角（度），仅 Sector 使用。</summary>
        public float AngleDegrees;

        /// <summary>胶囊长度（米），仅 Capsule 使用。</summary>
        public float Length;

        public static XHitQuery Circle(Vector3 origin, float radius)
        {
            return new XHitQuery
            {
                Shape = XHitShape.Circle,
                Origin = origin,
                Forward = Vector3.forward,
                Radius = radius,
            };
        }

        public static XHitQuery Sector(Vector3 origin, Vector3 forward, float radius, float angleDegrees)
        {
            return new XHitQuery
            {
                Shape = XHitShape.Sector,
                Origin = origin,
                Forward = forward,
                Radius = radius,
                AngleDegrees = angleDegrees,
            };
        }

        public static XHitQuery Capsule(Vector3 origin, Vector3 forward, float radius, float length)
        {
            return new XHitQuery
            {
                Shape = XHitShape.Capsule,
                Origin = origin,
                Forward = forward,
                Radius = radius,
                Length = length,
            };
        }

        /// <summary>矩形：halfWidth 为半宽，length 为前向长度。</summary>
        public static XHitQuery Rect(Vector3 origin, Vector3 forward, float halfWidth, float length)
        {
            return new XHitQuery
            {
                Shape = XHitShape.Rect,
                Origin = origin,
                Forward = forward,
                Radius = halfWidth,
                Length = length,
            };
        }
    }

    /// <summary>
    /// 空间命中判定（P9-4.5）：技能判定阶段按形状筛选存活目标。
    ///
    /// 约定：
    ///   - 只做水平几何判定，不做物理射线/碰撞体查询，副本与测试都可确定化；
    ///   - 死亡目标永不命中；相同 Team 的过滤交给 XCombatSystem（本类只做几何）；
    ///   - Overlap 会先清空结果列表，调用方可用同一个 buffer 反复复用。
    /// </summary>
    public static class XHitDetector
    {
        private const float Epsilon = 1e-5f;

        /// <summary>目标是否落在查询范围内。</summary>
        public static bool Contains(in XHitQuery query, XCombatEntity target)
        {
            if (target == null || target.IsDead) return false;
            // 原版 Not_Selected（潜地/隐身窗口）：不可选中目标任何形状都不命中
            if (target.Untargetable) return false;

            Vector3 forward = query.Forward.sqrMagnitude > Epsilon
                ? query.Forward.normalized
                : Vector3.forward;

            Vector3 offset = target.Position - query.Origin;
            float reach = Mathf.Max(0f, query.Radius) + Mathf.Max(0f, target.Radius);
            float reachSqr = reach * reach;

            switch (query.Shape)
            {
                case XHitShape.Circle:
                    return offset.sqrMagnitude <= reachSqr;

                case XHitShape.Sector:
                    if (offset.sqrMagnitude > reachSqr) return false;
                    if (offset.sqrMagnitude <= Epsilon) return true;

                    float halfAngle = Mathf.Clamp(query.AngleDegrees, 0f, 360f) * 0.5f;
                    return Vector3.Angle(forward, offset) <= halfAngle;

                case XHitShape.Capsule:
                    Vector3 start = query.Origin;
                    Vector3 segment = forward * Mathf.Max(0f, query.Length);
                    float lengthSqr = segment.sqrMagnitude;

                    float t = lengthSqr > Epsilon
                        ? Mathf.Clamp01(Vector3.Dot(target.Position - start, segment) / lengthSqr)
                        : 0f;
                    Vector3 closest = start + segment * t;
                    return (target.Position - closest).sqrMagnitude <= reachSqr;

                case XHitShape.Rect:
                    float forwardDist = Vector3.Dot(offset, forward);
                    if (forwardDist < -reach) return false;
                    if (forwardDist > Mathf.Max(0f, query.Length) + reach) return false;

                    Vector3 right = Vector3.Cross(Vector3.up, forward);
                    if (right.sqrMagnitude <= Epsilon) right = Vector3.right;
                    right.Normalize();

                    return Mathf.Abs(Vector3.Dot(offset, right)) <= reach;

                default:
                    return false;
            }
        }

        /// <summary>把命中目标写入 results（先清空）。返回命中数量。</summary>
        public static int Overlap(in XHitQuery query, IReadOnlyList<XCombatEntity> targets, List<XCombatEntity> results)
        {
            if (results == null) return 0;

            results.Clear();
            if (targets == null) return 0;

            for (int i = 0; i < targets.Count; i++)
            {
                if (Contains(query, targets[i])) results.Add(targets[i]);
            }
            return results.Count;
        }
    }
}
