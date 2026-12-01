namespace EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan
{
    /// <summary>Units per job in one wave of each budget tier, shared by every faction.</summary>
    public interface IFleetTemplates
    {
        /// <summary>Seconds of income added to the money for the wave budget.</summary>
        float WaveSeconds { get; }

        int GetCount(FleetBudgetTier tier, FleetJob job);
    }
}
