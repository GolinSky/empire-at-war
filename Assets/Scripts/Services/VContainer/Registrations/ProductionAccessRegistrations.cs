using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Entities.Game;
using EmpireAtWar.Services.Stations;
using global::VContainer;

namespace EmpireAtWar.Services.VContainer
{
    public static class ProductionAccessRegistrations
    {
        public static void Register(IContainerBuilder builder, BattleDefinition battle, BattlePlayer player)
        {
            PlayerId host = battle.GetProductionHost(player).Slot.Id;
            // An online takeover uses the AI controller but retains the original human slot's production rules.
            bool stationsOnly = battle.GetPlayer(player.Slot.Id).Role == PlayerRole.AiOpponent;
            if (player.IsHosted)
                builder.Register<IProductionAccess>(resolver =>
                    new HostedProductionAccess(host, resolver.Resolve<IStationRegistry>(),
                        resolver.Resolve<IPlayerRoster>()), Lifetime.Singleton);
            else
                builder.Register<IProductionAccess>(resolver =>
                    new SelfProductionAccess(host, resolver.Resolve<IStationRegistry>(),
                        resolver.Resolve<IPlayerRoster>(), stationsOnly), Lifetime.Singleton);
        }
    }
}
