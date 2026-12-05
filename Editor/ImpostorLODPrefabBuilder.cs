using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ImpostorSystem.Editor;
using TriInspector;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static ImpostorSystem.Editor.ImpostorAssetPaths;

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

        [PropertyTooltip("3D 메시가 임포스터로 바뀌는 화면 높이입니다(기본 0.5). 아래 모든 값보다 커야 합니다.")]
        [Group("lod"), LabelText("$" + nameof(Lod0Label)), Slider(0.001f, 1f)]
        public float lod0ScreenHeight;

        [PropertyTooltip("원본 LOD1이 임포스터로 바뀌는 화면 높이입니다(기본 0.35). LOD0보다 작아야 합니다.")]
        [Group("lod"), LabelText("$" + nameof(SourceLod1Label)), Slider(0.001f, 1f), ShowIf(nameof(keepSourceLod1))]
        public float sourceLod1ScreenHeight;

        [PropertyTooltip("한 단계 단순한 임포스터로 바뀌는 화면 높이입니다(기본 0.25). 이전 값보다 작아야 합니다.")]
        [Group("lod"), LabelText("$" + nameof(Slice8Label)), Slider(0.001f, 1f)]
        public float slice8ScreenHeight;

        [PropertyTooltip("한 단계 단순한 임포스터로 바뀌는 화면 높이입니다(기본 0.12). 이전 값보다 작아야 합니다.")]
        [Group("lod"), LabelText("$" + nameof(Slice4Label)), Slider(0.001f, 1f)]
        public float slice4ScreenHeight;

        [PropertyTooltip("단일 쿼드로 바뀌는 화면 높이입니다(기본 0.06). 이전 값보다 작아야 합니다.")]
        [Group("lod"), LabelText("$" + nameof(Slice2Label)), Slider(0.001f, 1f)]
        public float slice2ScreenHeight;

        [PropertyTooltip("1-Slice 임포스터를 컬링하기 시작하는 화면 높이입니다(기본 0.03). 이전 값보다 작아야 합니다.")]
        [Group("lod"), LabelText("1-Slice → 컬링"), Slider(0.001f, 1f)]
        public float slice1CullScreenHeight;

        [PropertyTooltip("LODGroup이 완전히 컬링되는 최종 화면 높이입니다(기본 0.005). 1-Slice→컬링 단계보다 작아야 합니다.")]
        [Group("lod"), LabelText("LODGroup 컬링"), Slider(0.001f, 1f), ValidateInput(nameof(ValidateThresholdSequence))]
        public float cullScreenHeight;

        [PropertyTooltip("원본 LOD1을 3D와 임포스터 사이에 유지합니다(기본 켜짐).")]
        [Group("lod"), LabelText("원본 LOD1 유지")]
        public bool keepSourceLod1;

        [NonSerialized]
        public SilhouetteTopology labelTopology;

        private string Lod0Label => "3D → " + StudioText.LevelName(8, labelTopology);
        private string SourceLod1Label => "원본 LOD1 → " + StudioText.LevelName(8, labelTopology);
        private string Slice8Label => StudioText.LevelName(8, labelTopology) + " → " + StudioText.LevelName(4, labelTopology);
        private string Slice4Label => StudioText.LevelName(4, labelTopology) + " → " + StudioText.LevelName(2, labelTopology);
        private string Slice2Label => StudioText.LevelName(2, labelTopology) + " → 1-Slice";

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
        const string PrefabExtension = ".prefab";

        public static readonly int[] SliceLevels = { 8, 4, 2, 1 };

        public static GameObject BuildLODPrefab(GameObject sourceTreePrefab, Material impostorBaseMaterial, string outputPrefabPath, LODBuildSettings settings)
        {
            if (sourceTreePrefab == null)
            {
                Debug.LogError("[ImpostorLOD] A source tree prefab is required.");
                return null;
            }

            if (!ImpostorMaterialContract.IsValid(impostorBaseMaterial))
            {
                Debug.LogError(
                    "[ImpostorLOD] The impostor base material must use the '" + OctahedralImpostorBaker.OutputShaderName +
                    "' shader with its albedo, normal and slice-bounds LUT atlases assigned. Bake the source tree and use the baked material.",
                    impostorBaseMaterial);
                return null;
            }

            if (string.IsNullOrEmpty(outputPrefabPath))
            {
                Debug.LogError("[ImpostorLOD] An output prefab path is required.");
                return null;
            }

            outputPrefabPath = outputPrefabPath.Replace('\\', '/').TrimEnd('/');
            if (!outputPrefabPath.EndsWith(PrefabExtension, StringComparison.OrdinalIgnoreCase))
            {
                outputPrefabPath += PrefabExtension;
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

            if (!CheckAliasing(sourceTreePrefab, impostorBaseMaterial, outputPrefabPath) || !CheckOutputOwnership(outputPrefabPath))
            {
                return null;
            }

            Scene buildScene = EditorSceneManager.NewPreviewScene();
            try
            {
                return Build(sourceTreePrefab, impostorBaseMaterial, outputPrefabPath, settings, buildScene);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(buildScene);
            }
        }

        static GameObject Build(GameObject sourceTreePrefab, Material impostorBaseMaterial, string outputPrefabPath, LODBuildSettings settings, Scene buildScene)
        {
            GameObject instance = InstantiateClone(sourceTreePrefab, buildScene);
            instance.name = sourceTreePrefab.name;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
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
                return null;
            }

            LODGroup sourceGroup = instance.GetComponent<LODGroup>();
            if (sourceGroup != null)
            {
                UnityEngine.Object.DestroyImmediate(sourceGroup);
            }

            Vector3 boundsCenter;
            float radius;
            ResolveSpeciesBounds(impostorBaseMaterial, lod0, out boundsCenter, out radius);

            EnsureFolder(GeneratedFolder(outputPrefabPath));
            bool radial = ImpostorMaterialContract.GetBakedTopology(impostorBaseMaterial) == SilhouetteTopology.Radial16Fan;
            var impostorRenderers = new Dictionary<int, Renderer>(SliceLevels.Length);
            foreach (int sliceLevel in SliceLevels)
            {
                Mesh mesh = EnsureGeneratedMesh(GeneratedMeshPath(outputPrefabPath, sliceLevel), sliceLevel, boundsCenter, radius, radial);
                Material material = EnsureGeneratedMaterial(impostorBaseMaterial, GeneratedMaterialPath(outputPrefabPath, sliceLevel), sliceLevel);

                var child = new GameObject(ImpostorChildName(sliceLevel, radial));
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

        static Mesh EnsureGeneratedMesh(string path, int sliceLevel, Vector3 boundsCenter, float radius, bool radial)
        {
            Mesh mesh = AssetDatabase.LoadMainAssetAtPath(path) as Mesh;
            bool created = mesh == null;
            if (created)
            {
                mesh = new Mesh();
            }

            if (radial && sliceLevel != 1)
                ImpostorMeshGenerator.WriteFanMesh(mesh, sliceLevel, boundsCenter, radius);
            else
                ImpostorMeshGenerator.WriteSpeciesMesh(mesh, sliceLevel, boundsCenter, radius);
            mesh.name = Path.GetFileNameWithoutExtension(path);
            if (created)
            {
                AssetDatabase.CreateAsset(mesh, path);
            }
            else
            {
                EditorUtility.SetDirty(mesh);
            }

            return mesh;
        }

        static Material EnsureGeneratedMaterial(Material baseMaterial, string path, int sliceLevel)
        {
            Material material = AssetDatabase.LoadMainAssetAtPath(path) as Material;
            if (material == null)
            {
                material = new Material(baseMaterial) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = baseMaterial.shader;
                material.CopyPropertiesFromMaterial(baseMaterial);
            }

            material.SetFloat("_FixedSliceLevel", sliceLevel);
            ImpostorMaterialContract.StampOutput(material, baseMaterial);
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

        static string GeneratedFolder(string outputPrefabPath)
        {
            return outputPrefabPath.Substring(0, outputPrefabPath.Length - PrefabExtension.Length) + "_Generated";
        }

        static string GeneratedAssetPath(string outputPrefabPath, int sliceLevel, string extension)
        {
            return GeneratedFolder(outputPrefabPath) + "/" + Path.GetFileNameWithoutExtension(outputPrefabPath) + "_Impostor" + sliceLevel + "Slice" + extension;
        }

        static string GeneratedMeshPath(string outputPrefabPath, int sliceLevel)
        {
            return GeneratedAssetPath(outputPrefabPath, sliceLevel, ".asset");
        }

        static string GeneratedMaterialPath(string outputPrefabPath, int sliceLevel)
        {
            return GeneratedAssetPath(outputPrefabPath, sliceLevel, ".mat");
        }

        static string ImpostorChildName(int sliceLevel, bool radial = false)
        {
            if (radial && sliceLevel > 1)
                return "Impostor_" + (2 * sliceLevel) + "Fan";
            return "Impostor_" + sliceLevel + "Slice";
        }

        public static bool NeedsLodRebuild(GameObject prefab, Material baseMaterial)
        {
            if (prefab == null) return false;
            bool radial = ImpostorMaterialContract.GetBakedTopology(baseMaterial) == SilhouetteTopology.Radial16Fan;
            foreach (int level in SliceLevels)
            {
                Transform child = prefab.transform.Find(ImpostorChildName(level, radial));
                if (child == null || !child.TryGetComponent<MeshFilter>(out var filter) || !child.TryGetComponent<MeshRenderer>(out var renderer))
                    return true;
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || mesh.vertexCount != (radial && level > 1 ? 2 * level + 1 : level * 4) ||
                    !ImpostorMaterialContract.MatchesBake(renderer.sharedMaterial, baseMaterial))
                    return true;
            }
            return false;
        }

        static List<string> GeneratedTargets(string outputPrefabPath)
        {
            var targets = new List<string>(SliceLevels.Length * 2);
            foreach (int sliceLevel in SliceLevels)
            {
                targets.Add(GeneratedMeshPath(outputPrefabPath, sliceLevel));
                targets.Add(GeneratedMaterialPath(outputPrefabPath, sliceLevel));
            }

            return targets;
        }

        static bool CheckAliasing(GameObject source, Material baseMaterial, string outputPrefabPath)
        {
            var targets = GeneratedTargets(outputPrefabPath);
            targets.Add(outputPrefabPath);
            string aliased = FindReferencedTarget(targets, new UnityEngine.Object[] { source, baseMaterial });
            if (aliased != null)
            {
                Debug.LogError("[ImpostorLOD] '" + aliased + "' is a target of this build but is used by the source prefab or the base material, so it was left untouched. Choose another output path or move that asset.", source);
                return false;
            }

            foreach (int sliceLevel in SliceLevels)
            {
                if (source.transform.Find(ImpostorChildName(sliceLevel)) != null ||
                    source.transform.Find(ImpostorChildName(sliceLevel, true)) != null)
                {
                    Debug.LogError("[ImpostorLOD] '" + source.name + "' already has a child named '" + ImpostorChildName(sliceLevel) + "', which is reserved for generated impostor renderers. Rename that child or select the original tree prefab.", source);
                    return false;
                }
            }

            foreach (Renderer renderer in source.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material != null && material.shader != null && material.shader.name == OctahedralImpostorBaker.OutputShaderName)
                    {
                        Debug.LogError("[ImpostorLOD] '" + renderer.name + "' in '" + source.name + "' already renders with the impostor shader, so the source looks like a generated impostor prefab. Select the original 3D tree prefab.", source);
                        return false;
                    }
                }
            }

            return true;
        }

        static bool CheckOutputOwnership(string outputPrefabPath)
        {
            UnityEngine.Object existing = AssetDatabase.LoadMainAssetAtPath(outputPrefabPath);
            if (existing != null || IsOccupied(outputPrefabPath))
            {
                if (IsOwnedOutput(existing as GameObject, outputPrefabPath))
                {
                    return true;
                }

                Debug.LogError("[ImpostorLOD] '" + outputPrefabPath + "' already exists and was not generated by the impostor LOD builder for this path, so it was left untouched. Delete it or choose another output path.", existing);
                return false;
            }

            foreach (string target in GeneratedTargets(outputPrefabPath))
            {
                if (IsOccupied(target))
                {
                    Debug.LogError("[ImpostorLOD] '" + target + "' already exists but no impostor LOD prefab at '" + outputPrefabPath + "' owns it, so it was left untouched. Move or delete it, or choose another output path.", AssetDatabase.LoadMainAssetAtPath(target));
                    return false;
                }
            }

            return true;
        }

        static bool IsOwnedOutput(GameObject prefab, string outputPrefabPath)
        {
            if (prefab == null || prefab.GetComponent<LODGroup>() == null)
            {
                return false;
            }

            bool radial = prefab.transform.Find(ImpostorChildName(8, true)) != null;
            foreach (int sliceLevel in SliceLevels)
            {
                Transform child = prefab.transform.Find(ImpostorChildName(sliceLevel, radial));
                MeshFilter filter = child != null ? child.GetComponent<MeshFilter>() : null;
                MeshRenderer renderer = child != null ? child.GetComponent<MeshRenderer>() : null;
                if (filter == null || renderer == null || filter.sharedMesh == null || renderer.sharedMaterial == null ||
                    filter.sharedMesh != AssetDatabase.LoadMainAssetAtPath(GeneratedMeshPath(outputPrefabPath, sliceLevel)) ||
                    renderer.sharedMaterial != AssetDatabase.LoadMainAssetAtPath(GeneratedMaterialPath(outputPrefabPath, sliceLevel)))
                {
                    return false;
                }
            }

            return true;
        }

        static GameObject InstantiateClone(GameObject source, Scene scene)
        {
            var holder = new GameObject();
            SceneManager.MoveGameObjectToScene(holder, scene);
            GameObject clone = UnityEngine.Object.Instantiate(source, holder.transform, false);
            clone.transform.SetParent(null, false);
            UnityEngine.Object.DestroyImmediate(holder);
            return clone;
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
                var cloneOf = new Dictionary<Transform, Transform>();
                MapClone(sourcePrefab.transform, instance.transform, cloneOf);

                LOD[] sourceLods = sourceGroup.GetLODs();
                for (int level = 0; level < sourceLods.Length; level++)
                {
                    foreach (Renderer sourceRenderer in sourceLods[level].renderers)
                    {
                        if (sourceRenderer == null || !cloneOf.TryGetValue(sourceRenderer.transform, out Transform instanceTransform))
                        {
                            continue;
                        }

                        Renderer instanceRenderer = instanceTransform.GetComponent<Renderer>();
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

        static void MapClone(Transform source, Transform clone, Dictionary<Transform, Transform> cloneOf)
        {
            cloneOf.Add(source, clone);
            for (int index = 0; index < source.childCount; index++)
            {
                MapClone(source.GetChild(index), clone.GetChild(index), cloneOf);
            }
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
    }
}
