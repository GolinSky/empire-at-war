using System.Collections.Generic;

namespace EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan
{
    /// <summary>A faction's job list and the shared fleet templates.</summary>
    public interface IFleetJobs
    {
        IReadOnlyList<FleetJobEntry> Entries { get; }
        IFleetTemplates Templates { get; }

        /// <summary>The faction's taste for a job: multiplies its need when the plan picks. 1 is neutral.</summary>
        float GetDoctrine(FleetJob job);
    }
}
