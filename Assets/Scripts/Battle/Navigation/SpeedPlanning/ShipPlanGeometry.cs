using Unity.Collections;
using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Route and profile evaluation for the Burst planner (O4): <see cref="ShipRoute.EvaluateDistance"/>,
    /// <see cref="ShipRoutePiece.Evaluate"/>, <see cref="ShipSpeedProfile.Evaluate"/> and
    /// <see cref="ShipSpeedProfile.HullAt"/> over the shared arrays, in the managed operation order. Only sin/cos differ
    /// (Burst's, within 1 ulp at <c>FloatPrecision.High</c>).
    /// </summary>
    internal static class ShipPlanGeometry
    {
        // Vector2.normalized returns zero below this magnitude.
        private const float NORMALIZE_EPSILON = 1E-05f;

        public static float2 Evaluate(NativeArray<ShipRoutePiece> pieces, NativeArray<float> starts,
            in ShipPlanRoute route, float distance, ref int pieceIndex, out float2 tangent)
        {
            float clamped = math.clamp(distance, 0f, route.Length);
            while (pieceIndex < route.Count - 1 && clamped >= starts[route.First + pieceIndex + 1]) pieceIndex++;
            while (pieceIndex > 0 && clamped < starts[route.First + pieceIndex]) pieceIndex--;
            ShipRoutePiece piece = pieces[route.First + pieceIndex];
            return EvaluatePiece(piece, clamped - starts[route.First + pieceIndex], out tangent);
        }

        /// <summary>A planar heading from a route tangent: normalized, or +z when there is none.</summary>
        public static float2 Direction(float2 tangent)
        {
            float squared = tangent.x * tangent.x + tangent.y * tangent.y;
            if (!(squared > float.Epsilon)) return new float2(0f, 1f);
            float magnitude = math.sqrt(squared);
            return magnitude > NORMALIZE_EPSILON ? tangent / magnitude : float2.zero;
        }

        public static void EvaluateProfile(NativeArray<ShipSpeedProfilePiece> pieces, in ShipPlanReservation reservation,
            float routeLength, float time, out float distance, out float speed)
        {
            if (reservation.ProfileCount == 0 || time <= 0f)
            {
                distance = reservation.ProfileStartDistance;
                speed = reservation.ProfileStartSpeed;
            }
            else
            {
                int index = reservation.ProfileCount - 1;
                for (int i = 0; i < reservation.ProfileCount - 1; i++)
                {
                    if (time < pieces[reservation.ProfileFirst + i].EndTime)
                    {
                        index = i;
                        break;
                    }
                }
                ShipSpeedProfilePiece piece = pieces[reservation.ProfileFirst + index];
                float local = math.min(time, piece.EndTime) - piece.StartTime;
                distance = piece.StartDistance + piece.StartSpeed * local + 0.5f * piece.Acceleration * local * local;
                speed = math.max(0f, piece.StartSpeed + piece.Acceleration * local);
                if (time > piece.EndTime) distance += speed * (time - piece.EndTime);
            }
            distance = math.min(distance, routeLength);
        }

        private static float2 EvaluatePiece(in ShipRoutePiece piece, float distance, out float2 tangent)
        {
            float travelled = math.clamp(distance, 0f, piece.Length);
            float angle = piece.Heading + travelled * piece.Curvature;
            tangent = new float2(math.sin(angle), math.cos(angle));
            var start = new float2(piece.Start.x, piece.Start.z);
            if (piece.Curvature == 0f) return start + tangent * travelled;
            // Midpoint form, as ShipRoutePiece.Evaluate.
            float halfSweep = travelled * piece.Curvature * 0.5f;
            float chord = 2f * math.sin(halfSweep) / piece.Curvature;
            float middle = piece.Heading + halfSweep;
            return start + new float2(math.sin(middle), math.cos(middle)) * chord;
        }
    }
}
