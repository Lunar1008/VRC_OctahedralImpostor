using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ImpostorSystem.Editor;
using TriInspector;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ImpostorSystem.EditorTools
{
    public enum ChunkMergeSource
    {
        [InspectorName("부모 Transform")]
        ParentTransform,
        [InspectorName("Terrain 프로토타입")]
        TerrainPrototype
    }

    [Serializable]
    public struct ChunkMergeSettings
    {
        [LabelText("청크 크기 (m)"), ValidateInput(nameof(ValidateChunkSize))]
        [PropertyTooltip("임포스터를 묶는 공간 청크 한 변 길이(m, > 0, 기본 64)입니다. 밀집된 숲은 32~48m로 줄이면 앞뒤 정렬과 컬링 효율이 높아지고, 클수록 드로우콜이 줄어듭니다.")]
        public float chunkSize;

        [LabelText("출력 폴더"), ValidateInput(nameof(ValidateOutputFolder))]
        [PropertyTooltip("청크 메시(.asset)와 머티리얼(.mat)을 저장할 Assets 폴더입니다. 없으면 생성되며 재병합 시 덮어써 GUID가 유지됩니다.")]
        public string outputFolder;

        [LabelText("원본 나무 비활성화")]
        [PropertyTooltip("부모 Transform 모드 전용입니다. 병합 후 원본 나무를 비활성화하며, Terrain 프로토타입은 Tree Distance로 제어하세요.")]
        public bool disableSourceTrees;

        [LabelText("색상 변화 시드")]
        [PropertyTooltip("나무별 색상 변화 시드 정수입니다(기본 1337). 같은 시드와 배치는 항상 동일한 밝기·색조를 생성합니다.")]
        public int colorVariationSeed;

        public TriValidationResult ValidateChunkSize()
        {
            if (!(chunkSize > 0f))
            {
                return TriValidationResult.Error("청크 크기는 0보다 커야 합니다. 예: 64");
            }

            return TriValidationResult.Valid;
        }

        public TriValidationResult ValidateOutputFolder()
        {
            if (string.IsNullOrWhiteSpace(outputFolder))
            {
                return TriValidationResult.Error("출력 폴더를 지정해야 합니다. 예: Assets/ImpostorSystem/Chunks");
            }

            if (!BakeSettings.IsValidOutputFolder(outputFolder))
            {
                return TriValidationResult.Error("Assets 또는 Assets/ 하위 폴더만 사용할 수 있습니다. 상위 경로(..)는 허용되지 않습니다.");
            }

            return TriValidationResult.Valid;
        }

        public static ChunkMergeSettings Default
        {
            get
            {
                return new ChunkMergeSettings
                {
                    chunkSize = 64f,
                    outputFolder = "Assets/ImpostorSystem/Chunks",
                    disableSourceTrees = false,
                    colorVariationSeed = 1337
                };
            }
        }
    }

    [Serializable]
    public struct ChunkMergeStats
    {
        public int trees;
        public int chunks;
        public int triangles;
        public int vertices;
        public long meshBytes;

        public string Format()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "Trees merged: {0}\nChunk count (draw calls): {1}\nTriangles: {2}\nVertices: {3}\nEstimated VRAM: {4}",
                trees, chunks, triangles, vertices, FormatBytes(meshBytes));
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024f * 1024f));
            }

            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} KB", bytes / 1024f);
        }
    }

    public static class ImpostorChunkMerger
    {
        public const int VerticesPerTree = 32;
        public const int TrianglesPerTree = 16;
        public const int Slices = 8;

        // Vertex footprint of the 8-slice contract: position (12) + three Vector4 streams (48).
        const int BytesPerVertex = 60;

        const string UndoName = "Merge Impostor Chunks";
        const string ChunkKeyword = "_CHUNK_MODE";

        // Relative float error of composed transforms that still reduce exactly to position, yaw and uniform scale.
        const float TransformTolerance = 1e-3f;
        const int MaxListedProblems = 10;

        public static bool NeedsChunkRemerge(GameObject mergedRoot, Material baseMaterial)
        {
            if (mergedRoot == null) return false;
            bool radial = ImpostorMaterialContract.GetBakedTopology(baseMaterial) == SilhouetteTopology.Radial16Fan;
            if (mergedRoot.transform.childCount == 0) return true;
            foreach (Transform chunk in mergedRoot.transform)
            {
                if (!chunk.TryGetComponent<MeshFilter>(out var filter) || !chunk.TryGetComponent<MeshRenderer>(out var renderer))
                    return true;
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || mesh.subMeshCount != 1 || mesh.vertexCount == 0 ||
                    (long)mesh.vertexCount * (TrianglesPerTree * 3) != (long)mesh.GetIndexCount(0) * (radial ? 17 : VerticesPerTree) ||
                    !ImpostorMaterialContract.MatchesBake(renderer.sharedMaterial, baseMaterial))
                    return true;
            }
            return false;
        }

        struct TreeSample
        {
            public Vector3 worldPosition;
            public float yawRadians;
            public float scale;
            public GameObject source;
        }

        sealed class ChunkOutput
        {
            public string folder;
            public string rootName;
            public Scene scene;
            public string sourceId;
            public UnityEngine.Object[] sourceAssets;
            public ImpostorChunkManifest manifest;
            public GameObject root;

            public string RootObjectName => rootName + "_MergedImpostors";

            public string MaterialPath => folder + "/" + rootName + "_Chunk.mat";

            public string ManifestPath => folder + "/" + rootName + "_Chunks.asset";

            public string MeshPath(Vector2Int key) => folder + "/" + rootName + "_Chunk_" + key.x + "_" + key.y + ".asset";
        }

        public static ChunkMergeStats MergeFromParent(Transform parent, Material baseMaterial, ChunkMergeSettings settings, out GameObject mergedRoot)
        {
            mergedRoot = null;
            if (parent == null)
            {
                Debug.LogError("[ImpostorChunks] A parent transform is required.");
                return default;
            }

            if (!ValidateMaterial(baseMaterial) || !ValidateSettings(settings, out string outputFolder) || !CheckParentHoldsNoChunks(parent))
            {
                return default;
            }

            if (!TryOpenOutput(parent.gameObject, CollectRendererAssets(parent), parent.gameObject.scene, outputFolder, ResolveRootName(parent.name), out ChunkOutput output))
            {
                return default;
            }

            HashSet<GameObject> ownedDisabled = ResolveOwnedDisabled(output);
            var samples = new List<TreeSample>();
            var problems = new List<string>();
            foreach (Transform treeRoot in CollectSceneTreeRoots(parent, ownedDisabled))
            {
                if (TryReduceTransform(treeRoot.localToWorldMatrix, out float yawRadians, out float scale, out string problem))
                {
                    samples.Add(new TreeSample
                    {
                        worldPosition = treeRoot.position,
                        yawRadians = yawRadians,
                        scale = scale,
                        source = treeRoot.gameObject
                    });
                }
                else
                {
                    problems.Add(HierarchyPath(treeRoot) + ": " + problem);
                }
            }

            if (problems.Count > 0)
            {
                Debug.LogError(
                    "[ImpostorChunks] " + problems.Count + " tree(s) under '" + parent.name +
                    "' cannot be represented by impostor chunks, which support only Y-axis rotation and uniform positive scale:" +
                    FormatProblems(problems) +
                    "\nReset their X/Z rotation and use uniform positive scale (parents included), or move them out of '" + parent.name + "', then merge again.",
                    parent);
                return default;
            }

            if (samples.Count == 0)
            {
                Debug.LogError("[ImpostorChunks] '" + parent.name + "' contains no mesh renderers to merge.");
                return default;
            }

            return Merge(samples, baseMaterial, settings, output, ownedDisabled, out mergedRoot);
        }

        public static ChunkMergeStats MergeFromTerrain(Terrain terrain, int prototypeIndex, Material baseMaterial, ChunkMergeSettings settings, out GameObject mergedRoot)
        {
            mergedRoot = null;
            if (terrain == null || terrain.terrainData == null)
            {
                Debug.LogError("[ImpostorChunks] A terrain with terrain data is required.");
                return default;
            }

            if (!ValidateMaterial(baseMaterial))
            {
                return default;
            }

            TreePrototype[] prototypes = terrain.terrainData.treePrototypes;
            if (prototypeIndex < 0 || prototypeIndex >= prototypes.Length)
            {
                Debug.LogError(string.Format(
                    CultureInfo.InvariantCulture,
                    "[ImpostorChunks] Prototype index {0} is outside the terrain's {1} prototypes.",
                    prototypeIndex, prototypes.Length));
                return default;
            }

            if (!ValidateSettings(settings, out string outputFolder))
            {
                return default;
            }

            if (!TryOpenOutput(terrain, new UnityEngine.Object[] { terrain.terrainData }, terrain.gameObject.scene, outputFolder, ResolveRootName(terrain.name + "_Prototype" + prototypeIndex), out ChunkOutput output))
            {
                return default;
            }

            var samples = new List<TreeSample>();
            var problems = new List<string>();
            CollectTerrainTrees(terrain, prototypeIndex, samples, problems);
            if (problems.Count > 0)
            {
                Debug.LogError(
                    "[ImpostorChunks] " + problems.Count + " instance(s) of terrain prototype " + prototypeIndex +
                    " cannot be represented by impostor chunks, which support only uniform positive scale:" +
                    FormatProblems(problems) +
                    "\nRepaint them with 'Lock Width to Height' enabled, then merge again.",
                    terrain);
                return default;
            }

            if (samples.Count == 0)
            {
                Debug.LogError("[ImpostorChunks] Terrain has no instances of prototype " + prototypeIndex + ".");
                return default;
            }

            return Merge(samples, baseMaterial, settings, output, ResolveOwnedDisabled(output), out mergedRoot);
        }

        static bool ValidateMaterial(Material baseMaterial)
        {
            if (ImpostorMaterialContract.IsValid(baseMaterial))
            {
                return true;
            }

            Debug.LogError(
                "[ImpostorChunks] The impostor base material must use the '" + OctahedralImpostorBaker.OutputShaderName +
                "' shader with its albedo, normal and slice-bounds LUT atlases assigned. Bake the tree and use the baked material.",
                baseMaterial);
            return false;
        }

        static bool CheckParentHoldsNoChunks(Transform parent)
        {
            foreach (Renderer renderer in parent.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material != null && material.IsKeywordEnabled(ChunkKeyword))
                    {
                        Debug.LogError("[ImpostorChunks] '" + HierarchyPath(renderer.transform) + "' is a merged impostor chunk. Select the parent of the original trees, not a merged impostor root.", renderer);
                        return false;
                    }
                }
            }

            return true;
        }

        static bool TryOpenOutput(UnityEngine.Object source, UnityEngine.Object[] sourceAssets, Scene scene, string folder, string rootName, out ChunkOutput output)
        {
            output = null;
            if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(scene.path) || EditorSceneManager.IsPreviewScene(scene))
            {
                Debug.LogError("[ImpostorChunks] '" + source.name + "' must be in a scene saved as an asset. Save the scene, then merge again.", source);
                return false;
            }

            var candidate = new ChunkOutput
            {
                folder = folder,
                rootName = rootName,
                scene = scene,
                sourceId = ObjectId(source),
                sourceAssets = sourceAssets
            };

            candidate.manifest = AssetDatabase.LoadMainAssetAtPath(candidate.ManifestPath) as ImpostorChunkManifest;
            if (candidate.manifest == null && ImpostorAssetPaths.IsOccupied(candidate.ManifestPath))
            {
                Debug.LogError("[ImpostorChunks] '" + candidate.ManifestPath + "' already exists but is not a chunk manifest, so it was left untouched. Move or delete it, or choose another output folder.");
                return false;
            }

            if (candidate.manifest != null)
            {
                if (candidate.manifest.sourceId != candidate.sourceId && !CanAdoptOutput(candidate.manifest.sourceId, scene, out string owner))
                {
                    Debug.LogError("[ImpostorChunks] The chunk output '" + candidate.ManifestPath + "' belongs to " + owner + ". Choose another output folder or rename '" + source.name + "', then merge again.", source);
                    return false;
                }

                candidate.root = ResolveObject(candidate.manifest.rootId) as GameObject;
                if (candidate.root != null && candidate.root.scene != scene)
                {
                    candidate.root = null;
                }
            }

            foreach (GameObject sceneRoot in scene.GetRootGameObjects())
            {
                if (sceneRoot != candidate.root && sceneRoot.name == candidate.RootObjectName)
                {
                    Debug.LogError("[ImpostorChunks] Scene root '" + sceneRoot.name + "' was not created for this chunk output, so it was left untouched. Rename or delete it, then merge again.", sceneRoot);
                    return false;
                }
            }

            if (candidate.root != null)
            {
                List<string> foreign = FindForeignContent(candidate.root, candidate.manifest);
                if (foreign.Count > 0)
                {
                    Debug.LogError("[ImpostorChunks] '" + candidate.root.name + "' holds content the chunk merger did not create:" + FormatProblems(foreign) + "\nMove it out of the merged root, then merge again.", candidate.root);
                    return false;
                }
            }

            output = candidate;
            return true;
        }

        static bool CanAdoptOutput(string ownerId, Scene scene, out string owner)
        {
            owner = "another source";
            if (string.IsNullOrEmpty(ownerId) || !GlobalObjectId.TryParse(ownerId, out GlobalObjectId id))
            {
                return false;
            }

            string ownerSceneGuid = id.assetGUID.ToString();
            if (ownerSceneGuid != AssetDatabase.AssetPathToGUID(scene.path))
            {
                string ownerScenePath = AssetDatabase.GUIDToAssetPath(ownerSceneGuid);
                owner = "a source in scene '" + (string.IsNullOrEmpty(ownerScenePath) ? ownerSceneGuid : ownerScenePath) + "'";
                return false;
            }

            UnityEngine.Object previous = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id);
            if (previous != null)
            {
                owner = "'" + previous.name + "' in this scene";
                return false;
            }

            return true;
        }

        static List<string> FindForeignContent(GameObject root, ImpostorChunkManifest manifest)
        {
            var foreign = new List<string>();
            if (root.GetComponents<Component>().Length != 1)
            {
                foreign.Add(root.name + " (components other than Transform)");
            }

            foreach (Transform chunk in root.transform)
            {
                if (!IsOwnedChunk(chunk, manifest))
                {
                    foreign.Add(HierarchyPath(chunk));
                }
            }

            return foreign;
        }

        static bool IsOwnedChunk(Transform chunk, ImpostorChunkManifest manifest)
        {
            if (chunk.childCount != 0 || chunk.GetComponents<Component>().Length != 3)
            {
                return false;
            }

            MeshFilter filter = chunk.GetComponent<MeshFilter>();
            MeshRenderer renderer = chunk.GetComponent<MeshRenderer>();
            return filter != null && renderer != null && filter.sharedMesh != null &&
                   manifest.meshes.Contains(filter.sharedMesh) && renderer.sharedMaterial == manifest.material;
        }

        static HashSet<GameObject> ResolveOwnedDisabled(ChunkOutput output)
        {
            var disabled = new HashSet<GameObject>();
            if (output.manifest == null)
            {
                return disabled;
            }

            foreach (string id in output.manifest.disabledSourceIds)
            {
                if (ResolveObject(id) is GameObject source && source.scene == output.scene && !source.activeSelf)
                {
                    disabled.Add(source);
                }
            }

            return disabled;
        }

        static string ObjectId(UnityEngine.Object target)
        {
            return GlobalObjectId.GetGlobalObjectIdSlow(target).ToString();
        }

        static UnityEngine.Object ResolveObject(string id)
        {
            return !string.IsNullOrEmpty(id) && GlobalObjectId.TryParse(id, out GlobalObjectId parsed)
                ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed)
                : null;
        }

        static UnityEngine.Object[] CollectRendererAssets(Transform parent)
        {
            var assets = new HashSet<UnityEngine.Object>();
            foreach (Renderer renderer in parent.GetComponentsInChildren<Renderer>(true))
            {
                assets.UnionWith(renderer.sharedMaterials);
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    assets.Add(skinned.sharedMesh);
                }
                else if (renderer.TryGetComponent(out MeshFilter filter))
                {
                    assets.Add(filter.sharedMesh);
                }
            }

            var collected = new UnityEngine.Object[assets.Count];
            assets.CopyTo(collected);
            return collected;
        }

        static bool CheckTargets(ChunkOutput output, List<Vector2Int> keys, Material baseMaterial)
        {
            var targets = new List<string> { output.MaterialPath, output.ManifestPath };
            foreach (Vector2Int key in keys)
            {
                targets.Add(output.MeshPath(key));
            }

            var aliasRoots = new List<UnityEngine.Object>(output.sourceAssets) { baseMaterial };
            string aliased = ImpostorAssetPaths.FindReferencedTarget(targets, aliasRoots);
            if (aliased != null)
            {
                Debug.LogError("[ImpostorChunks] '" + aliased + "' is a target of this merge but is used by the merge source or the base material, so it was left untouched. Choose another output folder or move that asset.");
                return false;
            }

            foreach (string target in targets)
            {
                if (target != output.ManifestPath && !IsFreeOrOwned(output, target))
                {
                    Debug.LogError("[ImpostorChunks] '" + target + "' already exists but is not owned by this chunk output, so it was left untouched. Move or delete it, or choose another output folder.", AssetDatabase.LoadMainAssetAtPath(target));
                    return false;
                }
            }

            return true;
        }

        static bool IsFreeOrOwned(ChunkOutput output, string path)
        {
            UnityEngine.Object current = AssetDatabase.LoadMainAssetAtPath(path);
            if (current == null)
            {
                return !ImpostorAssetPaths.IsOccupied(path);
            }

            return output.manifest != null &&
                   (current == output.manifest.material || (current is Mesh mesh && output.manifest.meshes.Contains(mesh)));
        }

        static ChunkMergeStats Merge(
            List<TreeSample> samples,
            Material baseMaterial,
            ChunkMergeSettings settings,
            ChunkOutput output,
            HashSet<GameObject> ownedDisabled,
            out GameObject mergedRoot)
        {
            mergedRoot = null;

            var groups = new Dictionary<Vector2Int, List<TreeSample>>();
            var order = new List<Vector2Int>();
            foreach (TreeSample sample in samples)
            {
                var key = ChunkGridKey(sample.worldPosition, settings.chunkSize);

                if (!groups.TryGetValue(key, out List<TreeSample> bucket))
                {
                    bucket = new List<TreeSample>();
                    groups.Add(key, bucket);
                    order.Add(key);
                }

                bucket.Add(sample);
            }

            if (!CheckTargets(output, order, baseMaterial))
            {
                return default;
            }

            Vector4 center = baseMaterial.GetVector("_BoundsCenter");
            var boundsCenter = new Vector3(center.x, center.y, center.z);
            // Same lower clamp the shader applies to _ImpostorRadius.
            float radius = Mathf.Max(baseMaterial.GetFloat("_ImpostorRadius"), 1e-4f);

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            try
            {
                EnsureFolder(output.folder);
                Material chunkMaterial = EnsureChunkMaterial(baseMaterial, output.MaterialPath);
                Vector4[] layout;
                int[] indices;
                if (ImpostorMaterialContract.GetBakedTopology(baseMaterial) == SilhouetteTopology.Radial16Fan)
                    ImpostorMeshGenerator.FanLayout(Slices, out layout, out indices);
                else
                    ImpostorMeshGenerator.StripLayout(Slices, out layout, out indices);
                GameObject root = PrepareRoot(output);

                var stats = new ChunkMergeStats();
                var meshes = new List<Mesh>(order.Count);
                foreach (Vector2Int key in order)
                {
                    List<TreeSample> bucket = groups[key];
                    var origin = new Vector3(key.x * settings.chunkSize, 0f, key.y * settings.chunkSize);
                    Mesh mesh = BuildChunkMesh(bucket, origin, boundsCenter, radius, settings.colorVariationSeed, layout, indices, out long bytes);
                    Mesh savedMesh = SaveMeshAsset(mesh, output.MeshPath(key));
                    meshes.Add(savedMesh);

                    var chunkObject = new GameObject("Chunk_" + key.x + "_" + key.y);
                    chunkObject.transform.SetParent(root.transform, false);
                    chunkObject.transform.localPosition = origin;
                    chunkObject.transform.localRotation = Quaternion.identity;
                    chunkObject.transform.localScale = Vector3.one;

                    MeshFilter filter = chunkObject.AddComponent<MeshFilter>();
                    filter.sharedMesh = savedMesh;

                    MeshRenderer renderer = chunkObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = chunkMaterial;

                    GameObjectUtility.SetStaticEditorFlags(chunkObject, StaticEditorFlags.OccludeeStatic);
                    Undo.RegisterCreatedObjectUndo(chunkObject, UndoName);

                    stats.trees += bucket.Count;
                    stats.chunks++;
                    stats.vertices += savedMesh.vertexCount;
                    stats.triangles += bucket.Count * TrianglesPerTree;
                    stats.meshBytes += bytes;
                }

                List<string> disabledSourceIds = UpdateSourceActivity(samples, settings.disableSourceTrees, ownedDisabled);
                WriteManifest(output, root, chunkMaterial, meshes, disabledSourceIds);
                AssetDatabase.SaveAssets();
                mergedRoot = root;
                return stats;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        static GameObject PrepareRoot(ChunkOutput output)
        {
            GameObject root = output.root;
            if (root == null)
            {
                root = new GameObject(output.RootObjectName);
                SceneManager.MoveGameObjectToScene(root, output.scene);
                Undo.RegisterCreatedObjectUndo(root, UndoName);
            }
            else
            {
                if (root.transform.parent != null)
                {
                    Undo.SetTransformParent(root.transform, null, UndoName);
                }

                for (int index = root.transform.childCount - 1; index >= 0; index--)
                {
                    Undo.DestroyObjectImmediate(root.transform.GetChild(index).gameObject);
                }

                Undo.RecordObject(root, UndoName);
                root.name = output.RootObjectName;
                root.SetActive(true);
            }

            Undo.RecordObject(root.transform, UndoName);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;
            return root;
        }

        static List<string> UpdateSourceActivity(List<TreeSample> samples, bool disableSources, HashSet<GameObject> ownedDisabled)
        {
            var disabledIds = new List<string>();
            var keptDisabled = new HashSet<GameObject>();
            if (disableSources)
            {
                foreach (TreeSample sample in samples)
                {
                    if (sample.source == null)
                    {
                        continue;
                    }

                    if (sample.source.activeSelf)
                    {
                        Undo.RecordObject(sample.source, UndoName);
                        sample.source.SetActive(false);
                    }

                    keptDisabled.Add(sample.source);
                    disabledIds.Add(ObjectId(sample.source));
                }
            }

            foreach (GameObject source in ownedDisabled)
            {
                if (!keptDisabled.Contains(source))
                {
                    Undo.RecordObject(source, UndoName);
                    source.SetActive(true);
                }
            }

            return disabledIds;
        }

        static void WriteManifest(ChunkOutput output, GameObject root, Material chunkMaterial, List<Mesh> meshes, List<string> disabledSourceIds)
        {
            // Meshes of chunks that no longer exist stay on disk for Undo and remain owned by this output.
            var ownedMeshes = new List<Mesh>(meshes);
            if (output.manifest != null)
            {
                foreach (Mesh previous in output.manifest.meshes)
                {
                    if (previous != null && !ownedMeshes.Contains(previous))
                    {
                        ownedMeshes.Add(previous);
                    }
                }
            }

            ImpostorChunkManifest manifest = output.manifest;
            if (manifest == null)
            {
                manifest = ScriptableObject.CreateInstance<ImpostorChunkManifest>();
                AssetDatabase.CreateAsset(manifest, output.ManifestPath);
            }
            else
            {
                Undo.RecordObject(manifest, UndoName);
            }

            manifest.sourceId = output.sourceId;
            manifest.rootId = ObjectId(root);
            manifest.material = chunkMaterial;
            manifest.meshes = ownedMeshes;
            manifest.disabledSourceIds = disabledSourceIds;
            EditorUtility.SetDirty(manifest);
        }

        static Mesh BuildChunkMesh(List<TreeSample> trees, Vector3 origin, Vector3 boundsCenter, float radius, int colorSeed,
            Vector4[] layout, int[] indices, out long bytes)
        {
            int vertexCount = trees.Count * layout.Length;
            int triangleCount = trees.Count * TrianglesPerTree;
            bool wide = vertexCount > 65535;

            var vertices = new Vector3[vertexCount];
            var uv0 = new Vector4[vertexCount];
            var uv1 = new Vector4[vertexCount];
            var uv2 = new Vector4[vertexCount];
            var triangles = new int[triangleCount * 3];

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            for (int treeIndex = 0; treeIndex < trees.Count; treeIndex++)
            {
                TreeSample tree = trees[treeIndex];
                Vector3 pivot = tree.worldPosition - origin;
                float scaledRadius = radius * tree.scale;

                Quaternion yaw = Quaternion.Euler(0f, tree.yawRadians * Mathf.Rad2Deg, 0f);
                Vector3 treeCenter = pivot + yaw * (boundsCenter * tree.scale);
                Vector3 halfSize = Vector3.one * scaledRadius;
                min = Vector3.Min(min, treeCenter - halfSize);
                max = Vector3.Max(max, treeCenter + halfSize);

                float colorVariation = Hash01(tree.worldPosition, colorSeed);
                int vertexBase = treeIndex * layout.Length;
                int triangleBase = treeIndex * TrianglesPerTree * 3;

                for (int i = 0; i < layout.Length; i++)
                {
                    int index = vertexBase + i;
                    vertices[index] = pivot;
                    uv0[index] = layout[i];
                    uv1[index] = new Vector4(pivot.x, pivot.y, pivot.z, tree.scale);
                    uv2[index] = new Vector4(tree.yawRadians, colorVariation, 0f, 0f);
                }
                for (int i = 0; i < indices.Length; i++)
                    triangles[triangleBase + i] = vertexBase + indices[i];
            }

            Vector3 center = (min + max) * 0.5f;
            Vector3 size = max - min;

            var mesh = new Mesh
            {
                indexFormat = wide ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetUVs(2, uv2);
            mesh.SetTriangles(triangles, 0, true);
            mesh.bounds = new Bounds(center, Vector3.Max(size, Vector3.one * 0.01f));

            bytes = (long)vertexCount * BytesPerVertex + (long)triangles.Length * (wide ? 4 : 2);
            return mesh;
        }

        static Mesh SaveMeshAsset(Mesh mesh, string assetPath)
        {
            mesh.name = Path.GetFileNameWithoutExtension(assetPath);
            Mesh existing = AssetDatabase.LoadMainAssetAtPath(assetPath) as Mesh;
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, assetPath);
                return mesh;
            }

            Undo.RecordObject(existing, UndoName);
            EditorUtility.CopySerialized(mesh, existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static Material EnsureChunkMaterial(Material baseMaterial, string path)
        {
            Material material = AssetDatabase.LoadMainAssetAtPath(path) as Material;
            if (material == null)
            {
                material = new Material(baseMaterial) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                Undo.RecordObject(material, UndoName);
                material.shader = baseMaterial.shader;
                material.CopyPropertiesFromMaterial(baseMaterial);
            }

            material.SetFloat("_ChunkMode", 1f);
            ImpostorMaterialContract.StampOutput(material, baseMaterial);
            material.SetFloat("_FixedSliceLevel", 0f);
            material.EnableKeyword(ChunkKeyword);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static List<Transform> CollectSceneTreeRoots(Transform parent, HashSet<GameObject> ownedDisabled)
        {
            var treeRoots = new List<Transform>();
            foreach (Transform child in parent)
            {
                if (!IsInput(child, ownedDisabled))
                {
                    continue;
                }

                int found = treeRoots.Count;
                CollectTreeRoots(child, ownedDisabled, treeRoots);
                if (treeRoots.Count == found)
                {
                    treeRoots.Add(child);
                }
            }

            return treeRoots;
        }

        static void CollectTreeRoots(Transform scope, HashSet<GameObject> ownedDisabled, List<Transform> treeRoots)
        {
            if (scope.GetComponent<LODGroup>() != null || PrefabUtility.IsOutermostPrefabInstanceRoot(scope.gameObject))
            {
                treeRoots.Add(scope);
                return;
            }

            foreach (Transform child in scope)
            {
                if (IsInput(child, ownedDisabled))
                {
                    CollectTreeRoots(child, ownedDisabled, treeRoots);
                }
            }
        }

        // Activity is judged below the selected parent: trees this tool disabled stay inputs, and an inactive parent still regenerates.
        static bool IsInput(Transform scope, HashSet<GameObject> ownedDisabled)
        {
            if (!IsActiveInput(scope.gameObject, ownedDisabled))
            {
                return false;
            }

            foreach (Renderer renderer in scope.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.enabled && IsActiveBelow(renderer.transform, scope, ownedDisabled))
                {
                    return true;
                }
            }

            return false;
        }

        static bool IsActiveBelow(Transform transform, Transform scope, HashSet<GameObject> ownedDisabled)
        {
            for (Transform current = transform; current != scope; current = current.parent)
            {
                if (!IsActiveInput(current.gameObject, ownedDisabled))
                {
                    return false;
                }
            }

            return true;
        }

        static bool IsActiveInput(GameObject gameObject, HashSet<GameObject> ownedDisabled)
        {
            return gameObject.activeSelf || ownedDisabled.Contains(gameObject);
        }

        static bool TryReduceTransform(Matrix4x4 localToWorld, out float yawRadians, out float scale, out string problem)
        {
            Vector3 right = localToWorld.GetColumn(0);
            Vector3 up = localToWorld.GetColumn(1);
            Vector3 forward = localToWorld.GetColumn(2);
            scale = up.magnitude;
            yawRadians = NormalizeRadians(Mathf.Atan2(forward.x, forward.z));
            problem = null;

            if (Vector3.Dot(Vector3.Cross(right, up), forward) <= 0f)
            {
                problem = "mirrored or zero scale";
                return false;
            }

            float tolerance = TransformTolerance * Mathf.Max(right.magnitude, scale, forward.magnitude);
            if (Mathf.Abs(right.magnitude - scale) > tolerance || Mathf.Abs(forward.magnitude - scale) > tolerance)
            {
                problem = string.Format(
                    CultureInfo.InvariantCulture,
                    "non-uniform scale ({0:0.###}, {1:0.###}, {2:0.###})",
                    right.magnitude, scale, forward.magnitude);
                return false;
            }

            float sin = Mathf.Sin(yawRadians);
            float cos = Mathf.Cos(yawRadians);
            if ((right - new Vector3(cos, 0f, -sin) * scale).magnitude > tolerance ||
                (up - new Vector3(0f, scale, 0f)).magnitude > tolerance ||
                (forward - new Vector3(sin, 0f, cos) * scale).magnitude > tolerance)
            {
                problem = "rotation outside the Y axis or skew from parent transforms";
                return false;
            }

            return true;
        }

        static void CollectTerrainTrees(Terrain terrain, int prototypeIndex, List<TreeSample> samples, List<string> problems)
        {
            TerrainData data = terrain.terrainData;
            TreeInstance[] instances = data.treeInstances;
            Vector3 terrainPosition = terrain.transform.position;

            for (int index = 0; index < instances.Length; index++)
            {
                TreeInstance instance = instances[index];
                if (instance.prototypeIndex != prototypeIndex)
                {
                    continue;
                }

                float width = instance.widthScale;
                float height = instance.heightScale;
                if (!(width > 0f) || !(height > 0f) || Mathf.Abs(width - height) > TransformTolerance * Mathf.Max(width, height))
                {
                    problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "tree instance #{0}: width scale {1:0.###}, height scale {2:0.###}",
                        index, width, height));
                    continue;
                }

                samples.Add(new TreeSample
                {
                    worldPosition = terrainPosition + Vector3.Scale(instance.position, data.size),
                    yawRadians = NormalizeRadians(instance.rotation),
                    scale = height,
                    source = null
                });
            }
        }

        static string HierarchyPath(Transform transform)
        {
            var path = new StringBuilder(transform.name);
            for (Transform current = transform.parent; current != null; current = current.parent)
            {
                path.Insert(0, current.name + "/");
            }

            return path.ToString();
        }

        static string FormatProblems(List<string> problems)
        {
            var text = new StringBuilder();
            int listed = Mathf.Min(problems.Count, MaxListedProblems);
            for (int index = 0; index < listed; index++)
            {
                text.Append("\n  - ").Append(problems[index]);
            }

            if (problems.Count > listed)
            {
                text.Append("\n  - ... and ").Append(problems.Count - listed).Append(" more");
            }

            return text.ToString();
        }

        static Vector2Int ChunkGridKey(Vector3 position, float chunkSize)
        {
            return new Vector2Int(
                Mathf.FloorToInt(position.x / chunkSize),
                Mathf.FloorToInt(position.z / chunkSize));
        }

        static float NormalizeRadians(float radians)
        {
            const float twoPi = Mathf.PI * 2f;
            radians %= twoPi;
            return radians < 0f ? radians + twoPi : radians;
        }

        static float Hash01(Vector3 position, int seed)
        {
            unchecked
            {
                uint hash = 2166136261u ^ (uint)seed;
                hash = (hash ^ (uint)Mathf.RoundToInt(position.x * 100f)) * 16777619u;
                hash = (hash ^ (uint)Mathf.RoundToInt(position.y * 100f)) * 16777619u;
                hash = (hash ^ (uint)Mathf.RoundToInt(position.z * 100f)) * 16777619u;
                return (hash % 10000u) / 10000f;
            }
        }

        static string ResolveRootName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "ImpostorChunks";
            }

            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(invalid, '_');
            }

            return name.Replace(' ', '_');
        }

        static bool ValidateSettings(ChunkMergeSettings settings, out string outputFolder)
        {
            outputFolder = BakeSettings.NormalizeOutputFolder(settings.outputFolder);
            if (!(settings.chunkSize > 0f))
            {
                Debug.LogError("[ImpostorChunks] Chunk size must be greater than zero.");
                return false;
            }

            if (!BakeSettings.IsValidOutputFolder(outputFolder))
            {
                Debug.LogError("[ImpostorChunks] The output folder must be Assets or a subfolder inside Assets without '..'.");
                return false;
            }

            return true;
        }

        public static void EnsureFolder(string folder)
        {
            ImpostorMeshGenerator.EnsureAssetFolder(folder);
        }
    }
}
