using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Editor.AI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class WeaponLoadoutBakeTests
    {
        private const string WEAPONS_DATA = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
        private const string DAMAGE_MATRIX = "Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset";
        private const string REBAKE_HINT = "Run Tools/Empire At War/Units/AI/Bake Weapon Loadouts.";

        [Test]
        public void ShipLoadouts_MatchViewPrefabs()
        {
            foreach (ShipData data in WeaponLoadoutBaker.LoadAll<ShipData>(WeaponLoadoutBaker.SHIP_DATA_FOLDER))
            {
                Assert.That(Describe(data.WeaponLoadout),
                    Is.EqualTo(Describe(WeaponLoadoutBaker.DeriveLoadout(WeaponLoadoutBaker.LoadShipView(data)))),
                    $"{data.name}: {REBAKE_HINT}");
            }
        }

        [Test]
        public void SquadronLoadouts_MatchViewPrefabs()
        {
            foreach (SquadronData data in
                     WeaponLoadoutBaker.LoadAll<SquadronData>(WeaponLoadoutBaker.SQUADRON_DATA_FOLDER))
            {
                GameObject view = WeaponLoadoutBaker.LoadSquadronView(data);
                Assert.That(Describe(data.WeaponLoadout),
                    Is.EqualTo(Describe(WeaponLoadoutBaker.DeriveLoadout(view))), $"{data.name}: {REBAKE_HINT}");
                Assert.That(data.MemberCount, Is.EqualTo(WeaponLoadoutBaker.DeriveMemberCount(view)).And.Positive,
                    $"{data.name}: {REBAKE_HINT}");
            }
        }

        [TestCase(TestWeapons.LASER, true)]
        [TestCase(TestWeapons.POINT_DEFENSE, false)]
        public void CombatRating_SquadronShieldsTakeTheHullMultiplier(
            WeaponType weaponType, bool canHitCapital)
        {
            WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_DATA);
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX);
            WeaponLoadoutEntry[] loadout = { new WeaponLoadoutEntry(weaponType, 1) };
            UnitCombatProfile profile = UnitCombatProfileFactory.Create(ShipClass.Corvette, 500f, 800f,
                loadout, weapons, matrix, Array.Empty<UnitCombatProfile>());
            WeaponProfile weapon = weapons.GetProfile(weaponType);
            float rawDps = weapon.Damage * weapon.ShotsPerSalvo / weapon.Reload;
            float fighterShieldDps = HitDps(ShipClass.Fighter) *
                matrix.GetDamageMultiplier(weapon.DamageType, ShipClass.Fighter);
            float capitalShieldDps = canHitCapital
                ? HitDps(ShipClass.Capital) * matrix.GetShipShieldMultiplier(weapon.DamageType)
                : 0f;

            Assert.That(profile.ShieldDps(ShipClass.Fighter), Is.EqualTo(fighterShieldDps).Within(0.001f));
            Assert.That(profile.ShieldDps(ShipClass.Capital), Is.EqualTo(capitalShieldDps).Within(0.001f));

            float HitDps(ShipClass target) => rawDps * weapon.GetDamageBias(target) *
                Math.Min(1f, matrix.GetAccuracy(weapon.DamageType, target) * weapon.GetAccuracyBias(target));
        }

        [TestCase(ShipClass.HeavyCruiser)]
        [TestCase(ShipClass.Capital)]
        [TestCase(ShipClass.BattleCruiser)]
        [TestCase(ShipClass.Dreadnought)]
        [TestCase(ShipClass.Corvette)]
        public void CombatRating_HeavyWeaponsApplyCaliberDamageAndAccuracy(ShipClass target)
        {
            WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_DATA);
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX);
            WeaponProfile weapon = weapons.GetProfile(TestWeapons.HEAVY_TURBOLASER);
            UnitCombatProfile profile = UnitCombatProfileFactory.Create(ShipClass.Capital, 1000f, 1000f,
                new[] { new WeaponLoadoutEntry(TestWeapons.HEAVY_TURBOLASER, 1) },
                weapons, matrix, Array.Empty<UnitCombatProfile>());
            float expectedHitDps = weapon.Damage * weapon.ShotsPerSalvo / weapon.Reload *
                Math.Min(1f, matrix.GetAccuracy(weapon.DamageType, target) * weapon.GetAccuracyBias(target)) *
                weapon.GetDamageBias(target);

            Assert.That(profile.HullDps(target), Is.EqualTo(expectedHitDps *
                matrix.GetDamageMultiplier(weapon.DamageType, target) *
                matrix.GetStructureDamageScale(weapon.DamageType, target, false)).Within(0.001f));
            Assert.That(profile.ShieldDps(target), Is.EqualTo(expectedHitDps *
                matrix.GetShipShieldMultiplier(weapon.DamageType)).Within(0.001f));
        }

        [Test]
        public void CombatRating_AppliesTheUnitFactionDamageScale()
        {
            WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_DATA);
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX);
            var loadout = new[] { new WeaponLoadoutEntry(TestWeapons.HEAVY_DUAL_ION_CANNON, 1) };
            UnitCombatProfile neutral = UnitCombatProfileFactory.Create(ShipClass.Capital, 1000f, 1000f, loadout,
                weapons, matrix, Array.Empty<UnitCombatProfile>());
            UnitCombatProfile rebel = UnitCombatProfileFactory.Create(ShipClass.Capital, 1000f, 1000f, loadout,
                weapons, matrix, Array.Empty<UnitCombatProfile>(), faction: TestFactions.REBELLION);
            float scale = matrix.GetFactionDamageMultiplier(TestFactions.REBELLION, TestDamageTypes.ION);

            Assert.That(rebel.ShieldDps(ShipClass.Capital),
                Is.EqualTo(neutral.ShieldDps(ShipClass.Capital) * scale).Within(0.001f));
            Assert.That(rebel.HullDps(ShipClass.Capital),
                Is.EqualTo(neutral.HullDps(ShipClass.Capital) * scale).Within(0.001f));
        }

        [Test]
        public void CombatRating_AppliesTheShipWeaponDamageMultiplier()
        {
            WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_DATA);
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX);
            var loadout = new[] { new WeaponLoadoutEntry(TestWeapons.DUAL_HEAVY_TURBOLASER, 1),
                new WeaponLoadoutEntry(TestWeapons.HEAVY_QUAD_MASS_DRIVER, 1) };
            UnitCombatProfile plain = UnitCombatProfileFactory.Create(ShipClass.Dreadnought, 1000f, 1000f, loadout,
                weapons, matrix, Array.Empty<UnitCombatProfile>());
            UnitCombatProfile doubled = UnitCombatProfileFactory.Create(ShipClass.Dreadnought, 1000f, 1000f, loadout,
                weapons, matrix, Array.Empty<UnitCombatProfile>(), unitDamageMultiplier: 2f);

            Assert.That(doubled.ShieldDps(ShipClass.Capital), Is.EqualTo(plain.ShieldDps(ShipClass.Capital) * 2f).Within(0.001f));
            Assert.That(doubled.HullDps(ShipClass.Capital), Is.EqualTo(plain.HullDps(ShipClass.Capital) * 2f).Within(0.001f));
            Assert.That(doubled.PiercingDps(ShipClass.Capital), Is.EqualTo(plain.PiercingDps(ShipClass.Capital) * 2f).Within(0.001f));
            Assert.That(plain.PiercingDps(ShipClass.Capital), Is.GreaterThan(0f), "Mass drivers pierce shields.");
        }

        [TestCase(ShipClass.Capital, ShipClass.Capital)]
        [TestCase(ShipClass.Bomber, ShipClass.Capital)]
        [TestCase(ShipClass.Capital, ShipClass.Structure)]
        [TestCase(ShipClass.Bomber, ShipClass.Structure)]
        public void CombatRating_HullDamageTakesTheStructureDamageScale(ShipClass attacker, ShipClass target)
        {
            WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_DATA);
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX);
            const WeaponType BLOCKED = TestWeapons.LASER;
            const WeaponType PIERCING = TestWeapons.HEAVY_QUAD_MASS_DRIVER;
            UnitCombatProfile profile = UnitCombatProfileFactory.Create(attacker, 1000f, 1000f,
                new[] { new WeaponLoadoutEntry(BLOCKED, 1), new WeaponLoadoutEntry(PIERCING, 1) },
                weapons, matrix, Array.Empty<UnitCombatProfile>());
            float blockedScale = matrix.GetStructureDamageScale(weapons.GetProfile(BLOCKED).DamageType, target,
                attacker.IsStrikecraft());
            float piercingScale = matrix.GetStructureDamageScale(weapons.GetProfile(PIERCING).DamageType, target,
                attacker.IsStrikecraft());

            Assert.That(profile.FullHullDps(target), Is.Positive);
            Assert.That(profile.FullPiercingDps(target), Is.Positive);
            Assert.That(profile.HullDps(target), Is.EqualTo(profile.FullHullDps(target) * blockedScale).Within(0.001f));
            Assert.That(profile.PiercingDps(target),
                Is.EqualTo(profile.FullPiercingDps(target) * piercingScale).Within(0.001f));
        }

        [Test]
        public void CombatRating_SquadronTargetsTakeFullDamage()
        {
            WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_DATA);
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX);
            UnitCombatProfile profile = UnitCombatProfileFactory.Create(ShipClass.Corvette, 1000f, 1000f,
                new[] { new WeaponLoadoutEntry(TestWeapons.LASER, 1) }, weapons, matrix, Array.Empty<UnitCombatProfile>());

            Assert.That(profile.HullDps(ShipClass.Fighter), Is.Positive);
            Assert.That(profile.HullDps(ShipClass.Fighter), Is.EqualTo(profile.FullHullDps(ShipClass.Fighter)));
        }

        [Test]
        public void CombatRating_AbilityDamageTakesTheScaleOfItsDamageType()
        {
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX);
            UnitCombatProfile Rate(DamageType damageType) => UnitCombatProfileFactory.Create(ShipClass.BattleCruiser,
                1f, 1f, Array.Empty<WeaponLoadoutEntry>(), null, matrix, Array.Empty<UnitCombatProfile>(),
                abilities: new[] { new AbilityDamageRate(damageType, 1000f, 10f, _ => 1f) });

            foreach (DamageType damageType in new[] { TestDamageTypes.SUPERLASER, TestDamageTypes.ION })
            {
                UnitCombatProfile profile = Rate(damageType);
                float full = profile.FullHullDps(ShipClass.Capital) + profile.FullPiercingDps(ShipClass.Capital);
                Assert.That(full, Is.Positive, damageType.ToString());
                Assert.That(profile.HullDps(ShipClass.Capital) + profile.PiercingDps(ShipClass.Capital),
                    Is.EqualTo(full * matrix.GetStructureDamageScale(damageType, ShipClass.Capital, false)).Within(0.001f),
                    damageType.ToString());
            }
            Assert.That(matrix.GetStructureDamageScale(TestDamageTypes.SUPERLASER, ShipClass.Capital, false), Is.EqualTo(1f),
                "Superweapons ignore the structure scale.");
        }

        [Test]
        public void EveryArmedUnit_GetsACombatRating()
        {
            WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_DATA);
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX);
            foreach (ShipData data in WeaponLoadoutBaker.LoadAll<ShipData>(WeaponLoadoutBaker.SHIP_DATA_FOLDER))
            {
                AssertRated(data.name, UnitCombatProfileFactory.Create(data.ShipClass, data.Hull, data.Shields,
                    data.WeaponLoadout, weapons, matrix, Array.Empty<UnitCombatProfile>()), data.WeaponLoadout);
            }

            foreach (SquadronData data in
                     WeaponLoadoutBaker.LoadAll<SquadronData>(WeaponLoadoutBaker.SQUADRON_DATA_FOLDER))
            {
                AssertRated(data.name, UnitCombatProfileFactory.Create(data.ShipClass,
                    data.TotalHull, data.TotalShields,
                    data.WeaponLoadout, weapons, matrix, Array.Empty<UnitCombatProfile>()), data.WeaponLoadout);
            }
        }

        private static void AssertRated(string name, UnitCombatProfile profile, IReadOnlyList<WeaponLoadoutEntry> loadout)
        {
            Assert.That(profile.Hull, Is.Positive, name);
            if (loadout.Count == 0)
            {
                return;
            }

            float total = ForceComposition.Classes.Sum(target =>
                profile.HullDps(target) + profile.PiercingDps(target));
            Assert.That(total, Is.Positive, $"{name} has weapons but deals no damage to any class.");
            Assert.That(float.IsInfinity(total) || float.IsNaN(total), Is.False, name);
        }

        private static string Describe(IEnumerable<WeaponLoadoutEntry> loadout) =>
            string.Join(", ", loadout.OrderBy(entry => entry.WeaponType).Select(entry => $"{CombatLogKeys.Get(entry.WeaponType)}×{entry.Count}"));
    }
}
