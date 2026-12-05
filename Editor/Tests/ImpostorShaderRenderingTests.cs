using System.Collections.Generic;
using System.Linq;
using ImpostorSystem.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ImpostorSystem.Tests
{
    public class ImpostorShaderRenderingTests
    {
        private const string ImpostorShaderName = "Octahedral Impostor/8-Slice";
        private const int TargetSize = 64;
        private const int Center = TargetSize / 2;
        private const float Radius = 1f;
        private const float FieldOfView = 60f;

        private static readonly int MirrorModeId = Shader.PropertyToID("_VRChatMirrorMode");
        private static readonly int MirrorCameraPosId = Shader.PropertyToID("_VRChatMirrorCameraPos");

        private readonly List<Object> created = new List<Object>();
        private Scene scene;
        private bool previousAsyncCompilation;
        private float previousMirrorMode;
        private Vector4 previousMirrorCameraPos;

        [SetUp]
        public void SetUp()
        {
            previousAsyncCompilation = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            previousMirrorMode = Shader.GetGlobalFloat(MirrorModeId);
            previousMirrorCameraPos = Shader.GetGlobalVector(MirrorCameraPosId);
            scene = EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(scene);
            RenderTexture.active = null;
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] is RenderTexture target)
                    target.Release();
                if (created[i] != null)
                    Object.DestroyImmediate(created[i]);
            }

            created.Clear();
            Shader.SetGlobalFloat(MirrorModeId, previousMirrorMode);
            Shader.SetGlobalVector(MirrorCameraPosId, previousMirrorCameraPos);
            ShaderUtil.allowAsyncCompilation = previousAsyncCompilation;
        }

        // The baked depth (0 = radius behind the bounds center) is measured in prefab units along the view axis, so under
        // a nonuniform transform only the scale along that axis (z = 1 here) may stretch it, not the largest one (x = 3).
        [TestCase(0.75f, true)]
        [TestCase(1.25f, false)]
        public void PixelDepthOffsetFollowsTheTransformScaleAlongTheViewAxis(float markerDistanceBehindCenter, bool markerVisible)
        {
            Material material = CreateImpostorMaterial(2, 0f);
            material.EnableKeyword("_ENABLE_PDO");
            material.SetFloat("_EnablePdo", 1f);
            material.SetFloat("_PdoStrength", 1f);
            material.SetFloat("_FixedSliceLevel", 1f);
            CreateImpostor(material, Vector3.zero, new Vector3(3f, 1f, 1f));
            CreateMarker(new Vector3(0f, 0f, markerDistanceBehindCenter * Radius));
            Camera camera = CreateCamera(new Vector3(0f, 0f, -8f), Vector3.zero);

            camera.Render();
            Color pixel = ReadPixel(camera.targetTexture, Center, Center);

            Assert.That(IsMarker(pixel), Is.EqualTo(markerVisible), "Center pixel " + pixel);
        }

        // VRChat renders a mirror viewed in VR one eye at a time; both eye renders must show the same frames and slices.
        [TestCase(1f)]
        [TestCase(3f)]
        public void MirrorEyesRenderedOneAtATimeSelectTheSameFramesAndSlices(float debugView)
        {
            Vector3 centerEye = Vector3.zero;
            Vector3 eyeOffset = new Vector3(0.5f, 0f, 0f);
            Vector3 target = new Vector3(2f, -1f, 2f);
            Material material = CreateImpostorMaterial(8, 1f);
            material.EnableKeyword("_IMPOSTOR_DEBUG_VIEW");
            material.SetFloat("_DebugView", debugView);
            material.SetFloat("_FixedSliceLevel", 0f);
            material.SetFloat("_MaxSlices", 8f);
            // Places the 4/8 slice switch between the two eye distances, with the center eye on the 8-slice side.
            float centerHeightPx = Radius / Mathf.Tan(0.5f * FieldOfView * Mathf.Deg2Rad) * TargetSize / Vector3.Distance(centerEye, target);
            material.SetFloat("_SliceMinPx", centerHeightPx / 8.5f);
            CreateImpostor(material, target, Vector3.one);
            Shader.SetGlobalFloat(MirrorModeId, 1f);
            Shader.SetGlobalVector(MirrorCameraPosId, centerEye);

            Camera leftEye = CreateCamera(centerEye - eyeOffset, target);
            leftEye.Render();
            Color left = ReadPixel(leftEye.targetTexture, Center, Center);
            Camera rightEye = CreateCamera(centerEye + eyeOffset, target);
            rightEye.Render();
            Color right = ReadPixel(rightEye.targetTexture, Center, Center);

            Assert.That(left.a, Is.GreaterThan(0.5f), "The impostor must cover the left eye center pixel.");
            Assert.That(new[] { right.r, right.g, right.b }, Is.EqualTo(new[] { left.r, left.g, left.b }).Within(2f / 255f),
                "Left " + left + " right " + right);
        }

        // The ShadowCaster pass also renders the camera depth texture, which must reproduce the forward depth even for an
        // orthographic camera that looks along the shadowing directional light.
        [Test]
        public void CameraDepthTextureMatchesForwardDepthForOrthographicCameraAlignedWithLight()
        {
            Quaternion lightRotation = Quaternion.Euler(50f, 30f, 0f);
            CreateLight(LightType.Directional, Vector3.zero, lightRotation);
            Material material = CreateImpostorMaterial(2, 1f);
            material.SetFloat("_FixedSliceLevel", 1f);
            CreateImpostor(material, Vector3.zero, Vector3.one);
            Camera camera = CreateCamera(lightRotation * Vector3.back * 10f, Vector3.zero);
            camera.orthographic = true;
            camera.orthographicSize = 2f;
            camera.depthTextureMode = DepthTextureMode.Depth;

            RenderTexture color = Track(new RenderTexture(TargetSize, TargetSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear));
            RenderTexture depth = Track(new RenderTexture(TargetSize, TargetSize, 24, RenderTextureFormat.Depth));
            camera.targetTexture = null;
            camera.SetTargetBuffers(color.colorBuffer, depth.depthBuffer);
            RenderTexture depthTextureCopy = CreateFloatTarget();
            using (var copy = new CommandBuffer { name = "Copy camera depth texture" })
            {
                copy.Blit(BuiltinRenderTextureType.Depth, depthTextureCopy);
                camera.AddCommandBuffer(CameraEvent.AfterDepthTexture, copy);
                camera.Render();
                camera.RemoveCommandBuffer(CameraEvent.AfterDepthTexture, copy);
            }

            RenderTexture forwardCopy = CreateFloatTarget();
            Graphics.Blit(depth, forwardCopy);
            float forwardDepth = ReadPixel(forwardCopy, Center, Center).r;
            float depthTextureDepth = ReadPixel(depthTextureCopy, Center, Center).r;

            Assert.That(forwardDepth, Is.InRange(1e-4f, 1f - 1e-4f), "The impostor must cover the center pixel.");
            Assert.That(depthTextureDepth, Is.EqualTo(forwardDepth).Within(1e-3f));
        }

        // Light shadow maps keep the light-facing billboard: under a light shining straight down the impostor's shadow
        // covers its footprint, while a billboard facing the low camera would only cast a thin sliver. Lights with zero
        // depth and normal bias must cast the same way.
        [TestCase(LightType.Directional, false)]
        [TestCase(LightType.Directional, true)]
        [TestCase(LightType.Spot, false)]
        [TestCase(LightType.Spot, true)]
        public void LightShadowMapsUseTheLightFacingBillboard(LightType lightType, bool zeroBias)
        {
            Light light = CreateLight(lightType, new Vector3(0f, 6f, 0f), Quaternion.Euler(90f, 0f, 0f));
            if (zeroBias)
            {
                light.shadowBias = 0f;
                light.shadowNormalBias = 0f;
            }

            Material material = CreateImpostorMaterial(2, 1f);
            material.SetFloat("_FixedSliceLevel", 1f);
            CreateImpostor(material, Vector3.zero, Vector3.one).shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            const float groundHeight = -1.5f;
            CreateGround(groundHeight);
            Vector3 underImpostor = new Vector3(0f, groundHeight, 0.6f * Radius);
            Vector3 openGround = new Vector3(3.5f * Radius, groundHeight, 0.6f * Radius);
            Camera camera = CreateCamera(new Vector3(0f, 1f, -8f), underImpostor);

            camera.Render();
            float shadowed = Luminance(ReadWorldPoint(camera, underImpostor));
            float lit = Luminance(ReadWorldPoint(camera, openGround));

            Assert.That(lit, Is.GreaterThan(0.25f), "The open ground must be lit.");
            Assert.That(shadowed, Is.LessThan(0.5f * lit));
        }

        private Material CreateImpostorMaterial(int grid, float depth01)
        {
            Shader shader = Shader.Find(ImpostorShaderName);
            Assert.That(shader, Is.Not.Null, ImpostorShaderName + " was not found.");
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, ImpostorShaderName + " has compile errors.");

            int atlasSize = grid * 16;
            var material = Track(new Material(shader));
            material.SetTexture("_AlbedoAlphaAtlas", CreateSolidTexture(atlasSize, atlasSize, Color.white, false, FilterMode.Bilinear));
            material.SetTexture("_NormalDepthAOAtlas", CreateSolidTexture(atlasSize, atlasSize, new Color(0.5f, 0.5f, depth01, 1f), true, FilterMode.Bilinear));
            material.SetTexture("_SliceBoundsLUT", CreateSolidTexture(grid * grid, 15, new Color(0f, 1f, 0f, 1f), true, FilterMode.Point));
            material.SetFloat("_GridSize", grid);
            material.SetFloat("_ImpostorRadius", Radius);
            material.SetVector("_BoundsCenter", Vector4.zero);
            material.SetFloat("_Cutoff", 0.5f);
            return material;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RadialFansKeepEveryFullQuadSilhouettePixelAcrossFrameAndQualityTransitions(bool lowerHemisphere)
        {
            using (var assets = new ImpostorTestAssets())
            {
                BakeSettings settings = BakeSettings.Default;
                settings.gridSize = 6;
                settings.atlasResolution = 1024;
                settings.outputFolder = assets.Folder;
                settings.boundsPaddingPixels = 0;
                settings.enableLowerHemisphere = lowerHemisphere;
                settings.lowerHemisphereAngle = 60f;
                settings.topology = SilhouetteTopology.Radial16Fan;
                BakeResult result = OctahedralImpostorBaker.Bake(assets.CreateAsymmetricTree(), settings);
                Assert.IsTrue(result.success, result.message);
                var baked = AssetDatabase.LoadAssetAtPath<Material>(result.materialPath);
                var fan = Track(new Material(baked));
                var strips = Track(new Material(baked));
                strips.SetFloat("_RadialTopology", 0);
                strips.SetFloat("_FixedSliceLevel", 8);
                var reference = Track(new Material(strips));
                reference.SetFloat("_FixedSliceLevel", 1);
                reference.SetTexture("_SliceBoundsLUT", CreateSolidTexture(settings.ViewCount, 15, new Color(0, 1, 0, 1), true, FilterMode.Point));
                MeshRenderer renderer = CreateImpostor(fan, Vector3.zero, Vector3.one);
                var filter = renderer.GetComponent<MeshFilter>();
                Mesh stripMesh = filter.sharedMesh;
                Mesh quad = Track(ImpostorMeshGenerator.CreateMesh(1));
                var fanMesh = Track(new Mesh());
                ImpostorMeshGenerator.WriteFanMesh(fanMesh, 8, result.boundsCenter, result.radius);
                stripMesh.bounds = quad.bounds = fanMesh.bounds;
                Camera camera = CreateCamera(Vector3.back * 8, result.boundsCenter);
                const int size = 256;
                camera.targetTexture = Track(new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear));
                var readback = Track(new Texture2D(size, size, TextureFormat.RGBA32, false, true));
                Texture atlas = baked.GetTexture("_AlbedoAlphaAtlas");
                Texture solid = CreateSolidTexture(atlas.width, atlas.height, Color.white, false, FilterMode.Bilinear);
                float minY = settings.LowerHemisphereMinY;
                var views = new List<Vector3> { Vector3.back, new Vector3(0.8f, 0.4f, 0.3f), Vector3.up,
                    new Vector3(-0.045f, 1, 0.01f), ImpostorBakeMath.DecodeHemiOct(new Vector2(0.70f, 0.5332f), minY),
                    ImpostorBakeMath.DecodeHemiOct(new Vector2(0.70f, 0.5335f), minY) };
                if (lowerHemisphere)
                {
                    views.Add(new Vector3(0.5f, minY, 0f));
                    views.Add(ImpostorBakeMath.DecodeHemiOct(new Vector2(0.91f, 0.7432f), minY));
                    views.Add(ImpostorBakeMath.DecodeHemiOct(new Vector2(0.91f, 0.7435f), minY));
                }
                int fanArea = 0, stripArea = 0, quadArea = 0;
                foreach (Vector3 view in views)
                {
                    camera.transform.position = result.boundsCenter + view.normalized * (result.radius * 3.2f);
                    camera.transform.rotation = ImpostorBakeMath.ComputeCaptureBasis(view.normalized).rotation;
                    Color32[] expected = DrawMask(camera, filter, renderer, quad, reference, readback);
                    Assert.Greater(expected.Count(p => p.a > 0), 200, view.ToString());
                    foreach (int level in new[] { 8, 4, 2, 1 })
                    {
                        fan.SetFloat("_FixedSliceLevel", level);
                        Color32[] actual = DrawMask(camera, filter, renderer, fanMesh, fan, readback);
                        int clipped = 0;
                        for (int i = 0; i < expected.Length; i++)
                            if (expected[i].a != 0 && actual[i].a == 0) clipped++;
                        Assert.AreEqual(0, clipped, $"view {view}, quality {level}");
                    }
                    fan.SetFloat("_FixedSliceLevel", 8);
                    foreach (var m in new[] { fan, strips, reference }) m.SetTexture("_AlbedoAlphaAtlas", solid);
                    Color32[] high = DrawMask(camera, filter, renderer, fanMesh, fan, readback);
                    fanArea += high.Count(p => p.a != 0);
                    stripArea += DrawMask(camera, filter, renderer, stripMesh, strips, readback).Count(p => p.a != 0);
                    Color32[] full = DrawMask(camera, filter, renderer, quad, reference, readback);
                    quadArea += full.Count(p => p.a != 0);
                    if (view == Vector3.back)
                    {
                        string[] globals = { "_UdonImpostorOverrideEnabled", "_UdonImpostorMaxSlices", "_UdonImpostorMinSlicePx" };
                        float[] previous = globals.Select(Shader.GetGlobalFloat).ToArray();
                        try
                        {
                            fan.SetFloat("_FixedSliceLevel", 0);
                            fan.SetFloat("_MaxSlices", 1);
                            Shader.SetGlobalFloat(globals[0], 1);
                            Shader.SetGlobalFloat(globals[1], 8);
                            Shader.SetGlobalFloat(globals[2], 1);
                            CollectionAssert.AreEqual(high.Select(p => p.a), DrawMask(camera, filter, renderer, fanMesh, fan, readback).Select(p => p.a));
                            Shader.SetGlobalFloat(globals[1], 1);
                            CollectionAssert.AreEqual(full.Select(p => p.a), DrawMask(camera, filter, renderer, fanMesh, fan, readback).Select(p => p.a));
                            Shader.SetGlobalFloat(globals[1], 8);
                            Shader.SetGlobalFloat(globals[2], 999);
                            CollectionAssert.AreEqual(full.Select(p => p.a), DrawMask(camera, filter, renderer, fanMesh, fan, readback).Select(p => p.a));
                        }
                        finally
                        {
                            for (int i = 0; i < globals.Length; i++) Shader.SetGlobalFloat(globals[i], previous[i]);
                            fan.SetFloat("_MaxSlices", 8);
                        }
                    }
                    foreach (var m in new[] { fan, strips, reference }) m.SetTexture("_AlbedoAlphaAtlas", atlas);
                }
                Assert.Less(fanArea, quadArea, "The outline must remove empty billboard area.");
                Debug.Log($"Test tree raster area, {views.Count} 256x256 views: radial {fanArea}, strip {stripArea}, full quad {quadArea} pixels.");
            }
        }

        static Color32[] DrawMask(Camera camera, MeshFilter filter, Renderer renderer, Mesh mesh, Material material, Texture2D readback)
        {
            filter.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            return ReadMask(camera, readback);
        }

        static Color32[] ReadMask(Camera camera, Texture2D readback)
        {
            camera.Render();
            RenderTexture.active = camera.targetTexture;
            readback.ReadPixels(new Rect(0, 0, readback.width, readback.height), 0, 0);
            RenderTexture.active = null;
            return readback.GetPixels32();
        }

        [Test]
        public void RadialRebakeKeepsRenderersUsingSharedStripMeshesVisible()
        {
            using (var assets = new ImpostorTestAssets())
            {
                var settings = BakeSettings.Default;
                settings.gridSize = 4;
                settings.atlasResolution = 256;
                settings.outputFolder = assets.Folder;
                GameObject tree = assets.CreateAsymmetricTree();
                BakeResult strip = OctahedralImpostorBaker.Bake(tree, settings);
                Assert.IsTrue(strip.success, strip.message);
                Material material = AssetDatabase.LoadAssetAtPath<Material>(strip.materialPath);
                material.SetFloat("_FixedSliceLevel", 8);
                Camera camera = CreateCamera(strip.boundsCenter + Vector3.back * (strip.radius * 3), strip.boundsCenter);
                var readback = Track(new Texture2D(TargetSize, TargetSize, TextureFormat.RGBA32, false, true));
                var renderers = new List<MeshRenderer>();
                foreach (int count in new[] { 8, 4, 2 })
                {
                    MeshRenderer renderer = CreateImpostor(material, Vector3.zero, Vector3.one);
                    renderer.GetComponent<MeshFilter>().sharedMesh = ImpostorMeshGenerator.EnsureSharedMesh(assets.Folder + "/Meshes", count);
                    renderer.enabled = false;
                    renderers.Add(renderer);
                }
                var masks = new List<byte[]>();
                foreach (MeshRenderer renderer in renderers)
                {
                    renderer.enabled = true;
                    byte[] mask = ReadMask(camera, readback).Select(p => p.a).ToArray();
                    Assert.IsTrue(mask.Any(a => a != 0));
                    masks.Add(mask);
                    renderer.enabled = false;
                }

                settings.topology = SilhouetteTopology.Radial16Fan;
                BakeResult radial = OctahedralImpostorBaker.Bake(tree, settings);
                Assert.IsTrue(radial.success, radial.message);
                for (int i = 0; i < renderers.Count; i++)
                {
                    renderers[i].enabled = true;
                    Assert.AreEqual(settings.topology, ImpostorMaterialContract.GetBakedTopology(renderers[i].sharedMaterial));
                    CollectionAssert.AreEqual(masks[i], ReadMask(camera, readback).Select(p => p.a));
                    renderers[i].enabled = false;
                }
            }
        }

        [Test]
        public void FilteredAlphaCrossingAnAtlasSeamIsNotCutOffByAnEmptyFrameOutline()
        {
            const int grid = 3, tile = 30, width = grid * tile;
            var material = CreateImpostorMaterial(grid, 1f);
            var pixels = new Color32[width * width];
            for (int y = 0; y < tile; y++)
                pixels[(tile + y) * width + 2 * tile] = new Color32(255, 255, 255, 255);
            var outline = CreateSolidTexture(grid * grid, ImpostorRadialOutline.Rows, Color.clear, true, FilterMode.Point);
            outline.SetPixels32(ImpostorRadialOutline.Build(pixels, grid, tile, 0));
            outline.Apply();
            var atlas = CreateSolidTexture(width, width, Color.clear, false, FilterMode.Bilinear);
            // A block straddling the seam can carry alpha into the otherwise empty centre frame.
            for (int y = 0; y < tile; y++)
                pixels[(tile + y) * width + 2 * tile - 1] = new Color32(255, 255, 255, 255);
            atlas.SetPixels32(pixels);
            atlas.Apply();
            material.SetTexture("_AlbedoAlphaAtlas", atlas);
            material.SetFloat("_FixedSliceLevel", 8);
            Material fan = Track(new Material(material));
            fan.SetFloat("_RadialTopology", 1);
            fan.SetTexture("_RadialOutline", outline);
            var renderer = CreateImpostor(fan, Vector3.zero, Vector3.one);
            var filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = Track(new Mesh());
            ImpostorMeshGenerator.WriteFanMesh(mesh, 8, Vector3.zero, 1);
            Camera camera = CreateCamera(Vector3.up * 4, Vector3.zero);
            camera.orthographic = true;
            camera.orthographicSize = 1.1f;
            var readback = Track(new Texture2D(TargetSize, TargetSize, TextureFormat.RGBA32, false, true));
            var expected = DrawMask(camera, filter, renderer, Track(ImpostorMeshGenerator.CreateMesh(1)), material, readback);
            var actual = DrawMask(camera, filter, renderer, mesh, fan, readback);
            Assert.IsTrue(expected.Any(p => p.a != 0));
            CollectionAssert.AreEqual(expected.Select(p => p.a), actual.Select(p => p.a));
        }

        [TestCase(UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x)]
        [TestCase(UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan)]
        public void AndroidChunkAndInstancedPassesCompile(UnityEditor.Rendering.ShaderCompilerPlatform platform)
        {
            var sub = ShaderUtil.GetShaderData(Shader.Find(ImpostorShaderName)).GetSubshader(0);
            for (int i = 0; i < sub.PassCount; i++)
            {
                var pass = sub.GetPass(i);
                string light = i == 2 ? "SHADOWS_DEPTH" : "DIRECTIONAL";
                foreach (string geometry in new[] { "_CHUNK_MODE", "INSTANCING_ON" })
                    foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                    {
                        var variant = pass.CompileVariant(stage, new[] { geometry, light, "_USE_LIGHT_VOLUMES", "_ENABLE_PDO" },
                            platform, BuildTarget.Android);
                        Assert.IsTrue(variant.Success, $"{i} {geometry} {stage}: " +
                            string.Join("\n", variant.Messages.Select(m => m.message)));
                    }
            }
        }

        [Test]
        public void SnowFoliageShaderCompilesWithoutErrors()
        {
            Shader shader = Shader.Find(OctahedralImpostorBaker.SnowFoliageShaderName);
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader),
                string.Join("\n", ShaderUtil.GetShaderMessages(shader).Select(m => m.message)));
        }

        private Texture2D CreateSolidTexture(int width, int height, Color color, bool linear, FilterMode filter)
        {
            var texture = Track(new Texture2D(width, height, TextureFormat.RGBA32, false, linear)
            {
                filterMode = filter,
                wrapMode = TextureWrapMode.Clamp,
            });
            var pixels = new Color32[width * height];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = color;
            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }

        private MeshRenderer CreateImpostor(Material material, Vector3 position, Vector3 scale)
        {
            GameObject impostor = CreateObject("Impostor");
            impostor.transform.position = position;
            impostor.transform.localScale = scale;
            impostor.AddComponent<MeshFilter>().sharedMesh = Track(ImpostorMeshGenerator.CreateMesh(8));
            var renderer = impostor.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        private void CreateMarker(Vector3 position)
        {
            var material = Track(new Material(Shader.Find("Unlit/Color")));
            material.color = Color.magenta;
            CreateQuad("Marker", position, Quaternion.identity, 0.5f, material);
        }

        private void CreateGround(float height)
        {
            var material = Track(new Material(Shader.Find("Standard")));
            material.color = Color.white;
            CreateQuad("Ground", new Vector3(0f, height, 0f), Quaternion.Euler(90f, 0f, 0f), 20f, material).shadowCastingMode = ShadowCastingMode.Off;
        }

        private MeshRenderer CreateQuad(string name, Vector3 position, Quaternion rotation, float size, Material material)
        {
            GameObject quad = CreateObject(name);
            quad.transform.SetPositionAndRotation(position, rotation);
            quad.transform.localScale = Vector3.one * size;
            quad.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderer = quad.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        private Light CreateLight(LightType type, Vector3 position, Quaternion rotation)
        {
            GameObject lightObject = CreateObject(type + " Light");
            lightObject.transform.SetPositionAndRotation(position, rotation);
            var light = lightObject.AddComponent<Light>();
            light.type = type;
            light.color = Color.white;
            light.intensity = type == LightType.Directional ? 1f : 8f;
            light.range = 20f;
            light.spotAngle = 90f;
            light.shadows = LightShadows.Hard;
            light.shadowStrength = 1f;
            return light;
        }

        private Camera CreateCamera(Vector3 position, Vector3 lookAt)
        {
            GameObject cameraObject = CreateObject("Camera");
            cameraObject.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.scene = scene;
            camera.renderingPath = RenderingPath.Forward;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.useOcclusionCulling = false;
            camera.fieldOfView = FieldOfView;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 30f;
            camera.targetTexture = Track(new RenderTexture(TargetSize, TargetSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear));
            return camera;
        }

        private GameObject CreateObject(string name)
        {
            var gameObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            return gameObject;
        }

        private RenderTexture CreateFloatTarget()
        {
            return Track(new RenderTexture(TargetSize, TargetSize, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear));
        }

        private T Track<T>(T asset) where T : Object
        {
            asset.hideFlags = HideFlags.HideAndDontSave;
            created.Add(asset);
            return asset;
        }

        private Color ReadWorldPoint(Camera camera, Vector3 worldPoint)
        {
            Vector3 screen = camera.WorldToScreenPoint(worldPoint);
            return ReadPixel(camera.targetTexture, Mathf.FloorToInt(screen.x), Mathf.FloorToInt(screen.y));
        }

        private static Color ReadPixel(RenderTexture source, int x, int y)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            bool isFloat = source.format == RenderTextureFormat.RFloat;
            var readback = new Texture2D(1, 1, isFloat ? TextureFormat.RFloat : TextureFormat.RGBA32, false, true);
            readback.ReadPixels(new Rect(x, y, 1, 1), 0, 0, false);
            readback.Apply(false);
            Color pixel = readback.GetPixel(0, 0);
            RenderTexture.active = previous;
            Object.DestroyImmediate(readback);
            return pixel;
        }

        private static bool IsMarker(Color pixel)
        {
            return pixel.r > 0.9f && pixel.g < 0.1f && pixel.b > 0.9f;
        }

        private static float Luminance(Color pixel)
        {
            return 0.299f * pixel.r + 0.587f * pixel.g + 0.114f * pixel.b;
        }
    }
}
