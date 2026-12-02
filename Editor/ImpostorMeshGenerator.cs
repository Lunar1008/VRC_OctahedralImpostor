using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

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

        public static bool IsSupportedSliceCount(int sliceCount) =>
            sliceCount == 1 || sliceCount == 2 || sliceCount == 4 || sliceCount == 8;

        public static string GetMeshName(int sliceCount) => "Impostor_" + sliceCount + "Slice";

        public static string GetAssetPath(int sliceCount) => MeshFolder + "/" + GetMeshName(sliceCount) + ".asset";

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

            int vertexCount = sliceCount * 4;
            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uv0 = new List<Vector4>(vertexCount);
            var triangles = new int[sliceCount * 6];

            int vertex = 0;
            int index = 0;
            for (int slice = 0; slice < sliceCount; slice++)
            {
                int baseVertex = vertex;
                for (int corner = 0; corner < QuadCorners.Length; corner++)
                {
                    Vector2 position = QuadCorners[corner];
                    vertices[vertex] = new Vector3(position.x, position.y, 0f);
                    normals[vertex] = Vector3.forward;
                    uv0.Add(new Vector4(position.x + 0.5f, position.y + 0.5f, slice, sliceCount));
                    vertex++;
                }

                triangles[index++] = baseVertex;
                triangles[index++] = baseVertex + 1;
                triangles[index++] = baseVertex + 2;
                triangles[index++] = baseVertex + 2;
                triangles[index++] = baseVertex + 1;
                triangles[index++] = baseVertex + 3;
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv0);
            mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        }

        public static Mesh EnsureSharedMesh(int sliceCount)
        {
            string path = GetAssetPath(sliceCount);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
                return mesh;

            mesh = CreateMesh(sliceCount);
            EnsureAssetFolder(MeshFolder);
            AssetDatabase.CreateAsset(mesh, path);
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

        public static Mesh[] GenerateAndSaveMeshes()
        {
            EnsureAssetFolder(MeshFolder);
            var meshes = new Mesh[SharedSliceCounts.Length];
            for (int i = 0; i < SharedSliceCounts.Length; i++)
            {
                int sliceCount = SharedSliceCounts[i];
                string path = GetAssetPath(sliceCount);
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null)
                {
                    mesh = CreateMesh(sliceCount);
                    AssetDatabase.CreateAsset(mesh, path);
                }
                else if (!HasVertexContract(mesh, sliceCount))
                {
                    WriteMesh(mesh, sliceCount);
                    EditorUtility.SetDirty(mesh);
                }

                meshes[i] = mesh;
            }

            AssetDatabase.SaveAssets();
            return meshes;
        }

        public static bool HasVertexContract(Mesh mesh, int sliceCount)
        {
            if (mesh == null || !IsSupportedSliceCount(sliceCount) || mesh.vertexCount != sliceCount * 4)
                return false;

            if (mesh.subMeshCount != 1 || mesh.GetTriangles(0).Length != sliceCount * 6)
                return false;

            if (mesh.bounds != new Bounds(Vector3.zero, Vector3.one * 2f))
                return false;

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
            Mesh sourceMesh = source != null ? source : CreateMesh(SharedSliceCounts[0]);
            Mesh mesh = UnityEngine.Object.Instantiate(sourceMesh);
            mesh.name = string.IsNullOrEmpty(meshName) ? GetMeshName(SharedSliceCounts[0]) + "_Species" : meshName;
            mesh.bounds = MakeSpeciesBounds(boundsCenter, radius);
            return mesh;
        }

        public static Mesh EnsureSpeciesMesh(string speciesName, Vector3 boundsCenter, float radius, int sliceCount = 8, string folder = MeshFolder)
        {
            folder = EnsureAssetFolder(folder);
            string assetPath = folder + "/" + Sanitize(speciesName) + "_Impostor_" + sliceCount + "Slice.asset";
            Bounds speciesBounds = MakeSpeciesBounds(boundsCenter, radius);

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (mesh != null)
            {
                if (mesh.bounds != speciesBounds)
                {
                    mesh.bounds = speciesBounds;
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
