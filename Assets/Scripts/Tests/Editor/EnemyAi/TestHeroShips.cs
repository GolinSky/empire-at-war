using System.Collections.Generic;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The hero ship types a test chooses; none by default.</summary>
    internal sealed class TestHeroShips : IEnemyHeroShips
    {
        private readonly HashSet<ShipType> _heroes;

        public TestHeroShips(params ShipType[] heroes)
        {
            _heroes = new HashSet<ShipType>(heroes);
        }

        public bool IsHeroShip(ShipType ship) => _heroes.Contains(ship);
    }
}
