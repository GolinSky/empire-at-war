using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>
    /// The single deployment rule for every team: a point is open when it is inside the map, the team sees it
    /// and no hostile spawn blocker covers it. Ships additionally need a clear landing hull
    /// and a flight path back to their own station's space; structures need
    /// clear space and must stay outside relay rings and capture sites.
    /// </summary>
    public interface IReinforcementSpawnRule
    {
        bool IsOpen(PlayerId team, Vector3 position);

        bool CanSpawnShip(PlayerId owner, ShipType shipType, Vector3 position);

        /// <summary>Same rule with the hull turned to a player-chosen heading.</summary>
        bool CanSpawnShip(PlayerId owner, ShipType shipType, Vector3 position, Quaternion rotation);

        // A station under siege can launch a defense wave within its own cover.
        bool CanLaunchStationDefenseShip(PlayerId owner, ShipType shipType, Vector3 position);

        /// <summary>Same rule with the hull turned to the heading the ship lands with.</summary>
        bool CanLaunchStationDefenseShip(PlayerId owner, ShipType shipType, Vector3 position, Quaternion rotation);

        bool IsOpenForStructure(PlayerId owner, Vector3 position);

        bool CanSpawnStructure(PlayerId owner, Vector3 position);
    }
}
