using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// P6: the faction's cloaked scout ship type (fleet jobs data). <see cref="EnemyStealthScout"/> reads it; the
    /// economy's <see cref="EnemyFactionModel"/> answers it.
    /// </summary>
    public interface IEnemyStealthScoutShip
    {
        bool TryGetStealthScout(out ShipType ship);
    }
}
