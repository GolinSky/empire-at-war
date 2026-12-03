using EmpireAtWar.Battle.Entities;
using System.Collections.Generic;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Health
{
    public interface IHardPointsFacade : IEntityFacade
    {
        IReadOnlyList<IHardPointStatus> HardPoints { get; }
    }
}
