using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Which of the faction's ship types are heroes (faction data). <see cref="EnemyFlagship"/> reads it; the economy's
    /// <see cref="EnemyFactionModel"/> answers it.
    /// </summary>
    public interface IEnemyHeroShips
    {
        bool IsHeroShip(ShipType ship);
    }
}
