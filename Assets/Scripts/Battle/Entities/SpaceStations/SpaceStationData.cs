using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    [CreateAssetMenu(fileName = nameof(SpaceStationData), menuName = "Data/SpaceStationData")]
    public class SpaceStationData:Data
    {
        [field: SerializeField] public EntityComponentData ComponentData { get; private set; }
        [Tooltip("Optional wrecks of each faction's station, one per level. A faction without them is only removed.")]
        [SerializeField] private DictionaryWrapper<FactionType, StationLevelWrecks> levelWrecks;

        [Header("Hangar")]
        [Tooltip("Squadron bay of each faction's station; lost squadrons are replaced from its reserve.")]
        [SerializeField] private DictionaryWrapper<FactionType, HangarBay> hangarBays;
        [field: SerializeField] public float HangarInitialDelay { get; private set; } = 1f;
        [field: SerializeField] public float HangarLaunchInterval { get; private set; } = 8f;

        [Header("Upgrades")]
        [Tooltip("Durability per station level; element 0 is level 1. Hardpoints set their own unlock level.")]
        [SerializeField] private StationLevelStats[] levelStats;

        public HangarBay GetHangarBay(FactionType factionType) => hangarBays.Dictionary[factionType];

        public StationLevelStats GetLevelStats(int level) => levelStats[level - 1];

        public StationLevelStats MaxLevelStats => levelStats[levelStats.Length - 1];

        public bool TryGetWrecks(FactionType factionType, out StationLevelWrecks wrecks) =>
            levelWrecks.Dictionary.TryGetValue(factionType, out wrecks);
    }
}
