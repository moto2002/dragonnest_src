Shader "FMK/PostProcess/XPostProcess"
{
    Properties
    {
        _MainTex ("Base", 2D) = "white" {}
        _BloomThreshold ("Bloom Threshold", Float) = 0.6
        _BloomIntensity ("Bloom Intensity", Float) = 1.5
        _DofIntensity ("DOF Intensity", Float) = 1
        _FocusStart ("Focus Start (world unit)", Float) = 4
        _FocusEnd ("Focus End (world unit)", Float) = 12
        _BlurDir ("Blur Direction", Float) = 1
        _RadialStrength ("Radial Blur Strength", Range(0, 1)) = 0
        _RadialCenter ("Radial Center", Vector) = (0.5, 0.5, 0, 0)
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"

        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        sampler2D _CameraDepthTexture;
        sampler2D _BloomTex;
        sampler2D _DofTex;

        float _BloomThreshold;
        float _BloomIntensity;
        float _DofIntensity;
        float _FocusStart;
        float _FocusEnd;
        float _BlurDir;
        float _RadialStrength;
        float4 _RadialCenter;

        struct v2f
        {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        v2f vert(appdata_img v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = v.texcoord;
            return o;
        }

        fixed4 frag_prefilter(v2f i) : SV_Target
        {
            fixed4 c = tex2D(_MainTex, i.uv);
            float lum = dot(c.rgb, float3(0.2126, 0.7152, 0.0722));
            float weight = saturate((lum - _BloomThreshold) / max(0.001, lum));
            c.rgb *= weight;
            return c;
        }

        fixed4 frag_blur(v2f i) : SV_Target
        {
            float2 dir = float2(_BlurDir, 1.0 - _BlurDir) * _MainTex_TexelSize.xy;

            fixed4 sum = tex2D(_MainTex, i.uv) * 0.227027;
            sum += (tex2D(_MainTex, i.uv + dir * 1.3846) + tex2D(_MainTex, i.uv - dir * 1.3846)) * 0.316216;
            sum += (tex2D(_MainTex, i.uv + dir * 3.2308) + tex2D(_MainTex, i.uv - dir * 3.2308)) * 0.070270;
            return sum;
        }

        fixed4 frag_composite(v2f i) : SV_Target
        {
            fixed4 src = tex2D(_MainTex, i.uv);
            fixed3 bloom = tex2D(_BloomTex, i.uv).rgb * _BloomIntensity;

            float eyeDepth = LinearEyeDepth(tex2D(_CameraDepthTexture, i.uv).r);
            float dofWeight = smoothstep(_FocusStart, _FocusEnd, eyeDepth) * _DofIntensity;
            fixed3 dofColor = tex2D(_DofTex, i.uv).rgb;
            fixed3 color = lerp(src.rgb, dofColor, saturate(dofWeight));

            return fixed4(color + bloom, 1.0);
        }

        // 径向模糊（原版 CameraPostEffect/RadialBlur）：沿屏幕中心向外的方向多点采样
        fixed4 frag_radial(v2f i) : SV_Target
        {
            float2 center = _RadialCenter.xy;
            float2 dir = i.uv - center;
            float strength = saturate(_RadialStrength) * 0.35;

            fixed4 sum = tex2D(_MainTex, i.uv);
            [unroll]
            for (int s = 1; s <= 9; s++)
            {
                float k = 1.0 - strength * (float)s / 9.0;
                sum += tex2D(_MainTex, center + dir * k);
            }
            return sum / 10.0;
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_prefilter
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_blur
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_composite
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_radial
            ENDCG
        }
    }

    Fallback Off
}
