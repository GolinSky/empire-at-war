using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Controllers.Economy;
using EmpireAtWar.Entities.EnemyFaction.Controllers;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Models.Reinforcement;
using EmpireAtWar.Services.CaptureSites;

namespace EmpireAtWar.Services.Player
{
    public sealed class PlayerRegistry : IPlayerRegistry
    {
        private readonly Dictionary<PlayerId, ReinforcementModel> _reinforcementReserves =
            new Dictionary<PlayerId, ReinforcementModel>();
        private readonly Dictionary<PlayerId, ISiteFacilityBuilder> _siteBuilders =
            new Dictionary<PlayerId, ISiteFacilityBuilder>();
        private readonly Dictionary<PlayerId, IEnemyStationCheat> _aiStationCheats =
            new Dictionary<PlayerId, IEnemyStationCheat>();
        private readonly Dictionary<PlayerId, IStationSpawner> _stationSpawners =
            new Dictionary<PlayerId, IStationSpawner>();
        private readonly Dictionary<PlayerId, ISquadronPrewarmer> _squadronPrewarmers =
            new Dictionary<PlayerId, ISquadronPrewarmer>();
        private readonly Dictionary<PlayerId, IEconomyProvider> _economies =
            new Dictionary<PlayerId, IEconomyProvider>();
        private readonly Dictionary<PlayerId, IFactionResearchModelObserver> _research =
            new Dictionary<PlayerId, IFactionResearchModelObserver>();

        public void RegisterSiteBuilder(PlayerId owner, ISiteFacilityBuilder builder)
        {
            _siteBuilders.Add(owner, builder);
        }

        public void RegisterAiStationCheat(PlayerId owner, IEnemyStationCheat station)
        {
            _aiStationCheats.Add(owner, station);
        }

        public void RegisterStationSpawner(PlayerId owner, IStationSpawner spawner)
        {
            _stationSpawners.Add(owner, spawner);
        }

        public void RegisterSquadronPrewarmer(PlayerId owner, ISquadronPrewarmer prewarmer)
        {
            _squadronPrewarmers.Add(owner, prewarmer);
        }

        public void RegisterEconomy(PlayerId owner, IEconomyProvider economy)
        {
            _economies.Add(owner, economy);
        }

        public void RegisterResearch(PlayerId owner, IFactionResearchModelObserver research)
        {
            _research.Add(owner, research);
        }

        public void UnregisterResearch(PlayerId owner)
        {
            _research.Remove(owner);
        }

        public IFactionResearchModelObserver GetResearch(PlayerId owner)
        {
            return _research[owner];
        }

        public bool TryGetResearch(PlayerId owner, out IFactionResearchModelObserver research) =>
            _research.TryGetValue(owner, out research);

        public void UnregisterSiteBuilder(PlayerId owner)
        {
            _siteBuilders.Remove(owner);
        }

        public void UnregisterAiStationCheat(PlayerId owner)
        {
            _aiStationCheats.Remove(owner);
        }

        public void UnregisterStationSpawner(PlayerId owner)
        {
            _stationSpawners.Remove(owner);
        }

        public void UnregisterSquadronPrewarmer(PlayerId owner)
        {
            _squadronPrewarmers.Remove(owner);
        }

        public void UnregisterEconomy(PlayerId owner)
        {
            _economies.Remove(owner);
        }

        public ISiteFacilityBuilder GetSiteBuilder(PlayerId owner)
        {
            return _siteBuilders[owner];
        }

        public IStationSpawner GetStationSpawner(PlayerId owner)
        {
            return _stationSpawners[owner];
        }

        public ISquadronPrewarmer GetSquadronPrewarmer(PlayerId owner)
        {
            return _squadronPrewarmers[owner];
        }

        public IEconomyProvider GetEconomy(PlayerId owner)
        {
            return _economies[owner];
        }

        public IEnemyStationCheat GetAiStationCheat(PlayerId owner)
        {
            return _aiStationCheats[owner];
        }

        public bool HasPendingReinforcement(PlayerId owner)
        {
            return TryGetReinforcementReserve(owner, out ReinforcementModel reserve) && reserve.HasReserve;
        }

        public bool TryGetReinforcementReserve(PlayerId owner, out ReinforcementModel reserve) =>
            _reinforcementReserves.TryGetValue(owner, out reserve);

        public void RegisterReinforcementReserve(PlayerId owner, ReinforcementModel reserve) =>
            _reinforcementReserves.Add(owner, reserve);

        public void UnregisterReinforcementReserve(PlayerId owner) => _reinforcementReserves.Remove(owner);
    }
}
