using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Editor;
using EmpireAtWar.Platform.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Audio")]
    public sealed class ShipSfxDataCoverageTests
    {
        private const string DATA_PATH = "Assets/Settings/Data/Models/Audio/ShipSfxData.asset";

        [TestCase(TestAbilities.INVULNERABILITY)]
        [TestCase(TestAbilities.BOOST_SHIELD_POWER)]
        public void ShieldAbilityTransitionsUseHighPriorityLocalFeedback(ShipAbilityId ability)
        {
            ShipSfxData data = AssetDatabase.LoadAssetAtPath<ShipSfxData>(DATA_PATH);
            ShipAbilityAudioProfile profile = data.GetAbility(ability);
            foreach (SfxProfile cue in new[] { profile.Start, profile.End })
            {
                Assert.That(cue.LocalFeedback, Is.True);
                Assert.That(cue.HasClip, Is.True);
                Assert.That(cue.Volume, Is.EqualTo(1f));
                Assert.That(cue.Priority, Is.GreaterThan(data.Alarm.Priority));
                Assert.That(cue.MaxInstances, Is.EqualTo(1));
            }
        }

        [Test]
        public void EveryUnitResolvesAnEngineAndExplosion()
        {
            ShipSfxData data = AssetDatabase.LoadAssetAtPath<ShipSfxData>(DATA_PATH);
            Assert.That(data, Is.Not.Null);
            foreach (ShipDefinition ship in EditorUnitCatalog.Load().Ships)
                AssertUnit(data.GetUnit(ship.TypeId.ShipType), ship.Key);
            foreach (SquadronDefinition squadron in EditorUnitCatalog.Load().Squadrons)
                AssertUnit(data.GetUnit(squadron.TypeId.SquadronType), squadron.Key);
        }

        [Test]
        public void DestructionTiersUseDistinctWorldOneShots()
        {
            ShipSfxData data = AssetDatabase.LoadAssetAtPath<ShipSfxData>(DATA_PATH);
            Assert.That(data, Is.Not.Null);
            foreach (SfxProfile profile in new[] { data.BigUnitExplosion, data.MediumUnitExplosion })
            {
                Assert.That(profile, Is.Not.Null);
                Assert.That(profile.HasClip, Is.True);
                Assert.That(profile.Loop, Is.False);
                Assert.That(profile.LocalFeedback, Is.False);
            }

            Assert.That(data.BigUnitExplosion.GetClip(), Is.Not.SameAs(data.MediumUnitExplosion.GetClip()));
        }

        [Test]
        public void EveryRandomClipPoolContainsOnlyAssignedClips()
        {
            ShipSfxData data = AssetDatabase.LoadAssetAtPath<ShipSfxData>(DATA_PATH);
            Assert.That(data, Is.Not.Null);
            using var serialized = new SerializedObject(data);
            SerializedProperty property = serialized.GetIterator();
            int checkedClips = 0;
            while (property.Next(true))
            {
                if (!property.isArray || property.propertyType == SerializedPropertyType.String ||
                    property.arrayElementType != "PPtr<$AudioClip>") continue;
                for (int i = 0; i < property.arraySize; i++)
                {
                    Assert.That(property.GetArrayElementAtIndex(i).objectReferenceValue, Is.InstanceOf<AudioClip>(),
                        $"{property.propertyPath}[{i}]");
                    checkedClips++;
                }
            }
            Assert.That(checkedClips, Is.GreaterThan(0));
        }

        [Test]
        public void AbilityCuesOutrankEveryAlarm()
        {
            ShipSfxData data = AssetDatabase.LoadAssetAtPath<ShipSfxData>(DATA_PATH);
            Assert.That(data, Is.Not.Null);
            float alarm = data.Alarm.Priority;
            foreach (ShipDefinition ship in EditorUnitCatalog.Load().Ships)
                if (data.GetUnit(ship.TypeId.ShipType).Alarm != null) alarm = Mathf.Max(alarm, data.GetUnit(ship.TypeId.ShipType).Alarm.Priority);
            Assert.That(data.AbilityActivated.Priority, Is.GreaterThan(alarm));
            using var serialized = new SerializedObject(data);
            SerializedProperty abilities = serialized.FindProperty("abilities");
            for (int i = 0; i < abilities.arraySize; i++)
                Assert.That(abilities.GetArrayElementAtIndex(i).FindPropertyRelative("start.priority").floatValue,
                    Is.GreaterThan(alarm), $"abilities[{i}].start");
        }

        [Test]
        public void EveryConfiguredShipAbilityResolvesSfx()
        {
            ShipSfxData data = AssetDatabase.LoadAssetAtPath<ShipSfxData>(DATA_PATH);
            Assert.That(data, Is.Not.Null);
            string[] guids = AssetDatabase.FindAssets("t:ShipData", new[] { "Assets/Settings/Data/Ship" });
            Assert.That(guids, Is.Not.Empty);
            foreach (string guid in guids)
            {
                ShipData ship = AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (ShipAbilityId ability in ship.Abilities)
                    Assert.That(data.GetAbility(ability), Is.Not.Null, $"{ship.name}:{ability}");
            }
        }

        private static void AssertUnit(ShipUnitAudioProfile profile, string unit)
        {
            Assert.That(profile, Is.Not.Null, unit);
            Assert.That(profile.Engine, Is.Not.Null, unit);
            Assert.That(profile.Engine.Loop, Is.True, unit);
            Assert.That(profile.Engine.GetClip(), Is.Not.Null, unit);
            Assert.That(profile.Explosion, Is.Not.Null, unit);
            Assert.That(profile.Explosion.GetClip(), Is.Not.Null, unit);
        }
    }
}
