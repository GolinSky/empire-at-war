using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Where a group stands and what it faces, from one <see cref="EnemyStrategicContextBuilder.Build"/>: its center,
    /// its own base and home, the focus enemy and that enemy's base target.
    /// </summary>
    internal readonly struct EnemyContextFocus
    {
        public EnemyContextFocus(Vector3 origin, IEntity ownBase, Vector3 home, IEntity allyAssaultStation,
            PlayerId focusEnemy, IEntity enemyBaseTarget)
        {
            Origin = origin;
            OwnBase = ownBase;
            Home = home;
            AllyAssaultStation = allyAssaultStation;
            FocusEnemy = focusEnemy;
            EnemyBaseTarget = enemyBaseTarget;
        }

        /// <summary>Center of the group's ships.</summary>
        public Vector3 Origin { get; }
        /// <summary>The own primary station the group defends; null when none stands.</summary>
        public IEntity OwnBase { get; }
        /// <summary>The own base, else a station still owned, else the home zone.</summary>
        public Vector3 Home { get; }
        /// <summary>S6: the hostile station allied human ships fight at, which the main force joins; usually null.</summary>
        public IEntity AllyAssaultStation { get; }
        public PlayerId FocusEnemy { get; }
        /// <summary>The focus enemy's station nearest the group, or the allied assault's station; null when none.</summary>
        public IEntity EnemyBaseTarget { get; }
    }
}
