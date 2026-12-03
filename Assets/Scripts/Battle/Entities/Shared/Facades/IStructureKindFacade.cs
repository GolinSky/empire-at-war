using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Entities
{
    public interface IStructureKindFacade : IEntityFacade
    {
        StructureKind Kind { get; }
    }
}
