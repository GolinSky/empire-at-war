using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.AI;
using EmpireAtWar.Game.Content;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class WeaponTaxonomyTests
    {
        private const string WEAPONS = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
        private const string MATRIX = "Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset";
        private const string SFX = "Assets/Settings/Data/Models/Audio/ShipSfxData.asset";
        private const string FACTIONS = "Assets/Settings/Data/Factions";
        private const float HEAVY_CALIBER_RAISE = 2.86f / 2.2f;

        private static WeaponsData Weapons => AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS);

        [TestCase(ShipClass.Corvette)]
        [TestCase(ShipClass.Frigate)]
        public void SavedShipWeapons_RespectClassCaliberRules(ShipClass shipClass)
        {
            WeaponsData weapons = Weapons;
            foreach (ShipData data in LoadAll<ShipData>().Where(data => data.ShipClass == shipClass))
            {
                foreach (WeaponLoadoutEntry entry in WeaponLoadoutBaker.DeriveLoadout(WeaponLoadoutBaker.LoadShipView(data)))
                {
                    WeaponDefinition definition = weapons.GetDefinition(entry.WeaponType);
                    string context = $"{data.name} mounts {definition.DisplayName}";
                    // The approved Procursator loadout explicitly includes triple support batteries.
                    if (data.name == "ProcursatorShipData" && entry.WeaponType == TestWeapons.PROCURSATOR_MEDIUM_TRIPLE_TURBOLASER)
                    {
                        Assert.That(definition.Caliber, Is.EqualTo(WeaponCaliber.Medium), context);
                        Assert.That(definition.Mount, Is.EqualTo(WeaponMount.Triple), context);
                        continue;
                    }
                    if (shipClass == ShipClass.Corvette)
                    {
                        Assert.That(definition.Family, Is.Not.EqualTo(TestWeaponFamilies.TURBOLASER), context);
                        Assert.That(definition.Caliber, Is.Not.EqualTo(WeaponCaliber.Heavy), context);
                    }
                    else if (shipClass == ShipClass.Frigate && definition.Family == TestWeaponFamilies.TURBOLASER)
                        Assert.That(definition.Caliber, Is.Not.EqualTo(WeaponCaliber.Heavy), context);
                }
            }
        }

        [Test]
        public void SavedShipLoadouts_MatchTheirFiringHardpoints()
        {
            foreach (ShipData data in LoadAll<ShipData>())
            {
                var mounted = WeaponLoadoutBaker.DeriveLoadout(WeaponLoadoutBaker.LoadShipView(data));
                Assert.That(data.WeaponLoadout.Select(entry => (entry.WeaponType, entry.Count)),
                    Is.EquivalentTo(mounted.Select(entry => (entry.WeaponType, entry.Count))), data.name);
            }
        }

        [Test]
        public void EveryHardpointWeapon_HasOneDefinitionAndBuildsAProfile()
        {
            WeaponsData weapons = Weapons;
            // Distinct: NUnit counts repeats, so a weapon that two units mount would not be a subset.
            WeaponType[] mounted = Loadouts().SelectMany(unit => unit.loadout).Select(entry => entry.WeaponType)
                .Distinct().ToArray();

            Assert.That(mounted, Is.SubsetOf(weapons.Weapons.Select(definition => definition.WeaponType)));
            foreach (WeaponDefinition definition in weapons.Weapons)
                Assert.That(weapons.GetProfile(definition.WeaponType).DamagePerSecond, Is.GreaterThan(0f), definition.Key);
        }

        [Test]
        public void EveryRow_HasItsOwnIdAndKey()
        {
            WeaponsData weapons = Weapons;
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);
            // Orbital super weapons fire from SuperWeaponData, not from hardpoints.
            WeaponType[] superWeapons = LoadAll<SuperWeaponData>().SelectMany(data =>
                EditorSuperWeaponCatalog.Load().Types
                    .Select(type => data.GetProfile(type).Weapon.WeaponType)).ToArray();

            Assert.That(weapons.Weapons.Select(row => row.WeaponType).Concat(superWeapons), Is.Unique);
            Assert.That(weapons.Families.Select(row => row.Family), Is.Unique);
            Assert.That(matrix.DamageTypes.Select(row => row.DamageType), Is.Unique);
            Assert.That(weapons.Weapons.Select(row => row.Key), Is.Unique.And.None.Empty);
            Assert.That(weapons.Families.Select(row => row.Key), Is.Unique.And.None.Empty);
            Assert.That(matrix.DamageTypes.Select(row => row.Key), Is.Unique.And.None.Empty);
        }

        [Test]
        public void EveryFamilyAndDamageTypeAWeaponNames_HasARow()
        {
            WeaponsData weapons = Weapons;
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);

            Assert.That(weapons.Weapons.Select(row => row.Family).Distinct(), Is.SubsetOf(weapons.Families.Select(row => row.Family)));
            Assert.That(weapons.Weapons.Select(row => weapons.GetProfile(row.WeaponType).DamageType)
                    .Append(KnownDamageTypes.PRECISION_STRIKE).Append(KnownDamageTypes.COMPOSITE_BEAM).Distinct(),
                Is.SubsetOf(matrix.DamageTypes.Select(row => row.DamageType)));
            Assert.That(new[] { KnownWeapons.LASER_BEAM, KnownWeapons.COMPOSITE_BEAM },
                Is.SubsetOf(weapons.Weapons.Select(row => row.WeaponType)));
        }

        [Test]
        public void IonWeapons_NeverFireAtStrikecraft()
        {
            WeaponsData weapons = Weapons;
            foreach (WeaponDefinition definition in weapons.Weapons)
            {
                WeaponProfile profile = weapons.GetProfile(definition.WeaponType);
                if (profile.DamageType is TestDamageTypes.ION or TestDamageTypes.ION_CANNON)
                    Assert.That(profile.ShipsOnly, Is.True, definition.Key);
            }
        }

        [Test]
        public void SquadronWarheads_AreLaunchersOfSquadronFamilies()
        {
            foreach (WeaponFamilyRule family in Weapons.Families)
            {
                bool squadronLauncher = family.Platform == WeaponPlatform.Squadron &&
                                        family.Traits.HasFlag(WeaponTraits.Launcher);
                Assert.That(family.Traits.HasFlag(WeaponTraits.SquadronWarhead), Is.EqualTo(squadronLauncher), family.Key);
            }
        }

        // Bolt color follows the unit's faction: the owner's when its roster lists the unit,
        // otherwise a faction that does, so a ship spawned for another faction keeps its colors.
        [Test]
        public void RosterUnits_ResolveToTheOwnerOrAFactionThatListsThem()
        {
            FactionCatalog catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(FACTIONS + "/Shared/FactionCatalog.asset");
            foreach (FactionDefinition faction in catalog.Factions)
            {
                foreach (FactionDefinition owner in catalog.Factions)
                {
                    foreach (ShipType ship in faction.Ships.Keys)
                    {
                        FactionType resolved = catalog.GetShipFaction(ship, owner.FactionType);
                        Assert.That(catalog.Get(resolved).Ships.ContainsKey(ship), UnitKeys.Get(ship));
                        if (owner == faction) Assert.That(resolved, Is.EqualTo(owner.FactionType), UnitKeys.Get(ship));
                    }
                    foreach (SquadronType squadron in faction.Squadrons.Keys)
                    {
                        FactionType resolved = catalog.GetSquadronFaction(squadron, owner.FactionType);
                        Assert.That(catalog.Get(resolved).Squadrons.ContainsKey(squadron), UnitKeys.Get(squadron));
                        if (owner == faction) Assert.That(resolved, Is.EqualTo(owner.FactionType), UnitKeys.Get(squadron));
                    }
                }
            }
        }

        [Test]
        public void EveryCaliberAndMount_HasExactlyOneRule()
        {
            WeaponsData weapons = Weapons;
            Assert.That(weapons.Calibers.Select(rule => rule.Caliber), Is.EquivalentTo(Enum.GetValues(typeof(WeaponCaliber))));
            Assert.That(weapons.Mounts.Select(rule => rule.Mount), Is.EquivalentTo(Enum.GetValues(typeof(WeaponMount))));
        }

        [Test]
        public void NoTwoWeaponDefinitionsShareTaxonomy()
        {
            foreach (var group in Weapons.Weapons.GroupBy(definition => (definition.Family, definition.Caliber,
                         definition.Mount, definition.Scope, definition.Faction, definition.Unit,
                         definition.DamageMultiplier, definition.ReloadMultiplier, definition.RangeMultiplier)))
                Assert.That(group.Count(), Is.EqualTo(1), string.Join(", ", group.Select(definition => definition.Key)));
        }

        [Test]
        public void AntiSquadronWeapons_HitStrikecraftHarderThanFrigatesWithoutBuffingShipShieldDamage()
        {
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);

            foreach (DamageType gun in new[] { TestDamageTypes.LASER, TestDamageTypes.POINT_DEFENSE })
            {
                Assert.That(matrix.GetShieldMultiplier(gun), Is.LessThanOrEqualTo(1f), gun + " must not buff ship shield damage.");
                foreach (ShipClass strikecraft in new[] { ShipClass.Fighter, ShipClass.Bomber, ShipClass.Interceptor })
                {
                    Assert.That(matrix.GetDamageMultiplier(gun, strikecraft), Is.GreaterThanOrEqualTo(matrix.GetShieldMultiplier(gun)),
                        gun + " must not be weaker against squadron shields than ship shields.");
                    Assert.That(matrix.GetDamageMultiplier(gun, strikecraft),
                        Is.GreaterThan(matrix.GetDamageMultiplier(gun, ShipClass.Frigate)), gun + " vs " + strikecraft);
                }
            }
        }

        [Test]
        public void ShipGuns_OnlyLasersAndPointDefenseCanTargetStrikecraft()
        {
            WeaponFamily[] shipFamilies =
            {
                TestWeaponFamilies.LASER, TestWeaponFamilies.TURBOLASER, TestWeaponFamilies.ION, TestWeaponFamilies.MASS_DRIVER,
                TestWeaponFamilies.MISSILE, TestWeaponFamilies.TORPEDO, TestWeaponFamilies.ION_TORPEDO, TestWeaponFamilies.POINT_DEFENSE,
                TestWeaponFamilies.BEAM,
            };
            WeaponsData weapons = Weapons;
            foreach (WeaponDefinition definition in weapons.Weapons.Where(d => shipFamilies.Contains(d.Family)))
            {
                bool antiStrikecraft = definition.Family is TestWeaponFamilies.LASER or TestWeaponFamilies.POINT_DEFENSE;
                Assert.That(weapons.GetProfile(definition.WeaponType).ShipsOnly, Is.EqualTo(!antiStrikecraft),
                    definition.Key);
            }
        }

        [Test]
        public void SquadronRoles_FighterAndInterceptorLasersShareStrikecraftRows()
        {
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);
            float Effectiveness(DamageType gun, ShipClass target) =>
                matrix.GetDamageMultiplier(gun, target) * matrix.GetAccuracy(gun, target);

            foreach (ShipClass strikecraft in new[] { ShipClass.Fighter, ShipClass.Bomber, ShipClass.Interceptor })
            {
                Assert.That(matrix.GetDamageMultiplier(TestDamageTypes.INTERCEPTOR_LASER, strikecraft),
                    Is.EqualTo(matrix.GetDamageMultiplier(TestDamageTypes.FIGHTER_LASER, strikecraft)), strikecraft.ToString());
                Assert.That(matrix.GetAccuracy(TestDamageTypes.INTERCEPTOR_LASER, strikecraft),
                    Is.EqualTo(matrix.GetAccuracy(TestDamageTypes.FIGHTER_LASER, strikecraft)), strikecraft.ToString());
            }
            foreach (DamageType gun in new[] { TestDamageTypes.LASER, TestDamageTypes.POINT_DEFENSE })
            {
                Assert.That(Effectiveness(gun, ShipClass.Fighter), Is.LessThan(Effectiveness(gun, ShipClass.Bomber)));
                Assert.That(matrix.GetAccuracy(gun, ShipClass.Interceptor), Is.LessThan(matrix.GetAccuracy(gun, ShipClass.Fighter)));
            }
        }

        [TestCase(TestUnits.X_WING, TestUnits.A_WING)]
        [TestCase(TestUnits.ARC170, TestUnits.V_WING)]
        [TestCase(TestUnits.V19_TORRENT, TestUnits.V_WING)]
        [TestCase(TestUnits.TIE_FIGHTER, TestUnits.TIE_INTERCEPTOR)]
        [TestCase(TestUnits.TIE_BRUTE, TestUnits.TIE_INTERCEPTOR)]
        public void SquadronRoles_InterceptorsHitHarder_FightersAreTougherSlowerAndCheaper(
            SquadronType fighterType, SquadronType interceptorType)
        {
            WeaponsData weapons = Weapons;
            FactionCatalog catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(FACTIONS + "/Shared/FactionCatalog.asset");
            SquadronData fighter = LoadSquadron(fighterType);
            SquadronData interceptor = LoadSquadron(interceptorType);
            Assert.That(fighter.ShipClass, Is.EqualTo(ShipClass.Fighter));
            Assert.That(interceptor.ShipClass, Is.EqualTo(ShipClass.Interceptor));
            float Bolt(SquadronData data) => data.WeaponLoadout
                .Select(entry => weapons.GetProfile(entry.WeaponType))
                .Where(profile => profile.DamageType is TestDamageTypes.FIGHTER_LASER or TestDamageTypes.INTERCEPTOR_LASER)
                .Max(profile => profile.Damage);
            int Price(SquadronType type) =>
                catalog.Factions.Single(faction => faction.Squadrons.ContainsKey(type)).Squadrons[type].Price;

            Assert.That(Bolt(interceptor), Is.GreaterThan(Bolt(fighter)));
            Assert.That(fighter.MemberHull + fighter.MemberShields,
                Is.GreaterThan(interceptor.MemberHull + interceptor.MemberShields));
            Assert.That(fighter.CruiseSpeed, Is.LessThan(interceptor.CruiseSpeed));
            Assert.That(fighter.CombatSpeed, Is.LessThan(interceptor.CombatSpeed));
            Assert.That(Price(interceptorType), Is.GreaterThan(Price(fighterType)));
        }

        [Test]
        public void TIEAvenger_IsTheFastestTIEAndFitsBetweenInterceptorAndDefender()
        {
            SquadronData avenger = LoadSquadron(TestUnits.TIE_AVENGER);
            SquadronData interceptor = LoadSquadron(TestUnits.TIE_INTERCEPTOR);
            SquadronData defender = LoadSquadron(TestUnits.TIE_DEFENDER);
            FactionDefinition empire = AssetDatabase.LoadAssetAtPath<FactionDefinition>(
                FACTIONS + "/Empire/EmpireFaction.asset");
            WeaponsData weapons = Weapons;

            Assert.That(avenger.ShipClass, Is.EqualTo(ShipClass.Interceptor));
            Assert.That(avenger.Abilities, Is.Empty);
            Assert.That(avenger.WeaponLoadout.Select(entry => entry.WeaponType),
                Is.EquivalentTo(new[] { TestWeapons.TIE_AVENGER_LASER, TestWeapons.TIE_AVENGER_MISSILE }));
            Assert.That(weapons.GetDefinition(TestWeapons.TIE_AVENGER_LASER).Family, Is.EqualTo(TestWeaponFamilies.INTERCEPTOR_LASER));
            Assert.That(weapons.GetDefinition(TestWeapons.TIE_AVENGER_MISSILE).Family, Is.EqualTo(TestWeaponFamilies.FIGHTER_MISSILE));
            Assert.That(RawDps(avenger, weapons), Is.GreaterThan(RawDps(interceptor, weapons))
                .And.LessThan(RawDps(defender, weapons)));
            Assert.That(empire.Squadrons[TestUnits.TIE_AVENGER].Price,
                Is.GreaterThan(empire.Squadrons[TestUnits.TIE_INTERCEPTOR].Price)
                    .And.LessThan(empire.Squadrons[TestUnits.TIE_DEFENDER].Price));
            foreach (SquadronType peer in empire.Squadrons.Keys.Where(type =>
                         UnitKeys.Get(type).StartsWith("TIE", StringComparison.Ordinal) && type != TestUnits.TIE_AVENGER))
            {
                SquadronData data = LoadSquadron(peer);
                Assert.That(avenger.CruiseSpeed, Is.GreaterThan(data.CruiseSpeed), UnitKeys.Get(peer));
                Assert.That(avenger.CombatSpeed, Is.GreaterThan(data.CombatSpeed), UnitKeys.Get(peer));
            }
        }

        [Test]
        public void Belbullab_IsAHeavyFighterWithItsOwnFighterLaser()
        {
            SquadronData belbullab = LoadSquadron(TestUnits.BELBULLAB22);
            SquadronData vulture = LoadSquadron(TestUnits.VULTURE);
            WeaponsData weapons = Weapons;

            Assert.That(belbullab.ShipClass, Is.EqualTo(ShipClass.Fighter));
            Assert.That(belbullab.WeaponLoadout.Single().WeaponType, Is.EqualTo(TestWeapons.BELBULLAB_TRIPLE_LASER));
            Assert.That(weapons.GetDefinition(TestWeapons.BELBULLAB_TRIPLE_LASER).Family, Is.EqualTo(TestWeaponFamilies.FIGHTER_LASER));
            Assert.That(belbullab.MemberHull, Is.GreaterThan(vulture.MemberHull));
            Assert.That(belbullab.MemberShields, Is.GreaterThan(vulture.MemberShields));
            // Lore speed: the Vulture is fast, the heavier Belbullab average.
            Assert.That(belbullab.CruiseSpeed, Is.LessThan(vulture.CruiseSpeed));
            Assert.That(belbullab.CombatSpeed, Is.LessThan(vulture.CombatSpeed));
            Assert.That(RawDps(belbullab, weapons), Is.GreaterThanOrEqualTo(RawDps(LoadSquadron(TestUnits.ARC170), weapons)));
        }

        private static float RawDps(SquadronData data, WeaponsData weapons) =>
            data.WeaponLoadout.Sum(entry => weapons.GetProfile(entry.WeaponType).DamagePerSecond * entry.Count);

        // Elite fighters (Delta-7, TIE Defender) are deliberately tougher than bombers and stay out of this rule.
        [TestCase(TestUnits.Y_WING_BOMBER, TestUnits.X_WING)]
        [TestCase(TestUnits.Y_WING, TestUnits.ARC170)]
        [TestCase(TestUnits.Y_WING, TestUnits.V19_TORRENT)]
        [TestCase(TestUnits.NTB630, TestUnits.ARC170)]
        [TestCase(TestUnits.NTB630, TestUnits.V19_TORRENT)]
        [TestCase(TestUnits.TIE_BOMBER, TestUnits.TIE_FIGHTER)]
        [TestCase(TestUnits.TIE_BOMBER, TestUnits.TIE_BRUTE)]
        [TestCase(TestUnits.TIE_PUNISHER, TestUnits.TIE_FIGHTER)]
        [TestCase(TestUnits.HYENA_BOMBER, TestUnits.VULTURE)]
        [TestCase(TestUnits.DROID_BOMBER, TestUnits.VULTURE)]
        public void SquadronRoles_BombersAreTougherThanFighters(SquadronType bomberType, SquadronType fighterType)
        {
            SquadronData bomber = LoadSquadron(bomberType);
            SquadronData fighter = LoadSquadron(fighterType);
            Assert.That(bomber.ShipClass, Is.EqualTo(ShipClass.Bomber));
            Assert.That(fighter.ShipClass, Is.EqualTo(ShipClass.Fighter));
            Assert.That(bomber.MemberHull + bomber.MemberShields,
                Is.GreaterThan(fighter.MemberHull + fighter.MemberShields));
        }

        [Test]
        public void HeroStrikecraft_ResistsNonHeroGuns_AndHeroLasersHitHeroes()
        {
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);
            float Effectiveness(DamageType gun, ShipClass target) =>
                matrix.GetDamageMultiplier(gun, target) * matrix.GetAccuracy(gun, target);

            foreach (DamageType gun in matrix.DamageTypes.Select(row => row.DamageType))
            {
                if (gun == TestDamageTypes.HERO_LASER) continue;
                Assert.That(Effectiveness(gun, ShipClass.HeroStrikecraft),
                    Is.LessThanOrEqualTo(Effectiveness(gun, ShipClass.Fighter) * 0.5f + 0.0001f), gun.ToString());
            }

            foreach (DamageType gun in new[] { TestDamageTypes.LASER, TestDamageTypes.POINT_DEFENSE, TestDamageTypes.FIGHTER_LASER,
                         TestDamageTypes.INTERCEPTOR_LASER })
                Assert.That(Effectiveness(TestDamageTypes.HERO_LASER, ShipClass.HeroStrikecraft),
                    Is.GreaterThan(Effectiveness(gun, ShipClass.HeroStrikecraft)), gun.ToString());
            foreach (ShipClass squadron in new[] { ShipClass.Fighter, ShipClass.Bomber, ShipClass.Interceptor })
                Assert.That(Effectiveness(TestDamageTypes.HERO_LASER, squadron),
                    Is.GreaterThan(Effectiveness(TestDamageTypes.FIGHTER_LASER, squadron)));
            Assert.That(Effectiveness(TestDamageTypes.HERO_LASER, ShipClass.Corvette),
                Is.GreaterThan(Effectiveness(TestDamageTypes.FIGHTER_LASER, ShipClass.Corvette)));
        }

        [Test]
        public void HeavyLasers_CanDefendAgainstSquadrons_WhileTurbolasersRemainPoorCounters()
        {
            WeaponsData weapons = Weapons;
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);
            WeaponCaliberRule heavy = weapons.GetCaliber(WeaponCaliber.Heavy);
            foreach (ShipClass target in new[] { ShipClass.Fighter, ShipClass.Bomber, ShipClass.Interceptor })
            {
                float laserEffectiveness = heavy.DamageMultiplier * heavy.DamageBias[target] *
                    heavy.AccuracyBias[target] * matrix.GetDamageMultiplier(TestDamageTypes.LASER, target) *
                    matrix.GetAccuracy(TestDamageTypes.LASER, target);
                float turboEffectiveness = heavy.DamageMultiplier * heavy.DamageBias[target] *
                    heavy.AccuracyBias[target] * matrix.GetDamageMultiplier(TestDamageTypes.TURBOLASER, target) *
                    matrix.GetAccuracy(TestDamageTypes.TURBOLASER, target);

                Assert.That(laserEffectiveness, Is.GreaterThan(turboEffectiveness * 5f), target.ToString());
                Assert.That(turboEffectiveness, Is.LessThan(0.1f));
            }
        }

        [Test]
        public void BiggerCalibers_DealMoreDamageAndReachFarther()
        {
            WeaponsData weapons = Weapons;
            WeaponCaliberRule light = weapons.GetCaliber(WeaponCaliber.Light);
            WeaponCaliberRule medium = weapons.GetCaliber(WeaponCaliber.Medium);
            WeaponCaliberRule heavy = weapons.GetCaliber(WeaponCaliber.Heavy);

            Assert.That(medium.DamageMultiplier, Is.GreaterThan(light.DamageMultiplier));
            Assert.That(heavy.DamageMultiplier, Is.GreaterThan(medium.DamageMultiplier));
            Assert.That(medium.RangeMultiplier, Is.GreaterThan(light.RangeMultiplier));
            Assert.That(heavy.RangeMultiplier, Is.GreaterThan(medium.RangeMultiplier));
            // Heavy guns favour big targets; light guns favour small ones.
            Assert.That(heavy.DamageBias[ShipClass.Capital], Is.GreaterThan(light.DamageBias[ShipClass.Capital]));
            Assert.That(heavy.AccuracyBias[ShipClass.Fighter], Is.LessThan(light.AccuracyBias[ShipClass.Fighter]));
        }

        // Phase 0 baseline (2f45f1371): the former Long range class gave the Long guns ×1.2 accuracy, now folded into damage.
        // Heavy caliber damage multiplier later raised 2.2 → 2.86 (aae27525d): ×1.3 on heavy guns.
        // Warhead rebalance (8ab5e40f0): heavy rocket baseline damage reduced from 93.75 to 75.
        // Projectile visual reduction (2026-11-19): missiles fire 1 shot per doubled reload with the salvo's damage,
        // so the baseline is held as sustained damage per second, not as shots and reload.
        // Executor range x1.5 -> x2.5 (2026-11-27): its navigation radius holds targets ~1150 from its center,
        // so x1.5 guns left about 1 in 4 mounts in reach.
        // Every weapon family range x1.5 (user 2026-12-17).
        [TestCase(TestWeapons.HEAVY_ARTILLERY_ROCKET, 75f, 1.2f, HEAVY_CALIBER_RAISE, 4, 10f, 1608.75f)]
        [TestCase(TestWeapons.EXECUTOR_HEAVY_TURBOLASER, 37.5f, 1.2f, HEAVY_CALIBER_RAISE, 3, 8f, 2193.75f)]
        [TestCase(TestWeapons.EXECUTOR_HEAVY_DUAL_TURBOLASER, 75f, 1.2f, HEAVY_CALIBER_RAISE, 3, 8f, 2193.75f)]
        [TestCase(TestWeapons.EXECUTOR_HEAVY_DUAL_ION_CANNON, 140.625f, 1.2f, HEAVY_CALIBER_RAISE, 2, 12f, 2437.5f)]
        [TestCase(TestWeapons.EXECUTOR_MEDIUM_DUAL_TURBOLASER, 60f, 1.2f, 1f, 3, 8f, 1940.625f)]
        [TestCase(TestWeapons.EXECUTOR_HEAVY_LASER, 9.375f, 1f, HEAVY_CALIBER_RAISE, 3, 1.5f, 585f)]
        [TestCase(TestWeapons.EXECUTOR_POINT_DEFENSE, 5f, 1f, 1f, 8, 2f, 345f)]
        public void Executor_WeaponProfilesMatchBaseline(WeaponType type, float baselineDamage, float foldedAccuracy,
            float caliberRaise, int shots, float reload, float range)
        {
            WeaponDefinition definition = Weapons.GetDefinition(type);
            WeaponProfile profile = Weapons.GetProfile(type);
            if (definition.Scope == WeaponScope.Unit) Assert.That(definition.Unit, Is.EqualTo(UnitKeys.Get(TestUnits.EXECUTOR)));

            float baselineDps = baselineDamage * foldedAccuracy * caliberRaise * shots / reload;
            Assert.That(profile.DamagePerSecond, Is.EqualTo(baselineDps).Within(baselineDps * 0.001f));
            Assert.That(profile.Range, Is.EqualTo(range).Within(0.01f));
        }

        // The Viscount's navigation radius keeps targets far from its center: its guns keep stock damage and reload but
        // must outrange the stock guns so most mounts reach.
        [TestCase(TestWeapons.VISCOUNT_HEAVY_DUAL_TURBOLASER, TestWeapons.DUAL_HEAVY_TURBOLASER)]
        [TestCase(TestWeapons.VISCOUNT_MEDIUM_DUAL_TURBOLASER, TestWeapons.DUAL_MEDIUM_TURBOLASER)]
        [TestCase(TestWeapons.VISCOUNT_MEDIUM_ION_CANNON, TestWeapons.MEDIUM_ION_CANNON)]
        [TestCase(TestWeapons.VISCOUNT_MEDIUM_PROTON_TORPEDO, TestWeapons.MEDIUM_PROTON_TORPEDO)]
        [TestCase(TestWeapons.VISCOUNT_HEAVY_DUAL_ION_CANNON, TestWeapons.HEAVY_DUAL_ION_CANNON)]
        public void Viscount_WeaponsMatchStockDamage_AndOutrangeIt(WeaponType viscountType, WeaponType stockType)
        {
            WeaponDefinition definition = Weapons.GetDefinition(viscountType);
            WeaponProfile viscount = Weapons.GetProfile(viscountType);
            WeaponProfile stock = Weapons.GetProfile(stockType);

            Assert.That(definition.Scope, Is.EqualTo(WeaponScope.Unit));
            Assert.That(definition.Unit, Is.EqualTo(UnitKeys.Get(TestUnits.VISCOUNT_DREADNOUGHT)));
            Assert.That(viscount.DamagePerSecond, Is.EqualTo(stock.DamagePerSecond).Within(stock.DamagePerSecond * 0.001f));
            Assert.That(viscount.ShotPrefab, Is.EqualTo(stock.ShotPrefab));
            Assert.That(viscount.Range, Is.GreaterThan(stock.Range));
        }

        // RaW 1.5.5 red/blue turbolaser projectiles: twin 1.67×, quad 2.0–2.67× the single bolt.
        [TestCase(WeaponMount.Dual, 1.6f)]
        [TestCase(WeaponMount.Triple, 2f)]
        [TestCase(WeaponMount.Quad, 2.4f)]
        [TestCase(WeaponMount.Octuple, 4f)]
        public void Mounts_MultiplyShotDamageByMountRule_AndKeepShots(WeaponMount mount, float multiplier)
        {
            WeaponsData weapons = Weapons;
            WeaponFamilyRule family = weapons.GetFamily(TestWeaponFamilies.TURBOLASER);
            WeaponProfile single = Build(weapons, WeaponMount.Single);
            WeaponProfile mounted = Build(weapons, mount);

            Assert.That(weapons.GetMount(mount).DamageMultiplier, Is.EqualTo(multiplier).Within(0.001f));
            Assert.That(mounted.Damage, Is.EqualTo(single.Damage * multiplier).Within(0.001f));
            Assert.That(mounted.ShotsPerSalvo, Is.EqualTo(single.ShotsPerSalvo));
            var expectedPrefab = family.MultiBarrelShotPrefab;
            Assert.That(expectedPrefab, Is.Not.Null);
            Assert.That(mounted.ShotPrefab, Is.EqualTo(expectedPrefab));
        }

        [Test]
        public void SquadronMounts_KeepFullDamagePerBarrel()
        {
            WeaponsData weapons = Weapons;
            WeaponDefinition definition = weapons.GetDefinition(TestWeapons.LIGHT_DUAL_LASER);
            float single = weapons.GetFamily(definition.Family).Damage * weapons.GetCaliber(definition.Caliber).DamageMultiplier;

            Assert.That(definition.Mount, Is.EqualTo(WeaponMount.Dual));
            Assert.That(weapons.GetProfile(definition.WeaponType).Damage, Is.EqualTo(single * 2).Within(0.001f));
        }

        [TestCase(WeaponMount.Single, 1, "Projectile")]
        [TestCase(WeaponMount.Dual, 2, "DualProjectile")]
        // Quad and larger mounts draw the two-bolt visual too: fewer bolts on screen, same damage.
        [TestCase(WeaponMount.Quad, 2, "DualProjectile")]
        [TestCase(WeaponMount.Octuple, 2, "DualProjectile")]
        public void MountProjectiles_EmitDistinctBoltsInCompactRows(WeaponMount mount, int count, string prefabName)
        {
            WeaponProfile profile = Build(Weapons, mount);
            Assert.That(profile.ShotPrefab.name, Is.EqualTo(prefabName));
            var bolt = (BoltShot)profile.ShotPrefab;
            var muzzle = new GameObject("Test muzzle");
            var target = new GameObject("Test target");
            var flights = new BoltFlightBatch();
            try
            {
                target.transform.position = Vector3.forward * 133f;
                var health = new EmpireAtWar.Tests.Weapon.BoltTestRig.VisualHealth();
                var impacts = EmpireAtWar.Tests.Weapon.BoltTestRig.Impacts(new EmpireAtWar.Tests.Weapon.BoltTestRig.RecordingImpactView());
                for (int shot = 1; shot <= 2; shot++)
                {
                    // Each shot adds one burst of barrels to the shared layer, never more.
                    flights.Launch(bolt, profile, muzzle.transform, target.transform, target.transform, Vector3.zero,
                        health, impacts, 1f, 1f, false, null, 0f);
                    flights.Advance(Time.time, 0f);
                    ParticleSystem particles = EmpireAtWar.Tests.Weapon.BoltTestRig.Particles(
                        EmpireAtWar.Tests.Weapon.BoltTestRig.Layer(flights, bolt));
                    var buffer = new ParticleSystem.Particle[count * shot + 1];
                    Assert.That(particles.GetParticles(buffer), Is.EqualTo(count * shot));
                    var burst = buffer.Skip(count * (shot - 1)).Take(count).ToArray();
                    foreach (var particle in burst)
                        Assert.That(Vector3.Dot(particle.velocity.normalized, Vector3.forward),
                            Is.GreaterThan(0.999f), "Stretched bolts must point along flight");
                    var positions = burst.Select(particle => particle.position).ToArray();
                    Assert.That(positions.Distinct().Count(), Is.EqualTo(count));
                    if (count >= 4)
                    {
                        Assert.That(positions.Count(position => position.y > 0f), Is.EqualTo(count / 2));
                        Assert.That(positions.Count(position => position.y < 0f), Is.EqualTo(count / 2));
                        Assert.That(positions.Max(position => position.x) - positions.Min(position => position.x),
                            Is.LessThanOrEqualTo(5.3f));
                    }
                }
            }
            finally
            {
                flights.Dispose();
                UnityEngine.Object.DestroyImmediate(muzzle);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void Variants_ExplainTheirMultipliers_AndNameTheirOwner()
        {
            foreach (WeaponDefinition definition in Weapons.Weapons)
            {
                string name = definition.Key;
                bool modified = !Mathf.Approximately(definition.DamageMultiplier, 1f) ||
                                !Mathf.Approximately(definition.ReloadMultiplier, 1f) ||
                                !Mathf.Approximately(definition.RangeMultiplier, 1f);
                if (modified || definition.Scope != WeaponScope.Shared)
                    Assert.That(definition.Reason, Is.Not.Empty, name);
                if (definition.Scope == WeaponScope.Unit)
                    Assert.That(definition.Unit, Is.Not.Empty, name);
            }
        }

        [Test]
        public void ScopedWeapons_AreMountedOnlyByTheirOwners()
        {
            WeaponsData weapons = Weapons;
            Dictionary<string, FactionType[]> unitFactions = UnitFactions();
            foreach ((string unit, IReadOnlyList<WeaponLoadoutEntry> loadout) in Loadouts())
            {
                foreach (WeaponLoadoutEntry entry in loadout)
                {
                    WeaponDefinition definition = weapons.GetDefinition(entry.WeaponType);
                    string context = $"{unit} mounts {definition.Key}";
                    if (definition.Scope == WeaponScope.Unit)
                        Assert.That(unit, Is.EqualTo(definition.Unit), context);
                    // Retired ships keep their data but sit on no faction roster (RetiredShipRosterTests).
                    if (definition.Scope == WeaponScope.Faction && unitFactions.TryGetValue(unit, out FactionType[] factions))
                        Assert.That(factions, Is.EqualTo(new[] { definition.Faction }), context);
                }
            }
        }

        [Test]
        public void ShipsMountShipWeapons_AndSquadronsMountSquadronWeapons()
        {
            WeaponsData weapons = Weapons;
            foreach (ShipData data in LoadAll<ShipData>())
                foreach (WeaponLoadoutEntry entry in data.WeaponLoadout)
                    Assert.That(weapons.GetFamily(weapons.GetDefinition(entry.WeaponType).Family).Platform,
                        Is.EqualTo(WeaponPlatform.Ship), $"{data.name} mounts {CombatLogKeys.Get(entry.WeaponType)}");
            foreach (SquadronData data in LoadAll<SquadronData>())
                foreach (WeaponLoadoutEntry entry in data.WeaponLoadout)
                    Assert.That(weapons.GetFamily(weapons.GetDefinition(entry.WeaponType).Family).Platform,
                        Is.EqualTo(WeaponPlatform.Squadron), $"{data.name} mounts {CombatLogKeys.Get(entry.WeaponType)}");
        }

        [Test]
        public void EveryWeapon_HasASound()
        {
            ShipSfxData sfx = AssetDatabase.LoadAssetAtPath<ShipSfxData>(SFX);
            foreach (WeaponDefinition definition in Weapons.Weapons)
                Assert.DoesNotThrow(() => sfx.GetWeapon(definition.WeaponType, definition.Family), definition.Key);
        }

        [Test]
        public void EveryUnitRadar_ReachesItsLongestGun()
        {
            WeaponsData weapons = Weapons;
            foreach (ShipData data in LoadAll<ShipData>())
                Assert.That(data.Range, Is.GreaterThanOrEqualTo(LongestGun(weapons, data.WeaponLoadout)), data.name);
            foreach (SquadronData data in LoadAll<SquadronData>())
                Assert.That(data.Range, Is.GreaterThanOrEqualTo(LongestGun(weapons, data.WeaponLoadout)), data.name);
        }

        [Test]
        public void EngagementRange_HoldsHeavyGunsBackFromCapitals_AndClosesLasersOnCorvettes()
        {
            WeaponsData weapons = Weapons;
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);
            WeaponProfile heavyTurbolaser = weapons.GetProfile(TestWeapons.HEAVY_TURBOLASER);
            WeaponProfile laser = weapons.GetProfile(TestWeapons.LASER);
            List<WeaponProfile> loadout = new List<WeaponProfile> { heavyTurbolaser, heavyTurbolaser, laser, laser, laser, laser };

            Assert.That(WeaponEngagementRange.Calculate(loadout, ShipClass.Capital, matrix), Is.EqualTo(heavyTurbolaser.Range));
            Assert.That(WeaponEngagementRange.Calculate(loadout, ShipClass.Corvette, matrix), Is.EqualTo(laser.Range));
        }

        [Test]
        public void PointDefenseOnly_ApproachesShipsToItsReach()
        {
            DamageMatrixData matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>(MATRIX);
            WeaponProfile pointDefense = Weapons.GetProfile(TestWeapons.POINT_DEFENSE);

            Assert.That(WeaponEngagementRange.Calculate(new[] { pointDefense }, ShipClass.Capital, matrix),
                Is.EqualTo(pointDefense.Range));
        }

        private static WeaponProfile Build(WeaponsData weapons, WeaponMount mount)
        {
            WeaponDefinition definition = new WeaponDefinition();
            SerializedDefinition.Set(definition, mount);
            return WeaponProfileFactory.Create(definition, weapons.GetFamily(TestWeaponFamilies.TURBOLASER),
                weapons.GetCaliber(WeaponCaliber.Heavy), weapons.GetMount(mount));
        }

        private static float LongestGun(WeaponsData weapons, IEnumerable<WeaponLoadoutEntry> loadout) =>
            loadout.Select(entry => weapons.GetProfile(entry.WeaponType).Range).DefaultIfEmpty(0f).Max();

        private static IEnumerable<(string unit, IReadOnlyList<WeaponLoadoutEntry> loadout)> Loadouts()
        {
            foreach (ShipData data in LoadAll<ShipData>())
                yield return (data.name.Replace("ShipData", ""), data.WeaponLoadout);
            foreach (SquadronData data in LoadAll<SquadronData>())
                yield return (data.name.Replace("SquadronData", ""), data.WeaponLoadout);
        }

        private static Dictionary<string, FactionType[]> UnitFactions()
        {
            Dictionary<string, List<FactionType>> owners = new Dictionary<string, List<FactionType>>();
            foreach (FactionDefinition faction in LoadAll<FactionDefinition>(FACTIONS))
            {
                foreach (string unit in faction.Ships.Keys.Select(type => UnitKeys.Get(type))
                             .Concat(faction.Squadrons.Keys.Select(type => UnitKeys.Get(type))))
                {
                    if (!owners.TryGetValue(unit, out List<FactionType> factions))
                        owners.Add(unit, factions = new List<FactionType>());
                    factions.Add(faction.FactionType);
                }
            }

            return owners.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        }

        private static SquadronData LoadSquadron(SquadronType type) =>
            AssetDatabase.LoadAssetAtPath<SquadronData>($"Assets/Settings/Data/Squadron/{UnitKeys.Get(type)}SquadronData.asset");

        private static IEnumerable<T> LoadAll<T>(string folder = "Assets/Settings/Data") where T : UnityEngine.Object =>
            AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { folder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid)));

        // WeaponDefinition has no public setters; tests build one through its serialized fields.
        private static class SerializedDefinition
        {
            public static void Set(WeaponDefinition definition, WeaponMount mount)
            {
                const System.Reflection.BindingFlags FIELDS =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(WeaponDefinition).GetField("mount", FIELDS).SetValue(definition, mount);
            }
        }
    }
}
