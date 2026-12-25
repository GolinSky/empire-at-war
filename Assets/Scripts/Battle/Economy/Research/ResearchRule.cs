namespace EmpireAtWar.Battle.Economy
{
    /// <summary>
    /// Gameplay a research line drives by its completed tiers, beyond the stat effects in its tiers. A new line picks
    /// from these; a new rule needs the code that reads it.
    /// </summary>
    public enum ResearchRule
    {
        /// <summary>Only the stat effects of its tiers.</summary>
        None = 0,
        /// <summary>Super weapon shots deal the damage of the completed tier.</summary>
        OrbitalWeapons = 1,
        /// <summary>Ships out of combat repair their hull.</summary>
        FieldRepairs = 2,
    }
}
