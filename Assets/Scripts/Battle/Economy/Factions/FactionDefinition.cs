using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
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
        [Tooltip("Ships the faction builds, each once. The AI and survival waves read them in this order.")]
        [SerializeField] private UnitRosterRow<ShipDefinition>[] shipRoster = Array.Empty<UnitRosterRow<ShipDefinition>>();
        [Tooltip("Squadrons the faction builds, each once. The AI and survival waves read them in this order.")]
        [SerializeField] private UnitRosterRow<SquadronDefinition>[] squadronRoster = Array.Empty<UnitRosterRow<SquadronDefinition>>();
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
        [Tooltip("Ships of this faction that the Merchant Space Dock sells. Each one also needs its row in Ship Roster.")]
        [SerializeField] private ShipDefinition[] merchantShips = Array.Empty<ShipDefinition>();

        [Header("Tutorial")]
        [Tooltip("The faction the guided tutorial puts against this one. It needs unit rows in the Tutorial Script.")]
        [SerializeField] private FactionDefinition tutorialOpponent;

        private Dictionary<ShipType, FactionData> _ships;
        private Dictionary<SquadronType, FactionData> _squadrons;
        // Not kept over a domain reload: Unity would restore a null array as an empty one.
        [NonSerialized] private ShipType[] _dockShips;

        public FactionType FactionType => factionType;
        public FactionId Id => FactionId.FromInt((int)factionType);
        public string Key => key;
        public string DisplayName => displayName;
        public Dictionary<ShipType, FactionData> Ships => _ships ??= BuildRoster(shipRoster, unit => unit.ShipType);
        public Dictionary<SquadronType, FactionData> Squadrons =>
            _squadrons ??= BuildRoster(squadronRoster, unit => unit.SquadronType);
        public Dictionary<ResearchType, ResearchLineData> ResearchLines => research.Dictionary;
        public IReadOnlyList<MiningFacilityType> MiningFacilities => miningFacilities;
        public IReadOnlyList<DefendPlatformType> DefendPlatforms => defendPlatforms;
        public IReadOnlyList<SuperWeaponType> SuperWeapons => superWeapons;
        public UnitRole ShipMarks => shipMarks;
        public FleetJobsData FleetJobs => fleetJobs;
        /// <summary>A mark only: price, build time and level stay in <see cref="Ships"/>.</summary>
        public IReadOnlyList<ShipType> DockShips => _dockShips ??= BuildDockShips();
        public FactionDefinition TutorialOpponent => tutorialOpponent != null
            ? tutorialOpponent
            : throw new InvalidOperationException($"Faction {key} has no tutorial opponent.");

        private void OnValidate()
        {
            _dockShips = null;
        }

        private Dictionary<TKey, FactionData> BuildRoster<TDefinition, TKey>(UnitRosterRow<TDefinition>[] rows,
            Func<UnitTypeId, TKey> toKey) where TDefinition : UnitDefinition
        {
            Dictionary<TKey, FactionData> roster = new Dictionary<TKey, FactionData>(rows.Length);
            foreach (UnitRosterRow<TDefinition> row in rows)
            {
                if (row.Unit == null)
                {
                    throw new InvalidOperationException($"{name}: a roster row has no {typeof(TDefinition).Name}.");
                }

                if (!roster.TryAdd(toKey(row.Unit.TypeId), row.Data))
                {
                    throw new InvalidOperationException($"{name}: {row.Unit.Key} is in the roster twice.");
                }
            }

            return roster;
        }

        private ShipType[] BuildDockShips() => Array.ConvertAll(merchantShips, ship => ship != null
            ? ship.TypeId.ShipType
            : throw new InvalidOperationException($"{name}: a merchant ship row has no {nameof(ShipDefinition)}."));
    }
}
