using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Every faction's shipped AI job list agrees with its roster and the job rules. No price or count is pinned: grade
    /// order is checked against the faction's own prices.
    /// </summary>
    [Category("EnemyAi")]
    public sealed class FleetJobsDataTests
    {
        private const string UNIT_CATALOG_PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";
        private const string SQUADRON_DATA_FOLDER = "Assets/Settings/Data/Squadron/";

        private static readonly FleetJob[] RequiredJobs =
            { FleetJob.Line, FleetJob.Screen, FleetJob.BomberStrike, FleetJob.FighterCover };

        private List<FactionDefinition> _factions;
        private UnitCatalog _units;

        [OneTimeSetUp]
        public void Load()
        {
            _units = AssetDatabase.LoadAssetAtPath<UnitCatalog>(UNIT_CATALOG_PATH);
            _factions = AssetDatabase.FindAssets("t:" + nameof(FactionDefinition))
                .Select(guid => AssetDatabase.LoadAssetAtPath<FactionDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
                .ToList();
            Assert.That(_factions, Is.Not.Empty);
        }

        private ShipData Ship(UnitTypeId unit) =>
            AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(_units.GetShip(unit.ShipType).Data.AssetGUID));

        private static SquadronData Squadron(UnitTypeId unit) =>
            AssetDatabase.LoadAssetAtPath<SquadronData>($"{SQUADRON_DATA_FOLDER}{unit.SquadronType}SquadronData.asset");

        private static FactionData Data(FactionDefinition faction, UnitTypeId unit) => unit.IsShip
            ? faction.Ships.TryGetValue(unit.ShipType, out FactionData ship) ? ship : null
            : faction.Squadrons.TryGetValue(unit.SquadronType, out FactionData squadron) ? squadron : null;

        [Test]
        public void EveryFaction_HasItsOwnJobList_WithTheSharedTemplates()
        {
            var templates = new HashSet<FleetTemplatesData>();
            foreach (FactionDefinition faction in _factions)
            {
                Assert.That(faction.FleetJobs, Is.Not.Null, faction.name);
                Assert.That(faction.FleetJobs.Faction, Is.EqualTo(faction.FactionType), faction.name);
                Assert.That(faction.FleetJobs.TemplatesData, Is.Not.Null, faction.name);
                templates.Add(faction.FleetJobs.TemplatesData);
            }
            Assert.That(templates, Has.Count.EqualTo(1), "Every faction shares one template asset.");
        }

        [Test]
        public void EveryRow_NamesExactlyOneUnitOfTheCatalog()
        {
            foreach (FactionDefinition faction in _factions)
            {
                SerializedProperty rows = new SerializedObject(faction.FleetJobs).FindProperty("entries");
                Assert.That(faction.FleetJobs.Entries, Has.Count.EqualTo(rows.arraySize), faction.name);
                for (int i = 0; i < rows.arraySize; i++)
                {
                    SerializedProperty row = rows.GetArrayElementAtIndex(i);
                    Object ship = row.FindPropertyRelative("shipDefinition").objectReferenceValue;
                    Object squadron = row.FindPropertyRelative("squadronDefinition").objectReferenceValue;
                    string label = $"{faction.name}: row {i}";
                    Assert.That(ship != null, Is.Not.EqualTo(squadron != null), label);
                    Assert.That(ship != null ? _units.Ships.Contains(ship) : _units.Squadrons.Contains(squadron), Is.True, label);
                }
            }
        }

        // User 2026-12-09: hero ships hold jobs (the fleet plan buys them first); hero wings stay with EnemyHeroPurchase.
        [Test]
        public void EveryEntry_IsAUnitOfThatFactionsRoster_AndNoHeroWing()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (FleetJobEntry entry in faction.FleetJobs.Entries)
            {
                FactionData data = Data(faction, entry.Unit);
                Assert.That(data, Is.Not.Null, $"{faction.FactionType}: {entry.Unit} is not in the roster.");
                Assert.That(data.IsHero && entry.Unit.IsSquadron, Is.False,
                    $"{faction.FactionType}: {entry.Unit} is a hero wing (bought by EnemyHeroPurchase).");
            }
            }
        }


        // P6 (user 2026-12-09): a faction's stealth scout is one of its own ships and can cloak; the Republic has one.
        [Test]
        public void StealthScout_IsAFactionShipWithCloak()
        {
            foreach (FactionDefinition faction in _factions)
            {
                if (!faction.FleetJobs.TryGetStealthScout(out ShipType scout))
                {
                    Assert.That(faction.FactionType, Is.Not.EqualTo(FactionType.Republic), "The Republic scouts cloaked.");
                    continue;
                }

                Assert.That(Data(faction, UnitTypeId.Ship(scout)), Is.Not.Null, $"{faction.FactionType}: {scout}.");
                Assert.That(Ship(UnitTypeId.Ship(scout)).Abilities, Has.Member(ShipAbilityId.Cloak),
                    $"{faction.FactionType}: {scout} cannot cloak.");
            }
        }

        // A unit may hold own grades in several jobs (user 2026-12-07: Gladiator carrier and artillery), one entry each.
        [Test]
        public void EveryUnit_HasOneEntryPerJob()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (IGrouping<UnitTypeId, FleetJobEntry> unit in faction.FleetJobs.Entries.GroupBy(entry => entry.Unit))
                {
                    Assert.That(unit.Select(entry => entry.Job).Distinct().Count(), Is.EqualTo(unit.Count()),
                    $"{faction.FactionType}: {unit.Key}");
                }
            }
        }

        // Without an own job the fleet plan never buys the ship, however long the AI owns the Merchant Space Dock.
        [Test]
        public void EveryDockShip_HoldsAnOwnJob()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (ShipType ship in faction.DockShips)
                {
                    Assert.That(faction.FleetJobs.Entries.Any(entry => entry.Unit.Equals(UnitTypeId.Ship(ship)) &&
                        entry.Grade != FleetJobGrade.LastResort), Is.True, $"{faction.FactionType}: {ship}");
                }
            }
        }

        [Test]
        public void EveryFaction_FillsLineScreenBombersAndFighters()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (FleetJob job in RequiredJobs)
                {
                    Assert.That(faction.FleetJobs.Entries.Any(entry =>
                        entry.Job == job && entry.Grade != FleetJobGrade.LastResort), Is.True,
                    $"{faction.FactionType}: {job}");
                }
            }
        }

        [Test]
        public void ShipJobs_HoldShips_AndWingJobs_HoldTheirWingClass()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (FleetJobEntry entry in faction.FleetJobs.Entries)
            {
                string label = $"{faction.FactionType} {entry.Job}: {entry.Unit}";
                Assert.That(entry.Unit.IsSquadron, Is.EqualTo(entry.Job.IsWing()), label);
                if (entry.Job == FleetJob.BomberStrike)
                    {
                        Assert.That(Squadron(entry.Unit).ShipClass, Is.EqualTo(ShipClass.Bomber), label);
                    }

                    if (entry.Job == FleetJob.FighterCover)
                    {
                        Assert.That(Squadron(entry.Unit).ShipClass, Is.EqualTo(ShipClass.Fighter).Or.EqualTo(ShipClass.Interceptor), label);
                    }
                }
            }
        }

        [Test]
        public void ScreenShips_PickStrikecraft()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (FleetJobEntry entry in faction.FleetJobs.Entries.Where(entry => entry.Job == FleetJob.Screen))
            {
                ShipData ship = Ship(entry.Unit);
                Assert.That(ShipEngagement.PicksStrikecraft(ship.Roles, ship.ShipClass), Is.True,
                    $"{faction.FactionType}: {entry.Unit} ({ship.ShipClass}, {ship.Roles})");
            }
            }
        }

        // D6: a last-resort artillery ship stands in with its missiles or torpedoes.
        [Test]
        public void LastResortArtillery_CarriesOrdnance()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (FleetJobEntry entry in faction.FleetJobs.Entries.Where(entry =>
                         entry.Job == FleetJob.Artillery && entry.Grade == FleetJobGrade.LastResort))
                {
                    Assert.That(Ship(entry.Unit).Roles.HasFlag(UnitRole.Ordnance), Is.True,
                    $"{faction.FactionType}: {entry.Unit}");
                }
            }
        }

        // An artillery entry at any grade either stands off or carries the Ordnance stand-in tag (missile launcher).
        [Test]
        public void ArtilleryShips_StandOffOrCarryOrdnance()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (FleetJobEntry entry in faction.FleetJobs.Entries.Where(entry => entry.Job == FleetJob.Artillery))
            {
                UnitRole roles = Ship(entry.Unit).Roles;
                Assert.That((roles & (UnitRole.Artillery | UnitRole.Ordnance)) != 0, Is.True,
                    $"{faction.FactionType}: {entry.Unit} ({roles})");
            }
            }
        }

        [Test]
        public void EveryDoctrineWeight_IsPositive()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (FleetJob job in (FleetJob[])System.Enum.GetValues(typeof(FleetJob)))
                {
                    Assert.That(faction.FleetJobs.GetDoctrine(job), Is.GreaterThan(0f), $"{faction.FactionType} {job}");
                }
            }
        }

        [Test]
        public void OwnGrades_FollowThePriceOrderWithinAJob()
        {
            foreach (FactionDefinition faction in _factions)
            {
                foreach (IGrouping<FleetJob, FleetJobEntry> job in faction.FleetJobs.Entries
                         .Where(entry => entry.Grade != FleetJobGrade.LastResort).GroupBy(entry => entry.Job))
            {
                var grades = job.GroupBy(entry => entry.Grade).OrderBy(grade => grade.Key).ToList();
                for (int i = 1; i < grades.Count; i++)
                {
                    float cheapestBetter = grades[i - 1].Min(entry => Data(faction, entry.Unit).Price);
                    float dearestWorse = grades[i].Max(entry => Data(faction, entry.Unit).Price);
                    Assert.That(dearestWorse, Is.LessThanOrEqualTo(cheapestBetter),
                        $"{faction.FactionType} {job.Key}: {grades[i].Key} costs more than {grades[i - 1].Key}");
                }
            }
            }
        }

        // The Classic rules ban whole classes: the plan must keep buying from what is left and want no super-heavy ship.
        [Test]
        public void ClassicRoster_KeepsThePlanBuyingAllowedShips_WithoutSuperHeavies()
        {
            const int PURCHASES = 60;
            const float RICH_MONEY = 1000000f;
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleRules rules = assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(BattleRuleset.Classic);
            StationLevelData levels = assets.Load<StationLevelData>(nameof(StationLevelData));
            float[] weights = Enumerable.Repeat(1f, EnemyFleetPlanModel.JobCount).ToArray();
            foreach (FactionDefinition faction in _factions)
            {
                var roster = new FactionRoster(faction,
                    assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)),
                    assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)),
                    assets.Load<SuperWeaponCatalog>(nameof(SuperWeaponCatalog)), rules, assets, _units);
                for (int level = levels.AiFleetPlanLevel; level <= levels.MaxLevel; level++)
                {
                    var plan = new EnemyFleetPlanModel(faction.FleetJobs);
                    TestFleetUnits units = CreateUnits(roster, level);
                    for (int purchase = 0; purchase < PURCHASES; purchase++)
                    {
                        string label = $"{faction.FactionType} level {level}, purchase {purchase}";
                        plan.Evaluate(RICH_MONEY, 0f, units);
                        Assert.That(plan.GetTarget(FleetJob.SuperHeavy), Is.Zero, label);
                        Assert.That(plan.TrySelect(units, float.PositiveInfinity, 0f, rules.MaxUnitCapacity, 0, weights,
                            true, true, false, out FleetPlanPick pick), Is.True, label);
                        Assert.That(pick.Unit.IsSquadron || rules.Allows(Ship(pick.Unit).ShipClass), Is.True,
                            $"{label}: {pick.Unit}");
                        units.Own(pick.Unit, units.GetOwned(pick.Unit) + 1);
                    }
                }
            }
        }

        // User 2026-12-22: the AI adapts to the ships only the Merchant Space Dock sells. With or without the dock, at
        // every plan level, a poor and a rich fleet find a ship to buy, and never a dock ship without the dock.
        [Test]
        public void FleetPlan_FindsAnUnlockedShip_WithAndWithoutTheDock([Values] BattleRuleset ruleset,
            [Values] bool ownsDock)
        {
            const int PURCHASES = 40;
            const float RICH_MONEY = 1000000f;
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleRules rules = assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(ruleset);
            StationLevelData levels = assets.Load<StationLevelData>(nameof(StationLevelData));
            float[] weights = Enumerable.Repeat(1f, EnemyFleetPlanModel.JobCount).ToArray();
            foreach (FactionDefinition faction in _factions)
            {
                FactionRoster roster = CreateRoster(faction, rules, assets);
                for (int level = levels.AiFleetPlanLevel; level <= levels.MaxLevel; level++)
                {
                    EnemyUnitUnlocks unlocks = CreateUnlocks(roster, levels, level, ownsDock);
                    foreach (float money in new[] { 0f, RICH_MONEY })
                    {
                        var plan = new EnemyFleetPlanModel(faction.FleetJobs);
                        TestFleetUnits units = CreateUnits(roster, unlocks);
                        for (int purchase = 0; purchase < PURCHASES; purchase++)
                        {
                            string label = $"{faction.FactionType} level {level}, money {money}, purchase {purchase}";
                            plan.Evaluate(money, 0f, units);
                            // Wings only once a ship was found: they must not hide a fleet without ships.
                            Assert.That(plan.TrySelect(units, float.PositiveInfinity, 0f, rules.MaxUnitCapacity, 0,
                                weights, true, purchase > 0, false, out FleetPlanPick pick), Is.True, label);
                            Assert.That(units.IsUnlocked(pick.Unit), Is.True, $"{label}: {pick.Unit}");
                            Assert.That(!ownsDock && pick.Unit.IsShip && roster.IsDockShip(pick.Unit.ShipType),
                                Is.False, $"{label}: {pick.Unit} is sold only at the dock.");
                            units.Own(pick.Unit, units.GetOwned(pick.Unit) + 1);
                        }
                    }
                }
            }
        }

        [Test]
        public void DockShips_AreUnlockedByTheirLevelAndTheDockTogether()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleRules rules = assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(BattleRuleset.Standard);
            StationLevelData levels = assets.Load<StationLevelData>(nameof(StationLevelData));
            foreach (FactionDefinition faction in _factions)
            {
                FactionRoster roster = CreateRoster(faction, rules, assets);
                for (int level = 1; level <= levels.MaxLevel; level++)
                {
                    EnemyUnitUnlocks without = CreateUnlocks(roster, levels, level, false);
                    EnemyUnitUnlocks with = CreateUnlocks(roster, levels, level, true);
                    foreach (KeyValuePair<ShipType, FactionData> ship in roster.Ships)
                    {
                        UnitTypeId unit = UnitTypeId.Ship(ship.Key);
                        string label = $"{faction.FactionType} level {level}: {ship.Key}";
                        bool levelReached = ship.Value.AvailableLevel <= level;
                        Assert.That(with.IsUnlocked(unit, ship.Value), Is.EqualTo(levelReached), label);
                        Assert.That(without.IsUnlocked(unit, ship.Value),
                            Is.EqualTo(levelReached && !roster.IsDockShip(ship.Key)), label);
                    }
                }
            }
        }

        private FactionRoster CreateRoster(FactionDefinition faction, BattleRules rules, CachedAssetService assets) =>
            new FactionRoster(faction,
                assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)),
                assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)),
                assets.Load<SuperWeaponCatalog>(nameof(SuperWeaponCatalog)), rules, assets, _units);

        private static EnemyUnitUnlocks CreateUnlocks(FactionRoster roster, StationLevelData levels, int level,
            bool ownsDock) =>
            new EnemyUnitUnlocks(new EnemyFactionModel(levels, roster) { CurrentLevel = level },
                new TestDockAccess { Owner = ownsDock ? TestPlayers.Enemy : TestPlayers.Human },
                TestPlayers.CreateDuel().Get(TestPlayers.Enemy));

        /// <summary>The roster's units, locked and unlocked by the AI's own rule (level 1 unlocked, level 2 locked).</summary>
        private static TestFleetUnits CreateUnits(FactionRoster roster, EnemyUnitUnlocks unlocks)
        {
            var units = new TestFleetUnits { Level = 1 };
            foreach (KeyValuePair<ShipType, FactionData> ship in roster.Ships)
            {
                UnitTypeId unit = UnitTypeId.Ship(ship.Key);
                units.Unit(unit, ship.Value.Price, ship.Value.UnitCapacity, unlocks.IsUnlocked(unit, ship.Value) ? 1 : 2);
                if (ship.Value.IsHero)
                {
                    units.Hero(unit);
                }
            }

            foreach (KeyValuePair<SquadronType, FactionData> squadron in roster.Squadrons)
            {
                UnitTypeId unit = UnitTypeId.Squadron(squadron.Key);
                units.Unit(unit, squadron.Value.Price, squadron.Value.UnitCapacity,
                    unlocks.IsUnlocked(unit, squadron.Value) ? 1 : 2);
            }

            return units;
        }

        private static TestFleetUnits CreateUnits(FactionRoster roster, int level)
        {
            var units = new TestFleetUnits { Level = level };
            foreach (KeyValuePair<ShipType, FactionData> ship in roster.Ships)
            {
                UnitTypeId unit = UnitTypeId.Ship(ship.Key);
                units.Unit(unit, ship.Value.Price, ship.Value.UnitCapacity, ship.Value.AvailableLevel);
                if (ship.Value.IsHero)
                {
                    units.Hero(unit);
                }
            }

            foreach (KeyValuePair<SquadronType, FactionData> squadron in roster.Squadrons)
            {
                units.Unit(UnitTypeId.Squadron(squadron.Key), squadron.Value.Price, squadron.Value.UnitCapacity,
                    squadron.Value.AvailableLevel);
            }

            return units;
        }
    }
}
