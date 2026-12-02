using UnityEngine;

namespace ImpostorSystem.Editor
{
    public static class ImpostorMaterialContract
    {
        public static bool IsValid(Material material)
        {
            return material != null && material.shader != null &&
                   material.shader.name == OctahedralImpostorBaker.OutputShaderName &&
                   material.GetTexture("_AlbedoAlphaAtlas") != null &&
                   material.GetTexture("_NormalDepthAOAtlas") != null &&
                   material.GetTexture("_SliceBoundsLUT") != null;
        }
    }
}
