using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ImpostorSystem.Editor;
using TriInspector;
using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.EditorTools
{
    // 8-slice impostor vertex contract shared with the impostor shader:
    // TEXCOORD0 = (cornerX, cornerY, atlasSliceIndex, 8)
    // TEXCOORD1 = (pivotX, pivotY, pivotZ, uniformScale)
    // TEXCOORD2 = (yawRadians, colorVariation01, 0, 0)
    [Serializable]
    [DeclareBoxGroup("lod", HideTitle = true)]
    public struct LODBuildSettings
    {
        public enum ThresholdViolation
        {
            None,
            Lod0Range,
            NotDecreasing
        }

        [PropertyTooltip("LOD0(3D 메시)가 다음 단계로 전환되는 화면 높이(0 < 값 ≤ 1, 기본 0.5)입니다. 아래 모든 임계값보다 커야 합니다.")]
        [Group("lod"), LabelText("3D → 8-Slice"), Slider(0.001f, 1f)]
        public float lod0ScreenHeight;

        [PropertyTooltip("원본 LOD1이 8-Slice로 전환되는 화면 높이입니다(기본 0.35). '원본 LOD1 유지' 시 적용되며 LOD0보다 작아야 합니다.")]
        [Group("lod"), LabelText("원본 LOD1 → 8-Slice"), Slider(0.001f, 1f), ShowIf(nameof(keepSourceLod1))]
        public float sourceLod1ScreenHeight;

        [PropertyTooltip("8-Slice에서 4-Slice로 전환되는 화면 높이입니다(기본 0.25). 슬라이스를 절반으로 줄이며 이전 단계보다 작아야 합니다.")]
        [Group("lod"), LabelText("8-Slice → 4-Slice"), Slider(0.001f, 1f)]
        public float slice8ScreenHeight;

        [PropertyTooltip("4-Slice에서 2-Slice로 전환되는 화면 높이입니다(기본 0.12). 슬라이스를 2개로 줄이며 8→4 단계보다 작아야 합니다.")]
        [Group("lod"), LabelText("4-Slice → 2-Slice"), Slider(0.001f, 1f)]
        public float slice4ScreenHeight;

        [PropertyTooltip("2-Slice에서 1-Slice 단일 쿼드(4정점·2삼각형)로 전환되는 화면 높이(기본 0.06)입니다. 4→2 단계보다 작아야 합니다.")]
        [Group("lod"), LabelText("2-Slice → 1-Slice"), Slider(0.001f, 1f)]
        public float slice2ScreenHeight;

        [PropertyTooltip("1-Slice 임포스터를 컬링하기 시작하는 화면 높이입니다(기본 0.03). 2→1 단계보다 작아야 합니다.")]
        [Group("lod"), LabelText("1-Slice → 컬링"), Slider(0.001f, 1f)]
        public float slice1CullScreenHeight;

        [PropertyTooltip("LODGroup이 완전히 컬링되는 최종 화면 높이입니다(기본 0.005). 1-Slice→컬링 단계보다 작아야 합니다.")]
        [Group("lod"), LabelText("LODGroup 컬링"), Slider(0.001f, 1f), ValidateInput(nameof(ValidateThresholdSequence))]
        public float cullScreenHeight;

        [PropertyTooltip("원본 프리팹의 LOD1을 3D LOD0와 8-Slice 사이에 유지합니다(기본 켜짐). 끄면 LOD0 다음이 바로 8-Slice가 됩니다.")]
        [Group("lod"), LabelText("원본 LOD1 유지")]
        public bool keepSourceLod1;

        public static ThresholdViolation FindThresholdViolation(LODBuildSettings settings, out float previous, out float current)
        {
            previous = settings.lod0ScreenHeight;
            current = previous;
            if (!(previous > 0f && previous <= 1f))
            {
                return ThresholdViolation.Lod0Range;
            }

            float[] sequence = settings.keepSourceLod1
                ? new[] { settings.sourceLod1ScreenHeight, settings.slice8ScreenHeight, settings.slice4ScreenHeight, settings.slice2ScreenHeight, settings.slice1CullScreenHeight, settings.cullScreenHeight }
                : new[] { settings.slice8ScreenHeight, settings.slice4ScreenHeight, settings.slice2ScreenHeight, settings.slice1CullScreenHeight, settings.cullScreenHeight };

            foreach (float threshold in sequence)
            {
                if (!(threshold < previous) || threshold <= 0f)
                {
                    current = threshold;
                    return ThresholdViolation.NotDecreasing;
                }

                previous = threshold;
            }

            return ThresholdViolation.None;
        }

        public TriValidationResult ValidateThresholdSequence()
        {
            ThresholdViolation violation = FindThresholdViolation(this, out float previous, out float current);
            switch (violation)
            {
                case ThresholdViolation.Lod0Range:
                    return TriValidationResult.Error(string.Format(
                        CultureInfo.InvariantCulture,
                        "LOD0(3D → 8-Slice) 화면 비율은 0보다 크고 1 이하여야 합니다. (현재 {0:0.####})",
                        previous));

                case ThresholdViolation.NotDecreasing:
                    return TriValidationResult.Error(string.Format(
                        CultureInfo.InvariantCulture,
                        "전환 임계값은 위에서 아래로 엄격히 감소해야 합니다. {0:0.####} 다음에 {1:0.####} 값이 옵니다.",
                        previous, current));

                default:
                    return TriValidationResult.Valid;
            }
        }

        public static LODBuildSettings Default
        {
            get
            {
                return new LODBuildSettings
                {
                    lod0ScreenHeight = 0.5f,
                    sourceLod1ScreenHeight = 0.35f,
                    slice8ScreenHeight = 0.25f,
                    slice4ScreenHeight = 0.12f,
                    slice2ScreenHeight = 0.06f,
                    slice1CullScreenHeight = 0.03f,
                    cullScreenHeight = 0.005f,
                    keepSourceLod1 = true
                };
            }
        }
    }

    public static class ImpostorLODPrefabBuilder
    {
        public const string MeshRoot = "Assets/ImpostorSystem/Meshes";
        public const string GeneratedMeshRoot = "Assets/ImpostorSystem/Meshes/Generated";
        public const string GeneratedMaterialRoot = "Assets/ImpostorSystem/Materials/Generated";

        public static readonly int[] SliceLevels = { 8, 4, 2, 1 };

        static readonly Vector2[] Corners =
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };

        public static GameObject BuildLODPrefab(GameObject sourceTreePrefab, Material impostorBaseMaterial, string outputPrefabPath, LODBuildSettings settings)
        {
            if (sourceTreePrefab == null)
            {
                Debug.LogError("[ImpostorLOD] A source tree prefab is required.");
                return null;
            }

            if (impostorBaseMaterial == null)
            {
                Debug.LogError("[ImpostorLOD] An impostor base material is required.");
                return null;
            }

            if (string.IsNullOrEmpty(outputPrefabPath))
            {
                Debug.LogError("[ImpostorLOD] An output prefab path is required.");
                return null;
            }

            outputPrefabPath = outputPrefabPath.Replace('\\', '/').TrimEnd('/');
            if (!outputPrefabPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                outputPrefabPath += ".prefab";
            }

            if (!ValidateThresholds(settings))
            {
                return null;
            }

            string prefabFolder = Path.GetDirectoryName(outputPrefabPath);
            if (!BakeSettings.IsValidOutputFolder(prefabFolder))
            {
                Debug.LogError("[ImpostorLOD] Output prefab must live inside the Assets folder.");
                return null;
            }

            EnsureFolder(prefabFolder);

            GameObject instance = UnityEngine.Object.Instantiate(sourceTreePrefab);
            instance.name = sourceTreePrefab.name;
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = Vector3.one;

            if (PrefabUtility.IsPartOfPrefabInstance(instance))
            {
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            List<Renderer> lod0;
            List<Renderer> lod1;
            CollectSourceLODs(sourceTreePrefab, instance, settings.keepSourceLod1, out lod0, out lod1);
            if (lod0.Count == 0)
            {
                Debug.LogError("[ImpostorLOD] '" + sourceTreePrefab.name + "' has no renderers to use as LOD0.", sourceTreePrefab);
                UnityEngine.Object.DestroyImmediate(instance);
                return null;
            }

            LODGroup sourceGroup = instance.GetComponent<LODGroup>();
            if (sourceGroup != null)
            {
                UnityEngine.Object.DestroyImmediate(sourceGroup);
            }

            string speciesKey = Sanitize(Path.GetFileNameWithoutExtension(outputPrefabPath));
            Vector3 boundsCenter;
            float radius;
            ResolveSpeciesBounds(impostorBaseMaterial, lod0, out boundsCenter, out radius);

            var impostorRenderers = new Dictionary<int, Renderer>(SliceLevels.Length);
            foreach (int sliceLevel in SliceLevels)
            {
                Mesh mesh = EnsureFittedMesh(sliceLevel, speciesKey, boundsCenter, radius);
                Material material = EnsureLODMaterial(impostorBaseMaterial, speciesKey, sliceLevel);

                var child = new GameObject("Impostor_" + sliceLevel + "Slice");
                child.transform.SetParent(instance.transform, false);
                child.transform.localPosition = Vector3.zero;
                child.transform.localRotation = Quaternion.identity;
                child.transform.localScale = Vector3.one;

                MeshFilter filter = child.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;

                MeshRenderer renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;

                GameObjectUtility.SetStaticEditorFlags(child, StaticEditorFlags.OccludeeStatic);
                impostorRenderers[sliceLevel] = renderer;
            }

            var lods = new List<LOD>(SliceLevels.Length + 3);
            lods.Add(new LOD(settings.lod0ScreenHeight, lod0.ToArray()));
            if (settings.keepSourceLod1 && lod1.Count > 0)
            {
                lods.Add(new LOD(settings.sourceLod1ScreenHeight, lod1.ToArray()));
            }

            lods.Add(new LOD(settings.slice8ScreenHeight, new[] { impostorRenderers[8] }));
            lods.Add(new LOD(settings.slice4ScreenHeight, new[] { impostorRenderers[4] }));
            lods.Add(new LOD(settings.slice2ScreenHeight, new[] { impostorRenderers[2] }));
            lods.Add(new LOD(settings.slice1CullScreenHeight, new[] { impostorRenderers[1] }));
            lods.Add(new LOD(settings.cullScreenHeight, Array.Empty<Renderer>()));

            LODGroup group = instance.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = true;
            group.SetLODs(lods.ToArray());
            group.RecalculateBounds();

            bool saved;
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(instance, outputPrefabPath, out saved);
            UnityEngine.Object.DestroyImmediate(instance);
            AssetDatabase.SaveAssets();

            if (!saved || savedPrefab == null)
            {
                Debug.LogError("[ImpostorLOD] Failed to save the prefab at " + outputPrefabPath + ".");
                return null;
            }

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[ImpostorLOD] Built {0}: {1} LOD levels, impostor radius {2:0.###}, bounds center ({3:0.###}, {4:0.###}, {5:0.###}).",
                outputPrefabPath, lods.Count, radius, boundsCenter.x, boundsCenter.y, boundsCenter.z));
            return savedPrefab;
        }

        public static Mesh EnsureTemplateMesh(int sliceLevel)
        {
            string path = TemplateMeshPath(sliceLevel);
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
            {
                return mesh;
            }

            EnsureFolder(MeshRoot);
            mesh = BuildTemplateMesh(sliceLevel, Vector3.zero, 1f);
            mesh.name = TemplateMeshName(sliceLevel);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        public static Mesh BuildTemplateMesh(int sliceLevel, Vector3 boundsCenter, float radius)
        {
            int sliceCount = Mathf.Clamp(sliceLevel, 1, 8);
            int vertexCount = sliceCount * Corners.Length;
            var vertices = new Vector3[vertexCount];
            var uv0 = new List<Vector4>(vertexCount);
            var uv1 = new List<Vector4>(vertexCount);
            var uv2 = new List<Vector4>(vertexCount);
            var triangles = new int[sliceCount * 6];

            for (int slice = 0; slice < sliceCount; slice++)
            {
                int vertexBase = slice * Corners.Length;
                int triangleBase = slice * 6;
                for (int corner = 0; corner < Corners.Length; corner++)
                {
                    vertices[vertexBase + corner] = Vector3.zero;
                    uv0.Add(new Vector4(Corners[corner].x, Corners[corner].y, slice, sliceCount));
                    uv1.Add(new Vector4(0f, 0f, 0f, 1f));
                    uv2.Add(Vector4.zero);
                }

                triangles[triangleBase + 0] = vertexBase + 0;
                triangles[triangleBase + 1] = vertexBase + 1;
                triangles[triangleBase + 2] = vertexBase + 2;
                triangles[triangleBase + 3] = vertexBase + 2;
                triangles[triangleBase + 4] = vertexBase + 1;
                triangles[triangleBase + 5] = vertexBase + 3;
            }

            var mesh = new Mesh();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = vertices;
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetUVs(2, uv2);
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(boundsCenter, Vector3.one * Mathf.Max(radius * 2f, 0.001f));
            return mesh;
        }

        public static Mesh EnsureFittedMesh(int sliceLevel, string speciesKey, Vector3 boundsCenter, float radius)
        {
            speciesKey = Sanitize(speciesKey);
            var required = new Bounds(boundsCenter, Vector3.one * Mathf.Max(radius * 2f, 0.001f));

            Mesh template = AssetDatabase.LoadAssetAtPath<Mesh>(TemplateMeshPath(sliceLevel));
            if (template != null && Covers(template.bounds, required))
            {
                return template;
            }

            string fileName = "Impostor_" + sliceLevel + "Slice_" + speciesKey;
            string path = GeneratedMeshRoot + "/" + fileName + ".asset";

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                if (existing.bounds != required)
                {
                    existing.bounds = required;
                    EditorUtility.SetDirty(existing);
                }

                return existing;
            }

            EnsureFolder(GeneratedMeshRoot);
            Mesh mesh = CreateFittedMesh(sliceLevel, fileName, boundsCenter, radius);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        public static Material EnsureLODMaterial(Material baseMaterial, string speciesKey, int sliceLevel)
        {
            speciesKey = Sanitize(speciesKey);
            string fileName = speciesKey + "_Impostor" + sliceLevel + "Slice";
            string path = GeneratedMaterialRoot + "/" + fileName + ".mat";
            EnsureFolder(GeneratedMaterialRoot);

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(baseMaterial) { name = fileName };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = baseMaterial.shader;
                material.CopyPropertiesFromMaterial(baseMaterial);
            }

            material.SetFloat("_FixedSliceLevel", sliceLevel);
            material.SetFloat("_ChunkMode", 0f);
            material.DisableKeyword("_CHUNK_MODE");
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        public static void EnsureFolder(string folder)
        {
            ImpostorMeshGenerator.EnsureAssetFolder(folder);
        }

        static Mesh CreateFittedMesh(int sliceLevel, string assetName, Vector3 boundsCenter, float radius)
        {
            Mesh template = EnsureTemplateMesh(sliceLevel);
            Mesh mesh = UnityEngine.Object.Instantiate(template);
            mesh.name = assetName;
            mesh.bounds = new Bounds(boundsCenter, Vector3.one * Mathf.Max(radius * 2f, 0.001f));
            return mesh;
        }

        static bool Covers(Bounds outer, Bounds required)
        {
            Vector3 outerMin = outer.center - outer.extents;
            Vector3 outerMax = outer.center + outer.extents;
            Vector3 requiredMin = required.center - required.extents;
            Vector3 requiredMax = required.center + required.extents;

            return outerMin.x <= requiredMin.x && outerMin.y <= requiredMin.y && outerMin.z <= requiredMin.z
                && outerMax.x >= requiredMax.x && outerMax.y >= requiredMax.y && outerMax.z >= requiredMax.z;
        }

        static bool ValidateThresholds(LODBuildSettings settings)
        {
            LODBuildSettings.ThresholdViolation violation = LODBuildSettings.FindThresholdViolation(settings, out float previous, out float current);
            switch (violation)
            {
                case LODBuildSettings.ThresholdViolation.Lod0Range:
                    Debug.LogError("[ImpostorLOD] The LOD0 screen height must be in (0, 1].");
                    return false;

                case LODBuildSettings.ThresholdViolation.NotDecreasing:
                    Debug.LogError(string.Format(
                        CultureInfo.InvariantCulture,
                        "[ImpostorLOD] LOD screen heights must strictly decrease and stay positive (got {0} after {1}).",
                        current, previous));
                    return false;

                default:
                    return true;
            }
        }

        static void CollectSourceLODs(GameObject sourcePrefab, GameObject instance, bool keepSourceLod1, out List<Renderer> lod0, out List<Renderer> lod1)
        {
            lod0 = new List<Renderer>();
            lod1 = new List<Renderer>();
            var assigned = new HashSet<Renderer>();

            LODGroup sourceGroup = sourcePrefab.GetComponent<LODGroup>();
            if (sourceGroup != null)
            {
                LOD[] sourceLods = sourceGroup.GetLODs();
                for (int level = 0; level < sourceLods.Length; level++)
                {
                    foreach (Renderer sourceRenderer in sourceLods[level].renderers)
                    {
                        if (sourceRenderer == null)
                        {
                            continue;
                        }

                        Renderer instanceRenderer = FindRendererBySource(sourcePrefab.transform, instance.transform, sourceRenderer.transform);
                        if (instanceRenderer == null || !assigned.Add(instanceRenderer))
                        {
                            continue;
                        }

                        if (level == 0)
                        {
                            lod0.Add(instanceRenderer);
                        }
                        else if (level == 1 && keepSourceLod1)
                        {
                            lod1.Add(instanceRenderer);
                        }
                        else
                        {
                            instanceRenderer.gameObject.SetActive(false);
                        }
                    }
                }
            }

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (assigned.Add(renderer))
                {
                    lod0.Add(renderer);
                }
            }
        }

        static Renderer FindRendererBySource(Transform sourceRoot, Transform instanceRoot, Transform sourceRenderer)
        {
            string path = RelativePath(sourceRoot, sourceRenderer);
            Transform found = string.IsNullOrEmpty(path) ? instanceRoot : instanceRoot.Find(path);
            return found == null ? null : found.GetComponent<Renderer>();
        }

        static string RelativePath(Transform root, Transform target)
        {
            if (target == root)
            {
                return string.Empty;
            }

            var parts = new List<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                parts.Add(current.name);
                current = current.parent;
            }

            parts.Reverse();
            return string.Join("/", parts);
        }

        static void ResolveSpeciesBounds(Material baseMaterial, List<Renderer> lod0Renderers, out Vector3 boundsCenter, out float radius)
        {
            boundsCenter = Vector3.zero;
            radius = 0f;

            if (baseMaterial.HasProperty("_BoundsCenter"))
            {
                Vector4 center = baseMaterial.GetVector("_BoundsCenter");
                boundsCenter = new Vector3(center.x, center.y, center.z);
            }

            if (baseMaterial.HasProperty("_ImpostorRadius"))
            {
                radius = baseMaterial.GetFloat("_ImpostorRadius");
            }

            if (radius > 0f)
            {
                return;
            }

            bool hasBounds = false;
            Bounds combined = default;
            foreach (Renderer renderer in lod0Renderers)
            {
                if (renderer == null)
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

            if (!hasBounds)
            {
                radius = 1f;
                return;
            }

            boundsCenter = combined.center;
            radius = Mathf.Max(combined.extents.magnitude, 0.01f);
        }

        static string TemplateMeshName(int sliceLevel)
        {
            return "Impostor_" + Mathf.Clamp(sliceLevel, 1, 8) + "Slice";
        }

        static string TemplateMeshPath(int sliceLevel)
        {
            return MeshRoot + "/" + TemplateMeshName(sliceLevel) + ".asset";
        }

        static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "Species";
            }

            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(invalid, '_');
            }

            return name.Replace(' ', '_');
        }
    }
}
