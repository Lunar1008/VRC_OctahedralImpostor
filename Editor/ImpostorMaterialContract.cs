using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.Editor
{
    public static class ImpostorMaterialContract
    {
        internal const string RevisionTag = "ImpostorBakeRevision";
        internal const string OwnerTag = "ImpostorBaseGuid";

        public static SilhouetteTopology GetBakedTopology(Material material) =>
            material != null && material.HasProperty("_RadialTopology") && material.GetFloat("_RadialTopology") > 0.5f
                ? SilhouetteTopology.Radial16Fan : SilhouetteTopology.Horizontal8Slice;

        public static bool NeedsRebake(Material material, BakeSettings settings) =>
            !IsValid(material) || GetBakedTopology(material) != settings.topology ||
            material.GetFloat("_GridSize") != settings.GridCount ||
            !Mathf.Approximately(material.GetFloat("_LowerHemisphereAngle"), settings.EffectiveLowerHemisphereAngle);

        internal static void StampOutput(Material output, Material source)
        {
            output.SetOverrideTag(OwnerTag, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)));
            output.SetOverrideTag(RevisionTag, source.GetTag(RevisionTag, false));
        }

        internal static bool MatchesBake(Material output, Material source)
        {
            if (output == source || !IsValid(source) || !IsValid(output) || GetBakedTopology(output) != GetBakedTopology(source))
                return false;
            string owner = output.GetTag(OwnerTag, false);
            return (owner == "" || owner == AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source))) &&
                   output.GetTag(RevisionTag, false) == source.GetTag(RevisionTag, false) &&
                   output.GetTexture("_AlbedoAlphaAtlas") == source.GetTexture("_AlbedoAlphaAtlas") &&
                   output.GetTexture("_SliceBoundsLUT") == source.GetTexture("_SliceBoundsLUT") &&
                   output.GetTexture("_NormalDepthAOAtlas") == source.GetTexture("_NormalDepthAOAtlas") &&
                   output.GetTexture("_RadialOutline") == source.GetTexture("_RadialOutline");
        }

        public static bool IsValid(Material material)
        {
            return material != null && material.shader != null &&
                   material.shader.name == OctahedralImpostorBaker.OutputShaderName &&
                   material.GetTexture("_AlbedoAlphaAtlas") != null &&
                   material.GetTexture("_NormalDepthAOAtlas") != null &&
                   material.GetTexture("_SliceBoundsLUT") != null &&
                   (GetBakedTopology(material) != SilhouetteTopology.Radial16Fan || material.GetTexture("_RadialOutline") != null);
        }
    }
}
