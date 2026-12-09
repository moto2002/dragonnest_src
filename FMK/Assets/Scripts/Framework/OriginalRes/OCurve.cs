using System;
using UnityEngine;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// 原版技能曲线（Curve/…，源资源是 Unity 4.7 的 AnimationCurve MonoBehaviour）。
    ///
    /// 由 tools/export_original_curves.py 导出为
    /// StreamingAssets/OriginalRes/curves/&lt;name&gt;.ocurve.json：
    ///   keys 为扁平数组，每 4 个一组 time/value/inSlope/outSlope（原版关键帧）。
    /// 技能脚本 XChargeData 只给曲线名，前冲位移的真实数值就来自这里。
    /// </summary>
    [Serializable]
    public sealed class OCurve
    {
        public string name;

        /// <summary>曲线时长（秒），即最后一个关键帧的时间。</summary>
        public float duration;

        /// <summary>曲线末值（原版位移总距离，单位与世界坐标一致）。</summary>
        public float value;

        /// <summary>扁平关键帧：time / value / inSlope / outSlope。</summary>
        public float[] keys;

        public int KeyCount => keys != null ? keys.Length / 4 : 0;

        /// <summary>按时间采样（三次 Hermite 插值，切线取原版 in/outSlope）。</summary>
        public float Evaluate(float time)
        {
            int count = this.KeyCount;
            if (count <= 0) return 0f;
            if (count == 1) return keys[1];
            if (time <= keys[0]) return keys[1];
            if (time >= keys[(count - 1) * 4]) return keys[(count - 1) * 4 + 1];

            int lo = 0;
            int hi = count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (keys[mid * 4] <= time) lo = mid;
                else hi = mid;
            }

            int i0 = lo * 4;
            int i1 = hi * 4;
            float t0 = keys[i0], v0 = keys[i0 + 1], out0 = keys[i0 + 3];
            float t1 = keys[i1], v1 = keys[i1 + 1], in1 = keys[i1 + 2];
            float span = t1 - t0;
            if (span <= 0.00001f) return v1;

            float u = (time - t0) / span;
            float u2 = u * u;
            float u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * v0
                 + (u3 - 2f * u2 + u) * span * out0
                 + (-2f * u3 + 3f * u2) * v1
                 + (u3 - u2) * span * in1;
        }

        /// <summary>按归一化进度（0~1）采样。</summary>
        public float EvaluateNormalized(float t)
        {
            return this.Evaluate(Mathf.Clamp01(t) * this.duration);
        }

        /// <summary>关键帧里的最大绝对值（末值接近 0 时作为归一化基准）。</summary>
        public float MaxAbsValue()
        {
            int count = this.KeyCount;
            float max = 0f;
            for (int i = 0; i < count; i++)
            {
                float v = Mathf.Abs(keys[i * 4 + 1]);
                if (v > max) max = v;
            }
            return max;
        }
    }
}
