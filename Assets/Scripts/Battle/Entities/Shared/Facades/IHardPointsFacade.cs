using System.Collections.Generic;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities
{
    public interface IHardPointsFacade : IEntityFacade
    {
        IReadOnlyList<IHardPointStatus> HardPoints { get; }
    }
}
