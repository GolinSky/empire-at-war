using System.Collections.Generic;

namespace EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan
{
    /// <summary>A faction's job list and the shared fleet templates.</summary>
    public interface IFleetJobs
    {
        IReadOnlyList<FleetJobEntry> Entries { get; }
        IFleetTemplates Templates { get; }
    }
}
