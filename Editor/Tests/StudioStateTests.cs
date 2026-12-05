using System.Linq;
using System.Reflection;
using ImpostorSystem.Editor;
using ImpostorSystem.EditorTools;
using NUnit.Framework;
using TriInspector;
using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.Tests
{
    public class StudioStateTests
    {
        ImpostorTestAssets assets;

        [SetUp]
        public void SetUp()
        {
            assets = new ImpostorTestAssets();
        }

        [TearDown]
        public void TearDown()
        {
            assets.Dispose();
        }

        [TestCase(StudioBakeState.Baked, false, false, StudioBuildState.None)]
        [TestCase(StudioBakeState.Baked, true, false, StudioBuildState.Synced)]
        [TestCase(StudioBakeState.Baked, true, true, StudioBuildState.Outdated)]
        [TestCase(StudioBakeState.Stale, true, true, StudioBuildState.Waiting)]
        [TestCase(StudioBakeState.Stale, true, false, StudioBuildState.Waiting)]
        [TestCase(StudioBakeState.None, true, true, StudioBuildState.Waiting)]
        [TestCase(StudioBakeState.Stale, false, true, StudioBuildState.None)]
        public void OutputsWaitForAPendingRebakeInsteadOfAskingForARebuild(
            StudioBakeState bake, bool exists, bool needsRebuild, StudioBuildState expected)
        {
            Assert.AreEqual(expected, StudioSpeciesState.Build(bake, exists, needsRebuild));
        }

        [TestCase(StudioBakeState.Baked, false, StudioBuildState.Synced, StudioBuildState.Outdated, StudioPhase.Pending)]
        [TestCase(StudioBakeState.Baked, false, StudioBuildState.Outdated, StudioBuildState.None, StudioPhase.Pending)]
        [TestCase(StudioBakeState.Baked, false, StudioBuildState.Synced, StudioBuildState.None, StudioPhase.Baked)]
        [TestCase(StudioBakeState.Baked, true, StudioBuildState.Synced, StudioBuildState.Synced, StudioPhase.Failed)]
        [TestCase(StudioBakeState.Stale, false, StudioBuildState.Waiting, StudioBuildState.Waiting, StudioPhase.Stale)]
        [TestCase(StudioBakeState.None, false, StudioBuildState.None, StudioBuildState.None, StudioPhase.None)]
        public void PhaseReportsTheFirstStepTheSpeciesStillNeeds(
            StudioBakeState bake, bool failed, StudioBuildState lod, StudioBuildState chunk, StudioPhase expected)
        {
            Assert.AreEqual(expected, new StudioSpeciesState(bake, failed, lod, chunk).Phase);
        }

        [Test]
        public void BakeSettingsThatDifferFromTheBakedMaterialRequireARebakeWithTheirReasons()
        {
            Material material = assets.CreateImpostorMaterial("Base", Color.white);
            BakeSettings settings = BakeSettings.Default;
            material.SetFloat("_GridSize", settings.GridCount);

            StudioSpeciesState state = StudioSpeciesState.Evaluate(material, settings, false, null, null);
            Assert.AreEqual(StudioBakeState.Baked, state.bake);
            Assert.AreEqual(StudioBuildState.None, state.lod);
            Assert.AreEqual(StudioBuildState.None, state.chunk);
            Assert.AreEqual(StudioPhase.Baked, state.Phase);

            BakeSettings radial = settings;
            radial.topology = SilhouetteTopology.Radial16Fan;
            state = StudioSpeciesState.Evaluate(material, radial, false, null, null);
            Assert.AreEqual(StudioPhase.Stale, state.Phase);
            Assert.IsTrue(state.topologyChanged);
            Assert.IsFalse(state.gridChanged);
            Assert.IsFalse(state.lowerChanged);

            BakeSettings finer = settings;
            finer.gridSize = settings.GridCount + 4;
            state = StudioSpeciesState.Evaluate(material, finer, false, null, null);
            Assert.AreEqual(StudioPhase.Stale, state.Phase);
            Assert.IsTrue(state.gridChanged);
            Assert.IsFalse(state.topologyChanged);

            BakeSettings lower = settings;
            lower.enableLowerHemisphere = true;
            state = StudioSpeciesState.Evaluate(material, lower, false, null, null);
            Assert.IsTrue(state.lowerChanged);

            Assert.AreEqual(StudioPhase.None, StudioSpeciesState.Evaluate(null, settings, false, null, null).Phase);
            Assert.AreEqual(StudioPhase.Failed, StudioSpeciesState.Evaluate(material, settings, true, null, null).Phase);
        }

        [Test]
        public void OneClickTopologySwitchRebuildsLodButLeavesOnlyTheSpeciesChunksPendingRemerge()
        {
            assets.OpenSavedScene();
            GameObject source = assets.CreateAsymmetricTree();
            Transform parent = new GameObject("Trees").transform;
            for (int index = 0; index < 2; index++)
                ImpostorTestAssets.CreateMeshObject("Tree" + index, parent).transform.localPosition = new Vector3(index + 1f, 0f, index + 1f);

            BakeSettings bake = BakeSettings.Default;
            bake.gridSize = 2;
            bake.atlasResolution = 128;
            bake.outputFolder = assets.Folder + "/Bake";
            ChunkMergeSettings chunkSettings = ChunkMergeSettings.Default;
            chunkSettings.outputFolder = assets.Folder + "/Chunks";
            string prefabPath = assets.Folder + "/Lod.prefab";

            BakeResult first = OctahedralImpostorBaker.Bake(source, bake);
            Assert.IsTrue(first.success, first.message);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(first.materialPath);
            GameObject lod = ImpostorLODPrefabBuilder.BuildLODPrefab(source, material, prefabPath, LODBuildSettings.Default);
            ImpostorChunkMerger.MergeFromParent(parent, material, chunkSettings, out GameObject chunks);
            Assert.IsNotNull(lod);
            Assert.IsNotNull(chunks);

            var roots = StudioSpeciesState.FindMergedRoots(material, StudioSpeciesState.FindMergedOutputs());
            CollectionAssert.AreEqual(new[] { chunks }, roots);
            Material other = assets.CreateImpostorMaterial("Other", Color.white);
            CollectionAssert.IsEmpty(StudioSpeciesState.FindMergedRoots(other, StudioSpeciesState.FindMergedOutputs()));
            Assert.AreEqual(StudioPhase.Baked, StudioSpeciesState.Evaluate(material, bake, false, lod, roots).Phase);

            bake.topology = SilhouetteTopology.Radial16Fan;
            StudioSpeciesState switched = StudioSpeciesState.Evaluate(material, bake, false, lod, roots);
            Assert.AreEqual(StudioPhase.Stale, switched.Phase);
            Assert.AreEqual(StudioBuildState.Waiting, switched.lod);
            Assert.AreEqual(StudioBuildState.Waiting, switched.chunk);

            BakeResult second = OctahedralImpostorBaker.Bake(source, bake);
            Assert.IsTrue(second.success, second.message);
            material = AssetDatabase.LoadAssetAtPath<Material>(second.materialPath);
            lod = ImpostorLODPrefabBuilder.BuildLODPrefab(source, material, prefabPath, LODBuildSettings.Default);
            Assert.IsNotNull(lod);

            roots = StudioSpeciesState.FindMergedRoots(material, StudioSpeciesState.FindMergedOutputs());
            StudioSpeciesState afterOneClick = StudioSpeciesState.Evaluate(material, bake, false, lod, roots);
            Assert.AreEqual(StudioBakeState.Baked, afterOneClick.bake);
            Assert.AreEqual(StudioBuildState.Synced, afterOneClick.lod);
            Assert.AreEqual(StudioBuildState.Outdated, afterOneClick.chunk);
            Assert.AreEqual(StudioPhase.Pending, afterOneClick.Phase);

            ImpostorChunkMerger.MergeFromParent(parent, material, chunkSettings, out chunks);
            roots = StudioSpeciesState.FindMergedRoots(material, StudioSpeciesState.FindMergedOutputs());
            Assert.AreEqual(StudioPhase.Baked, StudioSpeciesState.Evaluate(material, bake, false, lod, roots).Phase);
        }

        [Test]
        public void StripBakeFanPreviewUsesTheMaterialsBakePaddingAndMatchesTheRadialBake()
        {
            GameObject source = assets.CreateAsymmetricTree();
            BakeSettings bake = BakeSettings.Default;
            bake.gridSize = 2;
            bake.atlasResolution = 128;
            bake.boundsPaddingPixels = 5;
            bake.outputFolder = assets.Folder + "/Bake";

            BakeResult strip = OctahedralImpostorBaker.Bake(source, bake);
            Assert.IsTrue(strip.success, strip.message);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(strip.materialPath);
            ImpostorTopologyPreview derived = ImpostorTopologyPreview.Load(material);

            material.SetFloat("_BoundsPaddingPixels", -1f);
            ImpostorTopologyPreview unrecorded = ImpostorTopologyPreview.Load(material);
            Assert.IsFalse(unrecorded.paddingRecorded);
            Assert.IsFalse(unrecorded.HasFan);

            bake.topology = SilhouetteTopology.Radial16Fan;
            BakeResult radial = OctahedralImpostorBaker.Bake(source, bake);
            Assert.IsTrue(radial.success, radial.message);
            ImpostorTopologyPreview baked = ImpostorTopologyPreview.Load(AssetDatabase.LoadAssetAtPath<Material>(radial.materialPath));

            Assert.IsTrue(derived.HasFan);
            Assert.IsTrue(baked.HasFan);
            for (int view = 0; view < baked.ViewCount; view++)
                CollectionAssert.AreEqual(baked.Fan(view), derived.Fan(view));
        }

        [Test]
        public void FanRimCoversTheWholeTileForAFullSilhouetteAndCollapsesForAnEmptyOne()
        {
            var full = new float[16];
            for (int index = 0; index < full.Length; index++)
                full[index] = 2f;
            Assert.AreEqual(1f, ImpostorTopologyPreview.FanCoverage(ImpostorTopologyPreview.FanRim(full)), 1e-4f);
            Assert.AreEqual(0f, ImpostorTopologyPreview.FanCoverage(ImpostorTopologyPreview.FanRim(new float[16])), 1e-6f);
        }

        [Test]
        public void EmptyLutStripsAreNotDrawn()
        {
            Assert.IsFalse(ImpostorTopologyPreview.TryDecodeStrip(new Color32(255, 0, 255, 0), 3, 8, out _));
            Assert.IsTrue(ImpostorTopologyPreview.TryDecodeStrip(new Color32(0, 255, 0, 255), 3, 8, out Rect strip));
            Assert.AreEqual(Rect.MinMaxRect(0f, 3f / 8f, 1f, 4f / 8f), strip);
        }

        [Test]
        public void StudioWindowDoesNotDrawUnityWindowStateAsSettings()
        {
            string[] windowState = typeof(EditorWindow)
                .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Select(field => field.Name)
                .ToArray();
            var window = ScriptableObject.CreateInstance<ImpostorStudioWindow>();
            try
            {
                using (var serialized = new SerializedObject(window))
                using (var tree = new TriPropertyTreeForSerializedObject(serialized))
                {
                    tree.Update();
                    CollectionAssert.IsEmpty(tree.RootProperty.ChildrenProperties
                        .Select(property => property.RawName)
                        .Intersect(windowState));
                }
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }
    }
}
