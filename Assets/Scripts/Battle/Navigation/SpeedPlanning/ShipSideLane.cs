using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// A side lane around traffic on a route (plan Ship_Speed_Planning_SIPP, P4): from the ship out to a parallel lane
    /// beside the blocked stretch, along it, back onto the route, then the rest of the route unchanged (same
    /// destination). Straight legs only; the follower rounds the corners at the hull's turn rate.
    /// </summary>
    public static class ShipSideLane
    {
        // Lane-change legs cross at this angle to the route: steep enough to clear a hull within a few hull widths,
        // shallow enough to keep most of the speed through the turn.
        private const float LANE_CHANGE_DEGREES = 30f;
        private static readonly float _legPerOffset = 1f / Mathf.Tan(LANE_CHANGE_DEGREES * Mathf.Deg2Rad);

        /// <summary>
        /// Builds the lane at <paramref name="offset"/> to <paramref name="side"/> (+1 right, -1 left) of
        /// <paramref name="route"/> around the stretch [<paramref name="blockStart"/>, <paramref name="blockEnd"/>],
        /// clearing it by <paramref name="margin"/> fore and aft. The lane starts at <paramref name="position"/>.
        /// </summary>
        public static ShipRoute Build(ShipRoute route, float distance, Vector3 position, float blockStart, float blockEnd,
            float margin, float offset, int side)
        {
            float leg = offset * _legPerOffset;
            float outAt = Mathf.Max(distance + leg, blockStart - margin);
            float backAt = Mathf.Max(outAt, blockEnd + margin);
            float rejoinAt = Mathf.Min(backAt + leg, route.Length);
            Vector3 laneStart = Offset(route, outAt, offset, side);
            Vector3 laneEnd = Offset(route, backAt, offset, side);
            int piece = 0;
            Vector3 rejoin = route.EvaluateDistance(rejoinAt, ref piece, out Vector3 tangent, out float curvature);

            var pieces = new List<ShipRoutePiece>
            {
                ShipRoutePiece.Line(position, laneStart),
                ShipRoutePiece.Line(laneStart, laneEnd),
                ShipRoutePiece.Line(laneEnd, rejoin)
            };
            AppendRest(route, rejoinAt, rejoin, tangent, curvature, piece, pieces);
            pieces.RemoveAll(p => p.Length <= Mathf.Epsilon);
            return new ShipRoute(pieces);
        }

        private static Vector3 Offset(ShipRoute route, float distance, float offset, int side)
        {
            int piece = 0;
            Vector3 point = route.EvaluateDistance(distance, ref piece, out Vector3 tangent, out _);
            // Right of a heading in the XZ plane (Unity yaw grows to the right).
            var right = new Vector3(tangent.z, 0f, -tangent.x);
            return point + right.normalized * (offset * side);
        }

        // The route past the rejoin point: the rest of its piece from there, then every later piece as it is.
        private static void AppendRest(ShipRoute route, float rejoinAt, Vector3 rejoin, Vector3 tangent, float curvature,
            int piece, List<ShipRoutePiece> pieces)
        {
            float pieceStart = 0f;
            for (int i = 0; i < piece; i++) pieceStart += route.Pieces[i].Length;
            float rest = pieceStart + route.Pieces[piece].Length - rejoinAt;
            if (rest > Mathf.Epsilon) pieces.Add(ShipRoutePiece.Arc(rejoin, tangent, rest, curvature));
            for (int i = piece + 1; i < route.Pieces.Count; i++) pieces.Add(route.Pieces[i]);
        }
    }
}
