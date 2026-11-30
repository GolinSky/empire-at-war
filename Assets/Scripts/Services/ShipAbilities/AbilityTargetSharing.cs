namespace EmpireAtWar.Services.ShipAbilities
{
    /// <summary>How many automatic casts of an ability one target may take at a time.</summary>
    public enum AbilityTargetSharing
    {
        /// <summary>No limit.</summary>
        Shared,
        /// <summary>One cast of this ability per target (tractor beam).</summary>
        Exclusive,
        /// <summary>Casts until their expected damage covers the target's shields and hull (laser beams).</summary>
        UntilLethal
    }
}
