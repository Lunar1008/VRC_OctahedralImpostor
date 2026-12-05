Shader "Octahedral Impostor/8-Slice"
{
    Properties
    {
        [Header(Baked Atlases)]
        [NoScaleOffset] _AlbedoAlphaAtlas ("Albedo (RGB) Alpha (A) Atlas", 2D) = "white" {}
        [NoScaleOffset] _NormalDepthAOAtlas ("Oct Normal (RG) Depth (B) AO (A) Atlas", 2D) = "gray" {}
        [Toggle(_USE_MASK_ATLAS)] _UseMaskAtlas ("Use Mask Atlas", Float) = 0
        [NoScaleOffset] _MaskAtlas ("Mask Atlas (R Smoothness, G Translucency)", 2D) = "white" {}
        [NoScaleOffset] _SliceBoundsLUT ("Slice Bounds LUT", 2D) = "black" {}
        [HideInInspector] _RadialTopology ("방사형 외곽선 사용", Float) = 0
        [HideInInspector] _RadialOutline ("방사형 외곽선", 2D) = "black" {}
        _GridSize ("Grid Size", Float) = 12
        _LowerHemisphereAngle ("Lower Hemisphere Angle (deg)", Range(0, 80)) = 0
        _ImpostorRadius ("Impostor Radius", Float) = 1
        _BoundsCenter ("Bounds Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ImpostorBoundsCenter ("Bake Bounds Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _AlphaCutoff ("Bake Alpha Cutoff", Float) = 0.5
        [HideInInspector] _SphericalNormalBlend ("Bake Spherical Normal Blend", Float) = 0.35
        [HideInInspector] _BoundsPaddingPixels ("Bake Bounds Padding (px)", Float) = -1

        [Header(Surface)]
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Toggle(_ALPHA_TO_COVERAGE)] _AlphaToCoverage ("Alpha To Coverage (MSAA)", Float) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.2
        _Metallic ("Metallic", Range(0, 1)) = 0
        _AOStrength ("AO Strength", Range(0, 1)) = 1
        _ColorVariation ("Chunk Color Variation", Range(0, 1)) = 0.15

        [Header(Translucency)]
        _Translucency ("Translucency", Range(0, 1)) = 0.5
        _TranslucencyColor ("Translucency Color", Color) = (1, 1, 1, 1)
        _TranslucencyPower ("Translucency Power", Range(1, 32)) = 4
        _TranslucencyDistortion ("Translucency Distortion", Range(0, 1)) = 0.3

        [Header(Depth)]
        _ShadowDepthOffset ("Shadow Depth Offset", Range(0, 2)) = 0.6
        [Toggle(_ENABLE_PDO)] _EnablePdo ("Pixel Depth Offset", Float) = 0
        _PdoStrength ("Pixel Depth Offset Strength", Range(0, 2)) = 1

        [Header(Slices)]
        _FixedSliceLevel ("Fixed Slice Level (0 = Screen Size, 1, 2, 4, 8)", Float) = 0
        _SliceMinPx ("Min Slice Height (px)", Float) = 8
        _MaxSlices ("Max Slices (1, 2, 4, 8)", Float) = 8

        [Header(Lighting)]
        [Toggle(_USE_LIGHT_VOLUMES)] _UseLightVolumes ("VRC Light Volumes", Float) = 1

        [Header(Chunk Mode B)]
        [Toggle(_CHUNK_MODE)] _ChunkMode ("Chunk Mode", Float) = 0
        _FadeStartDist ("Near Fade Start (m)", Float) = 0
        _FadeEndDist ("Near Fade End (m)", Float) = 0
        _FarFadeStartDist ("Far Fade Start (m)", Float) = 0
        _FarFadeEndDist ("Far Fade End (m)", Float) = 0

        [Header(Debug)]
        [Enum(Off, 0, Slice Count, 1, Slice Bands, 2, Frame Weights, 3, Mip Level, 4)] _DebugView ("Debug View", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "AlphaTest"
            "RenderType" = "TransparentCutout"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "UnityPBSLighting.cginc"
        #include "AutoLight.cginc"
        #include "Packages/red.sim.lightvolumes/Shaders/LightVolumes.cginc"
        #include "ImpostorOctahedralCommon.cginc"

        sampler2D _AlbedoAlphaAtlas;
        float4 _AlbedoAlphaAtlas_TexelSize;
        sampler2D _NormalDepthAOAtlas;
        sampler2D _MaskAtlas;
        sampler2D _SliceBoundsLUT;
        sampler2D _RadialOutline;
        float _RadialTopology;

        float _GridSize;
        float _LowerHemisphereAngle;
        float _ImpostorRadius;
        float4 _BoundsCenter;

        half4 _Color;
        half _Cutoff;
        half _Smoothness;
        half _Metallic;
        half _AOStrength;
        half _ColorVariation;

        half _Translucency;
        half4 _TranslucencyColor;
        half _TranslucencyPower;
        half _TranslucencyDistortion;

        float _ShadowDepthOffset;
        float _PdoStrength;

        float _FixedSliceLevel;
        float _SliceMinPx;
        float _MaxSlices;

        float _FadeStartDist;
        float _FadeEndDist;
        float _FarFadeStartDist;
        float _FarFadeEndDist;

        float _DebugView;

        // Udon globals (VRCShader.SetGlobal*). Never declared as material properties, or the material value would win.
        float _UdonImpostorOverrideEnabled;
        float _UdonImpostorMaxSlices;
        float _UdonImpostorMinSlicePx;
        float _UdonImpostorShadowOffset;
        float _UdonImpostorSssScale;
        float _UdonImpostorPdoScale;

        float4 _UdonImpostorSunTint;
        float _UdonImpostorEnvOverrideEnabled;
        float _UdonImpostorEnvSssScale;

        #if defined(UNITY_REVERSED_Z) && !defined(SHADER_API_MOBILE)
            #define IMPOSTOR_DEPTH_SEMANTIC SV_DepthLessEqual
            // Conservative depth output requires the position input to be interpolated at the centroid.
            #define IMPOSTOR_DEPTH_WRITING_POSITION(name) noperspective centroid float4 name : SV_POSITION
        #else
            #define IMPOSTOR_DEPTH_SEMANTIC SV_Depth
            #define IMPOSTOR_DEPTH_WRITING_POSITION(name) UNITY_POSITION(name)
        #endif

        // ---------------------------------------------------------------- Udon quality / environment

        bool ImpostorQualityOverride()
        {
            return _UdonImpostorOverrideEnabled > 0.5;
        }

        float ImpostorMaxSlices()
        {
            return ImpostorQualityOverride() ? _UdonImpostorMaxSlices : _MaxSlices;
        }

        float ImpostorMinSlicePx()
        {
            return max(ImpostorQualityOverride() ? _UdonImpostorMinSlicePx : _SliceMinPx, 1.0);
        }

        float ImpostorShadowOffset()
        {
            return max(ImpostorQualityOverride() ? _UdonImpostorShadowOffset : _ShadowDepthOffset, 0.0);
        }

        float ImpostorPdoAmount()
        {
        #if defined(_ENABLE_PDO)
            return max(_PdoStrength * (ImpostorQualityOverride() ? _UdonImpostorPdoScale : 1.0), 0.0);
        #else
            return 0.0;
        #endif
        }

        float ImpostorSssScale()
        {
            float qualitySss = ImpostorQualityOverride() ? _UdonImpostorSssScale : 1.0;
            float envSss = _UdonImpostorEnvOverrideEnabled > 0.5 ? _UdonImpostorEnvSssScale : 1.0;
            return _Translucency * qualitySss * envSss;
        }

        half3 ImpostorSunTint()
        {
            return lerp(half3(1.0, 1.0, 1.0), _UdonImpostorSunTint.rgb, saturate(_UdonImpostorSunTint.a));
        }

        // ---------------------------------------------------------------- Slice selection

        float ImpostorSnapSliceCount(float sliceCount)
        {
            return sliceCount >= 8.0 ? 8.0 : (sliceCount >= 4.0 ? 4.0 : (sliceCount >= 2.0 ? 2.0 : 1.0));
        }

        float ImpostorSliceCap(float meshSlices)
        {
            float cap = min(ImpostorSnapSliceCount(meshSlices), ImpostorSnapSliceCount(ImpostorMaxSlices()));
            return _FixedSliceLevel >= 1.0 ? min(cap, ImpostorSnapSliceCount(_FixedSliceLevel)) : cap;
        }

        // Largest power-of-two slice count whose slices stay at least minSlicePx tall on screen.
        float ImpostorViewSliceCount(float meshSlices, float heightPx)
        {
            float cap = ImpostorSliceCap(meshSlices);
            return _FixedSliceLevel >= 1.0 ? cap : min(cap, ImpostorSnapSliceCount(heightPx / ImpostorMinSlicePx()));
        }

        float ImpostorShadowSliceCount(float meshSlices)
        {
            return min(2.0, ImpostorSliceCap(meshSlices));
        }

        float ImpostorProjectionScaleY()
        {
        #if defined(USING_STEREO_MATRICES)
            return 0.5 * (abs(unity_StereoMatrixP[0]._m11) + abs(unity_StereoMatrixP[1]._m11));
        #else
            return abs(UNITY_MATRIX_P._m11);
        #endif
        }

        // ---------------------------------------------------------------- Tree / capture space

        struct appdata_impostor
        {
            float4 vertex : POSITION;
            float4 texcoord : TEXCOORD0;  // (cornerU, cornerV, sliceIndex, meshSliceCount)
            float4 texcoord1 : TEXCOORD1; // Mode B: (pivotLocal.xyz, uniformScale)
            float4 texcoord2 : TEXCOORD2; // Mode B: (yawRadians, colorVariation01, 0, 0)
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct ImpostorTree
        {
            float3 pivot;
            float scale;
            float sinYaw;
            float cosYaw;
            float colorVariation;
        };

        ImpostorTree ImpostorGetTree(appdata_impostor v)
        {
            ImpostorTree tree;
        #if defined(_CHUNK_MODE)
            tree.pivot = v.texcoord1.xyz;
            tree.scale = max(v.texcoord1.w, 1e-4);
            sincos(v.texcoord2.x, tree.sinYaw, tree.cosYaw);
            tree.colorVariation = v.texcoord2.y;
        #else
            tree.pivot = float3(0.0, 0.0, 0.0);
            tree.scale = 1.0;
            tree.sinYaw = 0.0;
            tree.cosYaw = 1.0;
            tree.colorVariation = 0.5;
        #endif
            return tree;
        }

        // Quaternion.Euler(0, yaw, 0) * v
        float3 ImpostorRotateYaw(float3 v, float sinYaw, float cosYaw)
        {
            return float3(v.x * cosYaw + v.z * sinYaw, v.y, v.z * cosYaw - v.x * sinYaw);
        }

        float3 ImpostorRotateYawInverse(float3 v, float sinYaw, float cosYaw)
        {
            return float3(v.x * cosYaw - v.z * sinYaw, v.y, v.x * sinYaw + v.z * cosYaw);
        }

        // World point (w = 1) or direction (w = 0) -> capture space: baked root space with the origin at _BoundsCenter.
        float3 ImpostorWorldToCapture(ImpostorTree tree, float4 world)
        {
            float3 objectSpace = mul(unity_WorldToObject, world).xyz;
            return ImpostorRotateYawInverse(objectSpace - tree.pivot * world.w, tree.sinYaw, tree.cosYaw) / tree.scale
                - _BoundsCenter.xyz * world.w;
        }

        float3 ImpostorCaptureToObject(ImpostorTree tree, float3 capture)
        {
            return tree.pivot + ImpostorRotateYaw((capture + _BoundsCenter.xyz) * tree.scale, tree.sinYaw, tree.cosYaw);
        }

        float3 ImpostorSafeNormalize(float3 v)
        {
            return v * rsqrt(max(dot(v, v), 1e-12));
        }

        // ---------------------------------------------------------------- Viewers

        struct ImpostorViewer
        {
            float4 orient;    // drives frames, billboard facing and depth shift: position (w = 1) or direction toward the viewer (w = 0)
            float4 rayOrigin; // per-eye origin of the per-pixel rays, same encoding
            bool lightPass;
        };

        ImpostorViewer ImpostorCameraViewer()
        {
            ImpostorViewer viewer;
            if (unity_OrthoParams.w > 0.5)
            {
                viewer.orient = float4(ImpostorSafeNormalize(UNITY_MATRIX_V[2].xyz), 0.0);
                viewer.rayOrigin = viewer.orient;
            }
            else
            {
                viewer.orient = float4(GetStereoCenterCameraPosWS(), 1.0);
                viewer.rayOrigin = float4(_WorldSpaceCameraPos.xyz, 1.0);
            }
            viewer.lightPass = false;
            return viewer;
        }

        float3 ImpostorCameraRayDirWS(float3 positionWS)
        {
            return unity_OrthoParams.w > 0.5
                ? -ImpostorSafeNormalize(UNITY_MATRIX_V[2].xyz)
                : ImpostorSafeNormalize(positionWS - _WorldSpaceCameraPos.xyz);
        }

        // The ShadowCaster pass also renders the camera depth texture used for screen-space shadows; that render must
        // reproduce the camera-facing billboard. Built-in clears unity_LightShadowBias for the camera depth texture, while
        // every directional shadow map sets y = 1 (near-plane pancaking) and spot maps carry their depth / normal bias.
        // A spot light with both biases at zero is only recognisable by its shadow camera sitting on the light.
        bool ImpostorIsLightShadowPass()
        {
        #if defined(SHADOWS_CUBE)
            return true;
        #else
            if (any(unity_LightShadowBias != 0.0))
                return true;
            float3 lightVS = mul(UNITY_MATRIX_V, float4(_WorldSpaceLightPos0.xyz, 1.0)).xyz;
            return _WorldSpaceLightPos0.w > 0.5 && UNITY_MATRIX_P[3][3] < 0.5 && dot(lightVS, lightVS) < 1e-4;
        #endif
        }

        ImpostorViewer ImpostorShadowViewer()
        {
            if (ImpostorIsLightShadowPass())
            {
                ImpostorViewer viewer;
            #if defined(SHADOWS_CUBE)
                viewer.orient = float4(_LightPositionRange.xyz, 1.0);
            #else
                viewer.orient = _WorldSpaceLightPos0.w > 0.5
                    ? float4(_WorldSpaceLightPos0.xyz, 1.0)
                    : float4(ImpostorSafeNormalize(_WorldSpaceLightPos0.xyz), 0.0);
            #endif
                viewer.rayOrigin = viewer.orient;
                viewer.lightPass = true;
                return viewer;
            }
            return ImpostorCameraViewer();
        }

        float3 ImpostorLightShadowRayDirWS(float3 positionWS)
        {
        #if defined(SHADOWS_CUBE)
            return ImpostorSafeNormalize(positionWS - _LightPositionRange.xyz);
        #else
            return _WorldSpaceLightPos0.w > 0.5
                ? ImpostorSafeNormalize(positionWS - _WorldSpaceLightPos0.xyz)
                : -ImpostorSafeNormalize(_WorldSpaceLightPos0.xyz);
        #endif
        }

        // ---------------------------------------------------------------- Billboard construction

        struct ImpostorVertex
        {
            float3 positionOS;
            float3 positionWS;
            float3 frameRay0;
            float3 frameRay1;
            float3 frameRay2;
            float4 frameCells01;
            float4 frameCell2Weights;
            float4 centerRadiusWS;
            float4 axisFadeWS;
            float4 yawColor;
        #if defined(_IMPOSTOR_DEBUG_VIEW)
            float4 debugInfo;
        #endif
        };

        float ImpostorLowerMinY()
        {
            return ImpostorLowerAngleToMinY(_LowerHemisphereAngle);
        }

        // Intersection of the ray through p with the frame plane (through the bounds center, normal = frame direction),
        // in frame tile units. Numerator and denominator are both affine in p, so after perspective-correct
        // interpolation numerator / denominator is the exact per-pixel intersection.
        float3 ImpostorFrameRay(float3 p, float3 rayDir, float2 cell, float grid, float minY, float radius)
        {
            float3 frameDir = ImpostorFrameDirection(cell, grid, minY);
            float3 right, up;
            GetCaptureBasis(frameDir, right, up);
            float denom = dot(rayDir, frameDir);
            float3 hitTimesDenom = p * denom - rayDir * dot(p, frameDir);
            return float3(dot(hitTimesDenom, right), dot(hitTimesDenom, up), denom * 2.0 * radius);
        }

        #include "ImpostorRadial.cginc"

        // depthShift moves the billboard toward the viewer by depthShift * radius while keeping its screen footprint,
        // so per-pixel depth offsets only ever push depth away from the viewer.
        ImpostorVertex ImpostorBuildVertex(appdata_impostor v, ImpostorViewer viewer, float depthShift)
        {
            ImpostorVertex o;
            ImpostorTree tree = ImpostorGetTree(v);
            float grid = max(round(_GridSize), 1.0);
            float minY = ImpostorLowerMinY();
            float radius = max(_ImpostorRadius, 1e-4);

            float3 centerWS = mul(unity_ObjectToWorld, float4(ImpostorCaptureToObject(tree, float3(0.0, 0.0, 0.0)), 1.0)).xyz;
            float objectScale = max(length(unity_ObjectToWorld._m00_m10_m20), max(length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22)));
            float radiusWS = radius * tree.scale * objectScale;

            float3 viewerCapture = ImpostorWorldToCapture(tree, viewer.orient);
            float viewerDistance = length(viewerCapture);
            float3 viewDir = viewerDistance > 1e-6 ? viewerCapture / viewerDistance : float3(0.0, 1.0, 0.0);

            float2 cell0, cell1, cell2;
            float3 weights;
            ImpostorGridFrames(EncodeHemiOct(viewDir, minY), grid, cell0, cell1, cell2, weights);

            float cameraDistance = distance(GetStereoCenterCameraPosWS(), centerWS);
            float nearFade = _FadeEndDist > _FadeStartDist ? saturate((cameraDistance - _FadeStartDist) / (_FadeEndDist - _FadeStartDist)) : 1.0;
            float farFade = _FarFadeEndDist > _FarFadeStartDist ? 1.0 - saturate((cameraDistance - _FarFadeStartDist) / (_FarFadeEndDist - _FarFadeStartDist)) : 1.0;
            float fade = nearFade * farFade;

            float slice = v.texcoord.z;
            float sliceCount;
            if (viewer.lightPass)
            {
                sliceCount = ImpostorShadowSliceCount(v.texcoord.w);
            }
            else
            {
                float heightPx = radiusWS * ImpostorProjectionScaleY() * _ScreenParams.y;
                if (viewer.orient.w > 0.5)
                    heightPx /= max(cameraDistance, 1e-4);
                sliceCount = ImpostorViewSliceCount(v.texcoord.w, heightPx);
            }

            float3 billboardRight, billboardUp;
            GetCaptureBasis(viewDir, billboardRight, billboardUp);
            bool visible = fade > 0.0;
            float2 tileUV;
            // Shared strip meshes have only UV corners; the fan hub and every rim vertex have a fractional coordinate.
            bool fanVertex = any(frac(v.texcoord.xy) != 0.0);
            UNITY_BRANCH if (_RadialTopology > 0.5 && (fanVertex || v.texcoord.w < 1.5))
            {
                if (viewer.lightPass) sliceCount = 1.0;
                tileUV = v.texcoord.w < 1.5 ? v.texcoord.xy :
                    0.5 + 0.5 * ImpostorFanPoint(tree, v.texcoord, sliceCount, grid, minY, cell0, cell1, cell2,
                        radius, viewer, viewerDistance, viewDir, billboardRight, billboardUp, centerWS, depthShift);
            }
            else
            {
                float row = ImpostorLutRowBase(sliceCount) + slice;
                float4 bounds = ImpostorUnionBounds3(
                    SampleSliceBoundsLUT(_SliceBoundsLUT, grid, cell0, row),
                    SampleSliceBoundsLUT(_SliceBoundsLUT, grid, cell1, row),
                    SampleSliceBoundsLUT(_SliceBoundsLUT, grid, cell2, row));
                bounds = ImpostorRelaxBoundsTowardZenith(bounds, viewDir.y);
                visible = visible && slice < sliceCount && !ImpostorBoundsEmpty(bounds);
                tileUV = float2(lerp(bounds.x, bounds.y, v.texcoord.x),
                    (slice + lerp(bounds.z, bounds.w, v.texcoord.y)) / sliceCount);
            }
            // Collapsed slices put all four corners on one point: zero-area triangles are never rasterized.
            float3 planePoint = visible
                ? (billboardRight * (tileUV.x * 2.0 - 1.0) + billboardUp * (tileUV.y * 2.0 - 1.0)) * radius
                : float3(0.0, 0.0, 0.0);

            float shift = depthShift * radius;
            float3 p;
            if (viewer.orient.w > 0.5)
            {
                shift = min(shift, 0.5 * viewerDistance);
                p = viewerCapture + (planePoint - viewerCapture) * ((viewerDistance - shift) / max(viewerDistance, 1e-6));
            }
            else
            {
                p = planePoint + viewDir * shift;
            }

            float3 rayOriginCapture = ImpostorWorldToCapture(tree, viewer.rayOrigin);
            float3 rayDir = viewer.rayOrigin.w > 0.5 ? p - rayOriginCapture : -rayOriginCapture;
            o.frameRay0 = ImpostorFrameRay(p, rayDir, cell0, grid, minY, radius);
            o.frameRay1 = ImpostorFrameRay(p, rayDir, cell1, grid, minY, radius);
            o.frameRay2 = ImpostorFrameRay(p, rayDir, cell2, grid, minY, radius);
            o.frameCells01 = float4(cell0, cell1);
            o.frameCell2Weights = float4(cell2, weights.xy);

            o.positionOS = ImpostorCaptureToObject(tree, p);
            o.positionWS = mul(unity_ObjectToWorld, float4(o.positionOS, 1.0)).xyz;
            // Depth planes dot(capture, viewDir) = offset map to world planes along the inverse transpose of viewDir; under
            // nonuniform scale neither that normal nor its spacing matches the direction to the viewer or the largest scale.
            float3 axisCovectorWS = mul(ImpostorRotateYaw(viewDir, tree.sinYaw, tree.cosYaw), (float3x3)unity_WorldToObject) / tree.scale;
            float worldPerCaptureUnit = rsqrt(max(dot(axisCovectorWS, axisCovectorWS), 1e-12));
            o.centerRadiusWS = float4(centerWS, radius * worldPerCaptureUnit);
            o.axisFadeWS = float4(axisCovectorWS * worldPerCaptureUnit, fade);
            o.yawColor = float4(tree.sinYaw, tree.cosYaw, tree.colorVariation, 0.0);
        #if defined(_IMPOSTOR_DEBUG_VIEW)
            o.debugInfo = float4(v.texcoord.x, v.texcoord.y, slice, sliceCount);
        #endif
            return o;
        }

        // ---------------------------------------------------------------- Fragment helpers

        struct ImpostorFrameUVs
        {
            float2 uv0;
            float2 uv1;
            float2 uv2;
            float2 ddx0;
            float2 ddy0;
            float2 ddx1;
            float2 ddy1;
            float2 ddx2;
            float2 ddy2;
            float3 weights;
            float2 cell0;
            float2 cell1;
            float2 cell2;
            float grid;
            float mipLevel;
        };

        void ImpostorAtlasUV(float3 frameRay, float2 cell, float grid, float maxSafeMip,
            out float2 atlasUV, out float2 ddxUV, out float2 ddyUV, out float clampedMip)
        {
            float denom = frameRay.z >= 0.0 ? max(frameRay.z, 1e-6) : min(frameRay.z, -1e-6);
            float2 rawLocal = frameRay.xy / denom + 0.5;
            ddxUV = ddx(rawLocal) / grid;
            ddyUV = ddy(rawLocal) / grid;

            float2 dxPx = ddxUV * _AlbedoAlphaAtlas_TexelSize.zw;
            float2 dyPx = ddyUV * _AlbedoAlphaAtlas_TexelSize.zw;
            float rhoSq = max(dot(dxPx, dxPx), dot(dyPx, dyPx));
            float rawMip = 0.5 * log2(max(rhoSq, 1e-12));
            clampedMip = clamp(rawMip, 0.0, maxSafeMip);

            if (rawMip > maxSafeMip)
            {
                float gradScale = exp2(maxSafeMip - rawMip);
                ddxUV *= gradScale;
                ddyUV *= gradScale;
            }

            // Scales the border guard band with the active mip level so bilinear/trilinear taps stay inside the tile.
            float2 halfTexel = min(0.5 * exp2(ceil(clampedMip)) * grid * _AlbedoAlphaAtlas_TexelSize.xy, float2(0.49, 0.49));
            float2 local = clamp(rawLocal, halfTexel, 1.0 - halfTexel);
            atlasUV = (cell + local) / grid;
        }

        ImpostorFrameUVs ImpostorGetFrameUVs(float3 ray0, float3 ray1, float3 ray2, float4 cells01, float4 cell2Weights)
        {
            float grid = max(round(_GridSize), 1.0);
            float2 tilePx = _AlbedoAlphaAtlas_TexelSize.zw / grid;
            float maxSafeMip = max(0.0, floor(log2(max(min(tilePx.x, tilePx.y), 1.0))) - 2.0);

            ImpostorFrameUVs frames;
            float mip0, mip1, mip2;
            ImpostorAtlasUV(ray0, cells01.xy, grid, maxSafeMip, frames.uv0, frames.ddx0, frames.ddy0, mip0);
            ImpostorAtlasUV(ray1, cells01.zw, grid, maxSafeMip, frames.uv1, frames.ddx1, frames.ddy1, mip1);
            ImpostorAtlasUV(ray2, cell2Weights.xy, grid, maxSafeMip, frames.uv2, frames.ddx2, frames.ddy2, mip2);
            frames.weights = float3(cell2Weights.zw, 1.0 - cell2Weights.z - cell2Weights.w);
            frames.cell0 = cells01.xy;
            frames.cell1 = cells01.zw;
            frames.cell2 = cell2Weights.xy;
            frames.grid = grid;
            frames.mipLevel = dot(frames.weights, float3(mip0, mip1, mip2));
            return frames;
        }

        // Alpha is the plain 3-way blend; color and every later atlas blend use coverage-weighted frame weights so frames
        // that see empty atlas texels at this pixel do not leak dilation colors or background normals into the result.
        half4 ImpostorSampleAlbedoAlpha(inout ImpostorFrameUVs frames)
        {
            half4 s0 = tex2Dgrad(_AlbedoAlphaAtlas, frames.uv0, frames.ddx0, frames.ddy0);
            half4 s1 = tex2Dgrad(_AlbedoAlphaAtlas, frames.uv1, frames.ddx1, frames.ddy1);
            half4 s2 = tex2Dgrad(_AlbedoAlphaAtlas, frames.uv2, frames.ddx2, frames.ddy2);
            float3 coverage = frames.weights * float3(s0.a, s1.a, s2.a);
            float alpha = coverage.x + coverage.y + coverage.z;
            frames.weights = coverage / max(alpha, 1e-4);
            return half4(s0.rgb * frames.weights.x + s1.rgb * frames.weights.y + s2.rgb * frames.weights.z, alpha);
        }

        struct ImpostorSurfaceData
        {
            float3 normalCapture;
            float depth;     // [-1, 1] * radius along the frame direction, positive toward the viewer
            float occlusion;
        };

        ImpostorSurfaceData ImpostorSampleNormalDepthAO(ImpostorFrameUVs frames)
        {
            float4 s0 = tex2Dgrad(_NormalDepthAOAtlas, frames.uv0, frames.ddx0, frames.ddy0);
            float4 s1 = tex2Dgrad(_NormalDepthAOAtlas, frames.uv1, frames.ddx1, frames.ddy1);
            float4 s2 = tex2Dgrad(_NormalDepthAOAtlas, frames.uv2, frames.ddx2, frames.ddy2);
            float minY = ImpostorLowerMinY();

            ImpostorSurfaceData surface;
            surface.normalCapture = ImpostorSafeNormalize(
                ImpostorFrameToCaptureNormal(DecodeOctNormal(s0.rg), ImpostorFrameDirection(frames.cell0, frames.grid, minY)) * frames.weights.x
                + ImpostorFrameToCaptureNormal(DecodeOctNormal(s1.rg), ImpostorFrameDirection(frames.cell1, frames.grid, minY)) * frames.weights.y
                + ImpostorFrameToCaptureNormal(DecodeOctNormal(s2.rg), ImpostorFrameDirection(frames.cell2, frames.grid, minY)) * frames.weights.z);
            surface.depth = dot(frames.weights, float3(s0.b, s1.b, s2.b)) * 2.0 - 1.0;
            surface.occlusion = dot(frames.weights, float3(s0.a, s1.a, s2.a));
            return surface;
        }

        void ImpostorSampleMask(ImpostorFrameUVs frames, out half smoothness, out half translucencyMask)
        {
        #if defined(_USE_MASK_ATLAS)
            half4 mask = tex2Dgrad(_MaskAtlas, frames.uv0, frames.ddx0, frames.ddy0) * frames.weights.x
                + tex2Dgrad(_MaskAtlas, frames.uv1, frames.ddx1, frames.ddy1) * frames.weights.y
                + tex2Dgrad(_MaskAtlas, frames.uv2, frames.ddx2, frames.ddy2) * frames.weights.z;
            smoothness = _Smoothness * mask.r;
            translucencyMask = mask.g;
        #else
            smoothness = _Smoothness;
            translucencyMask = 1.0;
        #endif
        }

        float3 ImpostorNormalWorld(float3 normalCapture, float4 yawColor)
        {
            return UnityObjectToWorldNormal(ImpostorRotateYaw(normalCapture, yawColor.x, yawColor.y));
        }

        half3 ImpostorAlbedo(half3 atlasAlbedo, float colorVariation01)
        {
            return atlasAlbedo * _Color.rgb * (1.0 + (colorVariation01 * 2.0 - 1.0) * _ColorVariation);
        }

        float ImpostorDitherNoise(float2 pixel)
        {
            return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
        }

        void ImpostorApplyFades(float4 svPosition, float distanceFade)
        {
            float2 pixelCenter = floor(svPosition.xy) + 0.5;
            UNITY_APPLY_DITHER_CROSSFADE(pixelCenter);
            clip(distanceFade - ImpostorDitherNoise(pixelCenter));
        }

        // Point on the per-pixel ray whose distance from the bounds-center plane along the billboard axis is axisOffset.
        float3 ImpostorSurfacePositionWS(float3 positionWS, float3 rayDirWS, float4 centerRadiusWS, float3 axisWS, float axisOffset)
        {
            float rayDotAxis = min(dot(rayDirWS, axisWS), -1e-4);
            float t = dot(centerRadiusWS.xyz + axisWS * axisOffset - positionWS, axisWS) / rayDotAxis;
            return positionWS + rayDirWS * t;
        }

        float ImpostorClipToDeviceDepth(float4 clipPos)
        {
            float depth = clipPos.z / clipPos.w;
        #if !defined(UNITY_REVERSED_Z)
            if (UNITY_NEAR_CLIP_VALUE < 0.0)
                depth = depth * 0.5 + 0.5;
        #endif
            return depth;
        }

        // Never in front of the rasterized depth: keeps SV_DepthLessEqual valid and early depth rejection conservative.
        float ImpostorConservativeDepth(float depth, float rasterDepth)
        {
        #if defined(UNITY_REVERSED_Z)
            return min(depth, rasterDepth);
        #else
            return max(depth, rasterDepth);
        #endif
        }

        half3 ImpostorTranslucency(half3 albedo, float3 normalWS, float3 viewDirWS, float3 lightDirWS, half3 lightColor, half translucencyMask)
        {
            float3 transmitted = ImpostorSafeNormalize(lightDirWS + normalWS * _TranslucencyDistortion);
            float backLight = pow(saturate(dot(viewDirWS, -transmitted)), _TranslucencyPower);
            return albedo * _TranslucencyColor.rgb * lightColor * (backLight * ImpostorSssScale() * translucencyMask);
        }

        float ImpostorPdoDepth(float3 positionWS, float3 rayDirWS, float4 centerRadiusWS, float3 axisWS, float surfaceDepth, float rasterDepth)
        {
            float3 surfaceWS = ImpostorSurfacePositionWS(positionWS, rayDirWS, centerRadiusWS, axisWS, surfaceDepth * centerRadiusWS.w * ImpostorPdoAmount());
            return ImpostorConservativeDepth(ImpostorClipToDeviceDepth(UnityWorldToClipPos(surfaceWS)), rasterDepth);
        }

        // ---------------------------------------------------------------- Forward passes

        struct v2f_impostor
        {
        #if defined(_ENABLE_PDO)
            IMPOSTOR_DEPTH_WRITING_POSITION(pos);
        #else
            UNITY_POSITION(pos);
        #endif
            float3 frameRay0 : TEXCOORD0;
            float3 frameRay1 : TEXCOORD1;
            float3 frameRay2 : TEXCOORD2;
            nointerpolation float4 frameCells01 : TEXCOORD3;
            nointerpolation float4 frameCell2Weights : TEXCOORD4;
            float3 worldPos : TEXCOORD5;
            nointerpolation float4 centerRadiusWS : TEXCOORD6;
            nointerpolation float4 axisFadeWS : TEXCOORD7;
            nointerpolation float4 yawColor : TEXCOORD8;
            UNITY_LIGHTING_COORDS(9, 10)
            UNITY_FOG_COORDS(11)
        #if defined(_IMPOSTOR_DEBUG_VIEW)
            float4 debugInfo : TEXCOORD12;
        #endif
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        v2f_impostor vertForward(appdata_impostor v)
        {
            v2f_impostor o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(v2f_impostor, o);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

            ImpostorVertex iv = ImpostorBuildVertex(v, ImpostorCameraViewer(), ImpostorPdoAmount());
            o.pos = UnityWorldToClipPos(iv.positionWS);
            o.frameRay0 = iv.frameRay0;
            o.frameRay1 = iv.frameRay1;
            o.frameRay2 = iv.frameRay2;
            o.frameCells01 = iv.frameCells01;
            o.frameCell2Weights = iv.frameCell2Weights;
            o.worldPos = iv.positionWS;
            o.centerRadiusWS = iv.centerRadiusWS;
            o.axisFadeWS = iv.axisFadeWS;
            o.yawColor = iv.yawColor;
        #if defined(_IMPOSTOR_DEBUG_VIEW)
            o.debugInfo = iv.debugInfo;
        #endif

            // AutoLight transfer macros read the object-space position from v.vertex.
            v.vertex = float4(iv.positionOS, 1.0);
            UNITY_TRANSFER_LIGHTING(o, float2(0.0, 0.0));
            UNITY_TRANSFER_FOG(o, o.pos);
            return o;
        }

        // ---------------------------------------------------------------- Shadow caster

        struct v2f_impostor_shadow
        {
            IMPOSTOR_DEPTH_WRITING_POSITION(pos);
            float3 frameRay0 : TEXCOORD0;
            float3 frameRay1 : TEXCOORD1;
            float3 frameRay2 : TEXCOORD2;
            nointerpolation float4 frameCells01 : TEXCOORD3;
            nointerpolation float4 frameCell2Weights : TEXCOORD4;
            float3 worldPos : TEXCOORD5;
            nointerpolation float4 centerRadiusWS : TEXCOORD6;
            nointerpolation float4 axisFadeWS : TEXCOORD7;
            nointerpolation float isLightShadow : TEXCOORD8;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        v2f_impostor_shadow vertShadow(appdata_impostor v)
        {
            v2f_impostor_shadow o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(v2f_impostor_shadow, o);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

            ImpostorViewer viewer = ImpostorShadowViewer();
            float depthShift = viewer.lightPass ? ImpostorShadowOffset() : ImpostorPdoAmount();
            ImpostorVertex iv = ImpostorBuildVertex(v, viewer, depthShift);
            o.pos = UnityWorldToClipPos(iv.positionWS);
            if (viewer.lightPass)
                o.pos = UnityApplyLinearShadowBias(o.pos);
            o.isLightShadow = viewer.lightPass ? 1.0 : 0.0;
            o.frameRay0 = iv.frameRay0;
            o.frameRay1 = iv.frameRay1;
            o.frameRay2 = iv.frameRay2;
            o.frameCells01 = iv.frameCells01;
            o.frameCell2Weights = iv.frameCell2Weights;
            o.worldPos = iv.positionWS;
            o.centerRadiusWS = iv.centerRadiusWS;
            o.axisFadeWS = iv.axisFadeWS;
            return o;
        }

        #if defined(SHADOWS_CUBE) && !defined(SHADOWS_CUBE_IN_DEPTH_TEX)
        float4 fragShadow(v2f_impostor_shadow i) : SV_Target
        #else
        float4 fragShadow(v2f_impostor_shadow i, out float outDepth : IMPOSTOR_DEPTH_SEMANTIC) : SV_Target
        #endif
        {
            UNITY_SETUP_INSTANCE_ID(i);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

            ImpostorFrameUVs frames = ImpostorGetFrameUVs(i.frameRay0, i.frameRay1, i.frameRay2, i.frameCells01, i.frameCell2Weights);
            clip(ImpostorSampleAlbedoAlpha(frames).a * _Color.a - _Cutoff);
            ImpostorApplyFades(i.pos, i.axisFadeWS.w);

        #if !defined(SHADOWS_CUBE)
            UNITY_BRANCH
            if (i.isLightShadow < 0.5)
            {
            #if defined(_ENABLE_PDO)
                ImpostorSurfaceData cameraSurface = ImpostorSampleNormalDepthAO(frames);
                outDepth = ImpostorPdoDepth(i.worldPos, ImpostorCameraRayDirWS(i.worldPos), i.centerRadiusWS, i.axisFadeWS.xyz,
                    cameraSurface.depth, i.pos.z);
            #else
                outDepth = i.pos.z;
            #endif
                return 0;
            }
        #endif

            ImpostorSurfaceData surface = ImpostorSampleNormalDepthAO(frames);
            float3 surfaceWS = ImpostorSurfacePositionWS(i.worldPos, ImpostorLightShadowRayDirWS(i.worldPos), i.centerRadiusWS, i.axisFadeWS.xyz,
                surface.depth * i.centerRadiusWS.w * ImpostorShadowOffset());

        #if defined(SHADOWS_CUBE) && !defined(SHADOWS_CUBE_IN_DEPTH_TEX)
            return UnityEncodeCubeShadowDepth((length(surfaceWS - _LightPositionRange.xyz) + unity_LightShadowBias.x) * _LightPositionRange.w);
        #else
            outDepth = ImpostorConservativeDepth(ImpostorClipToDeviceDepth(UnityApplyLinearShadowBias(UnityWorldToClipPos(surfaceWS))), i.pos.z);
            return 0;
        #endif
        }
        ENDCG

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }
            Cull Off
            ZWrite On
            ZTest LEqual
            AlphaToMask [_AlphaToCoverage]

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertForward
            #pragma fragment fragForwardBase
            #pragma multi_compile_fwdbase nolightmap nodynlightmap nodirlightmap novertexlight
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options lodfade
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local _CHUNK_MODE
            #pragma shader_feature_local _USE_MASK_ATLAS
            #pragma shader_feature_local _ENABLE_PDO
            #pragma shader_feature_local _USE_LIGHT_VOLUMES
            #pragma shader_feature_local _ALPHA_TO_COVERAGE
            #pragma shader_feature_local _IMPOSTOR_DEBUG_VIEW

            half3 ImpostorIndirectDiffuse(float3 positionWS, float3 normalWS)
            {
            #if defined(_USE_LIGHT_VOLUMES)
                float3 L0, L1r, L1g, L1b;
                LightVolumeSH(positionWS, L0, L1r, L1g, L1b);
                return max(0.0, LightVolumeEvaluate(normalWS, L0, L1r, L1g, L1b));
            #else
                return max(0.0, ShadeSH9(float4(normalWS, 1.0)));
            #endif
            }

            #if defined(_IMPOSTOR_DEBUG_VIEW)
            half3 ImpostorSliceBandColor(float slice)
            {
                int idx = clamp((int)round(slice), 0, 7);
                if (idx == 0) return half3(0.95, 0.20, 0.20);
                if (idx == 1) return half3(1.00, 0.55, 0.10);
                if (idx == 2) return half3(0.95, 0.90, 0.15);
                if (idx == 3) return half3(0.20, 0.85, 0.25);
                if (idx == 4) return half3(0.10, 0.85, 0.90);
                if (idx == 5) return half3(0.20, 0.45, 1.00);
                if (idx == 6) return half3(0.65, 0.25, 0.95);
                return half3(1.00, 0.25, 0.70);
            }

            half3 ImpostorMipHeatmap(float mipLevel)
            {
                float m = clamp(mipLevel, 0.0, 5.0);
                if (m < 1.0) return lerp(half3(0.0, 0.2, 1.0), half3(0.0, 0.9, 1.0), m);
                if (m < 2.0) return lerp(half3(0.0, 0.9, 1.0), half3(0.1, 0.9, 0.2), m - 1.0);
                if (m < 3.0) return lerp(half3(0.1, 0.9, 0.2), half3(1.0, 0.95, 0.1), m - 2.0);
                if (m < 4.0) return lerp(half3(1.0, 0.95, 0.1), half3(1.0, 0.45, 0.0), m - 3.0);
                return lerp(half3(1.0, 0.45, 0.0), half3(1.0, 0.05, 0.05), m - 4.0);
            }

            half3 ImpostorDebugColor(float mode, half3 albedo, ImpostorFrameUVs frames, float4 debugInfo)
            {
                half lum = dot(albedo, half3(0.299, 0.587, 0.114));
                if (mode < 1.5)
                {
                    float sc = debugInfo.w;
                    half3 tint = sc >= 7.5 ? half3(0.0, 0.9, 1.0)
                        : (sc >= 3.5 ? half3(0.1, 0.9, 0.2)
                        : (sc >= 1.5 ? half3(1.0, 0.9, 0.1) : half3(1.0, 0.15, 0.85)));
                    return tint * (0.4 + 0.6 * lum);
                }
                if (mode < 2.5)
                {
                    half3 band = ImpostorSliceBandColor(debugInfo.z) * (0.45 + 0.55 * lum);
                    float2 edgeDist = min(debugInfo.xy, 1.0 - debugInfo.xy);
                    float border = 1.0 - smoothstep(0.02, 0.05, min(edgeDist.x, edgeDist.y));
                    return lerp(band, half3(1.0, 1.0, 1.0), border * 0.85);
                }
                if (mode < 3.5)
                {
                    return half3(frames.weights);
                }
                return ImpostorMipHeatmap(frames.mipLevel);
            }
            #endif

            half4 fragForwardBase(v2f_impostor i
            #if defined(_ENABLE_PDO)
                , out float outDepth : IMPOSTOR_DEPTH_SEMANTIC
            #endif
                ) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                ImpostorFrameUVs frames = ImpostorGetFrameUVs(i.frameRay0, i.frameRay1, i.frameRay2, i.frameCells01, i.frameCell2Weights);
                half4 albedoAlpha = ImpostorSampleAlbedoAlpha(frames);
                float rawAlpha = albedoAlpha.a * _Color.a;
            #if defined(_ALPHA_TO_COVERAGE)
                half outAlpha = saturate((rawAlpha - _Cutoff) / max(fwidth(rawAlpha), 1e-4) + 0.5);
                clip(outAlpha - 1e-3);
            #else
                clip(rawAlpha - _Cutoff);
                half outAlpha = 1.0;
            #endif
                ImpostorApplyFades(i.pos, i.axisFadeWS.w);

            #if defined(_IMPOSTOR_DEBUG_VIEW)
                if (_DebugView > 0.5)
                {
                    half3 debugCol = ImpostorDebugColor(_DebugView, albedoAlpha.rgb, frames, i.debugInfo);
                #if defined(_ENABLE_PDO)
                    ImpostorSurfaceData debugSurface = ImpostorSampleNormalDepthAO(frames);
                    outDepth = ImpostorPdoDepth(i.worldPos, ImpostorCameraRayDirWS(i.worldPos), i.centerRadiusWS, i.axisFadeWS.xyz, debugSurface.depth, i.pos.z);
                #endif
                    return half4(debugCol, outAlpha);
                }
            #endif

                ImpostorSurfaceData surface = ImpostorSampleNormalDepthAO(frames);
                float3 normalWS = ImpostorNormalWorld(surface.normalCapture, i.yawColor);
                float3 rayDirWS = ImpostorCameraRayDirWS(i.worldPos);
                float3 viewDirWS = -rayDirWS;
                float surfaceOffset = surface.depth * i.centerRadiusWS.w;
                float3 surfaceWS = ImpostorSurfacePositionWS(i.worldPos, rayDirWS, i.centerRadiusWS, i.axisFadeWS.xyz, surfaceOffset);
                float3 shadowPosWS = ImpostorSurfacePositionWS(i.worldPos, rayDirWS, i.centerRadiusWS, i.axisFadeWS.xyz, surfaceOffset * ImpostorShadowOffset());

                UNITY_LIGHT_ATTENUATION(atten, i, shadowPosWS);

                half3 albedo = ImpostorAlbedo(albedoAlpha.rgb, i.yawColor.z);
                half smoothness, translucencyMask;
                ImpostorSampleMask(frames, smoothness, translucencyMask);
                half occlusion = lerp(1.0, surface.occlusion, _AOStrength);

                half3 specColor;
                half oneMinusReflectivity;
                half3 diffColor = DiffuseAndSpecularFromMetallic(albedo, _Metallic, specColor, oneMinusReflectivity);

                UnityLight light;
                light.color = _LightColor0.rgb * ImpostorSunTint() * atten;
                light.dir = _WorldSpaceLightPos0.xyz;
                light.ndotl = saturate(dot(normalWS, light.dir));

                UnityIndirect gi;
                gi.diffuse = ImpostorIndirectDiffuse(surfaceWS, normalWS) * occlusion;
                Unity_GlossyEnvironmentData glossIn = UnityGlossyEnvironmentSetup(smoothness, viewDirWS, normalWS, specColor);
                gi.specular = Unity_GlossyEnvironment(UNITY_PASS_TEXCUBE(unity_SpecCube0), unity_SpecCube0_HDR, glossIn) * occlusion;

                half4 color = UNITY_BRDF_PBS(diffColor, specColor, oneMinusReflectivity, smoothness, normalWS, viewDirWS, light, gi);
                color.rgb += ImpostorTranslucency(albedo, normalWS, viewDirWS, light.dir, light.color, translucencyMask);
                UNITY_APPLY_FOG(i.fogCoord, color);
                color.a = outAlpha;

            #if defined(_ENABLE_PDO)
                outDepth = ImpostorPdoDepth(i.worldPos, rayDirWS, i.centerRadiusWS, i.axisFadeWS.xyz, surface.depth, i.pos.z);
            #endif
                return color;
            }
            ENDCG
        }

        Pass
        {
            Name "FORWARD_DELTA"
            Tags { "LightMode" = "ForwardAdd" }
            Blend One One
            Cull Off
            ZWrite Off
            ZTest LEqual
            AlphaToMask [_AlphaToCoverage]

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertForward
            #pragma fragment fragForwardAdd
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options lodfade
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local _CHUNK_MODE
            #pragma shader_feature_local _USE_MASK_ATLAS
            #pragma shader_feature_local _ENABLE_PDO
            #pragma shader_feature_local _ALPHA_TO_COVERAGE
            #pragma shader_feature_local _IMPOSTOR_DEBUG_VIEW

            half4 fragForwardAdd(v2f_impostor i
            #if defined(_ENABLE_PDO)
                , out float outDepth : IMPOSTOR_DEPTH_SEMANTIC
            #endif
                ) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                ImpostorFrameUVs frames = ImpostorGetFrameUVs(i.frameRay0, i.frameRay1, i.frameRay2, i.frameCells01, i.frameCell2Weights);
                half4 albedoAlpha = ImpostorSampleAlbedoAlpha(frames);
                float rawAlpha = albedoAlpha.a * _Color.a;
            #if defined(_ALPHA_TO_COVERAGE)
                half outAlpha = saturate((rawAlpha - _Cutoff) / max(fwidth(rawAlpha), 1e-4) + 0.5);
                clip(outAlpha - 1e-3);
            #else
                clip(rawAlpha - _Cutoff);
                half outAlpha = 0.0;
            #endif
                ImpostorApplyFades(i.pos, i.axisFadeWS.w);

            #if defined(_IMPOSTOR_DEBUG_VIEW)
                if (_DebugView > 0.5)
                {
                #if defined(_ENABLE_PDO)
                    outDepth = i.pos.z;
                #endif
                    return half4(0.0, 0.0, 0.0, outAlpha);
                }
            #endif

                ImpostorSurfaceData surface = ImpostorSampleNormalDepthAO(frames);
                float3 normalWS = ImpostorNormalWorld(surface.normalCapture, i.yawColor);
                float3 rayDirWS = ImpostorCameraRayDirWS(i.worldPos);
                float3 viewDirWS = -rayDirWS;
                float3 shadowPosWS = ImpostorSurfacePositionWS(i.worldPos, rayDirWS, i.centerRadiusWS, i.axisFadeWS.xyz,
                    surface.depth * i.centerRadiusWS.w * ImpostorShadowOffset());

                UNITY_LIGHT_ATTENUATION(atten, i, shadowPosWS);

                half3 albedo = ImpostorAlbedo(albedoAlpha.rgb, i.yawColor.z);
                half smoothness, translucencyMask;
                ImpostorSampleMask(frames, smoothness, translucencyMask);

                half3 specColor;
                half oneMinusReflectivity;
                half3 diffColor = DiffuseAndSpecularFromMetallic(albedo, _Metallic, specColor, oneMinusReflectivity);

                UnityLight light;
                light.color = _LightColor0.rgb * atten;
                light.dir = ImpostorSafeNormalize(UnityWorldSpaceLightDir(shadowPosWS));
                light.ndotl = saturate(dot(normalWS, light.dir));

                UnityIndirect gi;
                gi.diffuse = 0.0;
                gi.specular = 0.0;

                half4 color = UNITY_BRDF_PBS(diffColor, specColor, oneMinusReflectivity, smoothness, normalWS, viewDirWS, light, gi);
                color.rgb += ImpostorTranslucency(albedo, normalWS, viewDirWS, light.dir, light.color, translucencyMask);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, color, half4(0.0, 0.0, 0.0, 0.0));
                color.a = outAlpha;

            #if defined(_ENABLE_PDO)
                // The base pass wrote this depth; nudging toward the viewer absorbs rounding differences between the
                // two compiled passes so ZTest LEqual still accepts every base-pass pixel.
                float pdoDepth = ImpostorPdoDepth(i.worldPos, rayDirWS, i.centerRadiusWS, i.axisFadeWS.xyz, surface.depth, i.pos.z);
            #if defined(UNITY_REVERSED_Z)
                outDepth = min(pdoDepth * (1.0 + 1e-5), i.pos.z);
            #else
                outDepth = max(pdoDepth * (1.0 - 1e-5), i.pos.z);
            #endif
            #endif
                return color;
            }
            ENDCG
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma instancing_options lodfade
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local _CHUNK_MODE
            #pragma shader_feature_local _ENABLE_PDO
            ENDCG
        }
    }

    Fallback Off

    CustomEditor "ImpostorSystem.Editor.OctahedralImpostor8SliceShaderGUI"
}
