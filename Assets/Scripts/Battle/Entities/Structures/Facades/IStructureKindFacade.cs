using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Entities.Structures
{
    public interface IStructureKindFacade : IEntityFacade
    {
        StructureKind Kind { get; }
    }
}
