using UnityEngine;
using UnityEngine.Rendering;
using NewFramework.Core;

namespace NewFramework.Graphics
{
    /// <summary>
    /// 画质服务（P9-5.4）：三档 EffectsQuality，统一控制 Unity 质量等级、阴影距离、
    /// 动态分辨率缩放与后处理（Bloom / DOF）。
    ///
    /// 档位约定：
    ///   Fast（低）  ：QualityLevel=Low，后处理全关，渲染缩放 0.75
    ///   Normal（中）：QualityLevel=Medium，仅 Bloom，渲染缩放 0.9
    ///   High（高）  ：QualityLevel=High，Bloom + DOF，渲染缩放 1.0
    ///
    /// 后处理实例由 <see cref="XPostProcessEffect"/> 在挂载时自动注册，场景切相机无需手动绑定。
    /// </summary>
    public sealed class XQualityService
    {
        public static XQualityService Instance { get; } = new XQualityService();

        private XPostProcessEffect _postProcess;

        private XQualityService()
        {
        }

        /// <summary>当前特效档位。</summary>
        public EffectsQuality Current { get; private set; } = EffectsQuality.Normal;

        /// <summary>当前请求的动态分辨率缩放。</summary>
        public float RenderScale { get; private set; } = 0.9f;

        /// <summary>当前 Unity QualitySettings 等级索引。</summary>
        public int CurrentQualityIndex => QualitySettings.GetQualityLevel();

        /// <summary>当前注册的后处理实例（可为空）。</summary>
        public XPostProcessEffect PostProcess => _postProcess;

        public void RegisterPostProcess(XPostProcessEffect effect)
        {
            _postProcess = effect;
            ApplyPostProcess();
        }

        public void UnregisterPostProcess(XPostProcessEffect effect)
        {
            if (_postProcess == effect) _postProcess = null;
        }

        /// <summary>
        /// 兼容 IEntrance.SetQualityLevel(int)：0=低(Fast)、1=中(Normal)、2=高(High)，越界按最近档。
        /// </summary>
        public void SetQualityLevel(int level)
        {
            EffectsQuality quality;
            if (level <= 0) quality = EffectsQuality.Fast;
            else if (level == 1) quality = EffectsQuality.Normal;
            else quality = EffectsQuality.High;
            SetQuality(quality);
        }

        public void SetQuality(EffectsQuality quality)
        {
            Current = quality;

            switch (quality)
            {
                case EffectsQuality.Fast:
                    ApplyUnityQuality("Low", 1, 20f);
                    RenderScale = 0.75f;
                    break;

                case EffectsQuality.Normal:
                    ApplyUnityQuality("Medium", 2, 35f);
                    RenderScale = 0.9f;
                    break;

                default:
                    ApplyUnityQuality("High", 3, 60f);
                    RenderScale = 1f;
                    break;
            }

            ApplyPostProcess();
            ScalableBufferManager.ResizeBuffers(RenderScale, RenderScale);
            LogState();
        }

        // ============================================================
        //  内部
        // ============================================================

        private void ApplyUnityQuality(string levelName, int fallbackIndex, float shadowDistance)
        {
            int index = FindQualityIndex(levelName);
            if (index < 0) index = Mathf.Clamp(fallbackIndex, 0, QualitySettings.names.Length - 1);

            QualitySettings.SetQualityLevel(index, true);
            QualitySettings.shadowDistance = shadowDistance;
        }

        private void ApplyPostProcess()
        {
            if (_postProcess == null) return;

            bool bloom = Current != EffectsQuality.Fast;
            bool dof = Current == EffectsQuality.High;
            _postProcess.SetEffects(bloom, dof);
        }

        private static int FindQualityIndex(string levelName)
        {
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], levelName, System.StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        private void LogState()
        {
            string qName = QualitySettings.names.Length > CurrentQualityIndex
                ? QualitySettings.names[CurrentQualityIndex]
                : "?";
            bool bloom = _postProcess != null && _postProcess.BloomEnabled;
            bool dof = _postProcess != null && _postProcess.DofEnabled;

            XDebug.singleton.AddLog("[XQualityService] 画质=", Current.ToString(),
                " QualityLevel=", qName, "(", CurrentQualityIndex.ToString(), ")",
                " shadows=", QualitySettings.shadows.ToString(),
                " shadowDistance=", QualitySettings.shadowDistance.ToString("0"),
                " renderScale=", RenderScale.ToString("0.00"),
                " post=", bloom ? (dof ? "Bloom+DOF" : "Bloom") : "Off");
        }
    }
}
