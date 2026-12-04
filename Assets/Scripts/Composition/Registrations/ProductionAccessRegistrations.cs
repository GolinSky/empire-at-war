using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    public static class ProductionAccessRegistrations
    {
        public static void Register(IContainerBuilder builder, BattleDefinition battle, BattlePlayer player)
        {
            PlayerId host = battle.GetProductionHost(player).Slot.Id;
            // An online takeover uses the AI controller but retains the original human slot's production rules.
            // A hosted player produces through its host's base, never stations-only.
            bool stationsOnly = !player.IsHosted && battle.GetPlayer(player.Slot.Id).Role == PlayerRole.AiOpponent;
            builder.Register<IProductionAccess>(resolver =>
                new SelfProductionAccess(host, resolver.Resolve<IStationRegistry>(),
                    resolver.Resolve<IPlayerRoster>(), stationsOnly), Lifetime.Singleton);
        }
    }
}
