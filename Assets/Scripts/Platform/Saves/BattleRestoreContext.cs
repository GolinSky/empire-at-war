using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>The save being loaded and the views spawned from it, by saved entity id.</summary>
    public sealed class BattleRestoreContext
    {
        public BattleSave Save { get; }
        public Dictionary<long, IEntity> Ships { get; } = new Dictionary<long, IEntity>();
        public Dictionary<long, Squadron> Squadrons { get; } = new Dictionary<long, Squadron>();
        public Dictionary<long, IEntity> MiningFacilities { get; } = new Dictionary<long, IEntity>();
        public Dictionary<long, IEntity> DefendPlatforms { get; } = new Dictionary<long, IEntity>();
        public Dictionary<long, IEntity> SecondStations { get; } = new Dictionary<long, IEntity>();
        /// <summary>Facilities a capture site built; they belong to the site, not to their owner's structure limits.</summary>
        public HashSet<long> SiteFacilities { get; } = new HashSet<long>();

        public BattleRestoreContext(BattleSave save)
        {
            Save = save;
        }
    }
}
