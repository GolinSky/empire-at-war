namespace EmpireAtWar.Services.Enemy
{
    /// <summary>G5: an AI's part in its team's assault on one hostile station.</summary>
    public enum TeamAssaultRole
    {
        /// <summary>No team assault: the AI attacks alone, straight in.</summary>
        None = 0,
        /// <summary>Attacks the front, from its own approach bearing.</summary>
        Lead = 1,
        /// <summary>Approaches from the opposite side of the lead (or of a sieging human).</summary>
        Flank = 2
    }
}
