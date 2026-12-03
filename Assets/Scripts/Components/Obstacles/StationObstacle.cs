using UnityEngine;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Components.Obstacles
{
    /// <summary>
    /// Static navigation obstacle over a space station footprint. Radar reports stations as unit
    /// contacts, which navigation ignores, so ships would otherwise fly through them.
    /// </summary>
    public sealed class StationObstacle
    {
        public Vector3 Position { get; }
        public PlayerId Owner { get; }

        public StationObstacle(PlayerId owner, Vector3 position)
        {
            Owner = owner;
            Position = position;
        }

        public ObstacleContact GetContact(float radius, float bottom, float top) =>
            new ObstacleContact(Position, radius, false, bottom, top);
    }
}
