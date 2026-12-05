#ifndef IMPOSTOR_SNOW_INCLUDED
#define IMPOSTOR_SNOW_INCLUDED

// Shared by the capture shader and Octahedral Impostor/Snow Foliage so a near 3D tree and its baked impostor get the same snow.
// upNormalY is the Y component of the normal-mapped surface normal in a space whose +Y is the tree's up axis.
half ImpostorSnowMask(float upNormalY, half amount, half sharpness)
{
    return saturate((upNormalY - (1.0 - amount)) * sharpness);
}

half3 ImpostorApplySnow(half3 albedo, float upNormalY, half amount, half sharpness, half3 snowColor)
{
    return lerp(albedo, snowColor, ImpostorSnowMask(upNormalY, amount, sharpness));
}

#endif
