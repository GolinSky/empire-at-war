using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Entities.Structures
{
    public interface IStructureKindFacade : IEntityFacade
    {
        StructureKind Kind { get; }

        /// <summary>The station's faction, or the facility or platform type, as its enum value.</summary>
        int TypeId { get; }
    }
}
