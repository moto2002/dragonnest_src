using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace NewFramework.Core
{
    /// <summary>
    /// 通用数学 / 几何 / 工具集合。原版 XUtliPoolLib.XCommon（604 行）。
    ///
    /// 分类：
    ///   Hash              → 内部转调 HashUtil（原版 XHash / XHashLower / XHash(StringBuilder)）
    ///   比较 / 夹紧       → IsEqual / IsLess / IsGreater / IsEqualLess / IsEqualGreater / Range / Clamp
    ///   随机              → RandomInt / RandomFloat / RandomPercentage / GetToken / New_id / UniqueToken
    ///   时间              → FrameStep / TicksToSeconds / SecondsToTicks / SecondsToString
    ///   几何 / 角度       → AngleNormalize / AngleWithSign / FloatToAngle / AngleToFloat / Horizontal / Clockwise / IsRectCycleCross / IsInRect
    ///   向量 / 旋转       → HorizontalRotateVector2 / HorizontalRotateVector3 / VectorToQuaternion / FloatToQuaternion / RotateToGround
    ///   线 / 圆相交       → IsLineSegmentCross / Intersection / CrossProduct
    ///   插值 / 阻尼       → ProcessValueDamp / ProcessValueEvenPace / GetSmoothFactor / GetFloatingValue / IsInteger
    ///   StringBuilder 池  → shareSB / GetSharedStringBuilder / StringCombine / AppendString / CleanStringCombine
    ///   位运算合并       → CombineAdd / CombineSetHigh / CombineGetHigh / CombineSetLow / CombineGetLow
    ///   Unity 辅助       → FindChildRecursively / EnableParticle / EnableParticleRenderer
    /// </summary>
    public sealed class XCommon : Singleton<XCommon>
    {
        // —— 字段 ——
        public readonly float FrameStep = 0.0333333351f;
        private const float _eps = 0.0001f;
        private readonly System.Random _random = new System.Random(DateTime.Now.Millisecond);
        private int _newId;

        /// <summary>线程不安全的 StringBuilder 复用池（原版同一个；多线程访问请自己 new）。</summary>
        public StringBuilder shareSB = new StringBuilder();

        // —— 临时列表（Unity EnableParticle 辅助，避免每帧 new）——
        public static readonly List<ParticleSystem> tmpParticle = new List<ParticleSystem>();

        // —— 常量 ——

        public static float XEps => _eps;

        // —— ID / Token ——

        public int New_id => ++_newId;
        public long UniqueToken => DateTime.Now.Ticks + New_id;

        // ============================================================
        //  Hash（内部转调 HashUtil，跟原版 XHash / _idx=5 对齐）
        // ============================================================

        [Obsolete("Use HashUtil.Hash instead. Kept for original-project API parity.")]
        public uint XHash(string str) => HashUtil.Hash(str);

        [Obsolete("Use HashUtil.HashLower instead.")]
        public uint XHashLower(string str) => HashUtil.HashLower(str);

        [Obsolete("Use HashUtil.Hash(StringBuilder) instead.")]
        public uint XHash(StringBuilder str) => HashUtil.Hash(str);

        // ============================================================
        //  比较 / 夹紧
        // ============================================================

        public bool IsEqual(float a, float b) => a == b;
        public bool IsLess(float a, float b) => a < b;
        public bool IsGreater(float a, float b) => a > b;
        public bool IsEqualLess(float a, float b) => a <= b;
        public bool IsEqualGreater(float a, float b) => a >= b;

        public int Range(int value, int min, int max)
        {
            value = Math.Max(value, min);
            return Math.Min(value, max);
        }

        public double Clamp(double value, double min, double max)
            => Math.Min(Math.Max(min, value), max);

        // ============================================================
        //  随机
        // ============================================================

        public uint GetToken() => (uint)DateTime.Now.Millisecond;

        public float RandomPercentage() => (float)_random.NextDouble();

        public float RandomPercentage(float min)
        {
            if (IsEqualGreater(min, 1f)) return 1f;
            float r = (float)_random.NextDouble();
            if (IsGreater(r, min)) return r;
            return r / min * (1f - min) + min;
        }

        public float RandomFloat(float max) => RandomPercentage() * max;
        public float RandomFloat(float min, float max) => min + RandomFloat(max - min);
        public int RandomInt(int min, int max) => _random.Next(min, max);
        public int RandomInt(int max) => _random.Next(max);
        public int RandomInt() => _random.Next();

        // ============================================================
        //  时间
        // ============================================================

        public float TicksToSeconds(long tick)
        {
            long t = tick / 10000L;
            return (float)t / 1000f;
        }

        public long SecondsToTicks(float time)
        {
            long t = (long)(time * 1000f);
            return t * 10000L;
        }

        public string SecondsToString(int time)
        {
            int min = time / 60;
            int sec = time % 60;
            return $"{min:D2}:{sec}";
        }

        // ============================================================
        //  插值 / 阻尼 / 因子
        // ============================================================

        public void ProcessValueDamp(ref float value, float target, ref float factor, float deltaT)
        {
            if (IsEqual(value, target))
            {
                value = target;
                factor = 0f;
                return;
            }
            value += (target - value) * Mathf.Min(1f, deltaT * factor);
        }

        public void ProcessValueEvenPace(ref float value, float target, float speed, float deltaT)
        {
            float delta = target - value;
            float nextTarget = target - (delta - speed * deltaT);
            if (IsGreater((target - nextTarget) * delta, 0f))
            {
                value = nextTarget;
                return;
            }
            value = target;
        }

        public bool IsInteger(float n)
            => Mathf.Abs(n - (float)(int)n) < _eps || Mathf.Abs(n - (float)(int)n) > 1f - _eps;

        public float GetFloatingValue(float value, float floating)
        {
            if (IsEqualLess(floating, 0f) || IsEqualGreater(floating, 1f))
                return value;
            float ratio = IsLess(RandomPercentage(), 0.5f) ? (1f - floating) : (1f + floating);
            return value * ratio;
        }

        public float GetSmoothFactor(float distance, float timespan, float nearenough)
        {
            float result = 0f;
            distance = Mathf.Abs(distance);
            if (distance > XEps)
            {
                float smoothDelta = Time.smoothDeltaTime;
                float f = nearenough / distance;
                float num = timespan / smoothDelta;
                if (num > 1f)
                {
                    float num2 = Mathf.Pow(f, 1f / num);
                    result = (1f - num2) / smoothDelta;
                }
                else
                {
                    result = float.PositiveInfinity;
                }
            }
            return result;
        }

        public float GetJumpForce(float airTime, float g) => 0f;

        // ============================================================
        //  圆 / 矩形 相交
        // ============================================================

        public bool IsRectCycleCross(float rectw, float recth, Vector3 c, float r)
        {
            Vector3 v = new Vector3(Mathf.Max(Mathf.Abs(c.x) - rectw, 0f), 0f, Mathf.Max(Mathf.Abs(c.z) - recth, 0f));
            return v.sqrMagnitude < r * r;
        }

        public bool Intersection(Vector2 begin, Vector2 end, Vector2 center, float radius, out float t)
        {
            t = 0f;
            float r2 = radius * radius;
            Vector2 from = center - begin;
            float fm = from.sqrMagnitude;
            if (fm < r2) return true;
            Vector2 to = end - begin;
            if (to.sqrMagnitude > 0f)
            {
                float cos = Mathf.Sqrt(fm) * Mathf.Cos(Vector2.Angle(from, to));
                if (cos >= 0f)
                {
                    float b2 = fm - cos * cos;
                    if (b2 < r2)
                    {
                        float f = r2 - b2;
                        t = cos - Mathf.Sqrt(f);
                        return true;
                    }
                }
            }
            return false;
        }

        private float CrossProduct(float x1, float z1, float x2, float z2) => x1 * z2 - x2 * z1;

        public bool IsLineSegmentCross(Vector3 p1, Vector3 p2, Vector3 q1, Vector3 q2)
        {
            if (Mathf.Min(p1.x, p2.x) <= Mathf.Max(q1.x, q2.x) &&
                Mathf.Min(q1.x, q2.x) <= Mathf.Max(p1.x, p2.x) &&
                Mathf.Min(p1.z, p2.z) <= Mathf.Max(q1.z, q2.z) &&
                Mathf.Min(q1.z, q2.z) <= Mathf.Max(p1.z, p2.z))
            {
                float num = CrossProduct(p1.x - q1.x, p1.z - q1.z, q2.x - q1.x, q2.z - q1.z);
                float num2 = CrossProduct(p2.x - q1.x, p2.z - q1.z, q2.x - q1.x, q2.z - q1.z);
                float num3 = CrossProduct(q1.x - p1.x, q1.z - p1.z, p2.x - p1.x, p2.z - p1.z);
                float num4 = CrossProduct(q2.x - p1.x, q2.z - p1.z, p2.x - p1.x, p2.z - p1.z);
                return num * num2 <= 0f && num3 * num4 <= 0f;
            }
            return false;
        }

        // ============================================================
        //  方向 / 角度
        // ============================================================

        public Vector3 Horizontal(Vector3 v)
        {
            v.y = 0f;
            return v.normalized;
        }

        public void Horizontal(ref Vector3 v)
        {
            v.y = 0f;
            v.Normalize();
        }

        public float AngleNormalize(float basic, float degree)
        {
            Vector3 from = FloatToAngle(basic);
            Vector3 to = FloatToAngle(degree);
            float num = Vector3.Angle(from, to);
            if (!Clockwise(from, to)) return basic - num;
            return basic + num;
        }

        public Vector2 HorizontalRotateVector2(Vector2 v, float degree, bool normalized = true)
        {
            degree = -degree;
            float rad = degree * Mathf.Deg2Rad;
            float sin = Mathf.Sin(rad);
            float cos = Mathf.Cos(rad);
            float x = v.x * cos - v.y * sin;
            float y = v.x * sin + v.y * cos;
            v.x = x; v.y = y;
            return normalized ? v.normalized : v;
        }

        public Vector3 HorizontalRotateVector3(Vector3 v, float degree, bool normalized = true)
        {
            degree = -degree;
            float rad = degree * Mathf.Deg2Rad;
            float sin = Mathf.Sin(rad);
            float cos = Mathf.Cos(rad);
            float x = v.x * cos - v.z * sin;
            float z = v.x * sin + v.z * cos;
            v.x = x; v.z = z;
            return normalized ? v.normalized : v;
        }

        public float AngleToFloat(Vector3 dir)
        {
            float num = Vector3.Angle(Vector3.forward, dir);
            if (!Clockwise(Vector3.forward, dir)) return -num;
            return num;
        }

        public float AngleWithSign(Vector3 from, Vector3 to)
        {
            float num = Vector3.Angle(from, to);
            if (!Clockwise(from, to)) return -num;
            return num;
        }

        public Vector3 FloatToAngle(float angle)
            => Quaternion.Euler(0f, angle, 0f) * Vector3.forward;

        public Quaternion VectorToQuaternion(Vector3 v)
            => FloatToQuaternion(AngleWithSign(Vector3.forward, v));

        public Quaternion FloatToQuaternion(float angle)
            => Quaternion.Euler(0f, angle, 0f);

        public Quaternion RotateToGround(Vector3 pos, Vector3 forward)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Ray(pos + Vector3.up, Vector3.down), out hit, 5f, 513))
            {
                Vector3 normal = hit.normal;
                Vector3 fwd = forward;
                Vector3.OrthoNormalize(ref normal, ref fwd);
                return Quaternion.LookRotation(fwd, normal);
            }
            return Quaternion.identity;
        }

        public bool Clockwise(Vector3 fiduciary, Vector3 relativity)
        {
            float num = fiduciary.z * relativity.x - fiduciary.x * relativity.z;
            return num > 0f;
        }

        public bool Clockwise(Vector2 fiduciary, Vector2 relativity)
        {
            float num = fiduciary.y * relativity.x - fiduciary.x * relativity.y;
            return num > 0f;
        }

        public bool IsInRect(Vector3 point, Rect rect, Vector3 center, Quaternion rotation)
        {
            float angle = -(rotation.eulerAngles.y % 360f) / 180f * Mathf.PI;
            Quaternion inv = Quaternion.identity;
            inv.w = Mathf.Cos(angle / 2f);
            inv.x = 0f;
            inv.y = Mathf.Sin(angle / 2f);
            inv.z = 0f;
            point = inv * (point - center);
            return point.x > rect.xMin && point.x < rect.xMax && point.z > rect.yMin && point.z < rect.yMax;
        }

        // ============================================================
        //  StringBuilder 池
        // ============================================================

        public StringBuilder GetSharedStringBuilder() => shareSB;

        public void CleanStringCombine() => shareSB.Length = 0;

        public XCommon AppendString(string s) { shareSB.Append(s); return this; }
        public XCommon AppendString(string s0, string s1) { shareSB.Append(s0).Append(s1); return this; }
        public XCommon AppendString(string s0, string s1, string s2) { shareSB.Append(s0).Append(s1).Append(s2); return this; }

        public string StringCombine(string s0, string s1)
        {
            shareSB.Length = 0; shareSB.Append(s0).Append(s1);
            return shareSB.ToString();
        }

        public string StringCombine(string s0, string s1, string s2)
        {
            shareSB.Length = 0; shareSB.Append(s0).Append(s1).Append(s2);
            return shareSB.ToString();
        }

        public string StringCombine(string s0, string s1, string s2, string s3)
        {
            shareSB.Length = 0; shareSB.Append(s0).Append(s1).Append(s2).Append(s3);
            return shareSB.ToString();
        }

        // ============================================================
        //  位运算合并（原版把高低 16bit 塞进一个 uint）
        // ============================================================

        public uint CombineAdd(uint value, int high, int low)
        {
            int h = (int)((value >> 16) + (uint)high);
            int l = (int)((value & 65535u) + (uint)low);
            return (uint)(h << 16 | l);
        }

        public void CombineSetHigh(ref uint value, uint high)
            => value = (high << 16 | (value & 65535u));

        public ushort CombineGetHigh(uint value) => (ushort)(value >> 16);

        public void CombineSetLow(ref uint value, uint low)
            => value = (value & 4294901760u | (low & 65535u));

        public ushort CombineGetLow(uint value) => (ushort)(value & 65535u);

        // ============================================================
        //  Unity 辅助
        // ============================================================

        public Transform FindChildRecursively(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = FindChildRecursively(t.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        public void EnableParticleRenderer(GameObject go, bool enable)
        {
            var animator = go.GetComponentInChildren<Animator>();
            if (animator != null) animator.enabled = enable;
            EnableParticle(go, enable);
        }

        public void EnableParticle(GameObject go, bool enable)
        {
            go.GetComponentsInChildren(tmpParticle);
            int i = 0, count = tmpParticle.Count;
            while (i < count)
            {
                if (enable) tmpParticle[i].Play();
                else tmpParticle[i].Stop();
                i++;
            }
            tmpParticle.Clear();
        }
    }
}
