#ifndef IMPOSTOR_OCTAHEDRAL_COMMON_INCLUDED
#define IMPOSTOR_OCTAHEDRAL_COMMON_INCLUDED

#include "UnityShaderVariables.cginc"

// OctahedralImpostorBaker.LutHeight: rows 0..7 = 8-slice, 8..11 = 4-slice, 12..13 = 2-slice, 14 = 1-slice.
#define IMPOSTOR_LUT_ROWS 15.0
#define IMPOSTOR_ZENITH_RELAX_START 0.82
#define IMPOSTOR_ZENITH_RELAX_END 0.95

#define IMPOSTOR_LOWER_ANGLE_MAX_DEG 80.0

// Mirrors ImpostorBakeMath.LowerAngleToMinY.
float ImpostorLowerAngleToMinY(float lowerAngleDeg)
{
    float clamped = clamp(lowerAngleDeg, 0.0, IMPOSTOR_LOWER_ANGLE_MAX_DEG);
    return clamped > 1e-4 ? -sin(radians(clamped)) : 0.0;
}

// Mirrors ImpostorBakeMath.DecodeHemiOct.
float3 DecodeHemiOct(float2 uv, float minY)
{
    float2 oct = uv * 2.0 - 1.0;
    float px = 0.5 * (oct.x + oct.y);
    float pz = 0.5 * (oct.x - oct.y);
    float py = max(0.0, 1.0 - abs(px) - abs(pz));
    float3 d0 = normalize(float3(px, py, pz));

    if (minY >= -1e-6)
        return d0;

    float y = lerp(minY, 1.0, d0.y);
    float scale = sqrt(max(0.0, (1.0 - minY) * (1.0 + y) / max(1.0 + d0.y, 1e-6)));
    return normalize(float3(d0.x * scale, y, d0.z * scale));
}

float3 DecodeHemiOct(float2 uv)
{
    return DecodeHemiOct(uv, 0.0);
}

// Exact inverse of DecodeHemiOct; directions below minY clamp onto the lower cap boundary.
float2 EncodeHemiOct(float3 dir, float minY)
{
    dir = normalize(dir);
    if (minY < -1e-6)
    {
        float y = max(dir.y, minY);
        float y0 = saturate((y - minY) / max(1.0 - minY, 1e-6));
        float2 xz = dir.xz;
        float xzLenSq = dot(xz, xz);
        float r0 = sqrt(max(0.0, 1.0 - y0 * y0));
        float2 xz0 = xzLenSq > 1e-12
            ? xz * (r0 * rsqrt(xzLenSq))
            : (y0 < 0.5 ? float2(0.0, r0) : float2(0.0, 0.0));
        dir = float3(xz0.x, y0, xz0.y);
    }
    else if (dir.y < 0.0)
    {
        float2 xz = dir.xz;
        float xzLenSq = dot(xz, xz);
        dir = xzLenSq > 1e-12 ? float3(xz.x, 0.0, xz.y) : float3(0.0, 0.0, 1.0);
    }

    float2 p = dir.xz / max(abs(dir.x) + dir.y + abs(dir.z), 1e-6);
    return float2(p.x + p.y, p.x - p.y) * 0.5 + 0.5;
}

float2 EncodeHemiOct(float3 dir)
{
    return EncodeHemiOct(dir, 0.0);
}

float2 ImpostorSignNotZero(float2 v)
{
    return float2(v.x >= 0.0 ? 1.0 : -1.0, v.y >= 0.0 ? 1.0 : -1.0);
}

// Full-sphere octahedral unit vector <-> [0,1]^2.
float2 EncodeOctNormal(float3 n)
{
    n /= max(abs(n.x) + abs(n.y) + abs(n.z), 1e-6);
    float2 p = n.z >= 0.0 ? n.xy : (1.0 - abs(n.yx)) * ImpostorSignNotZero(n.xy);
    return p * 0.5 + 0.5;
}

float3 DecodeOctNormal(float2 encoded)
{
    float2 f = encoded * 2.0 - 1.0;
    float3 n = float3(f, 1.0 - abs(f.x) - abs(f.y));
    float t = saturate(-n.z);
    n.xy -= ImpostorSignNotZero(n.xy) * t;
    return normalize(n);
}

// Mirrors ImpostorBakeMath.ComputeCaptureBasis (Quaternion.LookRotation(-frameDir, refUp) axes).
void GetCaptureBasis(float3 frameDir, out float3 right, out float3 up)
{
    float3 camForward = -frameDir;
    float3 refUp = abs(frameDir.y) > 0.999 ? float3(0.0, 0.0, 1.0) : float3(0.0, 1.0, 0.0);
    right = normalize(cross(refUp, camForward));
    up = cross(camForward, right);
}

// Atlas normals are capture-space normals expressed in their frame's capture basis (x = right, y = up,
// z = toward the capture camera). Visible normals then stay in the z >= 0 half of the octahedral map, away from its
// folds, so bilinear filtering, mipmaps and block compression of the encoded values stay continuous.
float3 ImpostorCaptureToFrameNormal(float3 normal, float3 frameDir)
{
    float3 right, up;
    GetCaptureBasis(frameDir, right, up);
    return float3(dot(normal, right), dot(normal, up), dot(normal, frameDir));
}

float3 ImpostorFrameToCaptureNormal(float3 frameNormal, float3 frameDir)
{
    float3 right, up;
    GetCaptureBasis(frameDir, right, up);
    return right * frameNormal.x + up * frameNormal.y + frameDir * frameNormal.z;
}

// Frame cell (x = view % grid, y = view / grid) -> ImpostorBakeMath.GetViewUv / GetViewDirection.
float2 ImpostorCellUV(float2 cell, float gridSize)
{
    return (cell + 0.5) / gridSize;
}

float3 ImpostorFrameDirection(float2 cell, float gridSize, float minY)
{
    return DecodeHemiOct(ImpostorCellUV(cell, gridSize), minY);
}

float3 ImpostorFrameDirection(float2 cell, float gridSize)
{
    return DecodeHemiOct(ImpostorCellUV(cell, gridSize), 0.0);
}

// 3-way blend over the grid cell containing octUV, split into two triangles along frac.x >= frac.y.
void ImpostorGridFrames(float2 octUV, float gridSize, out float2 cell0, out float2 cell1, out float2 cell2, out float3 weights)
{
    float2 g = octUV * gridSize - 0.5;
    float2 baseCell = floor(g);
    float2 f = g - baseCell;
    float maxCell = gridSize - 1.0;
    bool lowerTriangle = f.x >= f.y;

    cell0 = clamp(baseCell, 0.0, maxCell);
    cell1 = clamp(baseCell + (lowerTriangle ? float2(1.0, 0.0) : float2(0.0, 1.0)), 0.0, maxCell);
    cell2 = clamp(baseCell + 1.0, 0.0, maxCell);
    weights = lowerTriangle ? float3(1.0 - f.x, f.x - f.y, f.y) : float3(1.0 - f.y, f.y - f.x, f.x);
}

// 8 -> 0, 4 -> 8, 2 -> 12, 1 -> 14.
float ImpostorLutRowBase(float sliceCount)
{
    return 16.0 - 2.0 * sliceCount;
}

// LUT texel (view, row) = (R: xMin, G: xMax) tile-local and (B: yMin, A: yMax) slice-local UV spans;
// empty slices store xMin >= xMax or yMin >= yMax.
float4 SampleSliceBoundsLUT(sampler2D lut, float gridSize, float2 cell, float row)
{
    float viewCount = gridSize * gridSize;
    float view = cell.x + cell.y * gridSize;
    float2 uv = float2((view + 0.5) / viewCount, (row + 0.5) / IMPOSTOR_LUT_ROWS);
    return tex2Dlod(lut, float4(uv, 0.0, 0.0));
}

bool ImpostorBoundsEmpty(float4 bounds)
{
    return bounds.x >= bounds.y || bounds.z >= bounds.w;
}

float4 ImpostorUnionBounds3(float4 b0, float4 b1, float4 b2)
{
    float4 result = float4(1.0, 0.0, 1.0, 0.0);
    if (!ImpostorBoundsEmpty(b0))
        result = float4(min(result.x, b0.x), max(result.y, b0.y), min(result.z, b0.z), max(result.w, b0.w));
    if (!ImpostorBoundsEmpty(b1))
        result = float4(min(result.x, b1.x), max(result.y, b1.y), min(result.z, b1.z), max(result.w, b1.w));
    if (!ImpostorBoundsEmpty(b2))
        result = float4(min(result.x, b2.x), max(result.y, b2.y), min(result.z, b2.z), max(result.w, b2.w));
    return result;
}

// Near the zenith or nadir the frame rows no longer line up with the billboard rows, so the span widens to the full tile.
// Empty spans start from a zero-width center span so they grow continuously instead of popping.
float4 ImpostorRelaxBoundsTowardZenith(float4 bounds, float localDirY)
{
    float t = smoothstep(IMPOSTOR_ZENITH_RELAX_START, IMPOSTOR_ZENITH_RELAX_END, abs(localDirY));
    float4 span = ImpostorBoundsEmpty(bounds) ? float4(0.5, 0.5, 0.5, 0.5) : bounds;
    return lerp(span, float4(0.0, 1.0, 0.0, 1.0), t);
}

// VRChat client globals (creators.vrchat.com "VRChat Shader Globals"); zero outside the VRChat client.
float _VRChatMirrorMode;
float3 _VRChatMirrorCameraPos;

// Both eyes must pick identical frames, slice counts and billboard orientation.
// USING_STEREO_MATRICES is defined for single-pass, single-pass instanced and multiview stereo, and is the condition
// under which unity_StereoWorldSpaceCameraPos is declared. Multi-pass stereo renders each eye as a separate mono
// view, where only VRChat mirrors (viewed in VR) publish an eye-independent camera position.
float3 GetStereoCenterCameraPosWS()
{
#if defined(USING_STEREO_MATRICES)
    return 0.5 * (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]);
#else
    return _VRChatMirrorMode > 0.5 ? _VRChatMirrorCameraPos : _WorldSpaceCameraPos.xyz;
#endif
}

#endif
