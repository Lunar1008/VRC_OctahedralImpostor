using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ImpostorSystem.Editor
{
    public static class OctahedralImpostorBaker
    {
        public const string CaptureShaderName = "Hidden/ImpostorSystem/Capture";
        public const string OutputShaderName = "Octahedral Impostor/8-Slice";

        public const int LutHeight = 15;
        public const int EightSliceCount = 8;

        private const byte SliceAlphaThreshold = 4;
        private const float EightOverTightRecommendThreshold = 0.15f;
        private const int DilationPasses = 16;
        private const int MaxBoundsVertices = 500000;
        private const float MinimumRadius = 0.001f;
        private const float CaptureRadiusMargin = 1.02f;

        private static readonly Vector3 TempOrigin = new Vector3(0f, -5000f, 0f);

        private sealed class RendererBinding
        {
            public Renderer renderer;
            public Material captureMaterial;
            public int submeshIndex;
        }

        private sealed class BoundsChunk
        {
            public Vector3[] vertices;
            public Matrix4x4 matrix;
        }

        public static BakeResult Bake(GameObject prefab, BakeSettings settings)
        {
            if (prefab == null)
                return BakeResult.Failure("No prefab assigned.");

            settings = settings.Clamped();

            Shader captureShader = Shader.Find(CaptureShaderName);
            if (captureShader == null)
                return BakeResult.Failure("Shader not found: " + CaptureShaderName + ". Add the capture shader to the project first.");

            Shader outputShader = Shader.Find(OutputShaderName);
            if (outputShader == null)
                return BakeResult.Failure("Shader not found: " + OutputShaderName + ". Add the impostor shader to the project first.");

            DateTime started = DateTime.UtcNow;
            string prefabName = prefab.name;
            string outputFolder = ImpostorMeshGenerator.EnsureAssetFolder(settings.outputFolder);

            GameObject tempRoot = null;
            GameObject instance = null;
            var captureMaterials = new List<Material>();
            try
            {
                tempRoot = new GameObject("ImpostorBake_" + prefabName) { hideFlags = HideFlags.HideAndDontSave };
                tempRoot.transform.SetPositionAndRotation(TempOrigin, Quaternion.identity);
                tempRoot.transform.localScale = Vector3.one;

                instance = InstantiatePrefab(prefab);
                instance.hideFlags = HideFlags.HideAndDontSave;
                instance.transform.SetParent(tempRoot.transform, false);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;

                List<Renderer> renderers = CollectRenderers(instance);
                if (renderers.Count == 0)
                    return BakeResult.Failure("No active MeshRenderers found under " + prefabName + ".");

                if (!TryComputeBounds(tempRoot.transform, renderers, out Vector3 boundsCenter, out float tightRadius))
                    return BakeResult.Failure("Could not compute bounds for " + prefabName + ".");

                float radius = tightRadius * CaptureRadiusMargin;

                EditorUtility.DisplayProgressBar("Octahedral Impostor", "Preparing capture materials", 0.05f);

                List<RendererBinding> bindings = CreateBindings(captureShader, renderers, settings, boundsCenter, radius, tempRoot.transform.worldToLocalMatrix, captureMaterials);
                if (bindings.Count == 0)
                    return BakeResult.Failure("No drawable submeshes found on " + prefabName + ".");

                int grid = settings.GridCount;
                int tileSize = settings.TileResolution;
                int atlasSize = settings.AtlasSize;
                int viewCount = settings.ViewCount;
                Vector3 worldCenter = tempRoot.transform.TransformPoint(boundsCenter);

                EditorUtility.DisplayProgressBar("Octahedral Impostor", "Capturing albedo", 0.1f);
                Color32[] albedoPixels = RenderViews(bindings, settings, 0, RenderTextureReadWrite.Default, atlasSize, tileSize, viewCount, worldCenter, radius);

                bool[] coverage = BuildCoverage(albedoPixels);
                EditorUtility.DisplayProgressBar("Octahedral Impostor", "Dilating albedo", 0.25f);
                DilateAtlas(albedoPixels, coverage, atlasSize, grid, tileSize, DilationPasses, false);

                string albedoPath = SavePng(outputFolder, prefabName + "_AlbedoAlpha.png", albedoPixels, atlasSize, false);
                ConfigureAlbedoImporter(albedoPath, settings);

                EditorUtility.DisplayProgressBar("Octahedral Impostor", "Capturing normal / depth / AO", 0.4f);
                Color32[] normalPixels = RenderViews(bindings, settings, 1, RenderTextureReadWrite.Linear, atlasSize, tileSize, viewCount, worldCenter, radius);
                DilateAtlas(normalPixels, coverage, atlasSize, grid, tileSize, DilationPasses, true);
                string normalPath = SavePng(outputFolder, prefabName + "_NormalDepthAO.png", normalPixels, atlasSize, true);
                ConfigureLinearImporter(normalPath, settings);

                string maskPath = string.Empty;
                if (settings.bakeMaskAtlas)
                {
                    EditorUtility.DisplayProgressBar("Octahedral Impostor", "Capturing mask", 0.55f);
                    Color32[] maskPixels = RenderViews(bindings, settings, 2, RenderTextureReadWrite.Linear, atlasSize, tileSize, viewCount, worldCenter, radius);
                    DilateAtlas(maskPixels, coverage, atlasSize, grid, tileSize, DilationPasses, true);
                    maskPath = SavePng(outputFolder, prefabName + "_Mask.png", maskPixels, atlasSize, true);
                    ConfigureLinearImporter(maskPath, settings);
                }

                EditorUtility.DisplayProgressBar("Octahedral Impostor", "Building slice bounds", 0.7f);
                BakeStats stats = ComputeSliceStats(albedoPixels, grid, tileSize, atlasSize, settings.boundsPaddingPixels, out Color32[] lutEntries);
                int lutWidth = viewCount;
                string lutPath = SavePng(outputFolder, prefabName + "_SliceBoundsLUT.png", lutEntries, lutWidth, true);
                ConfigureLutImporter(lutPath, lutWidth);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                EditorUtility.DisplayProgressBar("Octahedral Impostor", "Creating material", 0.85f);
                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                var mask = string.IsNullOrEmpty(maskPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
                var lut = AssetDatabase.LoadAssetAtPath<Texture2D>(lutPath);

                string materialPath = CreateMaterial(outputShader, outputFolder, prefabName, settings, boundsCenter, radius, albedo, normal, mask, lut);
                AssetDatabase.SaveAssets();

                var result = new BakeResult
                {
                    success = true,
                    message = "Baked " + prefabName + " (" + grid + "x" + grid + " views, " + atlasSize + "px atlas, radius " + radius.ToString("F3") + ").",
                    prefabName = prefabName,
                    albedoAlphaPath = albedoPath,
                    normalDepthAoPath = normalPath,
                    maskPath = maskPath,
                    sliceBoundsLutPath = lutPath,
                    materialPath = materialPath,
                    gridSize = grid,
                    lowerHemisphereAngle = settings.EffectiveLowerHemisphereAngle,
                    atlasSize = atlasSize,
                    tileSize = tileSize,
                    viewCount = viewCount,
                    boundsCenter = boundsCenter,
                    radius = radius,
                    stats = stats,
                    durationSeconds = (DateTime.UtcNow - started).TotalSeconds,
                };

                Debug.Log("[OctahedralImpostorBaker] " + result.message + "\n" + FormatStats(stats));
                if (stats.recommendedSliceCount < EightSliceCount)
                    Debug.LogWarning("[OctahedralImpostorBaker] " + stats.recommendation);

                return result;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return BakeResult.Failure("Bake failed: " + exception.Message);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                for (int i = 0; i < captureMaterials.Count; i++)
                {
                    if (captureMaterials[i] != null)
                        Object.DestroyImmediate(captureMaterials[i]);
                }

                if (instance != null)
                    Object.DestroyImmediate(instance);
                if (tempRoot != null)
                    Object.DestroyImmediate(tempRoot);
            }
        }

        public static string FormatStats(BakeStats stats)
        {
            return string.Format(
                "Opaque pixels: {0:N0}px\nFull quad area: {1:N0}px (x{2:F2})\nTight 1-slice AABB: {3:N0}px (x{4:F2}, {5:P1} saved vs full)\n8-slice total: {6:N0}px (x{7:F2}, {8:P1} saved vs full, {9:P1} saved vs 1-slice)\nRecommendation: {10}",
                stats.opaquePixels,
                stats.fullQuadPixels, stats.fullQuadMultiplier,
                stats.tightSlicePixels, stats.tightSliceMultiplier, stats.tightSavings,
                stats.eightSlicePixels, stats.eightSliceMultiplier, stats.eightSliceSavings, stats.eightOverTightSavings,
                stats.recommendation);
        }

        public static Texture2D LoadPreview(string assetPath)
        {
            return string.IsNullOrEmpty(assetPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static GameObject InstantiatePrefab(GameObject prefab)
        {
            PrefabAssetType assetType = PrefabUtility.GetPrefabAssetType(prefab);
            if (assetType != PrefabAssetType.NotAPrefab && assetType != PrefabAssetType.MissingAsset)
            {
                Object instance = PrefabUtility.InstantiatePrefab(prefab);
                if (instance is GameObject gameObject)
                    return gameObject;
                if (instance is Component component)
                    return component.gameObject;
                if (instance != null)
                    Object.DestroyImmediate(instance);
            }

            return Object.Instantiate(prefab);
        }

        private static List<Renderer> CollectRenderers(GameObject root)
        {
            var controlledByLodGroup = new HashSet<Renderer>();
            var lod0Renderers = new HashSet<Renderer>();

            LODGroup[] lodGroups = root.GetComponentsInChildren<LODGroup>(true);
            for (int g = 0; g < lodGroups.Length; g++)
            {
                LODGroup group = lodGroups[g];
                if (group == null)
                    continue;

                LOD[] lods = group.GetLODs();
                for (int lod = 0; lod < lods.Length; lod++)
                {
                    Renderer[] levelRenderers = lods[lod].renderers;
                    if (levelRenderers == null)
                        continue;

                    for (int r = 0; r < levelRenderers.Length; r++)
                    {
                        Renderer levelRenderer = levelRenderers[r];
                        if (levelRenderer == null)
                            continue;

                        controlledByLodGroup.Add(levelRenderer);
                        if (lod == 0)
                            lod0Renderers.Add(levelRenderer);
                    }
                }
            }

            var renderers = new List<Renderer>();
            MeshRenderer[] candidates = root.GetComponentsInChildren<MeshRenderer>(false);
            for (int i = 0; i < candidates.Length; i++)
            {
                MeshRenderer renderer = candidates[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;
                if (controlledByLodGroup.Contains(renderer) && !lod0Renderers.Contains(renderer))
                    continue;
                renderers.Add(renderer);
            }

            return renderers;
        }

        private static Mesh GetMesh(Renderer renderer)
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        private static bool TryComputeBounds(Transform root, List<Renderer> renderers, out Vector3 boundsCenter, out float radius)
        {
            boundsCenter = Vector3.zero;
            radius = 0f;

            Matrix4x4 worldToRoot = root.worldToLocalMatrix;
            var chunks = new List<BoundsChunk>();
            int vertexBudget = MaxBoundsVertices;
            bool hasBounds = false;
            Bounds localBounds = new Bounds();

            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer renderer = renderers[i];
                Matrix4x4 toRoot = worldToRoot * renderer.localToWorldMatrix;
                Mesh mesh = GetMesh(renderer);

                Vector3[] vertices = null;
                if (mesh != null && mesh.isReadable && mesh.vertexCount > 0 && mesh.vertexCount <= vertexBudget)
                {
                    vertices = mesh.vertices;
                    vertexBudget -= vertices.Length;
                }

                if (vertices == null || vertices.Length == 0)
                {
                    Bounds worldBounds = renderer.bounds;
                    vertices = new Vector3[8];
                    for (int c = 0; c < 8; c++)
                    {
                        vertices[c] = new Vector3(
                            (c & 1) == 0 ? worldBounds.min.x : worldBounds.max.x,
                            (c & 2) == 0 ? worldBounds.min.y : worldBounds.max.y,
                            (c & 4) == 0 ? worldBounds.min.z : worldBounds.max.z);
                    }

                    toRoot = worldToRoot;
                }

                chunks.Add(new BoundsChunk { vertices = vertices, matrix = toRoot });

                for (int v = 0; v < vertices.Length; v++)
                {
                    Vector3 point = toRoot.MultiplyPoint3x4(vertices[v]);
                    if (!hasBounds)
                    {
                        localBounds = new Bounds(point, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        localBounds.Encapsulate(point);
                    }
                }
            }

            if (!hasBounds)
                return false;

            boundsCenter = localBounds.center;
            float sqrRadius = 0f;
            for (int c = 0; c < chunks.Count; c++)
            {
                BoundsChunk chunk = chunks[c];
                for (int v = 0; v < chunk.vertices.Length; v++)
                {
                    Vector3 point = chunk.matrix.MultiplyPoint3x4(chunk.vertices[v]);
                    float sqr = (point - boundsCenter).sqrMagnitude;
                    if (sqr > sqrRadius)
                        sqrRadius = sqr;
                }
            }

            radius = Mathf.Max(Mathf.Sqrt(sqrRadius), MinimumRadius);
            return true;
        }

        private static List<RendererBinding> CreateBindings(
            Shader captureShader,
            List<Renderer> renderers,
            BakeSettings settings,
            Vector3 boundsCenter,
            float radius,
            Matrix4x4 rootInverse,
            List<Material> createdMaterials)
        {
            var bindings = new List<RendererBinding>();
            var materialCache = new Dictionary<int, Material>();

            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer renderer = renderers[i];
                if (GetMesh(renderer) == null)
                    continue;

                Material[] sharedMaterials = renderer.sharedMaterials;

                for (int submesh = 0; submesh < sharedMaterials.Length; submesh++)
                {
                    Material source = sharedMaterials[submesh];
                    if (source == null)
                        continue;

                    if (!materialCache.TryGetValue(source.GetInstanceID(), out Material captureMaterial))
                    {
                        captureMaterial = CreateCaptureMaterial(captureShader, source, settings, boundsCenter, radius, rootInverse);
                        materialCache.Add(source.GetInstanceID(), captureMaterial);
                        createdMaterials.Add(captureMaterial);
                    }

                    bindings.Add(new RendererBinding
                    {
                        renderer = renderer,
                        captureMaterial = captureMaterial,
                        submeshIndex = submesh,
                    });
                }
            }

            return bindings;
        }

        private static Material CreateCaptureMaterial(
            Shader captureShader,
            Material source,
            BakeSettings settings,
            Vector3 boundsCenter,
            float radius,
            Matrix4x4 rootInverse)
        {
            var material = new Material(captureShader)
            {
                name = "ImpostorCapture_" + source.name,
                hideFlags = HideFlags.HideAndDontSave,
            };

            Texture mainTexture = null;
            if (source.HasProperty("_MainTex"))
                mainTexture = source.GetTexture("_MainTex");
            if (mainTexture == null && source.HasProperty("_BaseMap"))
                mainTexture = source.GetTexture("_BaseMap");

            Color color = Color.white;
            if (source.HasProperty("_Color"))
                color = source.GetColor("_Color");
            else if (source.HasProperty("_BaseColor"))
                color = source.GetColor("_BaseColor");

            float cutoff = source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : settings.alphaCutoff;

            float smoothness = 0.5f;
            if (source.HasProperty("_Smoothness"))
                smoothness = source.GetFloat("_Smoothness");
            else if (source.HasProperty("_Glossiness"))
                smoothness = source.GetFloat("_Glossiness");

            Texture bumpTexture = null;
            if (source.HasProperty("_BumpMap"))
                bumpTexture = source.GetTexture("_BumpMap");
            else if (source.HasProperty("_NormalMap"))
                bumpTexture = source.GetTexture("_NormalMap");

            float bumpScale = source.HasProperty("_BumpScale") ? source.GetFloat("_BumpScale") : 1f;

            float translucency = 0f;
            if (source.HasProperty("_Translucency"))
                translucency = source.GetFloat("_Translucency");
            else if (source.HasProperty("_Thickness"))
                translucency = source.GetFloat("_Thickness");

            material.SetTexture("_MainTex", mainTexture);
            material.SetColor("_Color", color);
            material.SetFloat("_Cutoff", cutoff);
            material.SetFloat("_Smoothness", smoothness);
            material.SetTexture("_BumpMap", bumpTexture);
            material.SetFloat("_BumpScale", bumpScale);
            material.SetFloat("_Translucency", translucency);
            material.SetFloat("_SphericalNormalBlend", settings.sphericalNormalBlend);
            material.SetVector("_ImpostorBoundsCenter", boundsCenter);
            material.SetVector("_BoundsCenter", boundsCenter);
            material.SetFloat("_ImpostorRadius", radius);
            material.SetMatrix("_ImpostorRootInvMatrix", rootInverse);
            return material;
        }

        private static Color32[] RenderViews(
            List<RendererBinding> bindings,
            BakeSettings settings,
            int captureMode,
            RenderTextureReadWrite colorSpace,
            int atlasSize,
            int tileSize,
            int viewCount,
            Vector3 boundsCenter,
            float radius)
        {
            int grid = settings.GridCount;
            var colorTarget = new RenderTexture(atlasSize, atlasSize, 0, RenderTextureFormat.ARGB32, colorSpace)
            {
                name = "ImpostorCapture_Color",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false,
            };
            colorTarget.Create();

            var depthTarget = new RenderTexture(atlasSize, atlasSize, 24, RenderTextureFormat.Depth)
            {
                name = "ImpostorCapture_Depth",
                hideFlags = HideFlags.HideAndDontSave,
            };
            depthTarget.Create();

            Texture2D readback = null;
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                var clearCommand = new CommandBuffer { name = "ImpostorCaptureClear" };
                try
                {
                    clearCommand.SetRenderTarget(colorTarget, depthTarget);
                    clearCommand.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                    Graphics.ExecuteCommandBuffer(clearCommand);
                }
                finally
                {
                    clearCommand.Dispose();
                }

                for (int b = 0; b < bindings.Count; b++)
                    bindings[b].captureMaterial.SetFloat("_CaptureMode", captureMode);

                float lowerMinY = settings.LowerHemisphereMinY;
                for (int view = 0; view < viewCount; view++)
                {
                    int tileX = view % grid;
                    int tileY = view / grid;

                    Vector3 direction = ImpostorBakeMath.GetViewDirection(view, grid, lowerMinY);
                    CaptureBasis basis = ImpostorBakeMath.ComputeCaptureBasis(direction);
                    Vector3 cameraPosition = boundsCenter + direction * (radius * 2f);
                    // Unity's Matrix4x4.Ortho expects the OpenGL -Z view convention, matching Camera.worldToCameraMatrix.
                    Matrix4x4 viewMatrix = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(cameraPosition, basis.rotation, Vector3.one).inverse;
                    Matrix4x4 projectionMatrix = Matrix4x4.Ortho(-radius, radius, -radius, radius, radius * 0.5f, radius * 4f);
                    var viewDirection = new Vector4(direction.x, direction.y, direction.z, 0f);

                    for (int b = 0; b < bindings.Count; b++)
                        bindings[b].captureMaterial.SetVector("_ImpostorViewDir", viewDirection);

                    var command = new CommandBuffer { name = "ImpostorCaptureView" };
                    try
                    {
                        command.SetRenderTarget(colorTarget, depthTarget);
                        command.SetViewport(new Rect(tileX * tileSize, tileY * tileSize, tileSize, tileSize));
                        command.SetViewProjectionMatrices(viewMatrix, projectionMatrix);

                        for (int b = 0; b < bindings.Count; b++)
                        {
                            RendererBinding binding = bindings[b];
                            command.DrawRenderer(binding.renderer, binding.captureMaterial, binding.submeshIndex);
                        }

                        Graphics.ExecuteCommandBuffer(command);
                    }
                    finally
                    {
                        command.Dispose();
                    }
                }

                bool linear = colorSpace == RenderTextureReadWrite.Linear;
                readback = new Texture2D(atlasSize, atlasSize, TextureFormat.RGBA32, false, linear);
                RenderTexture.active = colorTarget;
                readback.ReadPixels(new Rect(0, 0, atlasSize, atlasSize), 0, 0, false);
                readback.Apply(false);
                Color32[] pixels = readback.GetPixels32();
                return pixels;
            }
            finally
            {
                RenderTexture.active = previousActive;
                if (readback != null)
                    Object.DestroyImmediate(readback);
                colorTarget.Release();
                Object.DestroyImmediate(colorTarget);
                depthTarget.Release();
                Object.DestroyImmediate(depthTarget);
            }
        }

        private static bool[] BuildCoverage(Color32[] pixels)
        {
            var coverage = new bool[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
                coverage[i] = pixels[i].a > SliceAlphaThreshold;
            return coverage;
        }

        private static void DilateAtlas(Color32[] pixels, bool[] coverage, int atlasSize, int grid, int tileSize, int passes, bool dilateAlpha)
        {
            for (int y = 0; y < grid; y++)
            {
                for (int x = 0; x < grid; x++)
                    DilateTile(pixels, coverage, atlasSize, x * tileSize, y * tileSize, tileSize, passes, dilateAlpha);
            }
        }

        private static void DilateTile(Color32[] pixels, bool[] coverage, int atlasSize, int originX, int originY, int tileSize, int passes, bool dilateAlpha)
        {
            if (passes <= 0 || tileSize <= 0)
                return;

            var filled = new bool[tileSize * tileSize];
            var written = new List<int>();
            for (int y = 0; y < tileSize; y++)
            {
                int atlasRow = (originY + y) * atlasSize + originX;
                for (int x = 0; x < tileSize; x++)
                    filled[y * tileSize + x] = coverage[atlasRow + x];
            }

            for (int pass = 0; pass < passes; pass++)
            {
                written.Clear();
                for (int y = 0; y < tileSize; y++)
                {
                    for (int x = 0; x < tileSize; x++)
                    {
                        int local = y * tileSize + x;
                        if (filled[local])
                            continue;

                        int r = 0, g = 0, b = 0, a = 0, count = 0;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int ny = y + dy;
                            if (ny < 0 || ny >= tileSize)
                                continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dy == 0)
                                    continue;
                                int nx = x + dx;
                                if (nx < 0 || nx >= tileSize)
                                    continue;
                                int neighbor = ny * tileSize + nx;
                                if (!filled[neighbor])
                                    continue;

                                Color32 sample = pixels[(originY + ny) * atlasSize + originX + nx];
                                r += sample.r;
                                g += sample.g;
                                b += sample.b;
                                a += sample.a;
                                count++;
                            }
                        }

                        if (count == 0)
                            continue;

                        int atlasIndex = (originY + y) * atlasSize + originX + x;
                        pixels[atlasIndex] = new Color32(
                            (byte)(r / count),
                            (byte)(g / count),
                            (byte)(b / count),
                            dilateAlpha ? (byte)(a / count) : pixels[atlasIndex].a);
                        written.Add(local);
                    }
                }

                if (written.Count == 0)
                    return;

                for (int i = 0; i < written.Count; i++)
                    filled[written[i]] = true;
            }
        }

        private static BakeStats ComputeSliceStats(
            Color32[] pixels,
            int grid,
            int tileSize,
            int atlasSize,
            int padding,
            out Color32[] lutEntries)
        {
            int viewCount = grid * grid;
            lutEntries = new Color32[viewCount * LutHeight];
            var empty = new Color32(255, 0, 255, 0);
            for (int i = 0; i < lutEntries.Length; i++)
                lutEntries[i] = empty;
            int[] rowMin = new int[tileSize];
            int[] rowMax = new int[tileSize];
            bool[] rowContent = new bool[tileSize];

            double fullArea = (double)viewCount * tileSize * tileSize;
            double opaqueArea = 0d;
            double tightArea = 0d;
            double eightArea = 0d;

            for (int view = 0; view < viewCount; view++)
            {
                int originX = (view % grid) * tileSize;
                int originY = (view / grid) * tileSize;

                for (int y = 0; y < tileSize; y++)
                {
                    int rowStart = (originY + y) * atlasSize + originX;
                    int min = int.MaxValue;
                    int max = -1;
                    for (int x = 0; x < tileSize; x++)
                    {
                        if (pixels[rowStart + x].a <= SliceAlphaThreshold)
                            continue;
                        opaqueArea += 1d;
                        if (x < min)
                            min = x;
                        if (x > max)
                            max = x;
                    }

                    rowContent[y] = max >= min;
                    rowMin[y] = min;
                    rowMax[y] = max;
                }

                for (int slice = 0; slice < EightSliceCount; slice++)
                {
                    float bandStart = slice * (float)tileSize / EightSliceCount;
                    float bandEnd = (slice + 1) * (float)tileSize / EightSliceCount;

                    if (!TryGetSliceBounds(rowMin, rowMax, rowContent, bandStart, bandEnd, padding, tileSize, out int xMin, out int xMax, out float yMin, out float yMax))
                        continue;

                    lutEntries[slice * viewCount + view] = EncodeBounds(xMin, xMax, tileSize, yMin, yMax, bandStart, bandEnd);
                    eightArea += (double)(xMax - xMin + 1) * (yMax - yMin);
                }

                for (int slice = 0; slice < 4; slice++)
                {
                    float bandStart = slice * (float)tileSize / 4f;
                    float bandEnd = (slice + 1) * (float)tileSize / 4f;

                    if (TryGetSliceBounds(rowMin, rowMax, rowContent, bandStart, bandEnd, padding, tileSize, out int xMin, out int xMax, out float yMin, out float yMax))
                        lutEntries[(EightSliceCount + slice) * viewCount + view] = EncodeBounds(xMin, xMax, tileSize, yMin, yMax, bandStart, bandEnd);
                }

                for (int slice = 0; slice < 2; slice++)
                {
                    float bandStart = slice * (float)tileSize / 2f;
                    float bandEnd = (slice + 1) * (float)tileSize / 2f;

                    if (TryGetSliceBounds(rowMin, rowMax, rowContent, bandStart, bandEnd, padding, tileSize, out int xMin, out int xMax, out float yMin, out float yMax))
                        lutEntries[(EightSliceCount + 4 + slice) * viewCount + view] = EncodeBounds(xMin, xMax, tileSize, yMin, yMax, bandStart, bandEnd);
                }

                if (TryGetSliceBounds(rowMin, rowMax, rowContent, 0f, tileSize, padding, tileSize, out int tightXMin, out int tightXMax, out float tightYMin, out float tightYMax))
                {
                    lutEntries[(LutHeight - 1) * viewCount + view] = EncodeBounds(tightXMin, tightXMax, tileSize, tightYMin, tightYMax, 0f, tileSize);
                    tightArea += (double)(tightXMax - tightXMin + 1) * (tightYMax - tightYMin);
                }
            }

            float tightSavings = fullArea > 0d ? Mathf.Clamp01((float)(1d - tightArea / fullArea)) : 0f;
            float eightSavings = fullArea > 0d ? Mathf.Clamp01((float)(1d - eightArea / fullArea)) : 0f;
            float eightOverTight = tightArea > 0d ? Mathf.Clamp01((float)(1d - eightArea / tightArea)) : 0f;

            float fullMultiplier = opaqueArea > 0d ? (float)(fullArea / opaqueArea) : 0f;
            float tightMultiplier = opaqueArea > 0d ? (float)(tightArea / opaqueArea) : 0f;
            float eightMultiplier = opaqueArea > 0d ? (float)(eightArea / opaqueArea) : 0f;

            var stats = new BakeStats
            {
                opaquePixels = (float)opaqueArea,
                fullQuadPixels = (float)fullArea,
                tightSlicePixels = (float)tightArea,
                eightSlicePixels = (float)eightArea,
                fullQuadMultiplier = fullMultiplier,
                tightSliceMultiplier = tightMultiplier,
                eightSliceMultiplier = eightMultiplier,
                tightSavings = tightSavings,
                eightSliceSavings = eightSavings,
                eightOverTightSavings = eightOverTight,
                recommendedSliceCount = eightOverTight >= EightOverTightRecommendThreshold ? EightSliceCount : 1,
            };

            stats.recommendation = stats.recommendedSliceCount == EightSliceCount
                ? string.Format(
                    "8-Slice saves {0:P1} over tight 1-Slice (x{1:F2} vs x{2:F2}, {3:P1} vs full quad); keep the 8-slice mesh.",
                    stats.eightOverTightSavings,
                    stats.eightSliceMultiplier,
                    stats.tightSliceMultiplier,
                    stats.eightSliceSavings)
                : string.Format(
                    "8-Slice saves only {0:P1} (< 15%) over tight 1-Slice (x{1:F2} vs x{2:F2}); use a 1-Slice mesh instead.",
                    stats.eightOverTightSavings,
                    stats.eightSliceMultiplier,
                    stats.tightSliceMultiplier);

            return stats;
        }

        private static bool TryGetSliceBounds(
            int[] rowMin,
            int[] rowMax,
            bool[] rowContent,
            float bandStart,
            float bandEnd,
            int padding,
            int tileSize,
            out int xMin,
            out int xMax,
            out float yMin,
            out float yMax)
        {
            if (tileSize <= 0 || bandEnd <= bandStart)
            {
                xMin = 1;
                xMax = 0;
                yMin = 1f;
                yMax = 0f;
                return false;
            }

            int scanStart = Mathf.Clamp(Mathf.FloorToInt(bandStart), 0, tileSize - 1);
            int scanEnd = Mathf.Clamp(Mathf.CeilToInt(bandEnd), scanStart + 1, tileSize);
            int minX = int.MaxValue;
            int maxX = -1;
            int firstY = int.MaxValue;
            int lastY = -1;
            for (int y = scanStart; y < scanEnd; y++)
            {
                if (!rowContent[y])
                    continue;
                if (rowMin[y] < minX)
                    minX = rowMin[y];
                if (rowMax[y] > maxX)
                    maxX = rowMax[y];
                if (y < firstY)
                    firstY = y;
                if (y > lastY)
                    lastY = y;
            }

            if (maxX < minX || maxX < 0 || lastY < firstY || lastY < 0)
            {
                xMin = 1;
                xMax = 0;
                yMin = 1f;
                yMax = 0f;
                return false;
            }

            int pad = Mathf.Max(0, padding);
            xMin = Mathf.Clamp(minX - pad, 0, tileSize - 1);
            xMax = Mathf.Clamp(maxX + pad, 0, tileSize - 1);
            yMin = Mathf.Clamp(firstY - pad, bandStart, bandEnd);
            yMax = Mathf.Clamp(lastY + 1 + pad, bandStart, bandEnd);
            return true;
        }

        private static Color32 EncodeBounds(
            int xMin,
            int xMax,
            int tileSize,
            float yMin,
            float yMax,
            float bandStart,
            float bandEnd)
        {
            // Half-open UV spans: RG in [0,1] across tile X, BA in [0,1] within fractional slice band [bandStart, bandEnd]; empty slices stay (255,0,255,0).
            float bandHeight = bandEnd - bandStart;
            float uMin = tileSize > 0 ? (float)xMin / tileSize : 0f;
            float uMax = tileSize > 0 ? (float)(xMax + 1) / tileSize : 0f;
            float vMin = bandHeight > 0f ? (yMin - bandStart) / bandHeight : 0f;
            float vMax = bandHeight > 0f ? (yMax - bandStart) / bandHeight : 0f;
            return new Color32(
                (byte)Mathf.Clamp(Mathf.FloorToInt(uMin * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.CeilToInt(uMax * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.FloorToInt(vMin * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.CeilToInt(vMax * 255f), 0, 255));
        }

        private static string SavePng(string folder, string fileName, Color32[] pixels, int width, bool linear)
        {
            string assetPath = folder + "/" + fileName;
            if (!BakeSettings.IsValidOutputFolder(assetPath))
                throw new ArgumentException("Generated textures must be inside Assets without '..'.", nameof(fileName));

            int height = pixels.Length / Mathf.Max(1, width);
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, linear);
            try
            {
                texture.SetPixels32(pixels);
                texture.Apply(false);
                byte[] png = texture.EncodeToPNG();
                File.WriteAllBytes(Path.GetFullPath(assetPath), png);
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return assetPath;
        }

        private static void ConfigureAlbedoImporter(string assetPath, BakeSettings settings)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.maxTextureSize = settings.atlasResolution;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipMapsPreserveCoverage = true;
            importer.alphaTestReferenceValue = settings.alphaCutoff;
            ApplyPlatformSettings(importer, settings, TextureImporterFormat.BC7);
            importer.SaveAndReimport();
        }

        private static void ConfigureLinearImporter(string assetPath, BakeSettings settings)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.maxTextureSize = settings.atlasResolution;
            importer.npotScale = TextureImporterNPOTScale.None;
            ApplyPlatformSettings(importer, settings, TextureImporterFormat.BC7);
            importer.SaveAndReimport();
        }

        private static void ConfigureLutImporter(string assetPath, int lutWidth)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = Mathf.NextPowerOfTwo(Mathf.Max(lutWidth, 512));
            importer.SaveAndReimport();
        }

        private static void ApplyPlatformSettings(TextureImporter importer, BakeSettings settings, TextureImporterFormat desktopFormat)
        {
            TextureImporterPlatformSettings defaultSettings = importer.GetDefaultPlatformTextureSettings();
            defaultSettings.format = TextureImporterFormat.Automatic;
            defaultSettings.maxTextureSize = settings.atlasResolution;
            defaultSettings.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SetPlatformTextureSettings(defaultSettings);

            TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
            android.overridden = settings.enableQuestOverride;
            android.maxTextureSize = settings.questAtlasResolution;
            android.format = TextureImporterFormat.ASTC_6x6;
            android.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SetPlatformTextureSettings(android);

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = true;
            standalone.maxTextureSize = settings.atlasResolution;
            standalone.format = desktopFormat;
            standalone.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SetPlatformTextureSettings(standalone);
        }

        private static string CreateMaterial(
            Shader outputShader,
            string outputFolder,
            string prefabName,
            BakeSettings settings,
            Vector3 boundsCenter,
            float radius,
            Texture2D albedo,
            Texture2D normalDepthAo,
            Texture2D mask,
            Texture2D sliceLut)
        {
            string materialPath = outputFolder + "/" + prefabName + "_Impostor.mat";
            Material material = new Material(outputShader)
            {
                name = prefabName + "_Impostor",
                enableInstancing = true,
            };

            try
            {
                material.SetTexture("_AlbedoAlphaAtlas", albedo);
                material.SetTexture("_NormalDepthAOAtlas", normalDepthAo);
                material.SetTexture("_SliceBoundsLUT", sliceLut);

                if (mask != null)
                {
                    material.SetTexture("_MaskAtlas", mask);
                    material.SetFloat("_UseMaskAtlas", 1f);
                    material.EnableKeyword("_USE_MASK_ATLAS");
                }
                else
                {
                    material.SetFloat("_UseMaskAtlas", 0f);
                    material.DisableKeyword("_USE_MASK_ATLAS");
                }

                material.SetFloat("_ChunkMode", 0f);
                material.DisableKeyword("_CHUNK_MODE");
                material.SetFloat("_UseLightVolumes", 1f);
                material.EnableKeyword("_USE_LIGHT_VOLUMES");

                material.SetFloat("_GridSize", settings.gridSize);
                material.SetFloat("_LowerHemisphereAngle", settings.EffectiveLowerHemisphereAngle);
                material.SetFloat("_ImpostorRadius", radius);
                material.SetVector("_BoundsCenter", boundsCenter);
                material.SetVector("_ImpostorBoundsCenter", boundsCenter);
                material.SetFloat("_Cutoff", settings.alphaCutoff);
                material.SetFloat("_AlphaCutoff", settings.alphaCutoff);
                material.SetFloat("_SphericalNormalBlend", settings.sphericalNormalBlend);

                var existing = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (existing != null)
                    AssetDatabase.DeleteAsset(materialPath);

                AssetDatabase.CreateAsset(material, materialPath);
                material = null;
            }
            finally
            {
                if (material != null)
                    Object.DestroyImmediate(material);
            }

            return materialPath;
        }
    }
}
