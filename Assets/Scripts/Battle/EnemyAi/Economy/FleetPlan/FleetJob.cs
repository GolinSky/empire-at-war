namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>What a bought unit is for in the AI fleet. Hand-made per faction, never derived from roles.</summary>
    public enum FleetJob
    {
        /// <summary>
        /// The fleet's core: ships with the best or very good hull and damage together (user 2026-12-07), not just
        /// the fattest hull.
        /// </summary>
        Anchor = 0,
        /// <summary>Capital with guns and a hangar.</summary>
        CapitalCarrier = 1,
        /// <summary>Small carrier and cruiser.</summary>
        LightCarrier = 2,
        /// <summary>Small damage cruiser.</summary>
        Line = 3,
        /// <summary>Torpedo or missile ship that stands off.</summary>
        Artillery = 4,
        /// <summary>Kills bombers that attack the fleet; only ships that pick strikecraft.</summary>
        Screen = 5,
        /// <summary>Bomber wings.</summary>
        BomberStrike = 6,
        /// <summary>Fighter and interceptor wings against enemy wings.</summary>
        FighterCover = 7,
        /// <summary>Dreadnought: wanted from the second wave on, only when it fits after one loss of the largest ship.</summary>
        SuperHeavy = 8,
        /// <summary>
        /// Special-ability ship (sensor jamming, gravity well): a flat limit per AI, never multiplied by the wave
        /// (<see cref="FleetJobExtensions.IsFlat"/>).
        /// </summary>
        Support = 9
    }
}
