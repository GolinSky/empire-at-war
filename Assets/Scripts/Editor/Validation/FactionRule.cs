using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Core;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Every faction has units to build, a station, an AI fleet plan and rows in the per-faction tables.</summary>
    public sealed class FactionRule : IContentRule
    {
        public const string ROSTER_EMPTY = "faction.roster-empty";
        public const string ROSTER_UNIT = "faction.roster-unit";
        public const string STATION_VIEW = "faction.station-view";
        public const string STATION_ROW = "faction.station-row";
        public const string FLEET_JOBS = "faction.fleet-jobs";
        public const string AUDIO = "faction.audio";

        private const string SHIP_ROSTER_FIELD = "shipRoster";
        private const string SQUADRON_ROSTER_FIELD = "squadronRoster";
        private const string ROSTER_UNIT_FIELD = "unit";

        public IEnumerable<ContentFinding> Check(ContentAssets content)
        {
            (Data Asset, string Field, HashSet<int> Factions)[] stationTables =
            {
                ReadTable(content.SpaceStation, "hangarBays"),
                ReadTable(content.StationLevels, "stationIcons"),
                ReadTable(content.Reinforcement, "secondStationWrapper")
            };
            (Data Asset, string Field, HashSet<int> Factions)[] audioTables =
            {
                ReadTable(content.ShipSfx, "voices"),
                ReadTable(content.InterfaceSfx, "factionAnnouncers"),
                ReadTable(content.Music, "battleMusicData")
            };

            return content.GetFactions().SelectMany(faction =>
                CheckRoster(faction, SHIP_ROSTER_FIELD, content.Units.Ships)
                    .Concat(CheckRoster(faction, SQUADRON_ROSTER_FIELD, content.Units.Squadrons))
                    .Concat(CheckStation(content, faction))
                    .Concat(CheckFleetJobs(faction))
                    .Concat(MissingRows(faction, stationTables).Select(table => ContentFinding.Error(STATION_ROW,
                        table.Asset, $"{faction.Key}: no row in {table.Field}")))
                    .Concat(MissingRows(faction, audioTables).Select(table => ContentFinding.Warning(AUDIO,
                        table.Asset, $"{faction.Key}: no row in {table.Field}"))));
        }

        private static IEnumerable<ContentFinding> CheckRoster<T>(FactionDefinition faction, string field,
            IReadOnlyList<T> catalog) where T : UnitDefinition
        {
            List<T> roster = SerializedRows.References<T>(faction, field, ROSTER_UNIT_FIELD);
            if (roster.Count == 0)
            {
                yield return ContentFinding.Error(ROSTER_EMPTY, faction, $"{faction.Key}: {field} is empty");
            }

            HashSet<T> known = new HashSet<T>(catalog);
            HashSet<T> listed = new HashSet<T>();
            for (int index = 0; index < roster.Count; index++)
            {
                T unit = roster[index];
                if (unit == null)
                {
                    yield return ContentFinding.Error(ROSTER_UNIT, faction, $"{faction.Key}: {field} row {index} has no unit");
                }
                else if (!known.Contains(unit))
                {
                    yield return ContentFinding.Error(ROSTER_UNIT, faction,
                        $"{faction.Key}: {field} lists {unit.Key}, which is not in the {nameof(UnitCatalog)}");
                }
                else if (!listed.Add(unit))
                {
                    yield return ContentFinding.Error(ROSTER_UNIT, faction, $"{faction.Key}: {field} lists {unit.Key} twice");
                }
            }
        }

        private static IEnumerable<ContentFinding> CheckStation(ContentAssets content, FactionDefinition faction)
        {
            if (content.LoadStationView(faction) == null)
            {
                yield return ContentFinding.Error(STATION_VIEW, faction, $"{faction.Key}: no station view prefab");
            }
        }

        // Any faction can be given to an AI player, so each one needs its fleet jobs.
        private static IEnumerable<ContentFinding> CheckFleetJobs(FactionDefinition faction)
        {
            if (faction.FleetJobs == null)
            {
                yield return ContentFinding.Error(FLEET_JOBS, faction, $"{faction.Key}: no AI fleet jobs");
                yield break;
            }

            if (faction.FleetJobs.Faction != faction.FactionType)
            {
                yield return ContentFinding.Error(FLEET_JOBS, faction.FleetJobs,
                    $"{faction.Key}: its AI fleet jobs name faction id {(int)faction.FleetJobs.Faction}");
            }

            if (faction.FleetJobs.TemplatesData == null)
            {
                yield return ContentFinding.Error(FLEET_JOBS, faction.FleetJobs, $"{faction.Key}: its AI fleet jobs have no templates");
            }

            string brokenRow = FindBrokenJob(faction);
            if (brokenRow != null)
            {
                yield return ContentFinding.Error(FLEET_JOBS, faction.FleetJobs, brokenRow);
            }
        }

        private static string FindBrokenJob(FactionDefinition faction)
        {
            try
            {
                return faction.FleetJobs.Entries.Count == 0 ? $"{faction.Key}: its AI fleet jobs are empty" : null;
            }
            // The data asset reports a row without the right unit this way; the message names the row.
            catch (InvalidOperationException exception)
            {
                return exception.Message;
            }
        }

        private static (Data, string, HashSet<int>) ReadTable(Data asset, string field) =>
            (asset, field, SerializedRows.DictionaryKeys(asset, field));

        private static IEnumerable<(Data Asset, string Field, HashSet<int> Factions)> MissingRows(FactionDefinition faction,
            IEnumerable<(Data Asset, string Field, HashSet<int> Factions)> tables) =>
            tables.Where(table => !table.Factions.Contains((int)faction.FactionType));
    }
}
