using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;

[assembly: InternalsVisibleTo("Lunar1008.OctahedralImpostor.Editor.Tests")]

namespace ImpostorSystem.Editor
{
    public static class ImpostorMeshGenerator
    {
        public const string MeshFolder = "Assets/ImpostorSystem/Meshes";

        public static readonly int[] SharedSliceCounts = { 8, 4, 2, 1 };

        private static readonly Vector2[] QuadCorners =
        {
            new Vector2(-0.5f, -0.5f),
            new Vector2(0.5f, -0.5f),
            new Vector2(-0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
        };

        private static readonly int[] QuadIndices = { 0, 1, 2, 2, 1, 3 };

        private const string RepairUndoName = "Repair Impostor Mesh";

        public static bool IsSupportedSliceCount(int sliceCount) =>
            sliceCount == 1 || sliceCount == 2 || sliceCount == 4 || sliceCount == 8;

        public static string GetMeshName(int sliceCount) => "Impostor_" + sliceCount + "Slice";

        public static string GetAssetPath(int sliceCount) => GetAssetPath(MeshFolder, sliceCount);

        internal static string GetAssetPath(string folder, int sliceCount) => folder + "/" + GetMeshName(sliceCount) + ".asset";

        public static Mesh CreateMesh(int sliceCount)
        {
            var mesh = new Mesh();
            WriteMesh(mesh, sliceCount);
            return mesh;
        }

        private static void WriteMesh(Mesh mesh, int sliceCount)
        {
            if (!IsSupportedSliceCount(sliceCount))
                throw new ArgumentOutOfRangeException(nameof(sliceCount), sliceCount, "Slice count must be 1, 2, 4 or 8.");

            mesh.Clear();
            mesh.name = GetMeshName(sliceCount);

            StripLayout(sliceCount, out Vector4[] uv0, out int[] triangles);
            var vertices = new Vector3[uv0.Length];
            var normals = new Vector3[uv0.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = new Vector3(uv0[i].x - 0.5f, uv0[i].y - 0.5f);
                normals[i] = Vector3.forward;
            }
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv0);
            mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        }

        internal static void StripLayout(int sliceCount, out Vector4[] uv0, out int[] triangles)
        {
            uv0 = new Vector4[sliceCount * 4];
            triangles = new int[sliceCount * 6];
            int vertex = 0;
            int index = 0;
            for (int slice = 0; slice < sliceCount; slice++)
            {
                int baseVertex = vertex;
                for (int corner = 0; corner < QuadCorners.Length; corner++)
                {
                    Vector2 position = QuadCorners[corner];
                    uv0[vertex++] = new Vector4(position.x + 0.5f, position.y + 0.5f, slice, sliceCount);
                }

                foreach (int quadIndex in QuadIndices)
                    triangles[index++] = baseVertex + quadIndex;
            }

        }

        public static Mesh EnsureSharedMesh(int sliceCount) => EnsureSharedMesh(MeshFolder, sliceCount);

        internal static Mesh EnsureSharedMesh(string folder, int sliceCount)
        {
            string path = GetAssetPath(folder, sliceCount);
            Mesh mesh = LoadMeshAsset(path);
            if (mesh == null)
            {
                mesh = CreateMesh(sliceCount);
                EnsureAssetFolder(folder);
                AssetDatabase.CreateAsset(mesh, path);
            }
            else if (!HasVertexContract(mesh, sliceCount))
            {
                Undo.RecordObject(mesh, RepairUndoName);
                WriteMesh(mesh, sliceCount);
                EditorUtility.SetDirty(mesh);
            }
            else
            {
                return mesh;
            }

            AssetDatabase.SaveAssets();
            return mesh;
        }

        public static Mesh[] EnsureSharedMeshes()
        {
            var meshes = new Mesh[SharedSliceCounts.Length];
            for (int i = 0; i < SharedSliceCounts.Length; i++)
                meshes[i] = EnsureSharedMesh(SharedSliceCounts[i]);
            return meshes;
        }

        public static Mesh[] GenerateAndSaveMeshes() => EnsureSharedMeshes();

        public static bool HasVertexContract(Mesh mesh, int sliceCount) =>
            HasTopology(mesh, sliceCount) && mesh.bounds == new Bounds(Vector3.zero, Vector3.one * 2f);

        private static Mesh LoadMeshAsset(string path)
        {
            if (!ImpostorAssetPaths.IsMissingOrAssetOfType<Mesh>(path))
                throw new InvalidOperationException("'" + path + "' is occupied by an asset that is not a mesh. Move or rename that asset, then generate the impostor meshes again.");

            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        private static bool HasTopology(Mesh mesh, int sliceCount)
        {
            if (mesh == null || !IsSupportedSliceCount(sliceCount) || mesh.vertexCount != sliceCount * 4)
                return false;

            if (mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles)
                return false;

            int[] indices = mesh.GetIndices(0);
            if (indices.Length != sliceCount * QuadIndices.Length)
                return false;

            for (int index = 0; index < indices.Length; index++)
            {
                int slice = index / QuadIndices.Length;
                if (indices[index] != slice * QuadCorners.Length + QuadIndices[index % QuadIndices.Length])
                    return false;
            }

            Vector3[] vertices = mesh.vertices;
            var uv0 = new List<Vector4>(mesh.vertexCount);
            mesh.GetUVs(0, uv0);
            if (uv0.Count != mesh.vertexCount)
                return false;

            for (int slice = 0; slice < sliceCount; slice++)
            {
                for (int corner = 0; corner < QuadCorners.Length; corner++)
                {
                    int index = slice * QuadCorners.Length + corner;
                    Vector2 cornerPosition = QuadCorners[corner];
                    Vector4 uv = uv0[index];
                    if ((vertices[index] - new Vector3(cornerPosition.x, cornerPosition.y, 0f)).sqrMagnitude > 1e-8f)
                        return false;
                    if (Mathf.Abs(uv.x - (cornerPosition.x + 0.5f)) > 1e-4f ||
                        Mathf.Abs(uv.y - (cornerPosition.y + 0.5f)) > 1e-4f ||
                        Mathf.Abs(uv.z - slice) > 1e-4f ||
                        Mathf.Abs(uv.w - sliceCount) > 1e-4f)
                        return false;
                }
            }

            return true;
        }

        public static Mesh CreateSpeciesMesh(Mesh source, Vector3 boundsCenter, float radius, string meshName = null)
        {
            Mesh mesh = source != null ? UnityEngine.Object.Instantiate(source) : CreateMesh(SharedSliceCounts[0]);
            mesh.name = string.IsNullOrEmpty(meshName) ? GetMeshName(SharedSliceCounts[0]) + "_Species" : meshName;
            mesh.bounds = MakeSpeciesBounds(boundsCenter, radius);
            return mesh;
        }

        public static Mesh EnsureSpeciesMesh(string speciesName, Vector3 boundsCenter, float radius, int sliceCount = 8, string folder = MeshFolder)
        {
            folder = EnsureAssetFolder(folder);
            string assetPath = folder + "/" + Sanitize(speciesName) + "_Impostor_" + sliceCount + "Slice.asset";
            Bounds speciesBounds = MakeSpeciesBounds(boundsCenter, radius);

            Mesh mesh = LoadMeshAsset(assetPath);
            if (mesh != null)
            {
                if (!HasTopology(mesh, sliceCount) || mesh.bounds != speciesBounds)
                {
                    Undo.RecordObject(mesh, RepairUndoName);
                    WriteSpeciesMesh(mesh, sliceCount, boundsCenter, radius);
                    mesh.name = Path.GetFileNameWithoutExtension(assetPath);
                    EditorUtility.SetDirty(mesh);
                    AssetDatabase.SaveAssets();
                }

                return mesh;
            }

            mesh = CreateSpeciesMesh(EnsureSharedMesh(sliceCount), boundsCenter, radius, Path.GetFileNameWithoutExtension(assetPath));
            mesh.bounds = speciesBounds;
            AssetDatabase.CreateAsset(mesh, assetPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        public static void WriteSpeciesMesh(Mesh mesh, int sliceCount, Vector3 boundsCenter, float radius)
        {
            WriteMesh(mesh, sliceCount);
            mesh.bounds = MakeSpeciesBounds(boundsCenter, radius);
        }

        internal static void FanLayout(int quality, out Vector4[] uv, out int[] indices)
        {
            int count = quality * 2;
            uv = new Vector4[count + 1];
            indices = new int[count * 3];
            uv[0] = new Vector4(0.5f, 0.5f, -1f, quality);
            for (int i = 0; i < count; i++)
            {
                float angle = Mathf.PI * (0.25f + 2f * i / count);
                uv[i + 1] = new Vector4(0.5f + 0.5f * Mathf.Cos(angle), 0.5f + 0.5f * Mathf.Sin(angle), i, quality);
                indices[i * 3 + 1] = i + 1;
                indices[i * 3 + 2] = 1 + (i + 1) % count;
            }
        }

        internal static void WriteFanMesh(Mesh mesh, int quality, Vector3 boundsCenter, float radius)
        {
            FanLayout(quality, out Vector4[] uv, out int[] indices);
            var verts = new Vector3[uv.Length];
            for (int i = 0; i < verts.Length; i++)
                verts[i] = new Vector3(uv[i].x - 0.5f, uv[i].y - 0.5f);
            mesh.Clear();
            mesh.vertices = verts;
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0, false);
            mesh.bounds = MakeSpeciesBounds(boundsCenter, radius);
        }

        private static Bounds MakeSpeciesBounds(Vector3 boundsCenter, float radius) =>
            new Bounds(boundsCenter, Vector3.one * (2f * Mathf.Max(radius, 0.0001f)));

        private static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "Species";

            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, '_');

            return name.Replace(' ', '_');
        }

        public static string EnsureAssetFolder(string folderPath)
        {
            string folder = BakeSettings.NormalizeOutputFolder(folderPath);
            if (!BakeSettings.IsValidOutputFolder(folder))
                throw new ArgumentException("Generated assets must be inside Assets without '..'.", nameof(folderPath));

            if (AssetDatabase.IsValidFolder(folder))
                return folder;

            string[] parts = folder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }

            return current;
        }
    }
}
