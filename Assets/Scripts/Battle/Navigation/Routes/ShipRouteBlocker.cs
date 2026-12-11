using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Another ship a new route must not run through (plan Ship_Speed_Planning_SIPP, R1/R3): a parked ship or a slot about
    /// to be parked on (From == To), or an oncoming ship's path (a capsule). Planar (x, z).
    /// </summary>
    public readonly struct ShipRouteBlocker
    {
        public Vector2 From { get; }
        public Vector2 To { get; }
        public float Radius { get; }
        /// <summary>Oncoming along the route: pass it keeping right (both ships do), not on the shorter side.</summary>
        public bool KeepRight { get; }

        public ShipRouteBlocker(Vector2 from, Vector2 to, float radius, bool keepRight)
        {
            From = from;
            To = to;
            Radius = radius;
            KeepRight = keepRight;
        }
    }
}
