using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.Combat
{
    /// <summary>
    /// 原版 Calculate/Charge 曲线采样器：按 XChargeData 的曲线名读取离线导出的
    /// .ocurve.json，返回 0~1 的归一化进度（末值 = 1）。
    ///
    /// 说明：原版 XChargeData 只给曲线名，没有位移数值；编译期由 SkillLibrary 把曲线末值
    /// 填进 Offset / SideOffset，运行时 "Offset × Sample()" 即回到原版曲线绝对值。
    /// 曲线末值接近 0（纯往复曲线）时改用关键帧最大绝对值归一化。
    /// </summary>
    public sealed class OriginalChargeCurveSampler : IXChargeCurveSampler
    {
        public float Sample(string curveName, float t)
        {
            OCurve curve = OriginalResLoader.LoadCurve(curveName);
            if (curve == null) return Mathf.Clamp01(t);

            float scale = curve.value;
            if (Mathf.Abs(scale) < 0.0001f) scale = curve.MaxAbsValue();
            if (Mathf.Abs(scale) < 0.0001f) return Mathf.Clamp01(t);

            return curve.EvaluateNormalized(t) / scale;
        }

        /// <summary>
        /// 按关键帧峰值归一化（上抛曲线）：曲线原值即离地高度，
        /// Height 在编译期存峰值，故 "Height × SamplePeak" 精确还原原版高度。
        /// </summary>
        public float SamplePeak(string curveName, float t)
        {
            OCurve curve = OriginalResLoader.LoadCurve(curveName);
            if (curve == null) return Mathf.Clamp01(t);

            float scale = curve.MaxAbsValue();
            if (Mathf.Abs(scale) < 0.0001f) return Mathf.Clamp01(t);

            return curve.EvaluateNormalized(t) / scale;
        }

        /// <summary>曲线关键帧峰值（离地上抛幅度）；缺失返回 0。</summary>
        public static float PeakValueOf(string curveName)
        {
            OCurve curve = OriginalResLoader.LoadCurve(curveName);
            return curve != null ? curve.MaxAbsValue() : 0f;
        }

        /// <summary>曲线时长（秒）；缺失返回 0。</summary>
        public static float DurationOf(string curveName)
        {
            OCurve curve = OriginalResLoader.LoadCurve(curveName);
            return curve != null ? curve.duration : 0f;
        }

        /// <summary>曲线末值（原版位移总距离）；缺失返回 0。</summary>
        public static float EndValueOf(string curveName)
        {
            OCurve curve = OriginalResLoader.LoadCurve(curveName);
            return curve != null ? curve.value : 0f;
        }
    }
}
