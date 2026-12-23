using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// What the battle side of one AI (context builder, patrol, super weapons) reads of its economy. Production and
    /// the controller write it (<see cref="EnemyFactionModel"/>); the battle side only reads.
    /// </summary>
    public interface IEnemyEconomyObserver
    {
        int CurrentLevel { get; }
        /// <summary>The main station has no further level to buy.</summary>
        bool IsAtTopLevel { get; }
        /// <summary>G3: reserve full and money for a fleet replacement; the fleet must attack.</summary>
        bool MustSpend { get; }
        /// <summary>The chosen ship is affordable but does not fit the free unit capacity.</summary>
        bool IsAtUnitCap { get; }
        int HeldShips { get; }
        /// <summary>Summed price of the finished ships waiting in the build queue to land.</summary>
        float HeldShipValue { get; }
        /// <summary>Population of finished combat units waiting in the build queue to land (G7).</summary>
        int ReserveReadyCapacity { get; }
        /// <summary>Finished assault capitals waiting in the build queue to land.</summary>
        int HeldAssaultCapitals { get; }
        /// <summary>No unlocked assault capital fits the free unit capacity, so no capital can join.</summary>
        bool IsAssaultCapitalCapped { get; }
        bool HasAssaultSurplus { get; }
        bool HasAssaultReinforcementPlan { get; }
        /// <summary>The main station reached the level from which a wing patrols instead of a corvette (data).</summary>
        bool HasWingPatrolLevel { get; }
        /// <summary>A fleet job has no regular ship to buy and the Merchant Space Dock, not owned, sells one for it.</summary>
        bool IsDockNeeded { get; }
        Dictionary<ShipType, FactionData> ShipFactionData { get; }
        Dictionary<SuperWeaponType, FactionData> SuperWeapons { get; }

        bool IsAssaultCapital(ShipType type, ShipClass shipClass);

        /// <summary>
        /// "Job:G" of the ship's first own fleet job from the faction's job list (G = Q, S, C or L for Quality,
        /// Standard, Cheap, LastResort); "unlisted" when the list does not name the ship. Telemetry reads it.
        /// </summary>
        string GetFleetJobLabel(ShipType ship);
    }
}
