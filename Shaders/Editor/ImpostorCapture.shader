Shader "Hidden/ImpostorSystem/Capture"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5
        _Translucency ("Translucency", Range(0, 1)) = 0
        _ImpostorBoundsCenter ("Bounds Center (Root Space)", Vector) = (0, 0, 0, 0)
        _BoundsCenter ("Bounds Center (Root Space)", Vector) = (0, 0, 0, 0)
        _ImpostorRadius ("Impostor Radius", Float) = 1
        _ImpostorViewDir ("Capture Direction (Root Space)", Vector) = (0, 1, 0, 0)
        _SphericalNormalBlend ("Spherical Normal Blend", Range(0, 1)) = 0.35
        _CaptureMode ("Capture Mode (0 Albedo, 1 Normal Depth AO, 2 Mask)", Float) = 0
        _SnowAmount ("Snow Amount", Range(0, 1)) = 0
        _SnowColor ("Snow Color", Color) = (0.92, 0.95, 1, 1)
        _SnowSharpness ("Snow Sharpness", Range(1, 16)) = 6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        Pass
        {
            Cull Off
            ZWrite On
            ZTest LEqual
            Blend Off

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"
            #include "../ImpostorOctahedralCommon.cginc"
            #include "../ImpostorSnow.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color;
            half _Cutoff;
            sampler2D _BumpMap;
            float4 _BumpMap_ST;
            half _BumpScale;
            half _Smoothness;
            half _Translucency;
            float4 _ImpostorBoundsCenter;
            float _ImpostorRadius;
            float4 _ImpostorViewDir;
            float _SphericalNormalBlend;
            float _CaptureMode;
            float4x4 _ImpostorRootInvMatrix;
            half _SnowAmount;
            half4 _SnowColor;
            half _SnowSharpness;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float4 worldTangent : TEXCOORD3;
            };

            float3 SafeNormalize(float3 v)
            {
                return v * rsqrt(max(dot(v, v), 1e-12));
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv.xy = TRANSFORM_TEX(v.uv, _MainTex);
                o.uv.zw = TRANSFORM_TEX(v.uv, _BumpMap);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = mul(v.normal, (float3x3)unity_WorldToObject);
                o.worldTangent = float4(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz), v.tangent.w * unity_WorldTransformParams.w);
                return o;
            }

            float3 SurfaceWorldNormal(v2f i, float facing)
            {
                float3 normal = SafeNormalize(i.worldNormal);
                float3 tangent = SafeNormalize(i.worldTangent.xyz);
                float3 bitangent = cross(normal, tangent) * i.worldTangent.w;
                float3 tangentNormal = UnpackNormalWithScale(tex2D(_BumpMap, i.uv.zw), _BumpScale);
                float3 worldNormal = SafeNormalize(tangent * tangentNormal.x + bitangent * tangentNormal.y + normal * tangentNormal.z);
                return worldNormal * (facing > 0.0 ? 1.0 : -1.0);
            }

            float4 frag(v2f i, float facing : VFACE) : SV_Target
            {
                half4 albedo = tex2D(_MainTex, i.uv.xy) * _Color;
                clip(albedo.a - _Cutoff);

                if (_CaptureMode < 0.5)
                {
                    // Snow uses the tree's own up axis; placed trees only rotate around Y, so it matches world up at runtime.
                    if (_SnowAmount > 0.0)
                    {
                        float3 snowNormal = SafeNormalize(mul((float3x3)_ImpostorRootInvMatrix, SurfaceWorldNormal(i, facing)));
                        albedo.rgb = ImpostorApplySnow(albedo.rgb, snowNormal.y, _SnowAmount, _SnowSharpness, _SnowColor.rgb);
                    }
                    return float4(albedo.rgb, 1.0);
                }

                if (_CaptureMode < 1.5)
                {
                    float3 worldNormal = SurfaceWorldNormal(i, facing);

                    float3 rootPos = mul(_ImpostorRootInvMatrix, float4(i.worldPos, 1.0)).xyz;
                    float3 rootNormal = SafeNormalize(mul((float3x3)_ImpostorRootInvMatrix, worldNormal));
                    float3 offset = rootPos - _ImpostorBoundsCenter.xyz;
                    float radius = max(_ImpostorRadius, 1e-4);
                    float3 sphericalNormal = dot(offset, offset) > 1e-12 ? normalize(offset) : rootNormal;
                    rootNormal = SafeNormalize(lerp(rootNormal, sphericalNormal, _SphericalNormalBlend));

                    float3 viewDir = SafeNormalize(_ImpostorViewDir.xyz);
                    // Same convention the impostor shader decodes: [-radius, radius] along the capture direction, positive toward the camera.
                    float depth01 = saturate(0.5 + 0.5 * dot(offset, viewDir) / radius);
                    // Radial canopy occlusion: geometry near the bounds center is enclosed by the rest of the crown.
                    float occlusion = lerp(0.4, 1.0, saturate(length(offset) / radius));
                    return float4(EncodeOctNormal(ImpostorCaptureToFrameNormal(rootNormal, viewDir)), depth01, occlusion);
                }

                return float4(_Smoothness, _Translucency, 0.0, 1.0);
            }
            ENDCG
        }
    }

    Fallback Off
}
