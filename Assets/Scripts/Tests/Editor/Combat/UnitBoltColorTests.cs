using System;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.AI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class UnitBoltColorTests
    {
        private const string WEAPONS = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
        private const string SHIPS = "Assets/Settings/Data/Ship/";

        private static WeaponsData Weapons => AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS);

        // Every faction buys these at the merchant dock, so the buyer's faction color must not leak into their guns.
        [TestCase("Pirate/IPV1")]
        [TestCase("Pirate/InterceptorFrigate")]
        [TestCase("Pirate/MandalorianKeldabe")]
        public void SharedDockShips_FireOneColorForEveryOwner(string ship)
        {
            ShipData data = LoadShip(ship);
            WeaponComponent weapon = LoadWeapon(data);
            FactionType[] owners = TestFactionCatalog.Load().Factions.Select(faction => faction.FactionType).ToArray();

            foreach (WeaponLoadoutEntry entry in data.WeaponLoadout)
            {
                Color[] colors = owners.Select(owner =>
                    weapon.WithUnitBoltColor(Weapons.GetProfile(entry.WeaponType, owner)).Color).Distinct().ToArray();
                Assert.That(colors, Has.Length.EqualTo(1), $"{ship} {CombatLogKeys.Get(entry.WeaponType)}");
            }
        }

        // The plasma mega-cannon is a mass driver by family; a mass driver color on these ships would recolor it.
        [TestCase("Underworld/Aggressor")]
        [TestCase("Underworld/Merciless")]
        public void PlasmaMegaCannon_KeepsItsWeaponColor(string ship)
        {
            WeaponProfile plasma = Weapons.GetProfile(TestWeapons.AGGRESSOR_PLASMA_MEGA_CANNON);

            Assert.That(LoadWeapon(LoadShip(ship)).WithUnitBoltColor(plasma).Color, Is.EqualTo(plasma.Color));
        }

        [Test]
        public void UnitBoltColor_ChangesOnlyTheColor()
        {
            WeaponProfile stock = Weapons.GetProfile(TestWeapons.HEAVY_QUAD_MASS_DRIVER);
            WeaponProfile colored = LoadWeapon(LoadShip("Underworld/Vengeance")).WithUnitBoltColor(stock);

            Assert.That(colored.Color, Is.Not.EqualTo(stock.Color));
            Assert.That(colored.DamagePerSecond, Is.EqualTo(stock.DamagePerSecond));
            Assert.That(colored.Range, Is.EqualTo(stock.Range));
            Assert.That(colored.ShotPrefab, Is.EqualTo(stock.ShotPrefab));
        }

        private static ShipData LoadShip(string ship) =>
            AssetDatabase.LoadAssetAtPath<ShipData>($"{SHIPS}{ship}ShipData.asset");

        private static WeaponComponent LoadWeapon(ShipData data) =>
            WeaponLoadoutBaker.LoadShipView(data).GetComponentInChildren<WeaponComponent>(true);
    }
}
