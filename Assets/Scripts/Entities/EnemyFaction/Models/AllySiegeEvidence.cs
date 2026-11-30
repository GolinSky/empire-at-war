using System;

namespace EmpireAtWar.Entities.EnemyFaction.Models
{
    /// <summary>Why allied human ships count as sieging a hostile station (2026-11-30 G2).</summary>
    [Flags]
    public enum AllySiegeEvidence
    {
        None = 0,
        /// <summary>An allied human ship holds an attack order on the station, its platforms or its defenders.</summary>
        Orders = 1,
        /// <summary>An allied human ship fires on the station or one of its platforms.</summary>
        Damage = 2,
        /// <summary>Allied human ships fight the station's defenders in front of it.</summary>
        Fight = 4
    }
}
