using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>A faction's job list and the shared fleet templates.</summary>
    public interface IFleetJobs
    {
        IReadOnlyList<FleetJobEntry> Entries { get; }
        IFleetTemplates Templates { get; }

        /// <summary>The faction's taste for a job: multiplies its need when the plan picks. 1 is neutral.</summary>
        float GetDoctrine(FleetJob job);

        /// <summary>P6: the faction's cloaked scout ship (one at a time, outside the jobs); false when it has none.</summary>
        bool TryGetStealthScout(out ShipType ship);
    }
}
