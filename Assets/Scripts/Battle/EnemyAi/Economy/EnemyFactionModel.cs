using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
    public class EnemyFactionModel : IModel, IFactionLevelObserver, IEnemyEconomyObserver, IEnemyHeroShips,
        IEnemyStealthScoutShip
    {
        public const int MINIMUM_ASSAULT_CAPITALS = 3;
        /// <summary>Fleet job label of a ship the faction's job list does not name (not a missing label).</summary>
        private const string NO_FLEET_JOB = "unlisted";

        private readonly StationLevelData _stationLevels;
        private readonly FactionRoster _roster;

        private int _currentLevel = 1;
        private Dictionary<ShipType, string> _fleetJobLabels;

        public event Action<int> OnLevelUpgraded;
        public event Action<int> LevelUpgradeCompleted;

        public int AdditionalStationsBuilt { get; set; }
        public bool HasAssaultSurplus { get; set; }
        public bool HasAssaultReinforcementPlan { get; set; }
        /// <summary>The chosen ship is affordable but does not fit the free unit capacity. Set by production.</summary>
        public bool IsAtUnitCap { get; set; }
        public int HeldShips { get; set; }
        /// <summary>Summed price of the finished ships waiting in the build queue to land. Set by production.</summary>
        public float HeldShipValue { get; set; }
        /// <summary>Population of finished combat units waiting in the build queue to land (G7). Set by the controller.</summary>
        public int ReserveReadyCapacity { get; set; }
        /// <summary>G3: reserve full and money for a fleet replacement; the fleet must attack. Set by the controller.</summary>
        public bool MustSpend { get; set; }
        /// <summary>Finished assault capitals waiting in the build queue to land. Set by the controller.</summary>
        public int HeldAssaultCapitals { get; set; }
        /// <summary>No unlocked assault capital fits the free unit capacity, so no capital can join. Set by the controller.</summary>
        public bool IsAssaultCapitalCapped { get; set; }
        /// <summary>
        /// Purchase capacity the fleet plan's saved ship still lacks while money pays it; the controller frees it from
        /// finished reserve ships waiting to land. Set by the production strategy, 0 when nothing waits for room.
        /// </summary>
        public int SavedShipRoomNeeded { get; set; }
        /// <summary>Unit capacity of that saved ship; only smaller waiting ships are refunded for it.</summary>
        public int SavedShipCapacity { get; set; }
        /// <summary>
        /// Credits the fleet plan's saved ship still lacks; 0 when none is saved for or it is paid. The controller
        /// cancels queued cheap ships to cover it (<c>EnemyProductionService.FreeMoneyForSavedShip</c>).
        /// </summary>
        public float SavedShipMoneyNeeded { get; set; }
        /// <summary>Price of the ship <see cref="SavedShipMoneyNeeded"/> is for.</summary>
        public float SavedShipPrice { get; set; }
        /// <summary>A fleet job has no regular ship and only the dock sells one. Set by the fleet plan picker.</summary>
        public bool IsDockNeeded { get; set; }

        /// <summary>The main station has no further level to buy.</summary>
        public bool IsAtTopLevel => GetCurrentLevelFactionData() == null;

        public FactionData SecondStationData => _stationLevels.GetSecondStationFactionData(_roster.FactionType);

        /// <summary>The main station reached the second station's level (data).</summary>
        public bool HasSecondStationLevel => CurrentLevel >= _stationLevels.SecondStationLevel;
        /// <summary>The main station reached the level from which the fleet plan buys (data).</summary>
        public bool HasFleetPlanLevel => CurrentLevel >= _stationLevels.AiFleetPlanLevel;
        /// <summary>The main station reached the level from which a wing patrols instead of a corvette (data).</summary>
        public bool HasWingPatrolLevel => CurrentLevel >= _stationLevels.AiWingPatrolLevel;
        /// <summary>The main station reached the level from which surplus money buys extra ships (data).</summary>
        public bool HasSurplusShipLevel => CurrentLevel >= _stationLevels.AiSurplusShipLevel;

        public bool IsAssaultCapital(ShipType type, ShipClass shipClass) =>
            (shipClass is ShipClass.Capital or ShipClass.BattleCruiser or ShipClass.Dreadnought) &&
            ShipFactionData.TryGetValue(type, out FactionData data) && data.AvailableLevel >= 4;

        public bool IsHeroShip(ShipType ship) =>
            ShipFactionData.TryGetValue(ship, out FactionData data) && data.IsHero;

        /// <summary>Sold only at the Merchant Space Dock; <see cref="EnemyUnitUnlocks"/> decides whether it may be ordered.</summary>
        public bool IsDockShip(ShipType ship) => _roster.IsDockShip(ship);

        /// <summary>P6: the faction's cloaked scout ship from its fleet jobs data; false when it has none.</summary>
        public bool TryGetStealthScout(out ShipType ship) => _roster.Definition.FleetJobs.TryGetStealthScout(out ship);

        public string GetFleetJobLabel(ShipType ship)
        {
            _fleetJobLabels ??= BuildFleetJobLabels();
            return _fleetJobLabels.TryGetValue(ship, out string label) ? label : NO_FLEET_JOB;
        }

        /// <summary>One label per own ship type, built on the first ask (FleetJobsData.Entries copies its rows).</summary>
        private Dictionary<ShipType, string> BuildFleetJobLabels()
        {
            IReadOnlyList<FleetJobEntry> entries = _roster.Definition.FleetJobs.Entries;
            var labels = new Dictionary<ShipType, string>();
            foreach (ShipType ship in ShipFactionData.Keys)
            {
                if (FleetJobExtensions.TryGetFirstJob(entries, UnitTypeId.Ship(ship), out FleetJobEntry first))
                {
                    labels.Add(ship, $"{first.Job}:{first.Grade.ToString()[0]}");
                }
            }

            return labels;
        }

        public void CompleteLevelUpgrade()
        {
            CurrentLevel++;
            LevelUpgradeCompleted?.Invoke(CurrentLevel);
        }

        public Dictionary<ShipType, FactionData> ShipFactionData => _roster.Ships;
        public Dictionary<SquadronType, FactionData> SquadronFactionData => _roster.Squadrons;
        public Dictionary<MiningFacilityType, FactionData> MiningFactions => _roster.MiningFacilities;
        public Dictionary<DefendPlatformType, FactionData> DefendPlatforms => _roster.DefendPlatforms;
        public Dictionary<SuperWeaponType, FactionData> SuperWeapons => _roster.SuperWeapons;

        public int CurrentLevel
        {
            get => _currentLevel;
            set
            {
                _currentLevel = value;
                OnLevelUpgraded?.Invoke(_currentLevel);
            }
        }

        public EnemyFactionModel(StationLevelData stationLevels, FactionRoster roster)
        {
            _stationLevels = stationLevels;
            _roster = roster;
        }

        public FactionData GetCurrentLevelFactionData()
        {
            return _stationLevels.GetLevelFactionData(CurrentLevel);
        }

        /// <summary>Cost of upgrading the second station from <paramref name="level"/>; null at max level.</summary>
        public FactionData GetSecondStationLevelFactionData(int level) =>
            _stationLevels.GetSecondStationLevelFactionData(level);
    }
}
