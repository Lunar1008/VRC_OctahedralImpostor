Shader "Octahedral Impostor/Snow Foliage"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo (RGB) Alpha (A)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "black" {}
        _GlossMapScale ("Smoothness Scale", Range(0, 1)) = 1
        _OcclusionMap ("Occlusion (G)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        _SnowAmount ("Snow Amount", Range(0, 1)) = 0
        _SnowColor ("Snow Color", Color) = (0.92, 0.95, 1, 1)
        _SnowSharpness ("Snow Sharpness", Range(1, 16)) = 6
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard alphatest:_Cutoff addshadow dithercrossfade
        #pragma target 3.0
        #pragma multi_compile_instancing

        #include "ImpostorSnow.cginc"

        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _MetallicGlossMap;
        sampler2D _OcclusionMap;
        half4 _Color;
        half _BumpScale;
        half _GlossMapScale;
        half _OcclusionStrength;
        half _SnowAmount;
        half4 _SnowColor;
        half _SnowSharpness;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldNormal;
            INTERNAL_DATA
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half4 albedo = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            float3 worldNormal = normalize(WorldNormalVector(IN, o.Normal));
            o.Albedo = ImpostorApplySnow(albedo.rgb, worldNormal.y, _SnowAmount, _SnowSharpness, _SnowColor.rgb);

            half4 metallicGloss = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Metallic = metallicGloss.r;
            o.Smoothness = metallicGloss.a * _GlossMapScale;
            o.Occlusion = lerp(1.0, tex2D(_OcclusionMap, IN.uv_MainTex).g, _OcclusionStrength);
            o.Alpha = albedo.a;
        }
        ENDCG
    }

    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}
