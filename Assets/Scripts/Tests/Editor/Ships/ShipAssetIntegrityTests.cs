using System.Linq;
using EmpireAtWar.Components.Ship.Cloak;
using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.DefendPlatform;
using EmpireAtWar.Entities.SpaceStation;
using EmpireAtWar.Entities.Ship.Data;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Models.Health;
using EmpireAtWar.Services.ShipAbilities;
using EmpireAtWar.ViewComponents.Health;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ships")]
    public sealed class ShipAssetIntegrityTests
    {
        [Test]
        public void SavedShips_InstalledHardpointsCoverHullBudgetWithoutFlatOverrides()
        {
            string settingsPath = AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:HardPointHealthSettings").Single());
            HardPointHealthBudget budget = AssetDatabase.LoadAssetAtPath<HardPointHealthSettings>(settingsPath).CreateBudget();
            foreach (BalanceUnit unit in BalanceInventory.BuildCombat().Units.Where(unit => unit.Data is ShipData))
            {
                ShipData data = (ShipData)unit.Data;
                Assert.That(new SerializedObject(data).FindProperty("hardPointHealth"), Is.Null, unit.Caption);
                HardPoint[] mounts = unit.Components.OfType<HealthComponent>().Single().ShipUnits.ToArray();
                if (mounts.Length == 0) continue;
                Assert.That(mounts.All(point => point.HealthOverride == 0f), Is.True, unit.Caption);
                HardPointModel[] models = mounts.Select(point => new HardPointModel(point.HardPointType,
                    point.Id, point.UnlockLevel, healthWeight: point.HealthWeight)).ToArray();
                float[] health = budget.Calculate(data.Hull, data.ShipClass, models);
                Assert.That(health.Sum(), Is.GreaterThanOrEqualTo(data.Hull * HardPointHealthBudget.DEFAULT_BUDGET_RATIO - 0.1f),
                    unit.Caption);
                for (int i = 0; i < models.Length; i++)
                    if (models[i].UnlockLevel <= 1)
                        Assert.That(health[i], Is.GreaterThan(0f), unit.Caption + " / " + mounts[i].name);
            }
        }

        [Test]
        public void SavedStationsAndDefendPlatforms_HardpointsTakeLargerHullShareThanShips()
        {
            string settingsPath = AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:HardPointHealthSettings").Single());
            HardPointHealthBudget budget = AssetDatabase.LoadAssetAtPath<HardPointHealthSettings>(settingsPath).CreateBudget();
            EntityComponentData[] structures = AssetDatabase.FindAssets("t:SpaceStationData")
                .Select(guid => AssetDatabase.LoadAssetAtPath<SpaceStationData>(AssetDatabase.GUIDToAssetPath(guid)).ComponentData)
                .Concat(AssetDatabase.FindAssets("t:DefendPlatformData")
                    .Select(guid => AssetDatabase.LoadAssetAtPath<DefendPlatformData>(AssetDatabase.GUIDToAssetPath(guid)).ComponentData))
                .ToArray();
            Assert.That(structures, Is.Not.Empty);
            foreach (EntityComponentData data in structures)
            {
                Assert.That(data.UsesHullHardPointBudget, Is.True);
                Assert.That(data.ShipClass, Is.EqualTo(ShipClass.Structure));
            }

            // Same hull and mounts: a structure's hardpoints must outlast a ship's, whatever the tuned ratios are.
            HardPointModel[] mounts = { new HardPointModel(HardPointType.Weapon, 0), new HardPointModel(HardPointType.ShieldGenerator, 1) };
            float structureTotal = budget.Calculate(10000f, ShipClass.Structure, mounts).Sum();
            float shipTotal = budget.Calculate(10000f, ShipClass.Capital, mounts).Sum();
            Assert.That(structureTotal, Is.GreaterThan(shipTotal));
            Assert.That(structureTotal, Is.GreaterThan(10000f), "Hardpoints must not all fall before the hull.");
        }

        [Test]
        public void CloakShips_BindCloakComponentWithEveryReferenceAssigned()
        {
            BalanceUnit[] cloakShips = BalanceInventory.BuildCombat().Units
                .Where(unit => unit.Data is ShipData data && data.Abilities.Contains(ShipAbilityId.Cloak)).ToArray();
            Assert.That(cloakShips, Is.Not.Empty);
            foreach (BalanceUnit unit in cloakShips)
            {
                EntityBindings bindings = unit.Prefab.GetComponent<EntityBindings>();
                CloakComponent cloak = bindings.Cloak;
                Assert.That(cloak, Is.Not.Null, unit.Caption + ": ShipInstaller registers the cloak from EntityBindings.Cloak.");
                Assert.That(bindings.Injectables, Has.No.Member(cloak),
                    unit.Caption + ": an injectable would also be injected for hostile viewers.");
                var serialized = new SerializedObject(cloak);
                SerializedProperty hulls = serialized.FindProperty("hullRenderers");
                Assert.That(hulls.arraySize, Is.GreaterThan(0), unit.Caption);
                for (int i = 0; i < hulls.arraySize; i++)
                    Assert.That(hulls.GetArrayElementAtIndex(i).objectReferenceValue, Is.Not.Null, unit.Caption);
                Assert.That(serialized.FindProperty("shieldRenderer").objectReferenceValue, Is.Not.Null, unit.Caption);
                Assert.That(serialized.FindProperty("cloakMaterial").objectReferenceValue, Is.Not.Null, unit.Caption);
            }
        }

        [TestCase("AcclamatorAssault")]
        [TestCase("VictoryI")]
        [TestCase("VictoryII")]
        public void RepairedShip_EveryHardPointIsTargetableAndHasHealth(string ship)
        {
            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Prefabs/Models/Ships/Empire/View/{ship}ShipView.prefab");
            ShipData data = AssetDatabase.LoadAssetAtPath<ShipData>(
                $"Assets/Settings/Data/Ship/Empire/{ship}ShipData.asset");
            HardPoint[] hardPoints = view.GetComponentsInChildren<HardPoint>(true);
            HealthComponent health = view.GetComponentsInChildren<HealthComponent>(true).Single();

            Assert.That(hardPoints, Is.Not.Empty);
            Assert.That(health.ShipUnits, Is.EquivalentTo(hardPoints));
            Assert.That(health.ShipUnits.Distinct().Count(), Is.EqualTo(health.ShipUnits.Count));
            foreach (HardPoint hardPoint in hardPoints)
            {
                Assert.That(hardPoint.HealthWeight, Is.GreaterThan(0f), hardPoint.name);
                Assert.That(hardPoint.HealthOverride, Is.Zero, hardPoint.name);
            }
        }

        [TestCase("Empire", "Victory")]
        [TestCase("Empire", "VictoryI")]
        [TestCase("Empire", "VictoryII")]
        [TestCase("Republic", "Arquitens")]
        [TestCase("Republic", "HeavyDreadnought")]
        [TestCase("Separatist", "Munificent")]
        [TestCase("Separatist", "Recusant")]
        public void NonCarrier_HasNoPhantomHangarHealth(string faction, string ship)
        {
            ShipData data = AssetDatabase.LoadAssetAtPath<ShipData>(
                $"Assets/Settings/Data/Ship/{faction}/{ship}ShipData.asset");
            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Prefabs/Models/Ships/{faction}/View/{ship}ShipView.prefab");

            Assert.That(data.HangarBays, Is.Empty);
            Assert.That(data.UsesHullHardPointBudget, Is.True);
            Assert.That(view.GetComponentsInChildren<HardPoint>(true)
                .Any(h => h.HardPointType == HardPointType.Hangar), Is.False);
        }

        [Test]
        public void Endurance_ContainsOnlyOperationalBays()
        {
            ShipData data = AssetDatabase.LoadAssetAtPath<ShipData>(
                "Assets/Settings/Data/Ship/Rebellion/EnduranceShipData.asset");

            Assert.That(data.HangarBays, Is.Not.Empty);
            Assert.That(data.HangarBays.All(b => b.MaxActive > 0 && b.Reserve > 0), Is.True);
        }

        [Test]
        public void Arquitens_UsesItsOwnWreckPrefab()
        {
            ShipData data = AssetDatabase.LoadAssetAtPath<ShipData>(
                "Assets/Settings/Data/Ship/Republic/ArquitensShipData.asset");

            Assert.That(data.Wreck, Is.Not.Null);
            Assert.That(data.Wreck.PrefabKey, Is.Not.Empty);
            Assert.That(AssetDatabase.GUIDToAssetPath(data.Wreck.PrefabKey),
                Is.EqualTo("Assets/Prefabs/Models/Wrecks/ArquitensWreckView.prefab"));
        }
    }
}
