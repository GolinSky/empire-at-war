#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// What one scripted battle did (<c>manifest.json</c> in its output folder). <c>Tools/BattleAudit</c> reads the
    /// field names.
    /// </summary>
    [Serializable]
    public sealed class ScenarioManifest
    {
        private const string MANIFEST_FILE = "manifest.json";
        private const string AVOIDANCE_SUFFIX = "_avoidance.csv";
        private const string MAP_FILE_PATTERN = "Battle_*_map.csv";
        private const string MAP_SEED_PREFIX = "map,map_seed,";

        public string scenarioFile;
        public string telemetryStem;
        public string mapFile;
        public int mapSeed;
        public float battleStartTime;
        public bool heightSeparation;
        public float endTime;
        public float endBattleClock;
        /// <summary>Ships with a lower entity id were in the battle before the groups spawned.</summary>
        public long firstSpawnId;
        /// <summary>Entity ids of the stations that take no damage.</summary>
        public long[] invulnerableStations = Array.Empty<long>();
        public List<GroupIds> groups = new List<GroupIds>();
        public List<StepRecord> steps = new List<StepRecord>();

        public static ScenarioManifest Load(string outFolder) =>
            JsonUtility.FromJson<ScenarioManifest>(File.ReadAllText(Path.Combine(outFolder, MANIFEST_FILE)));

        public void Save(string outFolder)
        {
            Directory.CreateDirectory(outFolder);
            File.WriteAllText(Path.Combine(outFolder, MANIFEST_FILE), JsonUtility.ToJson(this, true));
        }

        /// <summary>Takes the newest telemetry files; they exist from the first flush, about 10 s into the battle.</summary>
        public void ReadTelemetry()
        {
            var folder = new DirectoryInfo(TelemetryFiles.Folder);
            FileInfo avoidance = Newest(folder, "*" + AVOIDANCE_SUFFIX);
            telemetryStem = avoidance.Name.Substring(0, avoidance.Name.Length - AVOIDANCE_SUFFIX.Length);
            FileInfo map = Newest(folder, MAP_FILE_PATTERN);
            mapFile = map.Name;
            string seedLine = File.ReadLines(map.FullName)
                .First(line => line.StartsWith(MAP_SEED_PREFIX, StringComparison.Ordinal));
            mapSeed = int.Parse(seedLine.Substring(MAP_SEED_PREFIX.Length), CultureInfo.InvariantCulture);
        }

        /// <summary>"G1" = the whole group, "G2:4" = member 4 of G2; commas join several.</summary>
        public long[] Ids(string ships) =>
            ships.Split(',').SelectMany(reference => IdsOfOne(reference.Trim())).Distinct().ToArray();

        public StepRecord StepAt(int index, string name)
        {
            while (steps.Count <= index)
            {
                steps.Add(new StepRecord());
            }

            steps[index].name = name;
            return steps[index];
        }

        private long[] IdsOfOne(string reference)
        {
            string[] parts = reference.Split(':');
            long[] group = groups.First(candidate => candidate.name == parts[0]).entityIds;
            return parts.Length == 1 ? group : new[] { group[int.Parse(parts[1], CultureInfo.InvariantCulture)] };
        }

        private static FileInfo Newest(DirectoryInfo folder, string pattern) =>
            folder.GetFiles(pattern).OrderByDescending(file => file.LastWriteTimeUtc).First();

        [Serializable]
        public sealed class GroupIds
        {
            public string name;
            public int owner;
            public string[] types;
            public long[] entityIds;
        }

        [Serializable]
        public sealed class StepRecord
        {
            public string name;
            public string lineup;
            public string lineupApi;
            public float lineupOrderTime;
            public float lineupSettledTime;
            public bool lineupAllInPlace;
            public List<LineupRecord> lineupShips = new List<LineupRecord>();
            public float startTime;
            public float endTime;
            public string endReason;
            public List<OrderRecord> orders = new List<OrderRecord>();
            public List<ShipPosition> startPositions = new List<ShipPosition>();
            public List<ShipPosition> finalPositions = new List<ShipPosition>();
        }

        [Serializable]
        public sealed class LineupRecord
        {
            public long entityId;
            public string type;
            public float[] slot;
            public float[] approach;
            public float[] actualAtStart;
            public float distanceAtStart;
        }

        [Serializable]
        public sealed class OrderRecord
        {
            public string kind;
            public float time;
            public long[] entityIds = Array.Empty<long>();
            /// <summary>The ordered point; for an attack, where the target stood. Empty for a stop.</summary>
            public float[] destination;
            /// <summary>Attack orders only; 0 = none.</summary>
            public long targetEntityId;
            public List<ShipDestination> receiverDestinations = new List<ShipDestination>();
            public bool snapped;
            public string api;
        }

        [Serializable]
        public sealed class ShipDestination
        {
            public long entityId;
            public float[] destination;
        }

        [Serializable]
        public sealed class ShipPosition
        {
            public long entityId;
            public bool alive;
            public float[] position;
        }
    }
}
#endif
