#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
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

        /// <summary>Files name enum values by their C# name, factions and ships by their catalog key.</summary>
        public static T ParseEnum<T>(string name) where T : struct => (T)Enum.Parse(typeof(T), name);

        /// <summary>The file's settle rule with the step's own limits.</summary>
        public Settle SettleOf(StepSetup step) => new Settle
        {
            stillSeconds = settle.stillSeconds,
            minSeconds = step.minSeconds > 0f ? step.minSeconds : settle.minSeconds,
            maxSeconds = step.maxSeconds > 0f ? step.maxSeconds : settle.maxSeconds
        };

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
            /// <summary>Index into <see cref="BattleSetup.players"/>; 0 = the human.</summary>
            public int owner;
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
            /// <summary>Above 0: replaces <see cref="Settle.minSeconds"/> for this step.</summary>
            public float minSeconds;
            /// <summary>Above 0: replaces <see cref="Settle.maxSeconds"/> for this step.</summary>
            public float maxSeconds;
        }

        [Serializable]
        public sealed class OrderSetup
        {
            public const string MOVE = "move";
            public const string ATTACK_MOVE = "attackMove";
            public const string ATTACK = "attack";
            public const string STOP = "stop";
            /// <summary>Attack target: the main station of an enemy player.</summary>
            public const string ENEMY_STATION = "enemyStation";

            public string kind;
            public string ships;
            public float[] to;
            /// <summary><see cref="ENEMY_STATION"/> or one ship of an enemy group ("G3:0").</summary>
            public string target;
            /// <summary>Whose station; 0 = the first player on another team than the human.</summary>
            public int targetOwner;
            public float at;

            /// <summary>"attack" with a point and no target is the older spelling of an attack-move.</summary>
            public string OrderKind =>
                kind == ATTACK && string.IsNullOrEmpty(target) && to != null && to.Length > 0 ? ATTACK_MOVE : kind;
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
