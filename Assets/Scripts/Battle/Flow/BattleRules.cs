using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>The values of one <see cref="BattleRuleset"/>; every player of a battle shares them.</summary>
    [Serializable]
    public sealed class BattleRules
    {
        [SerializeField] private int maxUnitCapacity;
        [SerializeField] private ShipClass[] bannedShipClasses;

        /// <summary>Population each player may field.</summary>
        public int MaxUnitCapacity => maxUnitCapacity;
        public IReadOnlyList<ShipClass> BannedShipClasses => bannedShipClasses;
        public bool BansShips => bannedShipClasses.Length > 0;

        public BattleRules(int maxUnitCapacity, params ShipClass[] bannedShipClasses)
        {
            this.maxUnitCapacity = maxUnitCapacity;
            this.bannedShipClasses = bannedShipClasses;
        }

        public bool Allows(ShipClass shipClass) => Array.IndexOf(bannedShipClasses, shipClass) < 0;
    }
}
