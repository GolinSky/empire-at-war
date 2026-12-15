namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>Plan Ship_Height_Separation: what one planning tick did to a ship's height target.</summary>
    internal enum ShipHeightOutcome
    {
        /// <summary>Nothing changed this tick.</summary>
        None,
        /// <summary>The target left 0 before the hulls touch.</summary>
        Shifted,
        /// <summary>The target left 0 while the hulls already overlap.</summary>
        Late,
        /// <summary>The target grew on its side to clear a new ship.</summary>
        Extended,
        /// <summary>A ship is in the way and neither side is free: the ship flies on at its height.</summary>
        NoSide,
        /// <summary>Free of its partners, but another ship is in the way back.</summary>
        Held,
        /// <summary>The target went back to 0.</summary>
        Released
    }
}
