namespace EmpireAtWar.Services.Enemy
{
    /// <summary>A team asset a hostile armada can threaten.</summary>
    public enum ArmadaAssetKind
    {
        None = 0,
        Station = 1,
        HeldZone = 2,
        /// <summary>A zone the team held until recently (<c>TeamAiPicture.LOST_ZONE_RETAKE_SECONDS</c>): a retake target.</summary>
        LostZone = 3
    }
}
