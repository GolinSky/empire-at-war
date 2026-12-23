using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Gives the meshes listed in <see cref="ShipAoUv2Layout"/> a unique UV2 (no two faces share texels), placed in
    /// their layout rectangle. Ship Lit samples baked AO there when the material's _OcclusionUV is 1.
    /// The unwrap may split vertices at chart seams.
    /// </summary>
    public sealed class ShipAoUv2Postprocessor : AssetPostprocessor
    {
        private const int UV2_CHANNEL = 1;

        public override uint GetVersion()
        {
            // 2: every model depends on the layout file; the bump drops cached imports made without the dependency.
            return 2;
        }

        private void OnPreprocessModel()
        {
            // Every model depends on the layout, listed or not. A model imported without this dependency leaves a
            // cached import with no UV2 that matches any later layout: Unity then picks it after a layout change
            // instead of importing again (measured 2026-12-23: 537 of 543 listed meshes lost UV2).
            context.DependsOnSourceAsset(ShipAoUv2Layout.PATH);
        }

        private void OnPostprocessModel(GameObject root)
        {
            ShipAoUv2Layout.Model model = ShipAoUv2Layout.Load().Find(assetPath);
            if (model == null)
            {
                return;
            }

            var meshes = new HashSet<Mesh>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                meshes.Add(filter.sharedMesh);
            }
            foreach (SkinnedMeshRenderer skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                meshes.Add(skinned.sharedMesh);
            }

            foreach (Mesh mesh in meshes)
            {
                ShipAoUv2Layout.MeshPlacement placement = model.Find(mesh.name);
                if (placement != null)
                {
                    Unwrap(mesh, placement, assetPath);
                }
            }
        }

        /// <summary>Also used by <see cref="ShipAoUv2LayoutBuilder"/> on mesh assets saved outside model files.</summary>
        public static void Unwrap(Mesh mesh, ShipAoUv2Layout.MeshPlacement placement, string sourcePath)
        {
            UnwrapParam.SetDefaults(out UnwrapParam settings);
            settings.packMargin = placement.packMargin;
            if (!Unwrapping.GenerateSecondaryUVSet(mesh, settings))
            {
                // Seam splits can push a 16-bit mesh past 65,535 vertices.
                mesh.indexFormat = IndexFormat.UInt32;
                if (!Unwrapping.GenerateSecondaryUVSet(mesh, settings))
                {
                    throw new InvalidOperationException($"UV2 unwrap failed for {sourcePath}:{mesh.name}");
                }
            }

            var uvs = new List<Vector2>(mesh.vertexCount);
            mesh.GetUVs(UV2_CHANNEL, uvs);
            Rect rect = placement.rect;
            for (int i = 0; i < uvs.Count; i++)
            {
                uvs[i] = rect.min + Vector2.Scale(uvs[i], rect.size);
            }
            mesh.SetUVs(UV2_CHANNEL, uvs);
        }
    }
}
