using System.Collections.Generic;
using ImpostorSystem.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.Editor
{
    public enum StudioBakeState
    {
        None,
        Stale,
        Baked,
    }

    public enum StudioBuildState
    {
        None,
        Synced,
        Outdated,
        Waiting,
    }

    public enum StudioPhase
    {
        None,
        Failed,
        Stale,
        Pending,
        Baked,
    }

    public readonly struct StudioMergedOutput
    {
        public readonly Material chunkMaterial;
        public readonly GameObject root;

        public StudioMergedOutput(Material chunkMaterial, GameObject root)
        {
            this.chunkMaterial = chunkMaterial;
            this.root = root;
        }
    }

    public readonly struct StudioSpeciesState
    {
        public readonly StudioBakeState bake;
        public readonly bool failed;
        public readonly StudioBuildState lod;
        public readonly StudioBuildState chunk;
        public readonly bool topologyChanged;
        public readonly bool gridChanged;
        public readonly bool lowerChanged;

        public StudioSpeciesState(StudioBakeState bake, bool failed, StudioBuildState lod, StudioBuildState chunk,
            bool topologyChanged = false, bool gridChanged = false, bool lowerChanged = false)
        {
            this.bake = bake;
            this.failed = failed;
            this.lod = lod;
            this.chunk = chunk;
            this.topologyChanged = topologyChanged;
            this.gridChanged = gridChanged;
            this.lowerChanged = lowerChanged;
        }

        public StudioPhase Phase
        {
            get
            {
                if (failed)
                    return StudioPhase.Failed;
                if (bake == StudioBakeState.None)
                    return StudioPhase.None;
                if (bake == StudioBakeState.Stale)
                    return StudioPhase.Stale;
                return lod == StudioBuildState.Outdated || chunk == StudioBuildState.Outdated
                    ? StudioPhase.Pending
                    : StudioPhase.Baked;
            }
        }

        // Outputs of a bake that is missing or about to change wait for the rebake instead of being rebuilt now.
        public static StudioBuildState Build(StudioBakeState bake, bool exists, bool needsRebuild)
        {
            if (!exists)
                return StudioBuildState.None;
            if (bake != StudioBakeState.Baked)
                return StudioBuildState.Waiting;
            return needsRebuild ? StudioBuildState.Outdated : StudioBuildState.Synced;
        }

        public static StudioSpeciesState Evaluate(Material material, BakeSettings settings, bool failed,
            GameObject lodPrefab, IReadOnlyList<GameObject> mergedRoots)
        {
            bool valid = ImpostorMaterialContract.IsValid(material);
            StudioBakeState bake = !valid
                ? StudioBakeState.None
                : ImpostorMaterialContract.NeedsRebake(material, settings) ? StudioBakeState.Stale : StudioBakeState.Baked;

            bool chunkExists = false;
            bool chunkNeedsRemerge = false;
            if (mergedRoots != null)
            {
                foreach (GameObject root in mergedRoots)
                {
                    if (root == null)
                        continue;
                    chunkExists = true;
                    chunkNeedsRemerge |= ImpostorChunkMerger.NeedsChunkRemerge(root, material);
                }
            }

            return new StudioSpeciesState(
                bake,
                failed,
                Build(bake, lodPrefab != null, ImpostorLODPrefabBuilder.NeedsLodRebuild(lodPrefab, material)),
                Build(bake, chunkExists, chunkNeedsRemerge),
                valid && ImpostorMaterialContract.GetBakedTopology(material) != settings.topology,
                valid && material.GetFloat("_GridSize") != settings.GridCount,
                valid && !Mathf.Approximately(material.GetFloat("_LowerHemisphereAngle"), settings.EffectiveLowerHemisphereAngle));
        }

        public static List<StudioMergedOutput> FindMergedOutputs() => FindMergedOutputs(FindChunkManifests());

        public static List<ImpostorChunkManifest> FindChunkManifests()
        {
            var manifests = new List<ImpostorChunkManifest>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(ImpostorChunkManifest)))
            {
                var manifest = AssetDatabase.LoadAssetAtPath<ImpostorChunkManifest>(AssetDatabase.GUIDToAssetPath(guid));
                if (manifest != null)
                    manifests.Add(manifest);
            }

            return manifests;
        }

        // Resolves each manifest's scene root; roots in scenes that are not loaded are skipped.
        public static List<StudioMergedOutput> FindMergedOutputs(IReadOnlyList<ImpostorChunkManifest> manifests)
        {
            var outputs = new List<StudioMergedOutput>();
            foreach (ImpostorChunkManifest manifest in manifests)
            {
                if (manifest == null || manifest.material == null ||
                    string.IsNullOrEmpty(manifest.rootId) || !GlobalObjectId.TryParse(manifest.rootId, out GlobalObjectId id))
                {
                    continue;
                }

                if (GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) is GameObject root)
                    outputs.Add(new StudioMergedOutput(manifest.material, root));
            }

            return outputs;
        }

        public static List<GameObject> FindMergedRoots(Material baseMaterial, IReadOnlyList<StudioMergedOutput> outputs)
        {
            var roots = new List<GameObject>();
            if (baseMaterial == null || outputs == null)
                return roots;

            string baseGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(baseMaterial));
            Texture baseAlbedo = baseMaterial.HasProperty("_AlbedoAlphaAtlas") ? baseMaterial.GetTexture("_AlbedoAlphaAtlas") : null;
            foreach (StudioMergedOutput output in outputs)
            {
                if (output.root == null || output.chunkMaterial == null)
                    continue;

                string owner = output.chunkMaterial.GetTag(ImpostorMaterialContract.OwnerTag, false);
                // Chunk materials merged before ownership stamping are matched by their shared atlas.
                bool owned = owner.Length > 0
                    ? owner == baseGuid
                    : baseAlbedo != null && output.chunkMaterial.HasProperty("_AlbedoAlphaAtlas") &&
                      output.chunkMaterial.GetTexture("_AlbedoAlphaAtlas") == baseAlbedo;
                if (owned && !roots.Contains(output.root))
                    roots.Add(output.root);
            }

            return roots;
        }
    }
}
