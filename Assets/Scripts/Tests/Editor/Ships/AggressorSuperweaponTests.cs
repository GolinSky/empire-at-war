using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Editor.AI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ships")]
    public sealed class AggressorSuperweaponTests
    {
        private const string WEAPONS = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
        private const string MATRIX = "Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset";

        private static readonly ShipClass[] SHIP_CLASSES =
        {
            ShipClass.Corvette, ShipClass.Frigate, ShipClass.Cruiser, ShipClass.HeavyCruiser, ShipClass.Capital,
            ShipClass.BattleCruiser, ShipClass.Dreadnought, ShipClass.Structure
        };

        [Test]
        public void IonCannon_StripsShieldsOnly_PlasmaCannonIgnoresThem()
        {
            WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS);
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);
            WeaponProfile ion = weapons.GetProfile(TestWeapons.AGGRESSOR_ION_MEGA_CANNON);
            WeaponProfile plasma = weapons.GetProfile(TestWeapons.AGGRESSOR_PLASMA_MEGA_CANNON);

            Assert.That(matrix.IsShieldPiercing(ion.DamageType), Is.False);
            Assert.That(matrix.GetShipShieldMultiplier(ion.DamageType), Is.GreaterThan(0f));
            Assert.That(matrix.IsShieldPiercing(plasma.DamageType), Is.True);
            foreach (ShipClass target in SHIP_CLASSES)
            {
                Assert.That(matrix.GetDamageMultiplier(ion.DamageType, target), Is.Zero, target.ToString());
                Assert.That(matrix.GetDamageMultiplier(plasma.DamageType, target), Is.GreaterThan(0f), target.ToString());
            }

            Assert.That(ion.BlastDamage, Is.Zero);
            Assert.That(plasma.BlastDamage, Is.GreaterThan(0f).And.LessThan(plasma.Damage));
            Assert.That(plasma.BlastRadius, Is.GreaterThan(0f));
            Assert.That(ion.Reload, Is.EqualTo(plasma.Reload).Within(0.01f), "The pair must reload in step.");
            Assert.That(ion.Range, Is.EqualTo(plasma.Range).Within(1f), "The pair must reach the same targets.");
        }

        [Test]
        public void Blast_SurvivesEveryProfileCopy()
        {
            WeaponProfile plasma = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS)
                .GetProfile(TestWeapons.AGGRESSOR_PLASMA_MEGA_CANNON);

            foreach (WeaponProfile copy in new[]
                         { plasma.WithColor(Color.red), plasma.WithRangeMultiplier(2f), plasma.WithProjectileSpeed(1f) })
            {
                Assert.That(copy.BlastDamage, Is.EqualTo(plasma.BlastDamage));
                Assert.That(copy.BlastRadius, Is.EqualTo(plasma.BlastRadius));
                Assert.That(copy.DamageType, Is.EqualTo(plasma.DamageType));
            }

            Assert.That(plasma.WithDamageMultiplier(2f).BlastDamage, Is.EqualTo(plasma.BlastDamage * 2f).Within(0.01f));
        }

        [TestCase("AggressorShipData")]
        [TestCase("MercilessShipData")]
        public void IonMount_LeadsThePlasmaMountOfTheSameWeaponComponent(string shipDataName)
        {
            ShipData data = AssetDatabase.FindAssets(shipDataName + " t:" + nameof(ShipData))
                .Select(guid => AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(guid)))
                .Single(ship => ship.name == shipDataName);
            WeaponHardPoint[] mounts = WeaponLoadoutBaker.LoadShipView(data).GetComponentsInChildren<WeaponHardPoint>(true);
            WeaponHardPoint ion = mounts.Single(mount => mount.WeaponType == TestWeapons.AGGRESSOR_ION_MEGA_CANNON);
            WeaponHardPoint plasma = mounts.Single(mount => mount.WeaponType == TestWeapons.AGGRESSOR_PLASMA_MEGA_CANNON);

            Assert.That(GetFollower(ion), Is.SameAs(plasma));
            Assert.That(mounts.Where(mount => mount != ion).Select(GetFollower), Is.All.Null);
            Assert.That(ion.MinYaw, Is.EqualTo(plasma.MinYaw));
            Assert.That(ion.MaxYaw, Is.EqualTo(plasma.MaxYaw));
            Assert.That(ion.MinYaw, Is.LessThan(0f), "The cannons fire over the bow.");
            Assert.That(ion.MaxYaw, Is.GreaterThan(0f), "The cannons fire over the bow.");
        }

        private static WeaponHardPoint GetFollower(WeaponHardPoint mount)
        {
            using (SerializedObject serialized = new SerializedObject(mount))
            {
                return (WeaponHardPoint)serialized.FindProperty("salvoFollower").objectReferenceValue;
            }
        }
    }
}
