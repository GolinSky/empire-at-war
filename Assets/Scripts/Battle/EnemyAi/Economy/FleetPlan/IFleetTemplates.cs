namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Units per job in one wave of each budget tier, shared by every faction.</summary>
    public interface IFleetTemplates
    {
        /// <summary>Seconds of income added to the money for the wave budget.</summary>
        float WaveSeconds { get; }

        /// <summary>Seconds of income a ship job waits for a better grade before it takes a Cheap entry.</summary>
        float StandardWaitSeconds { get; }

        /// <summary><see cref="StandardWaitSeconds"/> from <see cref="LateStationLevel"/> on.</summary>
        float StandardWaitSecondsLate { get; }

        /// <summary>Station level from which <see cref="StandardWaitSecondsLate"/> applies.</summary>
        int LateStationLevel { get; }

        int GetCount(FleetBudgetTier tier, FleetJob job);
    }
}
