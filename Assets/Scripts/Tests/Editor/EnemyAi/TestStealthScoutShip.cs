using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The faction's cloaked scout ship as a test sets it; none by default.</summary>
    internal sealed class TestStealthScoutShip : IEnemyStealthScoutShip
    {
        private readonly ShipType? _ship;

        public TestStealthScoutShip(ShipType? ship = null)
        {
            _ship = ship;
        }

        public bool TryGetStealthScout(out ShipType ship)
        {
            ship = _ship.GetValueOrDefault();
            return _ship.HasValue;
        }
    }
}
