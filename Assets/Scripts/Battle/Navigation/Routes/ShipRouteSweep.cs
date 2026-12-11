using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// The own hull box swept along a route (plan Ship_Speed_Planning_SIPP, T1): a route runs through another ship when
    /// this box touches that ship's hull box. The own hull is padded by <see cref="MARGIN_SHARE"/> own half-widths on
    /// every side: room for the follower's tracking error.
    /// </summary>
    internal static class ShipRouteSweep
    {
        private const float MARGIN_SHARE = 0.5f;

        public static float Margin(float ownHalfWidth) => ownHalfWidth * MARGIN_SHARE;

        /// <summary>The padded own hull at <paramref name="point"/>, heading <paramref name="forward"/>.</summary>
        public static ShipHullBox At(Vector2 point, Vector2 forward, float halfLength, float halfWidth)
        {
            float margin = Margin(halfWidth);
            return new ShipHullBox(point, forward, halfLength + margin, halfWidth + margin);
        }

        /// <summary>The padded own hull anywhere on the straight leg <paramref name="a"/> → <paramref name="b"/>.</summary>
        public static ShipHullBox Leg(Vector2 a, Vector2 b, float halfLength, float halfWidth)
        {
            Vector2 leg = b - a;
            float length = leg.magnitude;
            Vector2 forward = length > Mathf.Epsilon ? leg / length : Vector2.up;
            return At((a + b) * 0.5f, forward, halfLength + 0.5f * length, halfWidth);
        }
    }
}
