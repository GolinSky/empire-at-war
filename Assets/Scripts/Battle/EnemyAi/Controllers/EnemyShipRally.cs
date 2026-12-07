using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    internal struct EnemyShipRally
    {
        public PlayerId Home { get; set; }
        public Vector3 Point { get; set; }
        public bool HasRally { get; set; }
        public bool DefendHome { get; set; }
        public bool HasDropPoint { get; set; }
        public bool PlannedWave { get; set; }
        public bool AllyDefenseLanding { get; set; }
    }
}
