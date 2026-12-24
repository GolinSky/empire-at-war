using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Editor.BattleSimulator;
using NUnit.Framework;
using UnityEditor;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Simulation")]
    public sealed class BattleBindingTests
    {
        [Test]
        public void RosterAudit_BuildsEveryUnit_WithEveryWeaponTargetable()
        {
            BalanceRegistration registry = BalanceInventory.BuildCombat();
            int ships = 0, squadrons = 0;
            using (var factory = new SimUnitFactory(registry, new BalanceDraft()))
                foreach (BalanceUnit unit in registry.Units)
                {
                    // Throws when a weapon mount is missing from its health bindings.
                    SimUnitDefinition definition = factory.Build(unit);
                    Assert.That(definition.HardPoints.Count, Is.GreaterThan(0), unit.Caption);
                    foreach (SimMountDefinition mount in definition.Mounts)
                    {
                        Assert.That(mount.Profile, Is.Not.Null, unit.Caption);
                        Assert.That(mount.HardPointId, Is.InRange(0, definition.HardPoints.Count - 1), unit.Caption);
                    }
                    if (definition.IsSquadron) squadrons++; else ships++;
                }
            TestContext.WriteLine($"Roster {registry.Units.Count}; ships {ships}; squadrons {squadrons}");
            Assert.That(ships, Is.GreaterThanOrEqualTo(3)); Assert.That(squadrons, Is.GreaterThanOrEqualTo(1));
            Assert.That(registry.Units.Select(u => u.Faction).Distinct().Count(),
                Is.EqualTo(TestFactionCatalog.Load().Factions.Count));
        }

        [Test]
        public void DraftHealth_IsCopiedWithoutChangingLiveAssets()
        {
            BalanceRegistration registry = BalanceInventory.BuildCombat();
            BalanceUnit unit = registry.Units.First(u => u.Kind == BalanceUnitKind.Ship);
            BalanceField field = registry.FieldsFor(unit.Data).Single(f => f.Stat == "Hull");
            string before = field.Read();
            var draft = new BalanceDraft(); draft.Set(field.Snapshot(), "12345");
            using (var factory = new SimUnitFactory(registry, draft)) Assert.That(factory.Build(unit).Hull, Is.EqualTo(12345));
            Assert.That(field.Read(), Is.EqualTo(before));
        }

        [Test]
        public void ShipDamageMultiplier_ScalesEveryMountInTheSimulation()
        {
            BalanceRegistration registry = BalanceInventory.BuildCombat();
            var draft = new BalanceDraft();
            // Any ship whose data boosts its weapons; the value is read from the asset, never repeated here.
            BalanceUnit unit = registry.Units.First(u => u.Data is ShipData data && data.WeaponDamageMultiplier > 1f);
            float multiplier = ((ShipData)unit.Data).WeaponDamageMultiplier;
            using (var weapons = new BalanceWeaponPreview(registry))
            using (var factory = new SimUnitFactory(registry, draft))
            {
                var profiles = weapons.CaptureProfiles(draft);
                SimUnitDefinition definition = factory.Build(unit);
                Assert.That(definition.Mounts, Is.Not.Empty, unit.Caption);
                foreach (SimMountDefinition mount in definition.Mounts)
                    Assert.That(mount.Profile.Damage,
                        Is.EqualTo(profiles[mount.Profile.WeaponType].Damage * multiplier).Within(0.01).Percent,
                        unit.Caption + " " + mount.Profile.WeaponType);
            }
        }

        [Test]
        public void EveryMount_HasTheProfileAndFiringRulesTheBattleGivesIt()
        {
            BalanceRegistration registry = BalanceInventory.BuildCombat();
            WeaponsData weapons = BalanceRegistration.One<WeaponsData>();
            using (var factory = new SimUnitFactory(registry, new BalanceDraft()))
                foreach (BalanceUnit unit in registry.Units)
                {
                    SimUnitDefinition definition = factory.Build(unit);
                    Assert.That(FactionLogKeys.Get(definition.Faction), Is.EqualTo(unit.Faction), unit.Caption);
                    var expected = new List<(WeaponHardPoint mount, WeaponProfile profile)>();
                    foreach (WeaponComponent component in unit.Components.OfType<WeaponComponent>())
                    {
                        float range = new SerializedObject(component).FindProperty("rangeMultiplier").floatValue;
                        foreach (WeaponHardPoint mount in BalancePrefabBindings.References(component, "hardPoints"))
                        {
                            WeaponProfile profile = weapons.GetProfile(mount.WeaponType).WithRangeMultiplier(range);
                            if (unit.Data is SquadronData squadron)
                                profile = profile.WithWarheadMultipliers(squadron.WarheadDamageMultiplier, squadron.WarheadReloadMultiplier);
                            if (unit.Data is ShipData ship) profile = profile.WithDamageMultiplier(ship.WeaponDamageMultiplier);
                            expected.Add((mount, profile));
                        }
                    }

                    Assert.That(definition.Mounts.Count, Is.EqualTo(expected.Count), unit.Caption);
                    for (int i = 0; i < expected.Count; i++)
                    {
                        SimMountDefinition actual = definition.Mounts[i];
                        (WeaponHardPoint mount, WeaponProfile profile) = expected[i];
                        string caption = unit.Caption + " " + mount.name;
                        Assert.That(actual.Profile.WeaponType, Is.EqualTo(profile.WeaponType), caption);
                        Assert.That(actual.Profile.DamageType, Is.EqualTo(profile.DamageType), caption);
                        Assert.That(actual.Profile.Damage, Is.EqualTo(profile.Damage).Within(0.01).Percent, caption);
                        Assert.That(actual.Profile.Reload, Is.EqualTo(profile.Reload).Within(0.01).Percent, caption);
                        Assert.That(actual.Profile.Range, Is.EqualTo(profile.Range).Within(0.01).Percent, caption);
                        Assert.That(actual.Profile.BlastDamage, Is.EqualTo(profile.BlastDamage).Within(0.01).Percent, caption);
                        Assert.That(actual.OncePerAttackRun, Is.EqualTo(mount is FighterTorpedoHardPoint), caption);
                        Object follower = new SerializedObject(mount).FindProperty("salvoFollower").objectReferenceValue;
                        int followerIndex = expected.FindIndex(entry => entry.mount == follower);
                        Assert.That(actual.SalvoFollower, Is.SameAs(follower == null ? null : definition.Mounts[followerIndex]), caption);
                    }
                }
        }

        [Test]
        public void DraftWeaponProfile_ChangesSimulationDamageWithoutWritingSource()
        {
            var registry = BalanceInventory.BuildCombat();
            var unit = registry.Units.First(u => u.Kind == BalanceUnitKind.Ship);
            using (var live = new SimUnitFactory(registry, new BalanceDraft()))
            {
                var original = live.Build(unit).Mounts[0].Profile;
                var field = registry.FieldsFor(BalanceRegistration.One<WeaponsData>()).Single(f =>
                    f.Stat == "weapon/" + (int)original.WeaponType + "/damageMultiplier");
                string before = field.Read();
                var draft = new BalanceDraft();
                draft.Set(field.Snapshot(), (double.Parse(before, CultureInfo.InvariantCulture) * 2).ToString(CultureInfo.InvariantCulture));
                using (var changed = new SimUnitFactory(registry, draft))
                    Assert.That(changed.Build(unit).Mounts[0].Profile.Damage, Is.EqualTo(original.Damage * 2).Within(0.001));
                Assert.That(field.Read(), Is.EqualTo(before));
            }
        }

        [Test]
        public void DraftLeaderHealth_IsCopiedSeparatelyFromEscorts()
        {
            BalanceRegistration registry = BalanceInventory.BuildCombat();
            BalanceUnit unit = registry.Units.First(u => u.Kind == BalanceUnitKind.Squadron);
            BalanceField hull = registry.FieldsFor(unit.Data).Single(f => f.Stat == "LeaderHull");
            BalanceField shields = registry.FieldsFor(unit.Data).Single(f => f.Stat == "LeaderShields");
            string before = hull.Read();
            var draft = new BalanceDraft();
            draft.Set(hull.Snapshot(), "3200");
            draft.Set(shields.Snapshot(), "2400");
            using (var factory = new SimUnitFactory(registry, draft))
            {
                SimUnitDefinition definition = factory.Build(unit);
                Assert.That(definition.LeaderHull, Is.EqualTo(3200f));
                Assert.That(definition.LeaderShields, Is.EqualTo(2400f));
                Assert.That(definition.MemberHull, Is.Not.EqualTo(definition.LeaderHull));
            }
            Assert.That(hull.Read(), Is.EqualTo(before));
        }
    }
}
