using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Profundity: the Rebel hero version of the MC75, same ship with stronger data and a shield ability.</summary>
    [Category("Ships")]
    public sealed class RebellionHeroCruiserTests
    {
        private const string VIEWS = "Assets/Prefabs/Models/Ships/Rebellion/View/";
        private const string BASE_VIEW = VIEWS + "MC75ProfundityShipView.prefab";
        private const string VIEW = VIEWS + "ProfundityShipView.prefab";
        private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/ProfundityReinforcementView.prefab";
        private const string BASE_DATA = "Assets/Settings/Data/Ship/Rebellion/MC75ProfundityShipData.asset";
        private const string DATA = "Assets/Settings/Data/Ship/Rebellion/ProfundityShipData.asset";
        private const string SHIPS = "Assets/Settings/Data/Ship/Shared/ShipsData.asset";
        private const string FACTION = "Assets/Settings/Data/Factions/Rebellion/RebellionFaction.asset";

        [Test]
        public void SavedHero_IsRegisteredAsASingleRebelHero_WithItsOwnName()
        {
            foreach (string path in new[] { VIEW, DATA, PREVIEW })
            {
                var entry = AddressableAssetSettingsDefaultObject.Settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
                Assert.That(entry.address, Is.EqualTo(System.IO.Path.GetFileNameWithoutExtension(path)), path);
            }

            Assert.That(AssetDatabase.LoadAssetAtPath<ShipsData>(SHIPS).GetShipDataPath(TestUnits.PROFUNDITY),
                Is.EqualTo(AssetDatabase.AssetPathToGUID(DATA)));
            var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>(FACTION);
            FactionData hero = faction.Ships[TestUnits.PROFUNDITY];
            Assert.That(hero.IsHero, Is.True);
            Assert.That(hero.MaxCount, Is.EqualTo(1));
            Assert.That(hero.DisplayName, Is.Not.EqualTo(faction.Ships[TestUnits.MC75_PROFUNDITY].DisplayName));
            Assert.That(faction.FleetJobs.Entries.Any(entry => entry.Unit.Equals(UnitTypeId.Ship(TestUnits.PROFUNDITY))), Is.True);
        }

        [Test]
        public void SavedView_IsMc75VariantWithEveryHardPointRegistered()
        {
            var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(view),
                Is.EqualTo(AssetDatabase.LoadAssetAtPath<GameObject>(BASE_VIEW)));
            HealthComponent health = view.GetComponentsInChildren<HealthComponent>(true).Single();
            Assert.That(health.ShipUnits, Is.EquivalentTo(view.GetComponentsInChildren<HardPoint>(true)));
        }

        [Test]
        public void SavedData_IsStrongerThanTheMc75_AndAddsPowerToShields()
        {
            var mc75 = AssetDatabase.LoadAssetAtPath<ShipData>(BASE_DATA);
            var hero = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
            Assert.That(hero.Hull, Is.GreaterThan(mc75.Hull));
            Assert.That(hero.Shields, Is.GreaterThan(mc75.Shields));
            Assert.That(hero.WeaponDamageMultiplier, Is.GreaterThan(mc75.WeaponDamageMultiplier));
            Assert.That(hero.ShipClass, Is.EqualTo(mc75.ShipClass));
            Assert.That(hero.Abilities, Is.EquivalentTo(mc75.Abilities.Append(ShipAbilityId.BoostShieldPower)));
        }
    }
}
