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
        // A sample every this many ticks (the planner uses 8 ticks per step: two samples per step).
        internal const int SAMPLE_TICKS = 4;
        // Blocked for good (standing ships); far past any window, small enough to add ticks to without overflow.
        internal const int FOREVER = int.MaxValue / 4;
        // A reserved ship this slow at the window's end counts as stopped (the route follower's pivot speed).
        private const float STOPPED_SPEED = 0.5f;
        // Headings within 60° of parallel (either way) count as flying along each other.
        private const float ALONG_COSINE = 0.5f;

        private readonly List<Reservation> _reservations = new List<Reservation>();
        private readonly List<ShipHullBox> _segments = new List<ShipHullBox>();

        public int Count => _reservations.Count;
        /// <summary>Owners that blocked a segment in the last <see cref="BuildBlocked"/>, and whether for good (diagnostics).</summary>
        public List<Vector2Int> LastBlockers { get; } = new List<Vector2Int>();

        public void Clear() => _reservations.Clear();

        /// <summary>
        /// Ship <paramref name="owner"/> flying <paramref name="profile"/>, planned <paramref name="age"/> seconds ago
        /// (O3: a ship not due this tick keeps its last plan).
        /// </summary>
        public void ReserveMoving(int owner, ShipSpeedProfile profile, float halfLength, float halfWidth,
            ShipHullSpan span, int order = 0, float age = 0f) =>
            _reservations.Add(new Reservation(owner, profile, profile.HullAt(age, halfLength, halfWidth), halfLength,
                halfWidth, span, false, order, age));

        /// <summary>
        /// O1: a key of the reservations on the own layer within <paramref name="radius"/> of <paramref name="at"/> (who,
        /// and whether standing, held or moving), the ones <see cref="BuildBlocked"/> would weigh. Equal keys on two
        /// ticks: the same ships are around, so a search that found no safe timing finds none again.
        /// </summary>
        public int NearbyKey(int owner, int ownOrder, Vector2 at, float radius, ShipHullSpan ownSpan)
        {
            unchecked
            {
                int key = 0;
                int count = 0;
                foreach (Reservation reservation in _reservations)
                {
                    if (reservation.Owner == owner || ownOrder != 0 && reservation.Order == ownOrder) continue;
                    if (!(ownSpan.Bottom < reservation.Span.Top && reservation.Span.Bottom < ownSpan.Top)) continue;
                    float reach = radius + reservation.Box.BoundingRadius;
                    if ((reservation.Box.Center - at).sqrMagnitude > reach * reach) continue;
                    int kind = reservation.Profile != null ? 0 : reservation.IsHeld ? 2 : 1;
                    key ^= Mix(reservation.Owner * 4 + kind);
                    count++;
                }
                return key ^ Mix(-count - 1);
            }
        }

        // Spreads the bits of an id (Murmur3 finalizer): XOR of mixed ids is an order-free set key.
        private static int Mix(int value)
        {
            unchecked
            {
                uint x = (uint)value;
                x ^= x >> 16;
                x *= 0x85EBCA6B;
                x ^= x >> 13;
                x *= 0xC2B2AE35;
                x ^= x >> 16;
                return (int)x;
            }
        }

        /// <summary>
        /// Ship <paramref name="owner"/> keeping its pose over the window. <paramref name="isHeld"/>: it only stands
        /// because its last plan held it; an aged ship plans through it (it can still move or take a lane).
        /// </summary>
        public void ReserveStanding(int owner, ShipHullBox box, ShipHullSpan span, bool isHeld = false) =>
            _reservations.Add(new Reservation(owner, null, box, box.HalfLength, box.HalfWidth, span, isHeld, 0));

        /// <summary>
        /// Fills <paramref name="blocked"/>[j] with the sorted, merged tick intervals during which the own hull, anywhere
        /// on segment j, overlaps a reserved hull on its layer; <paramref name="blocked"/>[segmentCount + b]: the own
        /// hull exactly at boundary b (waiting there). Segment j covers route distance
        /// [start + j·length, start + (j + 1)·length]. A hull still in the way when the window ends blocks for good.
        /// Skipped: the own reservation, and any hull the own hull overlaps now (<paramref name="ownNow"/>): the ship
        /// must be able to fly out of an overlap; blocking it there held it inside the other hull for good.
        /// </summary>
        public void BuildBlocked(int owner, int ownOrder, ShipHullBox ownNow, bool ignoreHeld, ShipRoute route,
            float startDistance,
            float segmentLength, int segmentCount, float ownHalfLength, float ownHalfWidth, ShipHullSpan ownSpan,
            float tickSeconds, int horizonTicks, List<List<Vector2Int>> blocked)
        {
            LastBlockers.Clear();
            while (blocked.Count < segmentCount) blocked.Add(new List<Vector2Int>());
            for (int j = 0; j < segmentCount; j++) blocked[j].Clear();
            // The own hull anywhere on a segment: its box stretched by half a segment fore and aft.
            _segments.Clear();
            int piece = 0;
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int j = 0; j < segmentCount; j++)
            {
                float middle = Mathf.Min(startDistance + (j + 0.5f) * segmentLength, route.Length);
                Vector3 point = route.EvaluateDistance(middle, ref piece, out Vector3 tangent, out _);
                var forward = new Vector2(tangent.x, tangent.z);
                forward = forward.sqrMagnitude > float.Epsilon ? forward.normalized : Vector2.up;
                var box = new ShipHullBox(new Vector2(point.x, point.z), forward, ownHalfLength + 0.5f * segmentLength,
                    ownHalfWidth);
                _segments.Add(box);
                min = Vector2.Min(min, box.Center);
                max = Vector2.Max(max, box.Center);
            }
            // Everything the own route window can touch: a cheap reject before the box tests.
            float reach = ownHalfLength + segmentLength + ownHalfWidth;
            min -= new Vector2(reach, reach);
            max += new Vector2(reach, reach);
            // Lists segmentCount + b: the own hull exactly at boundary b (waiting there needs only that clear; the
            // stretched segment ahead reached past it, and a ship stopping at another's edge found nowhere to stop).
            piece = 0;
            for (int b = 0; b < segmentCount; b++)
            {
                Vector3 point = route.EvaluateDistance(Mathf.Min(startDistance + b * segmentLength, route.Length),
                    ref piece, out Vector3 tangent, out _);
                var forward = new Vector2(tangent.x, tangent.z);
                forward = forward.sqrMagnitude > float.Epsilon ? forward.normalized : Vector2.up;
                _segments.Add(new ShipHullBox(new Vector2(point.x, point.z), forward, ownHalfLength, ownHalfWidth));
            }
            while (blocked.Count < 2 * segmentCount) blocked.Add(new List<Vector2Int>());
            for (int j = segmentCount; j < 2 * segmentCount; j++) blocked[j].Clear();

            foreach (Reservation reservation in _reservations)
            {
                if (reservation.Owner == owner) continue;
                // R1: ships of one order fly ways that never cross (Hungarian slots); they do not time around each other.
                if (ownOrder != 0 && reservation.Order == ownOrder) continue;
                // A held ship stands only for ships flying along it (rammed head-on or from behind); ships crossing it
                // time around it from its hold profile. An aged ship plans through held ships.
                if (reservation.IsHeld && (ignoreHeld ||
                        Mathf.Abs(Vector2.Dot(ownNow.Forward, reservation.Box.Forward)) < ALONG_COSINE)) continue;
                if (!(ownSpan.Bottom < reservation.Span.Top && reservation.Span.Bottom < ownSpan.Top)) continue;
                // Box: the hull now (moving reservations store it when reserved).
                if (ShipHullBox.Overlaps(ownNow, reservation.Box)) continue;
                if (reservation.Profile == null)
                {
                    if (!IsNear(reservation.Box, min, max)) continue;
                    bool blocks = false;
                    for (int j = 0; j < _segments.Count; j++)
                    {
                        // A standing ship blocks past the window too: waiting it out is no plan.
                        if (!ShipHullBox.Overlaps(_segments[j], reservation.Box)) continue;
                        Add(blocked[j], 0, FOREVER);
                        blocks = true;
                    }
                    if (blocks) LastBlockers.Add(new Vector2Int(reservation.Owner, reservation.IsHeld ? 2 : 1));
                    continue;
                }
                if (AddMoving(reservation, min, max, tickSeconds, horizonTicks, blocked, out bool forGood))
                    LastBlockers.Add(new Vector2Int(reservation.Owner, forGood ? 1 : 0));
            }
        }

        // Samples the moving hull every SAMPLE_TICKS; each sample's box is stretched by the distance flown in half a
        // sample either way, so the samples cover the whole sweep (conservative).
        // True when the reservation blocked any segment; forGood: one of its blocks never ends.
        private bool AddMoving(Reservation reservation, Vector2 min, Vector2 max, float tickSeconds, int horizonTicks,
            List<List<Vector2Int>> blocked, out bool forGood)
        {
            bool blocks = false;
            forGood = false;
            for (int tick = 0; tick <= horizonTicks; tick += SAMPLE_TICKS)
            {
                float time = tick * tickSeconds + reservation.Age;
                reservation.Profile.Evaluate(time, out _, out float speed);
                float sweep = 0.5f * SAMPLE_TICKS * tickSeconds * speed;
                ShipHullBox hull = reservation.Profile.HullAt(time, reservation.HalfLength + sweep, reservation.HalfWidth);
                if (!IsNear(hull, min, max)) continue;
                int from = Mathf.Max(0, tick - SAMPLE_TICKS / 2);
                // Stopped in the way when the window ends: it stays (free past the window, ships planned to wait it out
                // and then drove through a ship stopped ahead). Still moving then: it flies on past the window, like a
                // column leader pulling away (blocking for good there sent every ship behind it onto a side lane).
                bool staysForGood = tick + SAMPLE_TICKS > horizonTicks && speed <= STOPPED_SPEED;
                int to = staysForGood ? FOREVER : tick + SAMPLE_TICKS / 2;
                for (int j = 0; j < _segments.Count; j++)
                {
                    if (!ShipHullBox.Overlaps(_segments[j], hull)) continue;
                    Add(blocked[j], from, to);
                    blocks = true;
                    forGood |= staysForGood;
                }
            }
            return blocks;
        }

        private static bool IsNear(in ShipHullBox box, Vector2 min, Vector2 max)
        {
            float radius = box.BoundingRadius;
            return box.Center.x + radius >= min.x && box.Center.x - radius <= max.x &&
                box.Center.y + radius >= min.y && box.Center.y - radius <= max.y;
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

        private readonly struct Reservation
        {
            public readonly int Owner;
            public readonly ShipSpeedProfile Profile;
            public readonly ShipHullBox Box;
            public readonly float HalfLength;
            public readonly float HalfWidth;
            public readonly ShipHullSpan Span;
            public readonly bool IsHeld;
            public readonly int Order;
            // Seconds since the profile was planned: profile time = table time + Age.
            public readonly float Age;

            public Reservation(int owner, ShipSpeedProfile profile, ShipHullBox box, float halfLength, float halfWidth,
                ShipHullSpan span, bool isHeld, int order, float age = 0f)
            {
                Age = age;
                Order = order;
                IsHeld = isHeld;
                Owner = owner;
                Profile = profile;
                Box = box;
                HalfLength = halfLength;
                HalfWidth = halfWidth;
                Span = span;
            }
        }
    }
}
