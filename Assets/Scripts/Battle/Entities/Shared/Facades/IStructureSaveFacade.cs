using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Services.Saves;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Saves and restores a station, mining facility or defense platform.</summary>
    public interface IStructureSaveFacade : IEntityFacade
    {
        StructureKind Kind { get; }
        int TypeId { get; }

        StructureSave Capture();

        UnitHealthSave CaptureHealth();

        void RestoreHealth(UnitHealthSave save);

        /// <summary>Online client: a host health update, with destruction effects for parts lost since the last.</summary>
        void ApplyReplicaHealth(UnitHealthSave save);
    }
}
