#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    /// <summary>
    /// One scripted battle (<c>Tools/BattleAudit/Scenarios/*.json</c>); field names are the JSON keys. Lists a file
    /// leaves out are empty.
    /// </summary>
    [Serializable]
    public sealed class ScenarioFile
    {
        public BattleSetup battle;
        public GroupSetup[] groups = Array.Empty<GroupSetup>();
        public LineupSetup[] lineups = Array.Empty<LineupSetup>();
        public StepSetup[] steps = Array.Empty<StepSetup>();
        public Settle settle;
        public LineupSettle lineupSettle;

        public static ScenarioFile Read(string path) => Parse(File.ReadAllText(path));

        public static ScenarioFile Parse(string json) => JsonUtility.FromJson<ScenarioFile>(json);

        /// <summary>Files name enum values by their C# name.</summary>
        public static T ParseEnum<T>(string name) where T : struct => (T)Enum.Parse(typeof(T), name);

        [Serializable]
        public sealed class BattleSetup
        {
            public string mapSize;
            public string planet;
            public int seed;
            public bool freezeEnemyAi;
            public bool heightSeparation;
            public float minGameSeconds;
            public PlayerSetup[] players;
        }

        [Serializable]
        public sealed class PlayerSetup
        {
            public string occupant;
            public string faction;
            public int team;
        }

        [Serializable]
        public sealed class GroupSetup
        {
            public string name;
            public string[] types;
        }

        [Serializable]
        public sealed class LineupSetup
        {
            public string name;
            public LineupSlot[] slots;
        }

        [Serializable]
        public sealed class LineupSlot
        {
            public string ship;
            public string type;
            public float[] slot;
            public float[] approach;
        }

        [Serializable]
        public sealed class StepSetup
        {
            public string name;
            public string lineup;
            public OrderSetup[] orders;
        }

        [Serializable]
        public sealed class OrderSetup
        {
            public string kind;
            public string ships;
            public float[] to;
            public float at;
        }

        [Serializable]
        public sealed class Settle
        {
            public float stillSeconds;
            public float minSeconds;
            public float maxSeconds;
        }

        [Serializable]
        public sealed class LineupSettle
        {
            public float slotTolerance;
            public float stillSeconds;
            public float maxSeconds;
        }
    }
}
#endif
