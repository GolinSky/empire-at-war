using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Editor.Ship;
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
        private const int MIN_LAMPS = 3;
        private const int MAX_LAMPS = 7;
        // Half the placement clearance, measured against the selection collider instead of the hull mesh.
        private const float CLEARANCE_TOLERANCE = 0.5f;
        private const float SIZE_TOLERANCE = 0.01f;

        private static IEnumerable<string> WeaponPowerShipViews() => WeaponPowerBeaconSetup.FindRequiredViewPaths();

        private static IEnumerable<string> BeaconShipViews() => ShipEngineGlowSetup.FindShipViewPaths()
            .Where(path => AssetDatabase.LoadAssetAtPath<GameObject>(path)
                .GetComponentsInChildren<WeaponPowerBeaconComponent>(true).Length > 0);

        [Test]
        public void WeaponPowerShips_AreFound() => Assert.That(WeaponPowerShipViews(), Is.Not.Empty);

        /// <summary>Fix with Tools/Empire At War/Units/Ships/Set Up Weapon Power Beacons.</summary>
        [TestCaseSource(nameof(WeaponPowerShipViews))]
        public void WeaponPowerShip_HasAlertBeacons(string path) =>
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<EntityBindings>().WeaponPowerBeacons,
                Is.Not.Null, $"{path}: a ship with Power to Main Batteries or Boost Weapon Power needs alert lamps.");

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
            Assert.That(lamps.Length, Is.InRange(MIN_LAMPS, MAX_LAMPS), path);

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

        /// <summary>Fix with Tools/Empire At War/Units/Ships/Set Up Weapon Power Beacons.</summary>
        [TestCaseSource(nameof(BeaconShipViews))]
        public void Beacons_StayWithinMaxWorldSize(string path)
        {
            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (MeshRenderer lamp in view.GetComponentsInChildren<WeaponPowerBeaconComponent>(true).Single()
                         .GetComponentsInChildren<MeshRenderer>(true))
                Assert.That(lamp.transform.lossyScale.x, Is.LessThanOrEqualTo(WeaponPowerBeaconSetup.MAX_LAMP_WORLD_SIZE + SIZE_TOLERANCE),
                    $"{path}: {lamp.name} is too large.");
        }

        [TestCaseSource(nameof(BeaconShipViews))]
        public void Beacons_StayClearOfEnginesAndShieldGenerators(string path)
        {
            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            BoxCollider hull = view.GetComponent<BoxCollider>();
            float clearance = WeaponPowerBeaconSetup.AVOID_RADIUS_PER_LENGTH * CLEARANCE_TOLERANCE *
                              hull.size.z * view.transform.lossyScale.z;
            Vector3[] avoid = view.GetComponentsInChildren<HardPoint>(true)
                .Where(hardPoint => hardPoint.HardPointType is HardPointType.Engines or HardPointType.ShieldGenerator)
                .Select(hardPoint => hardPoint.transform.position).ToArray();
            foreach (MeshRenderer lamp in view.GetComponentsInChildren<WeaponPowerBeaconComponent>(true).Single()
                         .GetComponentsInChildren<MeshRenderer>(true))
            foreach (Vector3 hardPoint in avoid)
            {
                Vector3 position = lamp.transform.position;
                float distance = new Vector2(position.x - hardPoint.x, position.z - hardPoint.z).magnitude;
                Assert.That(distance, Is.GreaterThanOrEqualTo(clearance), $"{path}: {lamp.name} sits on an engine or shield generator.");
            }
        }

        private static Object[] References(Object component, string field)
        {
            SerializedProperty array = new SerializedObject(component).FindProperty(field);
            return Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
        }
    }
}
