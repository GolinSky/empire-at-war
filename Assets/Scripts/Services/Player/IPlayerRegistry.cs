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
    /// <summary>
    /// Scene-wide lookup for services that live inside one player's sub-container.
    /// Each player context registers its own services while it initializes.
    /// </summary>
    public interface IPlayerRegistry
    {
        void RegisterSiteBuilder(PlayerId owner, ISiteFacilityBuilder builder);

        void RegisterReinforcementReserve(PlayerId owner, ReinforcementModel reserve);

        void UnregisterReinforcementReserve(PlayerId owner);

        bool TryGetReinforcementReserve(PlayerId owner, out ReinforcementModel reserve);

        void RegisterAiStationCheat(PlayerId owner, IEnemyStationCheat station);

        void RegisterStationSpawner(PlayerId owner, IStationSpawner spawner);

        void RegisterSquadronPrewarmer(PlayerId owner, ISquadronPrewarmer prewarmer);

        void RegisterEconomy(PlayerId owner, IEconomyProvider economy);

        void RegisterResearch(PlayerId owner, IFactionResearchModelObserver research);

        void UnregisterSiteBuilder(PlayerId owner);

        void UnregisterAiStationCheat(PlayerId owner);

        void UnregisterStationSpawner(PlayerId owner);

        void UnregisterSquadronPrewarmer(PlayerId owner);

        void UnregisterEconomy(PlayerId owner);

        void UnregisterResearch(PlayerId owner);

        ISiteFacilityBuilder GetSiteBuilder(PlayerId owner);

        IStationSpawner GetStationSpawner(PlayerId owner);

        ISquadronPrewarmer GetSquadronPrewarmer(PlayerId owner);

        IEconomyProvider GetEconomy(PlayerId owner);

        IFactionResearchModelObserver GetResearch(PlayerId owner);

        /// <summary>False for owners without a faction, such as neutral units.</summary>
        bool TryGetResearch(PlayerId owner, out IFactionResearchModelObserver research);

        IEnemyStationCheat GetAiStationCheat(PlayerId owner);

        /// <summary>Purchased units waiting for deployment; builds still in production do not count.</summary>
        bool HasPendingReinforcement(PlayerId owner);
    }
}
