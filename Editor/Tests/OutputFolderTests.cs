using System;
using ImpostorSystem.Editor;
using ImpostorSystem.EditorTools;
using NUnit.Framework;

namespace ImpostorSystem.Tests
{
    public class OutputFolderTests
    {
        [TestCase(null)]
        [TestCase("")]
        [TestCase("Packages/com.lunar1008.octahedral-impostor/Generated")]
        [TestCase("AssetsBackup/Generated")]
        [TestCase("Assets/../Packages/Generated")]
        [TestCase("Assets\\..\\Packages\\Generated")]
        [TestCase("/Assets/Generated")]
        public void GeneratedFoldersRejectLocationsOutsideAssets(string folder)
        {
            Assert.Throws<ArgumentException>(() => ImpostorMeshGenerator.EnsureAssetFolder(folder));
            Assert.Throws<ArgumentException>(() => ImpostorLODPrefabBuilder.EnsureFolder(folder));
            Assert.Throws<ArgumentException>(() => ImpostorChunkMerger.EnsureFolder(folder));
        }
    }
}
