using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Services.ShipAbilities;
using EmpireAtWar.Services.ShipAbilities.Abilities;
using NUnit.Framework;
using UnityEditor;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Abilities")]
    public sealed class ShipAbilityCatalogTests
    {
        private const string CATALOG_PATH =
            "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset";

        [Test]
        public void Catalog_ContainsEveryAbilityWithAnIconAndTargetRange()
        {
            ShipAbilityCatalog catalog =
                AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);
            Assert.That(catalog, Is.Not.Null);

            foreach (ShipAbilityId id in Enum.GetValues(typeof(ShipAbilityId)))
            {
                if (id == ShipAbilityId.None) continue;
                ShipAbilityDefinition definition = catalog.Get(id);
                Assert.That(definition, Is.Not.Null, id.ToString());
                Assert.That(definition.Icon, Is.Not.Null, id.ToString());
                // Null also means the settings class was renamed or moved without [MovedFrom].
                Assert.That(definition.Settings, Is.Not.Null, id.ToString());
                if (definition.RequiresEnemyTarget)
                    Assert.That(definition.Range, Is.GreaterThan(0f), id.ToString());
            }
        }

        [Test]
        public void IonPulse_FastWaveSweepsTargetsBetweenFrames()
        {
            ShipAbilityCatalog catalog =
                AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);
            IonPulseSettings settings = (IonPulseSettings)catalog.Get(ShipAbilityId.IonPulse).Settings;
            Assert.That(settings.WaveSpeed, Is.GreaterThan(0f));
            // Range = one second of travel, so a single one-second frame finishes the wave.
            float range = settings.WaveSpeed;
            float midway = range * 0.5f;
            IonPulseModel wave = new IonPulseModel(settings.WaveSpeed);
            wave.Fire(range);

            wave.Advance(1f);

            Assert.That(wave.WaveComplete, Is.True);
            Assert.That(wave.Intersects(midway, 0f, settings.WaveRadius, settings.WaveThickness), Is.True);
            Assert.That(wave.Intersects(midway, settings.WaveRadius + 1f,
                settings.WaveRadius, settings.WaveThickness), Is.False);
        }

        [Test]
        public void EveryAbility_HasAnAutoPowerRoleOrAutoUseRule()
        {
            // The AI and player auto-power use abilities only through roles and rules; one without either is never
            // used automatically.
            ShipAbilityCatalog catalog =
                AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);
            foreach (KeyValuePair<ShipAbilityId, ShipAbilityDefinition> pair in Definitions(catalog))
                Assert.That(pair.Value.AutoPower != AutoPowerRole.None || ShipAbilityAutoUse.HasRule(pair.Value),
                    Is.True, $"{pair.Key} has neither an auto-power role nor an auto-use rule.");
        }

        [Test]
        public void LastingRuleAbilities_CanBeEndedByTheirStopRule()
        {
            // A stop rule ends the ability through a cancel, so the ability must allow one.
            ShipAbilityCatalog catalog =
                AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);
            foreach (KeyValuePair<ShipAbilityId, ShipAbilityDefinition> pair in Definitions(catalog))
                if (pair.Value.Settings is IShipAbilityAutoStopRule)
                    Assert.That(pair.Value.CanCancel, Is.True, $"{pair.Key} has a stop rule but cannot be cancelled.");
        }

        private static IEnumerable<KeyValuePair<ShipAbilityId, ShipAbilityDefinition>> Definitions(
            ShipAbilityCatalog catalog) =>
            ((DictionaryWrapper<ShipAbilityId, ShipAbilityDefinition>)typeof(ShipAbilityCatalog)
                .GetField("definitions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog)).Dictionary;

        [Test]
        public void ConfiguredShips_UseCatalogIdsWithoutDuplicates()
        {
            ShipAbilityCatalog catalog =
                AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);
            string[] guids = AssetDatabase.FindAssets("t:ShipData",
                new[] { "Assets/Settings/Data/Ship" });
            Assert.That(guids, Is.Not.Empty);
            foreach (string guid in guids)
            {
                ShipData ship = AssetDatabase.LoadAssetAtPath<ShipData>(
                    AssetDatabase.GUIDToAssetPath(guid));
                if (ship.UsesArtilleryStandoff)
                    Assert.That(ship.Abilities, Does.Contain(ShipAbilityId.FullSalvo), ship.name);
                HashSet<ShipAbilityId> seen = new HashSet<ShipAbilityId>();
                foreach (ShipAbilityId id in ship.Abilities)
                {
                    Assert.That(id, Is.Not.EqualTo(ShipAbilityId.None), ship.name);
                    Assert.That(seen.Add(id), Is.True, ship.name);
                    Assert.That(catalog.Get(id), Is.Not.Null, ship.name);
                }
            }
        }
    }
}
