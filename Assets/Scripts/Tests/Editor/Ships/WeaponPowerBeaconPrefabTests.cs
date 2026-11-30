using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Components.FogOfWar;
using EmpireAtWar.Components.Ship.WeaponPowerBeacons;
using EmpireAtWar.Components.TeamColor;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Entities.BaseEntity;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Power to Weapons alert lamps blink through their renderer user value (AlertBeacon.shader).</summary>
    [Category("Ships")]
    public sealed class WeaponPowerBeaconPrefabTests
    {
        private const string SHADER_PATH = "Assets/Art/Shaders/Units/AlertBeacon.shader";
        private const string ISDII_VIEW = "Assets/Prefabs/Models/Ships/Empire/View/ISDIIShipView.prefab";

        private static IEnumerable<string> BeaconShipViews() => ShipEngineGlowSetup.FindShipViewPaths()
            .Where(path => AssetDatabase.LoadAssetAtPath<GameObject>(path)
                .GetComponentsInChildren<WeaponPowerBeaconComponent>(true).Length > 0);

        [Test]
        public void ISDII_HasAlertBeacons() => Assert.That(BeaconShipViews(), Does.Contain(ISDII_VIEW));

        [TestCaseSource(nameof(BeaconShipViews))]
        public void Beacons_AreBoundListedFoggedAndHaveOneUserValueWriter(string path)
        {
            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            WeaponPowerBeaconComponent component = view.GetComponentsInChildren<WeaponPowerBeaconComponent>(true).Single();
            Assert.That(view.GetComponent<EntityBindings>().WeaponPowerBeacons, Is.EqualTo(component),
                $"{path}: ShipInstaller registers the lamps only through EntityBindings.WeaponPowerBeacons.");

            Object[] listed = References(component, "beacons");
            MeshRenderer[] lamps = component.GetComponentsInChildren<MeshRenderer>(true);
            Assert.That(listed, Is.All.Not.Null, path);
            Assert.That(listed, Is.EquivalentTo(lamps), $"{path}: every lamp must be listed once.");

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(SHADER_PATH);
            foreach (MeshRenderer lamp in lamps)
            {
                Assert.That(lamp.sharedMaterials.Select(material => material.shader), Is.All.EqualTo(shader), lamp.name);
                Assert.That(lamp.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), lamp.name);
            }

            foreach (FogVisibilityComponent fog in view.GetComponentsInChildren<FogVisibilityComponent>(true))
                Assert.That(References(fog, "renderers"), Is.SupersetOf(lamps), $"{path}: fog must hide the lamps.");
            foreach (UnitRenderStateComponent renderState in view.GetComponentsInChildren<UnitRenderStateComponent>(true))
                Assert.That(References(renderState, "meshRenderers").Intersect(lamps), Is.Empty,
                    $"{path}: the render state would overwrite the blink.");
        }

        private static Object[] References(Object component, string field)
        {
            SerializedProperty array = new SerializedObject(component).FindProperty(field);
            return Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
        }
    }
}
