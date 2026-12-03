using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Entities.Structures
{
    public sealed class StructureKindFacade : IStructureKindFacade
    {
        public StructureKind Kind { get; }
        public int TypeId { get; }

        public StructureKindFacade(StructureKind kind, int typeId)
        {
            Kind = kind;
            TypeId = typeId;
        }
    }
}
