using System.Reflection;
using EmpireAtWar.Components.Combat;
using EmpireAtWar.Components.Ship.WeaponPowerBeacons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ships")]
    public sealed class WeaponPowerBeaconComponentTests
    {
        private const int LAMP_COUNT = 3;

        private GameObject _root;
        private MeshRenderer[] _lamps;
        private CombatModifiers _modifiers;
        private WeaponPowerBeaconComponent _component;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Weapon power beacon test");
            _lamps = new MeshRenderer[LAMP_COUNT];
            for (int i = 0; i < LAMP_COUNT; i++)
            {
                var lamp = new GameObject("Lamp " + i);
                lamp.transform.SetParent(_root.transform);
                _lamps[i] = lamp.AddComponent<MeshRenderer>();
            }

            _component = _root.AddComponent<WeaponPowerBeaconComponent>();
            var serialized = new SerializedObject(_component);
            SerializedProperty beacons = serialized.FindProperty("beacons");
            beacons.arraySize = LAMP_COUNT;
            for (int i = 0; i < LAMP_COUNT; i++) beacons.GetArrayElementAtIndex(i).objectReferenceValue = _lamps[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();

            _modifiers = new CombatModifiers();
            typeof(WeaponPowerBeaconComponent).GetMethod("Construct", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_component, new object[] { _modifiers });
            _component.Initialize();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        [Test]
        public void LampsAreDark_UntilWeaponPowerIsBoosted()
        {
            foreach (MeshRenderer lamp in _lamps)
                Assert.That(lamp.GetShaderUserValue(), Is.EqualTo(WeaponPowerBeaconComponent.OFF));
        }

        [Test]
        public void PowerToMainBatteries_LightsEveryLampInSync()
        {
            _modifiers.SetMainBatteries(true, 0.5f);

            uint first = _lamps[0].GetShaderUserValue();
            Assert.That(first & WeaponPowerBeaconComponent.ON_BIT, Is.Not.Zero);
            for (int i = 1; i < LAMP_COUNT; i++)
                Assert.That(_lamps[i].GetShaderUserValue(), Is.EqualTo(first), $"lamp {i} must share the blink start.");
        }

        [Test]
        public void BoostWeaponPower_LightsTheLampsUntilItStops()
        {
            _modifiers.SetWeaponPowerShotInterval(0.5f);
            Assert.That(_lamps[0].GetShaderUserValue() & WeaponPowerBeaconComponent.ON_BIT, Is.Not.Zero);

            _modifiers.SetWeaponPowerShotInterval(1f);
            Assert.That(_lamps[0].GetShaderUserValue(), Is.EqualTo(WeaponPowerBeaconComponent.OFF));
        }

        [Test]
        public void UnrelatedModifierChange_KeepsTheBlinkPhase()
        {
            _modifiers.SetMainBatteries(true, 0.5f);
            uint before = _lamps[0].GetShaderUserValue();

            _modifiers.AddSensorJamming();

            Assert.That(_lamps[0].GetShaderUserValue(), Is.EqualTo(before));
        }

        [Test]
        public void Release_DarkensTheLampsAndStopsListening()
        {
            _modifiers.SetMainBatteries(true, 0.5f);

            _component.Release();
            _modifiers.SetMainBatteries(true, 0.5f);

            foreach (MeshRenderer lamp in _lamps)
                Assert.That(lamp.GetShaderUserValue(), Is.EqualTo(WeaponPowerBeaconComponent.OFF));
        }

        [Test]
        public void EncodedStartTime_RoundTripsInTicks()
        {
            uint value = WeaponPowerBeaconComponent.EncodeUserValue(12.5f);

            Assert.That((value >> WeaponPowerBeaconComponent.TIME_SHIFT) & WeaponPowerBeaconComponent.TIME_MASK, Is.EqualTo(1250u));
            Assert.That(value & WeaponPowerBeaconComponent.ON_BIT, Is.Not.Zero);
        }
    }
}
