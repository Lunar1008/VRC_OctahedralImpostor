using System.Collections.Generic;
using UnityEngine;

namespace ImpostorSystem.EditorTools
{
    public sealed class ImpostorChunkManifest : ScriptableObject
    {
        public string sourceId;
        public string rootId;
        public Material material;
        public List<Mesh> meshes = new List<Mesh>();
        public List<string> disabledSourceIds = new List<string>();
    }
}
