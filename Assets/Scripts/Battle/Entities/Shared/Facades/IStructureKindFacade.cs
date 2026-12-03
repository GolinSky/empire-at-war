using EmpireAtWar.Services.Saves;

namespace EmpireAtWar.Battle.Entities
{
    public interface IStructureKindFacade : IEntityFacade
    {
        StructureKind Kind { get; }
    }
}
