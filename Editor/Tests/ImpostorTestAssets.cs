using System;
using ImpostorSystem.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ImpostorSystem.Tests
{
    sealed class ImpostorTestAssets : IDisposable
    {
        public readonly string Folder;

        bool openedScene;

        public ImpostorTestAssets()
        {
            Folder = ImpostorMeshGenerator.EnsureAssetFolder("Assets/ImpostorTests_" + Guid.NewGuid().ToString("N"));
        }

        public string Subfolder(string name)
        {
            return ImpostorMeshGenerator.EnsureAssetFolder(Folder + "/" + name);
        }

        public Material CreateImpostorMaterial(string name, Color color)
        {
            var material = new Material(Shader.Find(OctahedralImpostorBaker.OutputShaderName)) { color = color };
            material.SetTexture("_AlbedoAlphaAtlas", CreateTexture(name + "_Albedo"));
            material.SetTexture("_NormalDepthAOAtlas", CreateTexture(name + "_Normal"));
            material.SetTexture("_SliceBoundsLUT", CreateTexture(name + "_Lut"));
            material.SetFloat("_ImpostorRadius", 2f);
            material.SetVector("_BoundsCenter", new Vector4(0f, 2f, 0f, 0f));
            AssetDatabase.CreateAsset(material, Folder + "/" + name + ".mat");
            return material;
        }

        public void OpenSavedScene()
        {
            EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single), Folder + "/Test.unity");
            openedScene = true;
        }

        public GameObject SavePrefab(GameObject root, string path)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, Folder + "/" + path + ".prefab");
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        public static GameObject CreateMeshObject(string name, Transform parent)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.SetParent(parent, false);
            gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            gameObject.AddComponent<MeshRenderer>();
            return gameObject;
        }

        public void Dispose()
        {
            if (openedScene)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }

            AssetDatabase.DeleteAsset(Folder);
        }

        Texture2D CreateTexture(string name)
        {
            var texture = new Texture2D(4, 4);
            AssetDatabase.CreateAsset(texture, Folder + "/" + name + ".asset");
            return texture;
        }
    }
}
