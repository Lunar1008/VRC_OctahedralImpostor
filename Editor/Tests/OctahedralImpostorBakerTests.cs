using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ImpostorSystem.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ImpostorSystem.Tests
{
    public class OctahedralImpostorBakerTests
    {
        private string root;

        [SetUp]
        public void SetUp()
        {
            root = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "ImpostorBakeTests_" + Guid.NewGuid().ToString("N")));
        }

        [TearDown]
        public void TearDown()
        {
            TextureImportHook.preprocess = null;
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            AssetDatabase.DeleteAsset(root);
        }

        [Test]
        public void SameNamedPrefabsBakeToSeparateOutputsKeyedBySourceGuid()
        {
            Material leaf = CreateSourceMaterial("Leaf");
            GameObject first = CreateSourcePrefab("A", "Tree", leaf);
            GameObject second = CreateSourcePrefab("B", "Tree", leaf);

            BakeResult firstResult = OctahedralImpostorBaker.Bake(first, Settings(2));
            BakeResult secondResult = OctahedralImpostorBaker.Bake(second, Settings(4));

            Assert.IsTrue(firstResult.success, firstResult.message);
            Assert.IsTrue(secondResult.success, secondResult.message);
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(first)), firstResult.sourceGuid);
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(second)), secondResult.sourceGuid);

            var firstMaterial = AssetDatabase.LoadAssetAtPath<Material>(firstResult.materialPath);
            var secondMaterial = AssetDatabase.LoadAssetAtPath<Material>(secondResult.materialPath);
            Assert.IsNotNull(firstMaterial);
            Assert.IsNotNull(secondMaterial);
            Assert.AreNotSame(firstMaterial, secondMaterial);
            Assert.AreEqual(2f, firstMaterial.GetFloat("_GridSize"));
            Assert.AreEqual(4f, secondMaterial.GetFloat("_GridSize"));
            Assert.AreEqual(firstResult.albedoAlphaPath, AssetDatabase.GetAssetPath(firstMaterial.GetTexture("_AlbedoAlphaAtlas")));
            Assert.AreEqual(secondResult.albedoAlphaPath, AssetDatabase.GetAssetPath(secondMaterial.GetTexture("_AlbedoAlphaAtlas")));
        }

        [Test]
        public void RenamedPrefabRebakesIntoTheSameOutputs()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(first.success, first.message);
            string outputFolder = Path.GetDirectoryName(first.materialPath);
            string[] filesBefore = Directory.GetFiles(outputFolder);
            string materialGuid = AssetDatabase.AssetPathToGUID(first.materialPath);

            Assert.IsEmpty(AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(prefab), "Pine"));
            BakeResult second = OctahedralImpostorBaker.Bake(prefab, Settings(4));

            Assert.IsTrue(second.success, second.message);
            Assert.AreEqual(first.materialPath, second.materialPath);
            Assert.AreEqual(first.albedoAlphaPath, second.albedoAlphaPath);
            Assert.AreEqual(first.normalDepthAoPath, second.normalDepthAoPath);
            Assert.AreEqual(first.sliceBoundsLutPath, second.sliceBoundsLutPath);
            Assert.AreEqual(materialGuid, AssetDatabase.AssetPathToGUID(second.materialPath));
            Assert.AreEqual(4f, AssetDatabase.LoadAssetAtPath<Material>(second.materialPath).GetFloat("_GridSize"));
            CollectionAssert.AreEquivalent(filesBefore, Directory.GetFiles(outputFolder));
        }

        [Test]
        public void RebakeKeepsMaterialReferencesAndUserSettings()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(first.success, first.message);

            var userColor = new Color(0.2f, 0.4f, 0.6f, 1f);
            var material = AssetDatabase.LoadAssetAtPath<Material>(first.materialPath);
            material.SetColor("_Color", userColor);
            material.SetFloat("_Cutoff", 0.3f);
            material.SetFloat("_UseLightVolumes", 0f);
            material.DisableKeyword("_USE_LIGHT_VOLUMES");
            material.renderQueue = 2460;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);

            string consumerPath = root + "/Consumer.prefab";
            var consumer = new GameObject("Consumer");
            try
            {
                consumer.AddComponent<MeshRenderer>().sharedMaterial = material;
                PrefabUtility.SaveAsPrefabAsset(consumer, consumerPath);
            }
            finally
            {
                Object.DestroyImmediate(consumer);
            }

            BakeResult second = OctahedralImpostorBaker.Bake(prefab, Settings(4));
            Assert.IsTrue(second.success, second.message);

            var rebaked = AssetDatabase.LoadAssetAtPath<Material>(second.materialPath);
            Assert.IsNotNull(rebaked);
            Assert.AreSame(rebaked, AssetDatabase.LoadAssetAtPath<GameObject>(consumerPath).GetComponent<MeshRenderer>().sharedMaterial);
            Assert.AreEqual(4f, rebaked.GetFloat("_GridSize"));
            Assert.AreEqual(second.albedoAlphaPath, AssetDatabase.GetAssetPath(rebaked.GetTexture("_AlbedoAlphaAtlas")));
            Assert.AreEqual(userColor, rebaked.GetColor("_Color"));
            Assert.AreEqual(0.3f, rebaked.GetFloat("_Cutoff"));
            Assert.IsFalse(rebaked.IsKeywordEnabled("_USE_LIGHT_VOLUMES"));
            Assert.AreEqual(2460, rebaked.renderQueue);
        }

        [Test]
        public void ImmediateRebakeAfterSavingAUserMaterialEditSucceeds()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(first.success, first.message);
            var material = AssetDatabase.LoadAssetAtPath<Material>(first.materialPath);
            material.SetFloat("_FarFadeEndDist", 123f);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();

            BakeResult second = OctahedralImpostorBaker.Bake(prefab, Settings(4));

            Assert.IsTrue(second.success, second.message);
            Assert.AreEqual(first.materialPath, second.materialPath);
            var rebaked = AssetDatabase.LoadAssetAtPath<Material>(second.materialPath);
            Assert.AreEqual(123f, rebaked.GetFloat("_FarFadeEndDist"));
            Assert.AreEqual(4f, rebaked.GetFloat("_GridSize"));
        }

        [Test]
        public void RebakeAppliesNewAlphaCutoffToUncustomizedMaterialCutoff()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeSettings settings = Settings(2);
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, settings);
            Assert.IsTrue(first.success, first.message);

            settings.alphaCutoff = 0.25f;
            BakeResult second = OctahedralImpostorBaker.Bake(prefab, settings);

            Assert.IsTrue(second.success, second.message);
            Assert.AreEqual(0.25f, AssetDatabase.LoadAssetAtPath<Material>(second.materialPath).GetFloat("_Cutoff"));
        }

        [Test]
        public void BakeWithoutRenderersFailsWithoutCreatingOutputs()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Empty", null);
            BakeSettings settings = Settings(2);

            BakeResult result = OctahedralImpostorBaker.Bake(prefab, settings);

            Assert.IsFalse(result.success);
            Assert.IsFalse(AssetDatabase.IsValidFolder(settings.outputFolder));
        }

        [Test]
        public void SceneObjectWithoutSourceAssetIsRejected()
        {
            GameObject sceneObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            try
            {
                BakeSettings settings = Settings(2);

                BakeResult result = OctahedralImpostorBaker.Bake(sceneObject, settings);

                Assert.IsFalse(result.success);
                Assert.IsFalse(AssetDatabase.IsValidFolder(settings.outputFolder));
            }
            finally
            {
                Object.DestroyImmediate(sceneObject);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ReadOnlyOutputFailsBeforeChangingAnyOutput(bool readOnlyMaterial)
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(first.success, first.message);
            Dictionary<string, byte[]> before = SnapshotOutputs(first);
            string readOnlyPath = readOnlyMaterial ? first.materialPath : first.sliceBoundsLutPath;
            File.SetAttributes(readOnlyPath, FileAttributes.ReadOnly);

            BakeResult second = OctahedralImpostorBaker.Bake(prefab, Settings(4));

            Assert.IsFalse(second.success);
            StringAssert.Contains(readOnlyPath, second.message);
            AssertUnchanged(before);
            Assert.AreEqual(2f, AssetDatabase.LoadAssetAtPath<Material>(first.materialPath).GetFloat("_GridSize"));
        }

        [Test]
        public void OutputHeldAgainstWritingFailsBeforeChangingAnyOutput()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(first.success, first.message);
            Dictionary<string, byte[]> before = SnapshotOutputs(first);

            BakeResult second;
            using (new FileStream(first.materialPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                second = OctahedralImpostorBaker.Bake(prefab, Settings(4));

            Assert.IsFalse(second.success);
            StringAssert.Contains(first.materialPath, second.message);
            AssertUnchanged(before);
            Assert.AreEqual(2f, AssetDatabase.LoadAssetAtPath<Material>(first.materialPath).GetFloat("_GridSize"));
        }

        [Test]
        public void MaterialPathOccupiedByAnotherAssetTypeIsNotReplaced()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeSettings settings = Settings(2);
            string guidFolder = settings.outputFolder + "/" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab));
            ImpostorMeshGenerator.EnsureAssetFolder(guidFolder);
            string materialPath = guidFolder + "/Impostor.mat";
            AssetDatabase.CreateAsset(new Texture2D(2, 2), materialPath);
            string occupantGuid = AssetDatabase.AssetPathToGUID(materialPath);

            BakeResult result = OctahedralImpostorBaker.Bake(prefab, settings);

            Assert.IsFalse(result.success);
            StringAssert.Contains(materialPath, result.message);
            Assert.AreEqual(typeof(Texture2D), AssetDatabase.GetMainAssetTypeAtPath(materialPath));
            Assert.AreEqual(occupantGuid, AssetDatabase.AssetPathToGUID(materialPath));
            CollectionAssert.AreEquivalent(new[] { "Impostor.mat", "Impostor.mat.meta" }, Directory.GetFiles(guidFolder).Select(Path.GetFileName));
        }

        [Test]
        public void MaterialSaveFailureRestoresThePreviousBake()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(first.success, first.message);
            Dictionary<string, byte[]> before = SnapshotOutputs(first);

            // Another process starts holding the material after the pre-bake checks, so only Unity's save can notice.
            FileStream materialLock = null;
            TextureImportHook.preprocess = (importer, assetPath) =>
            {
                if (assetPath == first.sliceBoundsLutPath && materialLock == null)
                    materialLock = new FileStream(first.materialPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            };
            LogAssert.ignoreFailingMessages = true;

            BakeResult second;
            try
            {
                second = OctahedralImpostorBaker.Bake(prefab, Settings(4));
            }
            finally
            {
                materialLock?.Dispose();
            }

            Assert.IsNotNull(materialLock, "The material lock was never taken, so the save failure was not exercised.");
            Assert.IsFalse(second.success);
            StringAssert.Contains(first.materialPath, second.message);
            AssertUnchanged(before);
            Assert.AreEqual(2f, AssetDatabase.LoadAssetAtPath<Material>(first.materialPath).GetFloat("_GridSize"));

            AssetDatabase.SaveAssets();
            AssertUnchanged(before);
        }

        [Test]
        public void LutImportRuleCaughtByStagingKeepsThePreviousLutValid()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(first.success, first.message);
            Dictionary<string, byte[]> before = SnapshotOutputs(first);
            string lutFileName = Path.GetFileName(first.sliceBoundsLutPath);
            TextureImportHook.preprocess = (importer, assetPath) =>
            {
                if (Path.GetFileName(assetPath) == lutFileName)
                    importer.filterMode = FilterMode.Bilinear;
            };

            LogAssert.Expect(LogType.Exception, new Regex("Slice bounds LUT imported as"));
            BakeResult second = OctahedralImpostorBaker.Bake(prefab, Settings(4));

            Assert.IsFalse(second.success);
            AssertUnchanged(before);
            AssertLutUsable(first.sliceBoundsLutPath, 4);
        }

        [Test]
        public void LutImportRuleOnTheOutputPathReportsThatThePreviousLutCannotBeRestored()
        {
            GameObject prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            BakeResult first = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(first.success, first.message);
            Dictionary<string, byte[]> before = SnapshotOutputs(first);
            // The rule also rewrites the LUT's import settings whenever it re-imports, so only its pixels can come back.
            before.Remove(first.sliceBoundsLutPath + ".meta");
            TextureImportHook.preprocess = (importer, assetPath) =>
            {
                if (assetPath == first.sliceBoundsLutPath)
                    importer.filterMode = FilterMode.Bilinear;
            };

            LogAssert.Expect(LogType.Exception, new Regex("Slice bounds LUT imported as"));
            BakeResult second = OctahedralImpostorBaker.Bake(prefab, Settings(4));

            Assert.IsFalse(second.success);
            StringAssert.Contains(first.sliceBoundsLutPath + " could not be restored", second.message);
            Assert.AreEqual(FilterMode.Bilinear, AssetDatabase.LoadAssetAtPath<Texture2D>(first.sliceBoundsLutPath).filterMode);
            AssertUnchanged(before);
        }

        [Test]
        public void CaptureAppliesTheSourceMainTextureTilingAndOffset()
        {
            var stripes = new Texture2D(2, 1, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            stripes.SetPixels32(new[] { new Color32(255, 0, 0, 255), new Color32(0, 255, 0, 255) });
            stripes.Apply();
            AssetDatabase.CreateAsset(stripes, root + "/Stripes.asset");

            // Scale 0.5 / offset 0.5 maps the whole quad onto the green right texel; ignoring the transform shows the red one.
            Material leaf = CreateSourceMaterial("Leaf");
            leaf.SetTexture("_MainTex", stripes);
            leaf.SetTextureScale("_MainTex", new Vector2(0.5f, 1f));
            leaf.SetTextureOffset("_MainTex", new Vector2(0.5f, 0f));
            EditorUtility.SetDirty(leaf);
            AssetDatabase.SaveAssetIfDirty(leaf);

            BakeResult result = OctahedralImpostorBaker.Bake(CreateSourcePrefab("Source", "Tree", leaf), Settings(2));
            Assert.IsTrue(result.success, result.message);

            var atlas = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(atlas.LoadImage(File.ReadAllBytes(result.albedoAlphaPath)));
                Color32[] covered = atlas.GetPixels32().Where(pixel => pixel.a >= 128).ToArray();
                Assert.IsNotEmpty(covered);
                Assert.IsTrue(covered.All(pixel => pixel.g > pixel.r), "The albedo atlas contains the texel hidden by the source tiling and offset.");
            }
            finally
            {
                Object.DestroyImmediate(atlas);
            }
        }

        [TestCase(0f, false)]
        [TestCase(1f, true)]
        public void SnowFoliageSourceBakesItsSnowOntoUpwardFacingSurfaces(float snowAmount, bool expectSnow)
        {
            var leaf = new Material(Shader.Find(OctahedralImpostorBaker.SnowFoliageShaderName)) { color = Color.red };
            leaf.SetFloat("_SnowAmount", snowAmount);
            leaf.SetFloat("_SnowSharpness", 16f);
            leaf.SetColor("_SnowColor", Color.blue);
            AssetDatabase.CreateAsset(leaf, root + "/SnowLeaf.mat");

            var source = new GameObject("SnowTree");
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.transform.SetParent(source.transform, false);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // The quad faces straight up.
            quad.GetComponent<MeshRenderer>().sharedMaterial = leaf;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(source, root + "/SnowTree.prefab");
            Object.DestroyImmediate(source);

            BakeResult result = OctahedralImpostorBaker.Bake(prefab, Settings(2));
            Assert.IsTrue(result.success, result.message);

            var atlas = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(atlas.LoadImage(File.ReadAllBytes(result.albedoAlphaPath)));
                Color32[] covered = atlas.GetPixels32().Where(pixel => pixel.a >= 128).ToArray();
                Assert.IsNotEmpty(covered);
                Assert.IsTrue(covered.All(pixel => pixel.b > pixel.r == expectSnow), expectSnow
                    ? "The upward-facing surface was baked without the source material's snow."
                    : "Snow appeared in the bake although the source material has no snow.");
            }
            finally
            {
                Object.DestroyImmediate(atlas);
            }
        }

        private BakeSettings Settings(int gridSize)
        {
            BakeSettings settings = BakeSettings.Default;
            settings.gridSize = gridSize;
            settings.atlasResolution = BakeSettings.MinAtlasResolution;
            settings.enableQuestOverride = false;
            settings.outputFolder = root + "/Baked";
            return settings;
        }

        [Test]
        public void ForeignOutlineAndFailedOutlineImportLeaveTheLastBakeIntact()
        {
            var prefab = CreateSourcePrefab("Source", "Tree", CreateSourceMaterial("Leaf"));
            var settings = Settings(2);
            var first = OctahedralImpostorBaker.Bake(prefab, settings);
            Assert.IsTrue(first.success, first.message);
            var snapshot = SnapshotOutputs(first);
            string path = Path.GetDirectoryName(first.materialPath).Replace('\\', '/') + "/RadialOutline.png";
            AssetDatabase.CopyAsset(first.sliceBoundsLutPath, path);
            byte[] foreign = File.ReadAllBytes(path);
            settings.topology = SilhouetteTopology.Radial16Fan;
            Assert.IsFalse(OctahedralImpostorBaker.Bake(prefab, settings).success);
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(path));
            AssertUnchanged(snapshot);
            AssetDatabase.DeleteAsset(path);

            TextureImportHook.preprocess = (importer, assetPath) =>
            {
                if (assetPath == path) importer.filterMode = FilterMode.Bilinear;
            };
            LogAssert.Expect(LogType.Exception, new Regex("방사형 외곽선 형식"));
            Assert.IsFalse(OctahedralImpostorBaker.Bake(prefab, settings).success);
            AssertUnchanged(snapshot);
            Assert.IsFalse(File.Exists(path));
        }

        private Material CreateSourceMaterial(string name)
        {
            var material = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(material, root + "/" + name + ".mat");
            return material;
        }

        private GameObject CreateSourcePrefab(string folderName, string prefabName, Material material)
        {
            string folder = root + "/" + folderName;
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(root, folderName);

            var source = new GameObject(prefabName);
            try
            {
                if (material != null)
                {
                    GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.transform.SetParent(source.transform, false);
                    quad.GetComponent<MeshRenderer>().sharedMaterial = material;
                }

                return PrefabUtility.SaveAsPrefabAsset(source, folder + "/" + prefabName + ".prefab");
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        // The shader reads slice bounds from exact LUT texels: one texel per view, unfiltered, unmipped, linear 8-bit RGBA.
        private static void AssertLutUsable(string lutPath, int viewCount)
        {
            var lut = AssetDatabase.LoadAssetAtPath<Texture2D>(lutPath);
            Assert.IsNotNull(lut);
            Assert.AreEqual(viewCount, lut.width);
            Assert.AreEqual(FilterMode.Point, lut.filterMode);
            Assert.AreEqual(1, lut.mipmapCount);
            Assert.AreEqual(GraphicsFormat.R8G8B8A8_UNorm, lut.graphicsFormat);
        }

        private static Dictionary<string, byte[]> SnapshotOutputs(BakeResult result)
        {
            var files = new Dictionary<string, byte[]>();
            foreach (string assetPath in new[] { result.albedoAlphaPath, result.normalDepthAoPath, result.sliceBoundsLutPath, result.materialPath })
            {
                files[assetPath] = File.ReadAllBytes(assetPath);
                files[assetPath + ".meta"] = File.ReadAllBytes(assetPath + ".meta");
            }

            return files;
        }

        private static void AssertUnchanged(Dictionary<string, byte[]> snapshot)
        {
            foreach (KeyValuePair<string, byte[]> file in snapshot)
                Assert.IsTrue(file.Value.SequenceEqual(File.ReadAllBytes(file.Key)), file.Key + " differs from the previous bake.");
        }
    }

    internal sealed class TextureImportHook : AssetPostprocessor
    {
        internal static Action<TextureImporter, string> preprocess;

        private void OnPreprocessTexture()
        {
            preprocess?.Invoke((TextureImporter)assetImporter, assetPath);
        }
    }
}
