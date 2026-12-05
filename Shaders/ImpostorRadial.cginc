// All radii are fractions of the ray to the square boundary. The rays include all four
// corners at every level, so expanding both endpoints of a sector cannot cut off a corner.
float2 FanSquare(float2 ray)
{
    return ray / max(abs(ray.x), abs(ray.y));
}

float3 FanClipAxis(ImpostorTree tree, float3 axis)
{
    float3 os = ImpostorRotateYaw(axis, tree.sinYaw, tree.cosYaw) * tree.scale;
    return mul(UNITY_MATRIX_VP, float4(mul((float3x3)unity_ObjectToWorld, os), 0.0)).xyw;
}

struct FanBillboard
{
    float3 center, right, up;
};

float FanSector(float viewU, float row, float2 normal, float2 a, float2 b, float3 X, float3 Y,
    float3 W, FanBillboard board, float2 overshoot, float pad, float border)
{
    float3 data = tex2Dlod(_RadialOutline, float4(viewU, (row + 0.5) / 140.0, 0, 0)).rgb;
    // If the filtered support reaches a clamped tile edge, rays outside that edge can
    // still see its alpha. Include that extrapolation, not just the in-tile support.
    float2 extension = step(data.gb * 2.0, pad + border) * overshoot;
    float support = data.r * 2.0 + dot(abs(normal), pad + extension);
    float3 plane = normal.x * X + normal.y * Y - support * W;
    float offset = dot(plane, board.center);
    float2 slopes = float2(dot(plane, board.right), dot(plane, board.up));
    float slope = min(dot(slopes, a), dot(slopes, b));
    return offset + slope <= 0.0 ? 1.0 : saturate(-offset / max(slope, 1e-20));
}

struct FanWedges
{
    float2 prev, rim, next, leftNormal, rightNormal, rows;
};

float4 FanExtrema(float3 plane, FanBillboard board, FanWedges w)
{
    float2 slope = float2(dot(plane, board.right), dot(plane, board.up));
    return dot(plane, board.center) + float4(0.0, dot(slope, w.prev), dot(slope, w.rim), dot(slope, w.next));
}

float FanMax(float4 e) { return max(max(e.x, e.y), max(e.z, e.w)); }

float FanFrame(ImpostorTree tree, float2 cell, float grid, float minY, float radius,
    float3 frameCenter, FanBillboard board, FanWedges w)
{
    float3 right, up;
    GetCaptureBasis(ImpostorFrameDirection(cell, grid, minY), right, up);
    float3 U = FanClipAxis(tree, right * radius), V = FanClipAxis(tree, up * radius);
    // Inverse homography: a screen point s sees frame coordinates (X.s, Y.s) / W.s.
    float3 X = cross(V, frameCenter), Y = cross(frameCenter, U), W = cross(U, V);
    float signW = dot(W, board.center) < 0.0 ? -1.0 : 1.0;
    X *= signW; Y *= signW; W *= signW;
    float4 denom = FanExtrema(W, board, w);
    if (-FanMax(-denom) <= 0.0)
        return 1.0;

    float2 extent = float2(FanMax(abs(FanExtrema(X, board, w) / denom)), FanMax(abs(FanExtrema(Y, board, w) / denom)));
    // Bound a one-pixel difference of the rational UV over these two complete sectors.
    float2 ndcPx = 2.0 / _ScreenParams.xy;
    float maxInverseW = FanMax(FanExtrema(float3(0, 0, 1), board, w) / denom);
    if (maxInverseW <= 0.0) return 1.0;
    float minScreenW = rcp(maxInverseW) - dot(abs(W.xy), ndcPx);
    if (minScreenW <= 0.0) return 1.0;
    float dx = length(abs(float2(X.x, Y.x)) + extent * abs(W.x)) * ndcPx.x;
    float dy = length(abs(float2(X.y, Y.y)) + extent * abs(W.y)) * ndcPx.y;
    float tile = _AlbedoAlphaAtlas_TexelSize.z / grid;
    float lod = ceil(log2(max(1.0, max(dx, dy) / minScreenW * tile * 0.5)));
    float texel = exp2(min(lod, max(0.0, floor(log2(tile)) - 2.0))) * 2.0 / tile;
    // A nontransparent source texel can influence a whole compressed block and its bilinear taps.
    #if defined(SHADER_API_MOBILE)
        float pad = 7.0 * texel; // ASTC 6x6
    #else
        float pad = 5.0 * texel; // BC7 4x4
    #endif
    if (pad >= 2.0) return 1.0;
    float bank = max(0.0, ceil(log2(pad * 8.0)));
    w.rows += 28.0 * bank;
    float2 overshoot = max(0.0, extent - (1.0 - 0.5 * texel));
    float u = (cell.x + cell.y * grid + 0.5) / (grid * grid);
    return max(FanSector(u, w.rows.x, w.leftNormal, w.prev, w.rim, X, Y, W, board, overshoot, pad, 0.5 * texel),
               FanSector(u, w.rows.y, w.rightNormal, w.rim, w.next, X, Y, W, board, overshoot, pad, 0.5 * texel));
}

float2 ImpostorFanPoint(ImpostorTree tree, float4 uv, float level, float grid, float minY,
    float2 c0, float2 c1, float2 c2, float radius, ImpostorViewer viewer, float distanceToViewer,
    float3 facing, float3 right, float3 up, float3 centerWS, float depthShift)
{
    if (level < 1.5)
    {
        // Move the hub to a corner; only two of the indexed triangles retain area.
        float q = uv.z < 0.0 ? 0.0 : fmod(1.0 + floor(uv.z * 2.0 / uv.w), 4.0);
        return float2(q == 1.0 || q == 2.0 ? -1.0 : 1.0, q >= 2.0 ? -1.0 : 1.0);
    }
    if (uv.z < 0.0) return 0.0;
    float count = level * 2.0;
    float index = floor(uv.z * level / uv.w);
    float stepAngle = 2.0 * UNITY_PI / count;
    float angle = UNITY_PI * 0.25 + index * stepAngle;
    float2 ray;
    sincos(angle, ray.y, ray.x);
    FanWedges w;
    w.rim = FanSquare(ray);
    if (_Cutoff <= 0.0) return w.rim;
    float2 adjacent;
    sincos(angle - stepAngle, adjacent.y, adjacent.x);
    w.prev = FanSquare(adjacent);
    sincos(angle + stepAngle, adjacent.y, adjacent.x);
    w.next = FanSquare(adjacent);
    sincos(angle - 0.5 * stepAngle, w.leftNormal.y, w.leftNormal.x);
    sincos(angle + 0.5 * stepAngle, w.rightNormal.y, w.rightNormal.x);
    w.rows = 32.0 - 2.0 * count + float2(fmod(index + count - 1.0, count), index);

    float shift = depthShift * radius;
    float scale = 1.0;
    if (viewer.orient.w > 0.5)
    {
        shift = min(shift, 0.5 * distanceToViewer);
        scale -= shift / max(distanceToViewer, 1e-6);
    }
    float3 frameCenter = UnityWorldToClipPos(centerWS).xyw;
    FanBillboard board;
    board.center = frameCenter + FanClipAxis(tree, facing * shift);
    board.right = FanClipAxis(tree, right * (radius * scale));
    board.up = FanClipAxis(tree, up * (radius * scale));
    float r0 = FanFrame(tree, c0, grid, minY, radius, frameCenter, board, w);
    float r1 = FanFrame(tree, c1, grid, minY, radius, frameCenter, board, w);
    float r2 = FanFrame(tree, c2, grid, minY, radius, frameCenter, board, w);
    return w.rim * max(r0, max(r1, r2));
}
