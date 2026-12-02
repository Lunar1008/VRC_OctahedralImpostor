using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ImpostorSystem.Editor;
using TriInspector;
using UnityEditor;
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

        static readonly Vector2[] Corners =
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };

        struct TreeSample
        {
            public Vector3 worldPosition;
            public float yawRadians;
            public float scale;
            public float radius;
            public GameObject source;
        }

        public static ChunkMergeStats MergeFromParent(Transform parent, Material baseMaterial, ChunkMergeSettings settings, out GameObject mergedRoot)
        {
            mergedRoot = null;
            if (parent == null)
            {
                Debug.LogError("[ImpostorChunks] A parent transform is required.");
                return default;
            }

            if (baseMaterial == null)
            {
                Debug.LogError("[ImpostorChunks] An impostor base material is required.");
                return default;
            }

            if (!ValidateSettings(settings, out string outputFolder))
            {
                return default;
            }

            var samples = new List<TreeSample>();
            CollectSceneTrees(parent, samples);
            if (samples.Count == 0)
            {
                Debug.LogError("[ImpostorChunks] '" + parent.name + "' contains no mesh renderers to merge.");
                return default;
            }

            return Merge(samples, baseMaterial, settings, outputFolder, ResolveRootName(parent.name), 0f, parent.gameObject.scene, out mergedRoot);
        }

        public static ChunkMergeStats MergeFromTerrain(Terrain terrain, int prototypeIndex, Material baseMaterial, ChunkMergeSettings settings, out GameObject mergedRoot)
        {
            mergedRoot = null;
            if (terrain == null || terrain.terrainData == null)
            {
                Debug.LogError("[ImpostorChunks] A terrain with terrain data is required.");
                return default;
            }

            if (baseMaterial == null)
            {
                Debug.LogError("[ImpostorChunks] An impostor base material is required.");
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

            var samples = new List<TreeSample>();
            CollectTerrainTrees(terrain, prototypeIndex, samples);
            if (samples.Count == 0)
            {
                Debug.LogError("[ImpostorChunks] Terrain has no instances of prototype " + prototypeIndex + ".");
                return default;
            }

            float prototypeRadius = ResolvePrototypeRadius(prototypes[prototypeIndex]);
            return Merge(samples, baseMaterial, settings, outputFolder, ResolveRootName(terrain.name + "_Prototype" + prototypeIndex), prototypeRadius, terrain.gameObject.scene, out mergedRoot);
        }

        static ChunkMergeStats Merge(
            List<TreeSample> samples,
            Material baseMaterial,
            ChunkMergeSettings settings,
            string outputFolder,
            string rootName,
            float defaultRadius,
            Scene scene,
            out GameObject mergedRoot)
        {
            mergedRoot = null;

            Vector3 boundsCenter = Vector3.zero;
            float materialRadius = 0f;
            if (baseMaterial.HasProperty("_BoundsCenter"))
            {
                Vector4 center = baseMaterial.GetVector("_BoundsCenter");
                boundsCenter = new Vector3(center.x, center.y, center.z);
            }

            if (baseMaterial.HasProperty("_ImpostorRadius"))
            {
                materialRadius = baseMaterial.GetFloat("_ImpostorRadius");
            }

            if (!(defaultRadius > 0f))
            {
                defaultRadius = 1f;
            }

            Material chunkMaterial = EnsureChunkMaterial(baseMaterial, outputFolder, rootName);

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

            string rootObjectName = rootName + "_MergedImpostors";
            GameObject root = FindExistingRoot(rootObjectName, scene);
            if (root == null)
            {
                root = new GameObject(rootObjectName);
                Undo.RegisterCreatedObjectUndo(root, "Merge Impostor Chunks");
                if (scene.IsValid())
                {
                    SceneManager.MoveGameObjectToScene(root, scene);
                }
            }
            else
            {
                Undo.RecordObject(root, "Merge Impostor Chunks");
                ClearChildren(root);
            }

            root.SetActive(true);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var stats = new ChunkMergeStats();

            foreach (Vector2Int key in order)
            {
                List<TreeSample> bucket = groups[key];
                var origin = new Vector3(key.x * settings.chunkSize, 0f, key.y * settings.chunkSize);
                Mesh mesh = BuildChunkMesh(bucket, origin, boundsCenter, materialRadius, defaultRadius, settings.colorVariationSeed, out long bytes);

                string assetPath = outputFolder + "/" + rootName + "_Chunk_" + key.x + "_" + key.y + ".asset";
                Mesh savedMesh = SaveMeshAsset(mesh, assetPath);

                var chunkObject = new GameObject("Chunk_" + key.x + "_" + key.y);
                Undo.RegisterCreatedObjectUndo(chunkObject, "Merge Impostor Chunks");
                chunkObject.transform.SetParent(root.transform, false);
                chunkObject.transform.localPosition = origin;
                chunkObject.transform.localRotation = Quaternion.identity;
                chunkObject.transform.localScale = Vector3.one;

                MeshFilter filter = chunkObject.AddComponent<MeshFilter>();
                filter.sharedMesh = savedMesh;

                MeshRenderer renderer = chunkObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = chunkMaterial;

                GameObjectUtility.SetStaticEditorFlags(chunkObject, StaticEditorFlags.OccludeeStatic);

                stats.trees += bucket.Count;
                stats.chunks++;
                stats.vertices += bucket.Count * VerticesPerTree;
                stats.triangles += bucket.Count * TrianglesPerTree;
                stats.meshBytes += bytes;
            }

            if (settings.disableSourceTrees)
            {
                foreach (TreeSample sample in samples)
                {
                    if (sample.source == null)
                    {
                        continue;
                    }

                    Undo.RecordObject(sample.source, "Disable Merged Impostor Sources");
                    sample.source.SetActive(false);
                }
            }

            EditorUtility.SetDirty(root);
            AssetDatabase.SaveAssets();
            mergedRoot = root;
            return stats;
        }

        static Mesh BuildChunkMesh(List<TreeSample> trees, Vector3 origin, Vector3 boundsCenter, float materialRadius, float defaultRadius, int colorSeed, out long bytes)
        {
            int vertexCount = trees.Count * VerticesPerTree;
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
                float radius = materialRadius > 0f ? materialRadius : (tree.radius > 0f ? tree.radius : defaultRadius);
                float scaledRadius = radius * tree.scale;

                Quaternion yaw = Quaternion.Euler(0f, tree.yawRadians * Mathf.Rad2Deg, 0f);
                Vector3 treeCenter = pivot + yaw * (boundsCenter * tree.scale);
                Vector3 halfSize = Vector3.one * scaledRadius;
                min = Vector3.Min(min, treeCenter - halfSize);
                max = Vector3.Max(max, treeCenter + halfSize);

                float colorVariation = Hash01(tree.worldPosition, colorSeed);
                int vertexBase = treeIndex * VerticesPerTree;
                int triangleBase = treeIndex * TrianglesPerTree * 3;

                for (int slice = 0; slice < Slices; slice++)
                {
                    for (int corner = 0; corner < Corners.Length; corner++)
                    {
                        int index = vertexBase + slice * Corners.Length + corner;
                        vertices[index] = pivot;
                        uv0[index] = new Vector4(Corners[corner].x, Corners[corner].y, slice, 8f);
                        uv1[index] = new Vector4(pivot.x, pivot.y, pivot.z, tree.scale);
                        uv2[index] = new Vector4(tree.yawRadians, colorVariation, 0f, 0f);
                    }

                    int sliceVertex = vertexBase + slice * Corners.Length;
                    int triangle = triangleBase + slice * 6;
                    triangles[triangle + 0] = sliceVertex + 0;
                    triangles[triangle + 1] = sliceVertex + 1;
                    triangles[triangle + 2] = sliceVertex + 2;
                    triangles[triangle + 3] = sliceVertex + 2;
                    triangles[triangle + 4] = sliceVertex + 1;
                    triangles[triangle + 5] = sliceVertex + 3;
                }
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
            string assetName = Path.GetFileNameWithoutExtension(assetPath);
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing == null)
            {
                mesh.name = assetName;
                AssetDatabase.CreateAsset(mesh, assetPath);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, existing);
            existing.name = assetName;
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static GameObject FindExistingRoot(string objectName, Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return null;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == objectName)
                {
                    return root;
                }
            }

            return null;
        }

        static void ClearChildren(GameObject root)
        {
            for (int index = root.transform.childCount - 1; index >= 0; index--)
            {
                Undo.DestroyObjectImmediate(root.transform.GetChild(index).gameObject);
            }
        }

        static Material EnsureChunkMaterial(Material baseMaterial, string outputFolder, string rootName)
        {
            string path = outputFolder + "/" + rootName + "_Chunk.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(baseMaterial) { name = rootName + "_Chunk" };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = baseMaterial.shader;
                material.CopyPropertiesFromMaterial(baseMaterial);
            }

            material.SetFloat("_ChunkMode", 1f);
            material.SetFloat("_FixedSliceLevel", 0f);
            material.EnableKeyword("_CHUNK_MODE");
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static void CollectSceneTrees(Transform parent, List<TreeSample> samples)
        {
            foreach (Transform child in parent)
            {
                if (!child.gameObject.activeInHierarchy || !HasActiveRenderer(child))
                {
                    continue;
                }

                var markers = new List<Transform>();
                CollectTreeRoots(child, markers);

                if (markers.Count == 0)
                {
                    AddTreeSample(child, samples);
                    continue;
                }

                foreach (Transform treeRoot in markers)
                {
                    AddTreeSample(treeRoot, samples);
                }
            }
        }

        static void CollectTreeRoots(Transform scope, List<Transform> markers)
        {
            if (scope.GetComponent<LODGroup>() != null || PrefabUtility.IsOutermostPrefabInstanceRoot(scope.gameObject))
            {
                markers.Add(scope);
                return;
            }

            foreach (Transform child in scope)
            {
                if (child.gameObject.activeInHierarchy && HasActiveRenderer(child))
                {
                    CollectTreeRoots(child, markers);
                }
            }
        }

        static bool HasActiveRenderer(Transform root)
        {
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.enabled && renderer.gameObject.activeInHierarchy)
                {
                    return true;
                }
            }

            return false;
        }

        static void AddTreeSample(Transform treeRoot, List<TreeSample> samples)
        {
            float scale = UniformScale(treeRoot.lossyScale);
            float worldRadius = 0f;
            bool hasBounds = false;
            Bounds combined = default;

            foreach (Renderer renderer in treeRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    combined = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderer.bounds);
                }
            }

            if (hasBounds)
            {
                worldRadius = combined.extents.magnitude;
            }

            samples.Add(new TreeSample
            {
                worldPosition = treeRoot.position,
                yawRadians = NormalizeRadians(treeRoot.eulerAngles.y * Mathf.Deg2Rad),
                scale = scale,
                radius = scale > 0f ? worldRadius / scale : worldRadius,
                source = treeRoot.gameObject
            });
        }

        static void CollectTerrainTrees(Terrain terrain, int prototypeIndex, List<TreeSample> samples)
        {
            TerrainData data = terrain.terrainData;
            TreeInstance[] instances = data.treeInstances;
            Vector3 terrainPosition = terrain.transform.position;

            foreach (TreeInstance instance in instances)
            {
                if (instance.prototypeIndex != prototypeIndex)
                {
                    continue;
                }

                Vector3 worldPosition = terrainPosition + Vector3.Scale(instance.position, data.size);
                samples.Add(new TreeSample
                {
                    worldPosition = worldPosition,
                    yawRadians = NormalizeRadians(instance.rotation),
                    scale = Mathf.Max(Mathf.Abs(instance.widthScale), Mathf.Abs(instance.heightScale)),
                    radius = 0f,
                    source = null
                });
            }
        }

        static float ResolvePrototypeRadius(TreePrototype prototype)
        {
            if (prototype == null || prototype.prefab == null)
            {
                return 2f;
            }

            string prefabPath = AssetDatabase.GetAssetPath(prototype.prefab);
            GameObject prefab = string.IsNullOrEmpty(prefabPath) ? prototype.prefab : AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                return 2f;
            }

            float radius = 0f;
            foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                radius = Mathf.Max(radius, renderer.bounds.extents.magnitude);
            }

            return radius > 0f ? radius : 2f;
        }

        static float UniformScale(Vector3 scale)
        {
            return Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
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

            ImpostorChunkMerger.EnsureFolder(outputFolder);
            return true;
        }

        public static void EnsureFolder(string folder)
        {
            ImpostorMeshGenerator.EnsureAssetFolder(folder);
        }
    }
}
