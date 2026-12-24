using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// P4 flagship (user 2026-12-09: heroes lead the fleet): a landed hero ship of the AI (faction data). The only owner
    /// of that fact for the fleet: <see cref="EnemyShipTaskGroupPlanner"/> keeps every flagship in the main force and
    /// the main force gathers on the first one.
    /// </summary>
    internal sealed class EnemyFlagship
    {
        /// <summary>A smaller hero (Sundered Heart, a corvette) is too fragile to gather a fleet on (user 2026-12-24).</summary>
        private const ShipClass SMALLEST_FLAGSHIP = ShipClass.Cruiser;

        private readonly IEntityLocator _entityLocator;
        private readonly IEnemyHeroShips _heroShips;

        internal EnemyFlagship(IEntityLocator entityLocator, IEnemyHeroShips heroShips)
        {
            _entityLocator = entityLocator;
            _heroShips = heroShips;
        }

        /// <summary>The ship is a living hero ship of cruiser size or larger.</summary>
        internal bool IsFlagship(IShipEntity ship) =>
            _entityLocator.TryGetEntity(ship.EntityId, out IEntity entity) && !entity.Status.IsDestroyed &&
            entity.Status.ShipClass.HullTier() >= SMALLEST_FLAGSHIP.HullTier() &&
            entity.TryGetFacade(out IUnitTypeFacade unit) && unit.UnitTypeId.IsShip &&
            _heroShips.IsHeroShip(unit.UnitTypeId.ShipType);

        /// <summary>The first flagship of <paramref name="ships"/>; null when none.</summary>
        internal IShipEntity Find(IReadOnlyList<IShipEntity> ships)
        {
            for (int i = 0; i < ships.Count; i++)
            {
                if (IsFlagship(ships[i]))
                {
                    return ships[i];
                }
            }

            return null;
        }
    }
}
