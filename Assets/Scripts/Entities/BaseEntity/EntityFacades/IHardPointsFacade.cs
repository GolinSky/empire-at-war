using System.Collections.Generic;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Entities.BaseEntity.EntityFacades
{
    public interface IHardPointsFacade : IEntityFacade
    {
        IReadOnlyList<IHardPointStatus> HardPoints { get; }
    }
}
