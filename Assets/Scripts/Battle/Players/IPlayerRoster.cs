using System.Collections.Generic;

namespace EmpireAtWar.Battle.Players
{
    public interface IPlayerRoster : IPlayerRelations
    {
        IReadOnlyList<PlayerSlot> Players { get; }

        PlayerSlot Get(PlayerId id);
    }
}
