using System.Text.RegularExpressions;
using System.Linq;
using ImpostorSystem.Editor;
using ImpostorSystem.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace ImpostorSystem.Tests
{
    public class ChunkMergerTests
    {
        ImpostorTestAssets assets;
        Material material;
        ChunkMergeSettings settings;

        [SetUp]
        public void SetUp()
        {
            assets = new ImpostorTestAssets();
            assets.OpenSavedScene();
            material = assets.CreateImpostorMaterial("Base", Color.white);
            settings = ChunkMergeSettings.Default;
            settings.outputFolder = assets.Folder + "/Chunks";
        }

        [TearDown]
        public void TearDown()
        {
            assets.Dispose();
        }

        [TestCase(typeof(MeshFilter))]
        [TestCase(typeof(MeshRenderer))]
        public void ChunkMissingAComponentNeedsRemerge(System.Type component)
        {
            GameObject root = Merge(CreateParent("Trees", 1));
            Assert.IsFalse(ImpostorChunkMerger.NeedsChunkRemerge(root, material));
            Object.DestroyImmediate(root.transform.GetChild(0).GetComponent(component));
            Assert.IsTrue(ImpostorChunkMerger.NeedsChunkRemerge(root, material));
        }

        [Test]
        public void RemergeRegeneratesTreesTheMergerDisabled()
        {
            Transform parent = CreateParent("Trees", 2);
            settings.disableSourceTrees = true;
            Merge(parent);
            Assert.IsFalse(parent.GetChild(0).gameObject.activeSelf);

            ChunkMergeStats stats = ImpostorChunkMerger.MergeFromParent(parent, material, settings, out GameObject root);

            Assert.IsNotNull(root);
            Assert.AreEqual(2, stats.trees);

            settings.disableSourceTrees = false;
            Merge(parent);
            Assert.IsTrue(parent.GetChild(0).gameObject.activeSelf);
            Assert.IsTrue(parent.GetChild(1).gameObject.activeSelf);
        }

        [Test]
        public void ContentAddedUnderTheMergedRootBlocksRemergeAndSurvives()
        {
            Transform parent = CreateParent("Trees", 2);
            GameObject root = Merge(parent);
            var userObject = new GameObject("UserLight");
            userObject.transform.SetParent(root.transform, false);

            LogAssert.Expect(LogType.Error, new Regex("UserLight"));
            ImpostorChunkMerger.MergeFromParent(parent, material, settings, out GameObject merged);

            Assert.IsNull(merged);
            Assert.IsFalse(userObject == null);
        }

        [Test]
        public void SameNamedRootNotCreatedByTheMergerIsLeftUntouched()
        {
            Transform parent = CreateParent("Trees", 2);
            var foreignRoot = new GameObject("Trees_MergedImpostors");
            var foreignChild = new GameObject("Keep");
            foreignChild.transform.SetParent(foreignRoot.transform, false);

            LogAssert.Expect(LogType.Error, new Regex("was not created for this chunk output"));
            ImpostorChunkMerger.MergeFromParent(parent, material, settings, out GameObject merged);

            Assert.IsNull(merged);
            Assert.AreEqual(1, foreignRoot.transform.childCount);
        }

        [Test]
        public void SecondParentWithTheSameNameCannotOverwriteTheFirstOutput()
        {
            Transform first = CreateParent("Trees", 2);
            Transform second = CreateParent("Trees", 3);
            Mesh firstMesh = Merge(first).GetComponentInChildren<MeshFilter>().sharedMesh;

            LogAssert.Expect(LogType.Error, new Regex("belongs to 'Trees' in this scene"));
            ImpostorChunkMerger.MergeFromParent(second, material, settings, out GameObject merged);

            Assert.IsNull(merged);
            Assert.AreEqual(2 * ImpostorChunkMerger.VerticesPerTree, firstMesh.vertexCount);
        }

        [Test]
        public void ParentThatIsAMergedRootIsRejected()
        {
            GameObject root = Merge(CreateParent("Trees", 2));

            LogAssert.Expect(LogType.Error, new Regex("is a merged impostor chunk"));
            ImpostorChunkMerger.MergeFromParent(root.transform, material, settings, out GameObject merged);

            Assert.IsNull(merged);
        }

        [Test]
        public void TreesWithUnrepresentableTransformsAreRejectedByPath()
        {
            Transform parent = CreateParent("Trees", 0);
            CreateTree(parent, "Tilted", Vector3.zero).rotation = Quaternion.Euler(20f, 0f, 0f);
            CreateTree(parent, "Stretched", Vector3.right).localScale = new Vector3(1f, 2f, 1f);
            Transform upright = CreateTree(parent, "Upright", Vector3.left);
            upright.rotation = Quaternion.Euler(0f, 45f, 0f);
            upright.localScale = Vector3.one * 1.5f;

            LogAssert.Expect(LogType.Error, new Regex(@"2 tree\(s\)[\s\S]*Trees/Tilted: rotation outside the Y axis[\s\S]*Trees/Stretched: non-uniform scale"));
            ImpostorChunkMerger.MergeFromParent(parent, material, settings, out GameObject merged);

            Assert.IsNull(merged);
            Assert.IsNull(GameObject.Find("Trees_MergedImpostors"));
        }

        [Test]
        public void TerrainTreesWithDifferentWidthAndHeightAreRejected()
        {
            GameObject prototype = assets.SavePrefab(ImpostorTestAssets.CreateMeshObject("TerrainTree", null), "TerrainTree");
            var data = new TerrainData { size = new Vector3(100f, 10f, 100f) };
            data.treePrototypes = new[] { new TreePrototype { prefab = prototype } };
            data.SetTreeInstances(new[]
            {
                new TreeInstance
                {
                    position = new Vector3(0.5f, 0f, 0.5f),
                    widthScale = 1f,
                    heightScale = 2f,
                    color = Color.white,
                    lightmapColor = Color.white,
                    prototypeIndex = 0
                }
            }, false);
            Terrain terrain = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();

            LogAssert.Expect(LogType.Error, new Regex("tree instance #0: width scale 1, height scale 2"));
            ImpostorChunkMerger.MergeFromTerrain(terrain, 0, material, settings, out GameObject merged);

            Assert.IsNull(merged);
        }

        [Test]
        public void RemergeResetsAMovedRootToIdentity()
        {
            Transform parent = CreateParent("Trees", 2);
            GameObject root = Merge(parent);
            root.transform.SetPositionAndRotation(new Vector3(5f, 0f, 0f), Quaternion.Euler(0f, 30f, 0f));
            root.transform.localScale = Vector3.one * 2f;

            Assert.AreSame(root, Merge(parent));

            Assert.IsTrue(root.transform.localToWorldMatrix == Matrix4x4.identity, root.transform.localToWorldMatrix.ToString());
        }

        [Test]
        public void UndoRestoresThePreviousChunkMeshData()
        {
            Transform parent = CreateParent("Trees", 2);
            Mesh mesh = Merge(parent).GetComponentInChildren<MeshFilter>().sharedMesh;
            CreateTree(parent, "Tree2", new Vector3(3f, 0f, 3f));
            Assert.AreSame(mesh, Merge(parent).GetComponentInChildren<MeshFilter>().sharedMesh);
            Assert.AreEqual(3 * ImpostorChunkMerger.VerticesPerTree, mesh.vertexCount);

            Undo.PerformUndo();

            Assert.AreEqual(2 * ImpostorChunkMerger.VerticesPerTree, mesh.vertexCount);
        }

        [Test]
        public void RemergeLeavesNoTemporaryMeshes()
        {
            Transform parent = CreateParent("Trees", 2);
            Merge(parent);
            int meshCount = Resources.FindObjectsOfTypeAll<Mesh>().Length;

            Merge(parent);

            Assert.AreEqual(meshCount, Resources.FindObjectsOfTypeAll<Mesh>().Length);
        }

        [Test]
        public void FirstMergeLeavesAnExistingMeshAtAChunkPathUnchanged()
        {
            Mesh occupant = Object.Instantiate(Resources.GetBuiltinResource<Mesh>("Cube.fbx"));
            AssetDatabase.CreateAsset(occupant, assets.Subfolder("Chunks") + "/Trees_Chunk_0_0.asset");
            int vertexCount = occupant.vertexCount;
            Transform parent = CreateParent("Trees", 2);

            LogAssert.Expect(LogType.Error, new Regex("Trees_Chunk_0_0.asset' already exists but is not owned by this chunk output"));
            ImpostorChunkMerger.MergeFromParent(parent, material, settings, out GameObject merged);

            Assert.IsNull(merged);
            Assert.AreEqual(vertexCount, occupant.vertexCount);
            Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(settings.outputFolder + "/Trees_Chunks.asset"));
            Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(settings.outputFolder + "/Trees_Chunk.mat"));
        }

        [Test]
        public void RemergeReusesTheMeshOfAChunkThatWasEmptiedEarlier()
        {
            Transform parent = CreateParent("Trees", 2);
            Merge(parent);
            parent.position = new Vector3(100f, 0f, 0f);
            Merge(parent);
            parent.position = Vector3.zero;

            ChunkMergeStats stats = ImpostorChunkMerger.MergeFromParent(parent, material, settings, out GameObject root);

            Assert.IsNotNull(root);
            Assert.AreEqual(2, stats.trees);
        }

        GameObject Merge(Transform parent)
        {
            ImpostorChunkMerger.MergeFromParent(parent, material, settings, out GameObject root);
            Assert.IsNotNull(root);
            return root;
        }

        [Test]
        public void RebakingRequiresIndependentLodAndSceneMeshRebuildsEvenWithUnchangedTopology()
        {
            GameObject source = assets.CreateAsymmetricTree();
            Transform parent = CreateParent("Trees", 2);
            var bake = BakeSettings.Default;
            bake.gridSize = 2;
            bake.atlasResolution = 128;
            bake.outputFolder = assets.Folder + "/Bake";
            string prefabPath = assets.Folder + "/Lod.prefab";
            Assert.AreEqual(SilhouetteTopology.Horizontal8Slice, ImpostorMaterialContract.GetBakedTopology(material));
            GameObject lod = ImpostorLODPrefabBuilder.BuildLODPrefab(source, material, prefabPath, LODBuildSettings.Default);
            GameObject chunks = Merge(parent);
            Assert.IsFalse(ImpostorLODPrefabBuilder.NeedsLodRebuild(lod, material));
            Assert.IsFalse(ImpostorChunkMerger.NeedsChunkRemerge(chunks, material));
            Assert.IsFalse(ImpostorChunkMerger.NeedsChunkRemerge(null, material));
            Assert.IsFalse(ImpostorLODPrefabBuilder.NeedsLodRebuild(null, material));

            foreach (SilhouetteTopology topology in new[] { SilhouetteTopology.Radial16Fan, SilhouetteTopology.Radial16Fan,
                         SilhouetteTopology.Horizontal8Slice })
            {
                bool radial = topology == SilhouetteTopology.Radial16Fan;
                bake.topology = topology;
                if (ImpostorMaterialContract.GetBakedTopology(material) != topology)
                    Assert.IsTrue(ImpostorMaterialContract.NeedsRebake(material, bake));
                BakeResult result = OctahedralImpostorBaker.Bake(source, bake);
                Assert.IsTrue(result.success, result.message);
                material = AssetDatabase.LoadAssetAtPath<Material>(result.materialPath);
                Assert.AreEqual(topology, ImpostorMaterialContract.GetBakedTopology(material));
                Assert.IsFalse(ImpostorMaterialContract.NeedsRebake(material, bake));
                var other = bake;
                other.gridSize++;
                Assert.IsTrue(ImpostorMaterialContract.NeedsRebake(material, other));
                other = bake;
                other.enableLowerHemisphere = true;
                Assert.IsTrue(ImpostorMaterialContract.NeedsRebake(material, other));
                Assert.AreEqual(15, material.GetTexture("_SliceBoundsLUT").height);
                if (radial)
                    Assert.AreEqual(bake.outputFolder + "/" + result.sourceGuid + "/RadialOutline.png",
                        AssetDatabase.GetAssetPath(material.GetTexture("_RadialOutline")));
                Assert.IsTrue(ImpostorLODPrefabBuilder.NeedsLodRebuild(lod, material));
                Assert.IsTrue(ImpostorChunkMerger.NeedsChunkRemerge(chunks, material));
                lod = ImpostorLODPrefabBuilder.BuildLODPrefab(source, material, prefabPath, LODBuildSettings.Default);
                Assert.IsNotNull(lod);
                var levels = lod.GetComponent<LODGroup>().GetLODs().SelectMany(l => l.renderers)
                    .Where(r => r.sharedMaterial.shader == material.shader).ToArray();
                var meshes = levels.Select(r => r.GetComponent<MeshFilter>().sharedMesh).ToArray();
                CollectionAssert.AreEqual(radial ? new[] { 17, 9, 5, 4 } : new[] { 32, 16, 8, 4 },
                    meshes.Select(m => m.vertexCount));
                CollectionAssert.AreEqual(new[] { 16, 8, 4, 2 },
                    meshes.Select(m => m.triangles.Length / 3));
                Assert.IsFalse(ImpostorLODPrefabBuilder.NeedsLodRebuild(lod, material));
                Assert.IsTrue(ImpostorChunkMerger.NeedsChunkRemerge(chunks, material));
                ChunkMergeStats stats = ImpostorChunkMerger.MergeFromParent(parent, material, settings, out chunks);
                Assert.IsNotNull(chunks);
                Mesh merged = chunks.GetComponentInChildren<MeshFilter>().sharedMesh;
                Assert.AreEqual(radial ? 34 : 64, stats.vertices);
                Assert.AreEqual(stats.vertices, merged.vertexCount);
                Assert.AreEqual(32, merged.triangles.Length / 3);
                Assert.IsFalse(ImpostorChunkMerger.NeedsChunkRemerge(chunks, material));
            }
        }

        static Transform CreateParent(string name, int treeCount)
        {
            Transform parent = new GameObject(name).transform;
            for (int index = 0; index < treeCount; index++)
            {
                CreateTree(parent, "Tree" + index, new Vector3(index + 1f, 0f, index + 1f));
            }

            return parent;
        }

        static Transform CreateTree(Transform parent, string name, Vector3 localPosition)
        {
            Transform tree = ImpostorTestAssets.CreateMeshObject(name, parent).transform;
            tree.localPosition = localPosition;
            return tree;
        }
    }
}
