using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Where ships that already planned will be (plan Ship_Speed_Planning_SIPP, rules 1–2): each reserves its hull box
    /// along its speed profile, or its pose when it stands. Turns that into the blocked tick intervals of every segment
    /// of another ship's route (SIPP's reservation table, reference <c>rsrv_tbl</c>).
    /// </summary>
    public sealed class ShipReservationTable
    {
        private readonly List<Reservation> _reservations = new List<Reservation>();

        public int Count => _reservations.Count;

        public void Clear() => _reservations.Clear();

        /// <summary>A ship flying <paramref name="profile"/>.</summary>
        public void ReserveMoving(ShipSpeedProfile profile, float halfLength, float halfWidth, ShipHullSpan span) =>
            _reservations.Add(new Reservation(profile, default, halfLength, halfWidth, span));

        /// <summary>A ship that keeps its pose over the window.</summary>
        public void ReserveStanding(ShipHullBox box, ShipHullSpan span) =>
            _reservations.Add(new Reservation(null, box, box.HalfLength, box.HalfWidth, span));

        /// <summary>
        /// Fills <paramref name="blocked"/>[j] with the sorted, merged tick intervals during which the own hull, anywhere
        /// on segment j, overlaps a reserved hull on its layer. Segment j covers route distance
        /// [start + j·length, start + (j + 1)·length]. Ticks past <paramref name="horizonTicks"/> are free.
        /// </summary>
        public void BuildBlocked(ShipRoute route, float startDistance, float segmentLength, int segmentCount,
            float ownHalfLength, float ownHalfWidth, ShipHullSpan ownSpan, float tickSeconds, int horizonTicks,
            List<List<Vector2Int>> blocked)
        {
            while (blocked.Count < segmentCount) blocked.Add(new List<Vector2Int>());
            for (int j = 0; j < segmentCount; j++) blocked[j].Clear();
            // The own hull anywhere on a segment: its box stretched by half a segment fore and aft.
            var segments = new ShipHullBox[segmentCount];
            int piece = 0;
            for (int j = 0; j < segmentCount; j++)
            {
                float middle = Mathf.Min(startDistance + (j + 0.5f) * segmentLength, route.Length);
                Vector3 point = route.EvaluateDistance(middle, ref piece, out Vector3 tangent, out _);
                var forward = new Vector2(tangent.x, tangent.z);
                forward = forward.sqrMagnitude > float.Epsilon ? forward.normalized : Vector2.up;
                segments[j] = new ShipHullBox(new Vector2(point.x, point.z), forward,
                    ownHalfLength + 0.5f * segmentLength, ownHalfWidth);
            }

            foreach (Reservation reservation in _reservations)
            {
                if (!(ownSpan.Bottom < reservation.Span.Top && reservation.Span.Bottom < ownSpan.Top)) continue;
                if (reservation.Profile == null)
                {
                    for (int j = 0; j < segmentCount; j++)
                    {
                        // A standing ship blocks past the window too: waiting it out is no plan.
                        if (ShipHullBox.Overlaps(segments[j], reservation.Box)) Add(blocked[j], 0, FOREVER);
                    }
                    continue;
                }
                AddMoving(reservation, segments, tickSeconds, horizonTicks, blocked);
            }
        }

        // Samples the moving hull every SAMPLE_TICKS; each sample's box is stretched by the distance flown in half a
        // sample either way, so the samples cover the whole sweep (conservative).
        private static void AddMoving(Reservation reservation, ShipHullBox[] segments, float tickSeconds,
            int horizonTicks, List<List<Vector2Int>> blocked)
        {
            for (int tick = 0; tick <= horizonTicks; tick += SAMPLE_TICKS)
            {
                float time = tick * tickSeconds;
                reservation.Profile.Evaluate(time, out _, out float speed);
                float sweep = 0.5f * SAMPLE_TICKS * tickSeconds * speed;
                ShipHullBox hull = reservation.Profile.HullAt(time, reservation.HalfLength + sweep, reservation.HalfWidth);
                int from = Mathf.Max(0, tick - SAMPLE_TICKS / 2);
                // Still in the way when the window ends: assume it stays (the future past the window is unknown, not
                // free). Free past the window, ships planned to wait it out and then drove through a ship stopped ahead.
                int to = tick + SAMPLE_TICKS > horizonTicks ? FOREVER : tick + SAMPLE_TICKS / 2;
                for (int j = 0; j < segments.Length; j++)
                {
                    if (ShipHullBox.Overlaps(segments[j], hull)) Add(blocked[j], from, to);
                }
            }
        }

        // Intervals arrive in increasing start order per reservation; merge overlapping or touching ones.
        private static void Add(List<Vector2Int> intervals, int from, int to)
        {
            for (int i = 0; i < intervals.Count; i++)
            {
                Vector2Int current = intervals[i];
                if (to < current.x - 1 || from > current.y + 1) continue;
                intervals.RemoveAt(i);
                Add(intervals, Mathf.Min(from, current.x), Mathf.Max(to, current.y));
                return;
            }
            int index = 0;
            while (index < intervals.Count && intervals[index].x < from) index++;
            intervals.Insert(index, new Vector2Int(from, to));
        }

        // A sample every this many ticks (the planner uses 8 ticks per step: two samples per step).
        internal const int SAMPLE_TICKS = 4;
        // Blocked for good (standing ships); far past any window, small enough to add ticks to without overflow.
        internal const int FOREVER = int.MaxValue / 4;

        private readonly struct Reservation
        {
            public readonly ShipSpeedProfile Profile;
            public readonly ShipHullBox Box;
            public readonly float HalfLength;
            public readonly float HalfWidth;
            public readonly ShipHullSpan Span;

            public Reservation(ShipSpeedProfile profile, ShipHullBox box, float halfLength, float halfWidth,
                ShipHullSpan span)
            {
                Profile = profile;
                Box = box;
                HalfLength = halfLength;
                HalfWidth = halfWidth;
                Span = span;
            }
        }
    }
}
