using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Editor.Rendering;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Scorch marks on unit lights (ShipLightOverlay.shader) line up with the hull only when the light renderer shares
    /// the hull renderer's object space and its material carries the hull material's mark scales.
    /// Fix failures with Tools/Empire At War/Rendering/Materials/Pair Unit Lights With Hull.
    /// </summary>
    [Category("Ships")]
    public sealed class UnitLightsHullPairingPrefabTests
    {
        private const string VIEW_FOLDER = "Assets/Prefabs/Models";

        [Test]
        public void EveryDrawnLight_SharesSpaceAndMarkScalesWithAHullRenderer()
        {
            int checkedLights = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { VIEW_FOLDER }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab.GetComponent<UnitRenderStateComponent>() == null)
                    continue;

                MeshRenderer[] hulls = UnitLightsHullPairing.HullRenderers(prefab);
                foreach (MeshRenderer light in UnitLightsSetup.LightRenderers(prefab).Where(light => light.enabled))
                {
                    MeshRenderer hull = UnitLightsHullPairing.FindPairedHull(light, hulls);
                    Assert.That(hull, Is.Not.Null, $"{path}: {light.name} shares no object space with a Ship Lit renderer.");

                    Material hullMaterial = hull.sharedMaterials.First(UnitLightsHullPairing.IsShipLit);
                    foreach (Material lightMaterial in light.sharedMaterials.Where(material => material != null))
                    {
                        Assert.That(lightMaterial.GetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY),
                            Is.EqualTo(hullMaterial.GetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY)).Within(1e-4f),
                            $"{path}: {light.name} ({lightMaterial.name}) mark scale differs from {hull.name}.");
                        Assert.That(lightMaterial.GetFloat(UnitLightsHullPairing.OPACITY_SCALE_PROPERTY),
                            Is.EqualTo(hullMaterial.GetFloat(UnitLightsHullPairing.OPACITY_SCALE_PROPERTY)).Within(1e-4f),
                            $"{path}: {light.name} ({lightMaterial.name}) opacity scale differs from {hull.name}.");
                    }

                    checkedLights++;
                }
            }

            Assert.That(checkedLights, Is.GreaterThan(0), "No unit light renderers were inspected.");
        }
    }
}
