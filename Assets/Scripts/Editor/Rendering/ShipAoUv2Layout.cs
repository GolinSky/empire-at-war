using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Where each mesh's generated UV2 sits in its AO texture. Meshes that share an AO material are packed side by
    /// side, so their baked occlusion never overlaps. Written by <see cref="ShipAoUv2LayoutBuilder"/>, applied on
    /// model import by <see cref="ShipAoUv2Postprocessor"/>.
    /// </summary>
    [Serializable]
    public sealed class ShipAoUv2Layout
    {
        public const string PATH = "Assets/Settings/Lighting/ShipAoUv2Layout.json";

        public List<Model> models = new List<Model>();

        public static ShipAoUv2Layout Load()
        {
            return File.Exists(PATH) ? JsonUtility.FromJson<ShipAoUv2Layout>(File.ReadAllText(PATH)) : new ShipAoUv2Layout();
        }

        public void Save()
        {
            File.WriteAllText(PATH, JsonUtility.ToJson(this, true));
        }

        public Model Find(string modelPath)
        {
            return models.Find(model => model.path == modelPath);
        }

        [Serializable]
        public sealed class Model
        {
            public string path;
            public List<MeshPlacement> meshes = new List<MeshPlacement>();

            public MeshPlacement Find(string meshName)
            {
                return meshes.Find(placement => placement.mesh == meshName);
            }
        }

        /// <summary>The mesh's own 0..1 unwrap is scaled into <see cref="rect"/>.</summary>
        [Serializable]
        public sealed class MeshPlacement
        {
            public string mesh;
            public Rect rect;
            public float packMargin;
        }
    }
}
