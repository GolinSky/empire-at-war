using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Core;
using EmpireAtWar.Ui.Base.Tooltip;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Station upgrade costs, shared by every faction.</summary>
    [CreateAssetMenu(fileName = nameof(StationLevelData), menuName = "Data/Factions/StationLevelData")]
    public class StationLevelData : Data
    {
        [SerializeField] private FactionData[] levels;
        [Tooltip("Purchase of a second station; it is built at level 1.")]
        [SerializeField] private FactionData secondStation;
        [SerializeField] private DictionaryWrapper<FactionType, IconEntry> stationIcons;
        [Tooltip("Second station upgrade costs, one per level like levels.")]
        [SerializeField] private FactionData[] secondStationLevels;

        [field: SerializeField] public int MaxLevel { get; private set; }

        [field: Header("Enemy AI")]
        [field: Tooltip("Main station level from which the AI buys by fleet plan.")]
        [field: SerializeField, Min(1)] public int AiFleetPlanLevel { get; private set; } = 2;
        [field: Tooltip("Main station level from which a fighter or interceptor wing patrols instead of a corvette.")]
        [field: SerializeField, Min(1)] public int AiWingPatrolLevel { get; private set; } = 2;
        [field: Tooltip("Main station level from which the AI buys extra ships with surplus money in the same cycle.")]
        [field: SerializeField, Min(1)] public int AiSurplusShipLevel { get; private set; } = 2;

        /// <summary>Main station level needed to buy the second station, for human and AI.</summary>
        public int SecondStationLevel => secondStation.AvailableLevel;

        /// <summary>Cost of upgrading from <paramref name="level"/> to the next one; null at max level.</summary>
        public FactionData GetLevelFactionData(int level)
        {
            if (level >= MaxLevel) return null;

            return levels[level - 1];
        }

        public string GetStationIconKey(FactionType faction) => stationIcons.Dictionary[faction].Key;

        public FactionData GetSecondStationFactionData(FactionType faction) =>
            secondStation.WithIcon(stationIcons.Dictionary[faction]);

        /// <summary>Cost of upgrading the second station from <paramref name="level"/>; null at max level.</summary>
        public FactionData GetSecondStationLevelFactionData(int level)
        {
            if (level >= MaxLevel) return null;

            return secondStationLevels[level - 1];
        }
    }
}
