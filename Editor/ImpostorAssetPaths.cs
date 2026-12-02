using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace ImpostorSystem.Editor
{
    internal static class ImpostorAssetPaths
    {
        public static bool IsOccupied(string path)
        {
            return File.Exists(path) || Directory.Exists(path);
        }

        public static string FindReferencedTarget(ICollection<string> targets, IEnumerable<UnityEngine.Object> roots)
        {
            var presentRoots = new List<UnityEngine.Object>();
            foreach (UnityEngine.Object root in roots)
            {
                if (root != null)
                {
                    presentRoots.Add(root);
                }
            }

            foreach (UnityEngine.Object dependency in EditorUtility.CollectDependencies(presentRoots.ToArray()))
            {
                string path = AssetPathOf(dependency);
                foreach (string target in targets)
                {
                    if (SamePath(path, target))
                    {
                        return path;
                    }
                }
            }

            return null;
        }

        public static bool SamePath(string assetPath, string expectedPath)
        {
            return !string.IsNullOrEmpty(assetPath) && string.Equals(assetPath, expectedPath, StringComparison.OrdinalIgnoreCase);
        }

        public static string AssetPathOf(UnityEngine.Object asset)
        {
            return asset == null ? string.Empty : AssetDatabase.GetAssetPath(asset);
        }

        public static bool IsMissingOrAssetOfType<T>(string path) where T : UnityEngine.Object
        {
            UnityEngine.Object existing = AssetDatabase.LoadMainAssetAtPath(path);
            return existing == null || existing is T;
        }
    }
}
