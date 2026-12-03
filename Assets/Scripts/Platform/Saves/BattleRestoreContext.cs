using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using DefendPlatformEntity = EmpireAtWar.Battle.Entities.DefendPlatforms.DefendPlatform;
using MiningFacilityEntity = EmpireAtWar.Battle.Entities.MiningFacilities.MiningFacility;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;
using SpaceStationEntity = EmpireAtWar.Battle.Entities.SpaceStations.SpaceStation;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>The save being loaded and the views spawned from it, by saved entity id.</summary>
    public sealed class BattleRestoreContext
    {
        public BattleSave Save { get; }
        public Dictionary<long, IEntity> Ships { get; } = new Dictionary<long, IEntity>();
        public Dictionary<long, Squadron> Squadrons { get; } = new Dictionary<long, Squadron>();
        public Dictionary<long, MiningFacilityEntity> MiningFacilities { get; } = new Dictionary<long, MiningFacilityEntity>();
        public Dictionary<long, DefendPlatformEntity> DefendPlatforms { get; } = new Dictionary<long, DefendPlatformEntity>();
        public Dictionary<long, SpaceStationEntity> SecondStations { get; } = new Dictionary<long, SpaceStationEntity>();
        /// <summary>Facilities a capture site built; they belong to the site, not to their owner's structure limits.</summary>
        public HashSet<long> SiteFacilities { get; } = new HashSet<long>();

        public BattleRestoreContext(BattleSave save)
        {
            Save = save;
        }
    }
}
