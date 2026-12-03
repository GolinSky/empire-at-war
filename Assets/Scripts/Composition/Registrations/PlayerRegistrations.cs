using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>BattleScope run: battle state, roster, player registry and team colors (order kept).</summary>
    public static class PlayerRegistrations
    {
        public static void RegisterRoster(IContainerBuilder builder, IReadOnlyList<PlayerSlot> players,
            TeamColorPalette teamColorPalette)
        {
            builder.Register<SkirmishStateModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            PlayerRoster roster = new PlayerRoster(players);
            builder.RegisterInstance(roster).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(teamColorPalette);
            builder.Register<TeamColorService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }
    }
}
