using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Ui.Hud.ShipSelection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Squadrons")]
    public sealed class UnderworldHeroFighterTests
    {
        [TestCase(SquadronType.BosskHoundsTooth)]
        [TestCase(SquadronType.IG88IG2000)]
        public void Heroes_AreUniqueUnderworldSingleFightersWhoseLoadoutMatchesTheirMounts(SquadronType type)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:FactionCatalog").Single()));
            Assert.That(catalog.Factions.Where(faction => faction.Squadrons.ContainsKey(type))
                .Select(faction => faction.FactionType), Is.EqualTo(new[] { FactionType.Underworld }));
            FactionData entry = catalog.Get(FactionType.Underworld).Squadrons[type];
            Assert.That(entry.IsHero, Is.True);
            Assert.That(entry.MaxCount, Is.EqualTo(1));
            Assert.That(entry.Price, Is.GreaterThan(0));
            Assert.That(entry.BuildTime, Is.GreaterThan(0));
            Assert.That(entry.UnitCapacity, Is.GreaterThan(0));
            Assert.That(AssetDatabase.GetAssetPath(entry.Icon),
                Is.EqualTo($"Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/{type}Icon.png"));
            var ui = AssetDatabase.LoadAssetAtPath<ShipUiData>("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
            Assert.That(ui.GetSquadronIcon(type), Is.EqualTo(entry.Icon));

            var data = AssetDatabase.LoadAssetAtPath<SquadronData>(
                $"Assets/Settings/Data/Squadron/{type}SquadronData.asset");
            Assert.That(data.ShipClass, Is.EqualTo(ShipClass.HeroStrikecraft));
            Assert.That(data.MemberCount, Is.EqualTo(1));
            Assert.That(data.MemberHull, Is.GreaterThan(0f));
            Assert.That(data.CombatSpeed, Is.GreaterThanOrEqualTo(data.CruiseSpeed));

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Prefabs/Models/Squadrons/{type}SquadronView.prefab");
            var flight = new SerializedObject(prefab.GetComponentInChildren<SquadronFlightComponent>(true));
            var health = new SerializedObject(prefab.GetComponentInChildren<SquadronHealthComponent>(true));
            Assert.That(flight.FindProperty("fighters").arraySize, Is.EqualTo(1));
            Assert.That(health.FindProperty("fighters").arraySize, Is.EqualTo(1));
            Assert.That(health.FindProperty("fighters").GetArrayElementAtIndex(0).objectReferenceValue,
                Is.EqualTo(flight.FindProperty("fighters").GetArrayElementAtIndex(0).objectReferenceValue));

            // One mount per loadout row: the data and the view name the same weapons.
            WeaponHardPoint[] guns = prefab.GetComponentsInChildren<WeaponHardPoint>(true);
            Assert.That(data.WeaponLoadout.Select(gun => (gun.WeaponType, gun.Count)),
                Is.EquivalentTo(guns.Select(gun => (gun.WeaponType, 1))));
            SerializedProperty hardPoints =
                new SerializedObject(prefab.GetComponentInChildren<WeaponComponent>(true)).FindProperty("hardPoints");
            Assert.That(Enumerable.Range(0, hardPoints.arraySize)
                .Select(index => hardPoints.GetArrayElementAtIndex(index).objectReferenceValue),
                Is.EquivalentTo(guns));
            Assert.That(prefab.GetComponent<EntityBindings>().Injectables, Is.SupersetOf(guns));

            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Prefabs/Ui/Reinforcement/{type}ReinforcementView.prefab"), Is.Not.Null);
        }
    }
}
