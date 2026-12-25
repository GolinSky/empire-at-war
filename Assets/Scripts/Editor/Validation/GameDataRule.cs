using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>The game's defaults name existing content, and each feature it switches on has its tables filled.</summary>
    public sealed class GameDataRule : IContentRule
    {
        public const string DEFAULT_FACTION = "defaults.faction";
        public const string DEFAULT_PLANET = "defaults.planet";
        public const string HULL_STRIKE = "defaults.hull-strike";
        public const string FEATURE = "features.catalog";

        private const string CATALOG_ENTRIES_FIELD = "entries";

        public IEnumerable<ContentFinding> Check(ContentAssets content) =>
            CheckDefaults(content).Concat(CheckFeatures(content));

        private static IEnumerable<ContentFinding> CheckDefaults(ContentAssets content)
        {
            GameDefaultsData defaults = content.Defaults;
            HashSet<FactionType> factions = new HashSet<FactionType>(content.GetFactions().Select(faction => faction.FactionType));
            foreach ((string name, FactionType faction) in new[]
                     {
                         (nameof(defaults.SkirmishPlayerFaction), defaults.SkirmishPlayerFaction),
                         (nameof(defaults.SkirmishOpponentFaction), defaults.SkirmishOpponentFaction),
                         (nameof(defaults.SurvivalPlayerFaction), defaults.SurvivalPlayerFaction),
                         (nameof(defaults.SurvivalEnemyFaction), defaults.SurvivalEnemyFaction),
                         (nameof(defaults.SimulationFactionA), defaults.SimulationFactionA),
                         (nameof(defaults.SimulationFactionB), defaults.SimulationFactionB),
                         (nameof(defaults.TutorialPlayerFaction), defaults.TutorialPlayerFaction)
                     })
            {
                if (!factions.Contains(faction))
                {
                    yield return ContentFinding.Error(DEFAULT_FACTION, defaults,
                        $"{name} is faction id {(int)faction}, which is not in the {nameof(FactionCatalog)}");
                }
            }

            HashSet<PlanetType> planets = new HashSet<PlanetType>(content.GetPlanets().Select(planet => planet.PlanetType));
            foreach ((string name, PlanetType planet) in new[]
                     {
                         (nameof(defaults.SkirmishPlanet), defaults.SkirmishPlanet),
                         (nameof(defaults.SurvivalPlanet), defaults.SurvivalPlanet),
                         (nameof(defaults.SimulationPlanet), defaults.SimulationPlanet),
                         (nameof(defaults.TutorialPlanet), defaults.TutorialPlanet)
                     })
            {
                if (!planets.Contains(planet))
                {
                    yield return ContentFinding.Error(DEFAULT_PLANET, defaults,
                        $"{name} is planet id {(int)planet}, which is not in the {nameof(PlanetCatalog)}");
                }
            }

            if (!content.DamageMatrix.DamageTypes.Any(row => row.DamageType == defaults.HullStrikeDamage && row.StrikesHullDirectly))
            {
                yield return ContentFinding.Error(HULL_STRIKE, defaults,
                    $"HullStrikeDamage is damage type id {(int)defaults.HullStrikeDamage}, which has no damage matrix row that strikes the hull directly");
            }
        }

        private static IEnumerable<ContentFinding> CheckFeatures(ContentAssets content)
        {
            IEnumerable<ContentFinding> findings = Enumerable.Empty<ContentFinding>();
            if (content.HasFeature(BattleFeatures.SuperWeapons))
            {
                findings = findings
                    .Concat(CheckPurchases(content, BattleFeatures.SuperWeapons, content.SuperWeapons, CATALOG_ENTRIES_FIELD,
                        faction => faction.SuperWeapons.Select(type => (int)type)))
                    .Concat(CheckPurchases(content, BattleFeatures.SuperWeapons, content.SuperWeaponProfiles, "profiles",
                        faction => faction.SuperWeapons.Select(type => (int)type)));
            }

            if (content.HasFeature(BattleFeatures.MiningSites))
            {
                findings = findings
                    .Concat(CheckPurchases(content, BattleFeatures.MiningSites, content.MiningFacilities, CATALOG_ENTRIES_FIELD,
                        faction => faction.MiningFacilities.Select(type => (int)type)))
                    .Concat(CheckFilled(BattleFeatures.MiningSites, content.Reinforcement, "spawnFacilityWrapper"));
            }

            if (content.HasFeature(BattleFeatures.DefendPlatforms))
            {
                findings = findings
                    .Concat(CheckPurchases(content, BattleFeatures.DefendPlatforms, content.DefendPlatforms, CATALOG_ENTRIES_FIELD,
                        faction => faction.DefendPlatforms.Select(type => (int)type)))
                    .Concat(CheckFilled(BattleFeatures.DefendPlatforms, content.Reinforcement, "defendPlatformWrapper"));
            }

            if (content.HasFeature(BattleFeatures.CaptureSites))
            {
                findings = findings
                    .Concat(CheckFilled(BattleFeatures.CaptureSites, content.CaptureSites, "facilityCosts"))
                    .Concat(CheckFilled(BattleFeatures.CaptureSites, content.CaptureSites, "allowedFacilities"))
                    .Concat(CheckFilled(BattleFeatures.CaptureSites, content.CaptureSites, "siteSettings"));
            }

            if (content.HasFeature(BattleFeatures.Economy))
            {
                findings = findings
                    .Concat(CheckStationLevels(content.StationLevels, "levels"))
                    .Concat(CheckStationLevels(content.StationLevels, "secondStationLevels"));
            }

            if (content.HasFeature(BattleFeatures.Research))
            {
                findings = findings.Concat(content.GetFactions()
                    .SelectMany(faction => CheckFilled(BattleFeatures.Research, faction, "research")));
            }

            return findings;
        }

        /// <summary>The table is not empty and has a row for everything the factions list.</summary>
        private static IEnumerable<ContentFinding> CheckPurchases(ContentAssets content, BattleFeatures feature, Data table,
            string field, Func<FactionDefinition, IEnumerable<int>> getListed)
        {
            HashSet<int> rows = SerializedRows.DictionaryKeys(table, field);
            return CheckFilled(feature, table, field).Concat(content.GetFactions().SelectMany(getListed).Distinct()
                .Where(id => !rows.Contains(id))
                .Select(id => ContentFinding.Error(FEATURE, table, $"{feature} is on, but {field} has no row for id {id}, which a faction lists")));
        }

        private static IEnumerable<ContentFinding> CheckFilled(BattleFeatures feature, Data table, string field)
        {
            if (SerializedRows.CountDictionary(table, field) == 0)
            {
                yield return ContentFinding.Error(FEATURE, table, $"{feature} is on, but {field} of {table.name} is empty");
            }
        }

        // One row per upgrade: the first level is not bought.
        private static IEnumerable<ContentFinding> CheckStationLevels(StationLevelData levels, string field)
        {
            if (SerializedRows.Count(levels, field) < levels.MaxLevel - 1)
            {
                yield return ContentFinding.Error(FEATURE, levels,
                    $"{BattleFeatures.Economy} is on, but {field} has fewer rows than there are station upgrades");
            }
        }
    }
}
