using UnityEngine;
using UnityEngine.Rendering;
using NewFramework.Core;

namespace NewFramework.Graphics
{
    /// <summary>
    /// 轻量后处理（P9-5.4）：Bloom + 远景 DOF，内置管线 OnRenderImage 实现，不依赖额外包。
    ///
    /// 挂载后自动注册到 <see cref="XQualityService"/>，由画质档位统一开关；
    /// 低档（Fast）直接 Blit，不产生额外 RT 开销。
    /// </summary>
    [RequireComponent(typeof(UnityEngine.Camera))]
    public sealed class XPostProcessEffect : MonoBehaviour
    {
        public const string ShaderName = "FMK/PostProcess/XPostProcess";

        public bool BloomEnabled { get; private set; } = true;

        public bool DofEnabled { get; private set; }

        /// <summary>Shader 是否加载成功（缺失时降级为直通 Blit，不崩溃）。</summary>
        public bool HasShader => _material != null;

        [Header("Bloom")]
        [Range(0f, 4f)] public float BloomIntensity = 1.5f;
        [Range(0f, 2f)] public float BloomThreshold = 0.6f;

        [Header("DOF")]
        [Range(0f, 2f)] public float DofIntensity = 1f;
        public float FocusStart = 4f;
        public float FocusEnd = 12f;

        private UnityEngine.Camera _camera;
        private Material _material;
        private DepthTextureMode _previousDepthMode;

        // 径向模糊（原版 CameraPostEffect/RadialBlur）：按窗口时长衰减
        private float _radialRemaining;
        private float _radialDuration;
        private float _radialStrength;

        /// <summary>径向模糊是否正在生效。</summary>
        public bool RadialActive => _radialRemaining > 0f && _radialStrength > 0.001f;

        /// <summary>播放径向模糊：strength 0~1，duration 秒（原版 At~End 窗口）。</summary>
        public void PlayRadialBlur(float strength, float duration)
        {
            _radialStrength = Mathf.Clamp01(strength);
            _radialDuration = Mathf.Max(0.05f, duration);
            _radialRemaining = _radialDuration;
        }

        private void Update()
        {
            if (_radialRemaining <= 0f) return;
            _radialRemaining = Mathf.Max(0f, _radialRemaining - Time.unscaledDeltaTime);
            if (_radialRemaining <= 0f) _radialStrength = 0f;
        }

        private void Awake()
        {
            _camera = GetComponent<UnityEngine.Camera>();

            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                XDebug.singleton.AddErrorLog("[XPostProcess] 找不到 Shader: " + ShaderName + "，后处理降级关闭");
                _material = null;
                return;
            }

            _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        }

        private void OnEnable()
        {
            if (_camera != null)
            {
                _previousDepthMode = _camera.depthTextureMode;
                _camera.depthTextureMode |= DepthTextureMode.Depth;
                _camera.allowDynamicResolution = true;
            }

            XQualityService.Instance.RegisterPostProcess(this);
        }

        private void OnDisable()
        {
            XQualityService.Instance.UnregisterPostProcess(this);

            if (_camera != null) _camera.depthTextureMode = _previousDepthMode;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }

        /// <summary>由画质服务调用：切换 Bloom / DOF。</summary>
        public void SetEffects(bool bloom, bool dof)
        {
            BloomEnabled = bloom;
            DofEnabled = dof;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            bool radial = this.RadialActive;
            if (_material == null || (!BloomEnabled && !DofEnabled && !radial))
            {
                UnityEngine.Graphics.Blit(source, destination);
                return;
            }

            // 径向模糊作为后处理链的输入：先模糊，再做 Bloom/DOF 与合成
            RenderTexture radialRt = null;
            RenderTexture input = source;
            if (radial)
            {
                radialRt = RenderTexture.GetTemporary(source.width, source.height, 0, source.format);
                // 首尾快速淡入淡出，避免强度跳变
                float k = Mathf.Clamp01(_radialRemaining / _radialDuration);
                float fade = Mathf.Clamp01(Mathf.Min((1f - k) * 8f, k * 4f));
                _material.SetFloat("_RadialStrength", _radialStrength * fade);
                _material.SetVector("_RadialCenter", new Vector4(0.5f, 0.5f, 0f, 0f));
                UnityEngine.Graphics.Blit(source, radialRt, _material, 3);
                input = radialRt;
            }

            int width = Mathf.Max(1, source.width / 2);
            int height = Mathf.Max(1, source.height / 2);

            RenderTexture bloom = null;
            if (BloomEnabled)
            {
                bloom = RenderTexture.GetTemporary(width, height, 0, source.format);
                RenderTexture bloomTemp = RenderTexture.GetTemporary(width, height, 0, source.format);

                UnityEngine.Graphics.Blit(input, bloom, _material, 0); // 亮度预筛

                _material.SetFloat("_BlurDir", 1f);
                UnityEngine.Graphics.Blit(bloom, bloomTemp, _material, 1); // 横向模糊
                _material.SetFloat("_BlurDir", 0f);
                UnityEngine.Graphics.Blit(bloomTemp, bloom, _material, 1); // 纵向模糊

                RenderTexture.ReleaseTemporary(bloomTemp);
            }

            RenderTexture dof = null;
            if (DofEnabled)
            {
                dof = RenderTexture.GetTemporary(width, height, 0, source.format);
                RenderTexture dofTemp = RenderTexture.GetTemporary(width, height, 0, source.format);

                _material.SetFloat("_BlurDir", 1f);
                UnityEngine.Graphics.Blit(input, dofTemp, _material, 1);
                _material.SetFloat("_BlurDir", 0f);
                UnityEngine.Graphics.Blit(dofTemp, dof, _material, 1);

                RenderTexture.ReleaseTemporary(dofTemp);
            }

            _material.SetTexture("_BloomTex", bloom != null ? (Texture)bloom : Texture2D.blackTexture);
            _material.SetTexture("_DofTex", dof != null ? (Texture)dof : Texture2D.blackTexture);
            _material.SetFloat("_BloomIntensity", BloomEnabled ? BloomIntensity : 0f);
            _material.SetFloat("_BloomThreshold", BloomThreshold);
            _material.SetFloat("_DofIntensity", DofEnabled ? DofIntensity : 0f);
            _material.SetFloat("_FocusStart", FocusStart);
            _material.SetFloat("_FocusEnd", FocusEnd);

            if (BloomEnabled || DofEnabled) UnityEngine.Graphics.Blit(input, destination, _material, 2);
            else UnityEngine.Graphics.Blit(input, destination);

            if (radialRt != null) RenderTexture.ReleaseTemporary(radialRt);
            if (bloom != null) RenderTexture.ReleaseTemporary(bloom);
            if (dof != null) RenderTexture.ReleaseTemporary(dof);
        }
    }
}
