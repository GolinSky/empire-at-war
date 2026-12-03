using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Entities
{
    public sealed class StructureKindFacade : IStructureKindFacade
    {
        public StructureKind Kind { get; }

        public StructureKindFacade(StructureKind kind) => Kind = kind;
    }
}
