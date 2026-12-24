using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Everything one faction owns: its units, research and the shared structures it may build.</summary>
    [CreateAssetMenu(fileName = nameof(FactionDefinition), menuName = "Data/Factions/FactionDefinition")]
    public class FactionDefinition : Data
    {
        [SerializeField] private FactionType factionType;
        [Tooltip("Text id, unique over factions.")]
        [SerializeField] private string key;
        [Tooltip("Name the player reads.")]
        [SerializeField] private string displayName;
        [SerializeField] private FactionDataWrapper ships;
        [SerializeField] private SquadronFactionDataWrapper squadrons;
        [SerializeField] private FactionResearchWrapper research;

        [Header("Shared Buildables")]
        [SerializeField] private MiningFacilityType[] miningFacilities;
        [SerializeField] private DefendPlatformType[] defendPlatforms;
        [SerializeField] private SuperWeaponType[] superWeapons;

        [Header("Ship Roles")]
        [Tooltip("What the whole fleet shares against the other factions (e.g. Slow, Dps); ship flags compare within the faction.")]
        [SerializeField] private UnitRole shipMarks;

        [Header("Enemy AI")]
        [Tooltip("The job and grade of each unit the AI buys for its fleet templates.")]
        [SerializeField] private FleetJobsData fleetJobs;

        [Header("Merchant Space Dock")]
        [Tooltip("Ships of this faction that the Merchant Space Dock sells. Each one also needs its entry in Ships.")]
        [SerializeField] private ShipType[] dockShips = Array.Empty<ShipType>();

        public FactionType FactionType => factionType;
        public FactionId Id => FactionId.FromInt((int)factionType);
        public string Key => key;
        public string DisplayName => displayName;
        public Dictionary<ShipType, FactionData> Ships => ships.Dictionary;
        public Dictionary<SquadronType, FactionData> Squadrons => squadrons.Dictionary;
        public Dictionary<ResearchType, ResearchLineData> ResearchLines => research.Dictionary;
        public IReadOnlyList<MiningFacilityType> MiningFacilities => miningFacilities;
        public IReadOnlyList<DefendPlatformType> DefendPlatforms => defendPlatforms;
        public IReadOnlyList<SuperWeaponType> SuperWeapons => superWeapons;
        public UnitRole ShipMarks => shipMarks;
        public FleetJobsData FleetJobs => fleetJobs;
        /// <summary>A mark only: price, build time and level stay in <see cref="Ships"/>.</summary>
        public IReadOnlyList<ShipType> DockShips => dockShips;
    }
}
