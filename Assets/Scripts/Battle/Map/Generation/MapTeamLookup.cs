using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>The team whose station is nearest a map position; zone placers use it to assign sides.</summary>
    internal static class MapTeamLookup
    {
        internal static TeamId GetNearestTeam(Vector3 position, IReadOnlyList<MapStation> stations,
            IReadOnlyList<PlayerSlot> players)
        {
            float nearest = float.MaxValue;
            PlayerId owner = PlayerId.None;
            foreach (MapStation station in stations)
            {
                float distance = PlanarGeometry.Distance(position, station.Position);
                if (distance < nearest)
                {
                    nearest = distance;
                    owner = station.Owner;
                }
            }
            return GetTeam(owner, players);
        }

        internal static TeamId GetTeam(PlayerId owner, IReadOnlyList<PlayerSlot> players)
        {
            foreach (PlayerSlot player in players)
                if (player.Id == owner)
                    return player.Team;
            throw new System.InvalidOperationException($"No player slot exists for station {owner}.");
        }
    }
}
