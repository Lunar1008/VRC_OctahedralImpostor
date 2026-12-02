using System;
using System.Linq;
using ImpostorSystem.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.Tests
{
    public class MeshGeneratorTests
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

        [Test]
        public void SharedMeshWithZeroedIndicesIsRepaired()
        {
            Mesh mesh = ImpostorMeshGenerator.EnsureSharedMesh(assets.Folder, 8);
            mesh.SetTriangles(new int[8 * 6], 0, false);

            Assert.AreSame(mesh, ImpostorMeshGenerator.EnsureSharedMesh(assets.Folder, 8));

            int[] indices = mesh.GetIndices(0);
            Assert.AreEqual(8 * 6, indices.Length);
            for (int slice = 0; slice < 8; slice++)
            {
                int corner = slice * 4;
                CollectionAssert.AreEqual(
                    new[] { corner, corner + 1, corner + 2, corner + 2, corner + 1, corner + 3 },
                    indices.Skip(slice * 6).Take(6).ToArray(),
                    "Slice " + slice);
            }
        }

        [Test]
        public void SharedMeshPathHeldByAnotherAssetTypeIsNotOverwritten()
        {
            string path = ImpostorMeshGenerator.GetAssetPath(assets.Folder, 8);
            AssetDatabase.CreateAsset(new Texture2D(4, 4), path);

            Assert.Throws<InvalidOperationException>(() => ImpostorMeshGenerator.EnsureSharedMesh(assets.Folder, 8));
            Assert.IsInstanceOf<Texture2D>(AssetDatabase.LoadMainAssetAtPath(path));
        }
    }
}
