using System.Collections.Generic;
using EmpireAtWar.Core;
using Unity.Mathematics;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Routes round other ships (plan Ship_Speed_Planning_SIPP, T2/T5): the first hull the own hull would touch along the
    /// route gets circles the tangent builder wraps (<see cref="ShipRouteWrap"/>, one per corner on the passing side):
    /// arc off the bow, tangent, arcs round the hull at the own turn radius (2/3 or 1/3 of it, flown slower, when the
    /// full one does not fit), tangent, on. Ships never enter the nav mesh.
    /// <para>T5 candidates: pass left or right of the first hull, then of the next one the detour meets, at most
    /// <see cref="MAX_DEPTH"/> hulls deep. Of the clear ones, the quickest (turn, then the route's speed profile) wins.
    /// Rejected: longer than <see cref="MAX_LENGTH_RATIO"/> × direct; a first turn over <see cref="MAX_FIRST_TURN"/>°
    /// with the goal within <see cref="GOAL_AHEAD"/>° of the bow; a detour starting nearer than one turn radius. None
    /// left → the quickest of those refused for the turn or the near start (a ship never stops, so the direct route
    /// rams); none at all → the direct route.</para>
    /// </summary>
    internal static class ShipHullDetours
    {
        private const int MAX_DEPTH = 2;
        // Extra wraps round one moving hull the detour still meets elsewhere (an oncoming ship closes in).
        private const int MAX_REWRAPS = 3;
        private const float MAX_LENGTH_RATIO = 1.3f;
        private const float MAX_FIRST_TURN = 60f;
        private const float GOAL_AHEAD = 30f;
        // Wrap radii round a hull: full, 2/3, 1/3 of the turn radius (same shares as the start arcs); the widest that
        // builds and clears the hull is taken.
        private const int WRAP_RADIUS_SHARES = 3;

        /// <summary>
        /// The route round the blockers on <paramref name="direct"/>, or <paramref name="direct"/> itself when nothing
        /// is in the way or no candidate is accepted. <paramref name="detour"/>: where the first wrap's arc starts.
        /// <paramref name="isBlocked"/>: a hull is on the route and no way round was accepted (the direct route stays).
        /// </summary>
        public static ShipRoute Build(IShipPathGraph graph, IReadOnlyList<Vector3> waypoints, Vector3 forward,
            float turnRadius, bool allowEscape, ShipTangentFailureSnapshot.AgentContext context, bool pivotStart,
            ShipRoute direct, IReadOnlyList<ShipRouteBlocker> blockers, in ShipDetourHull hull, out Vector3? detour,
            out bool isBlocked)
        {
            detour = null;
            isBlocked = false;
            if (blockers == null || blockers.Count == 0) return direct;
            if (!ShipRouteSweep.FirstHit(direct, blockers, hull.HalfLength, hull.HalfWidth, hull.Speed, out _,
                    out float hitDistance, out _))
            {
                Note(direct, blockers.Count, -1f, null, 0, 0, "clear");
                return direct;
            }
            isBlocked = true;
            var search = new Search(graph, waypoints, forward, turnRadius, allowEscape, context, pivotStart, blockers,
                hull);
            search.Expand(direct, new List<ShipRouteWrap>(), 0);
            ShipRoute best = null;
            float bestTime = float.MaxValue;
            // A ship never stops for avoidance, so a refused sharp turn meant ramming (battle 2026-12-13 12:20: Home One
            // and MC80 Independence head-on). Kept: the quickest clear candidate the turn and near-detour rules refused.
            ShipRoute sharp = null;
            float sharpTime = float.MaxValue;
            Vector3? sharpEntry = null;
            int tooLong = 0;
            int refused = 0;
            foreach (Candidate candidate in search.Candidates)
            {
                if (candidate.Route.Length > MAX_LENGTH_RATIO * direct.Length)
                {
                    tooLong++;
                    continue;
                }
                bool accepted = IsAccepted(candidate, waypoints, forward, turnRadius, out Vector3? entry);
                float time = Time(candidate.Route, forward, hull);
                if (!accepted)
                {
                    refused++;
                    if (time >= sharpTime) continue;
                    sharp = candidate.Route;
                    sharpTime = time;
                    sharpEntry = entry;
                    continue;
                }
                if (time >= bestTime) continue;
                best = candidate.Route;
                bestTime = time;
                detour = entry;
            }
            string outcome = best != null ? "round" : sharp != null ? "sharp" : "none";
            if (best == null && sharp != null)
            {
                best = sharp;
                detour = sharpEntry;
            }
            isBlocked = best == null;
            Note(best ?? direct, blockers.Count, hitDistance, search, tooLong, refused, outcome);
            return best ?? direct;
        }

        // Telemetry only (plan row "ships="): hulls considered / route distance of the first hull met / ways round
        // that came out clear / the way taken (clear = nothing met, round, sharp, none) and why the others were dropped:
        // long = over the length rule, refused = turn or near-start rule, build = no arcs fit, hit = still met the
        // hull, deep = more hulls than MAX_DEPTH.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private static void Note(ShipRoute route, int blockers, float hitDistance, Search search, int tooLong,
            int refused, string outcome)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            route.ShipDetours = search == null
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}/-/0/{1}", blockers, outcome)
                : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0}/{1:F0}/{2}/{3};long={4};refused={5};build={6};hit={7};deep={8}", blockers, hitDistance,
                    search.Candidates.Count, outcome, tooLong, refused, search.BuildFailures, search.StillHits,
                    search.TooDeep);
#endif
        }

        // The turn and near-detour rules (the length rule is the caller's). Entry: where the first wrap's arc starts.
        private static bool IsAccepted(Candidate candidate, IReadOnlyList<Vector3> waypoints, Vector3 forward,
            float turnRadius, out Vector3? entry)
        {
            entry = FindWrapEntry(candidate.Route, candidate.Wraps);
            Vector3 origin = waypoints[0];
            Vector3 goal = waypoints[waypoints.Count - 1];
            if (Vector3.Angle(PlanarGeometry.Flatten(forward), PlanarGeometry.Flatten(goal - origin)) <= GOAL_AHEAD &&
                Vector3.Angle(PlanarGeometry.Flatten(forward), FirstTurnHeading(candidate.Route)) > MAX_FIRST_TURN)
                return false;
            if (!entry.HasValue) return false;
            // A ship coming head-on is passed however near (battle 2026-12-11 21:50: two Imperators closing found no
            // detour far enough away and rammed, then held); a parked hull needs a detour one turn radius away at least.
            return candidate.FirstIsOncoming || PlanarGeometry.Flatten(entry.Value - origin).magnitude >= turnRadius;
        }

        // Where the hull points once its first turn is done: after the first arc, or along the first leg.
        private static Vector3 FirstTurnHeading(ShipRoute route)
        {
            ShipRoutePiece first = route.Pieces[0];
            return first.Curvature != 0f ? first.EndTangent : first.InitialTangent;
        }

        // Seconds to fly the route: the in-place turn onto it, then its speed profile (curves slow the hull).
        private static float Time(ShipRoute route, Vector3 forward, in ShipDetourHull hull)
        {
            float rotationSpeed = Mathf.Max(hull.RotationSpeed, Mathf.Epsilon);
            bool turns = Vector3.Angle(forward, route.InitialTangent) > 1f;
            float turn = turns
                ? ShipRotationKinematics.CalculateTurnDuration(
                    Quaternion.LookRotation(PlanarGeometry.NormalizeDirection(forward, Vector3.forward), Vector3.up),
                    route.InitialTangent, rotationSpeed)
                : 0f;
            return turn + new ShipRouteSpeedProfile(route, hull.Speed, rotationSpeed, turns ? 0f : hull.CurrentSpeed)
                .Duration;
        }

        // The waypoint segment closest to the hull (earliest on a tie) and how far along it the hull lies.
        private static void FindSegment(IReadOnlyList<Vector3> waypoints, Vector2 point, out int segment,
            out float along)
        {
            segment = 0;
            along = 0f;
            float nearest = float.MaxValue;
            for (int i = 0; i < waypoints.Count - 1; i++)
            {
                var a = new Vector2(waypoints[i].x, waypoints[i].z);
                Vector2 leg = new Vector2(waypoints[i + 1].x, waypoints[i + 1].z) - a;
                float length = leg.magnitude;
                float t = length > Mathf.Epsilon ? Mathf.Clamp(Vector2.Dot(point - a, leg / length), 0f, length) : 0f;
                Vector2 closest = length > Mathf.Epsilon ? a + leg / length * t : a;
                float distance = (point - closest).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                segment = i;
                along = t;
            }
        }

        private static int CompareWraps(ShipRouteWrap a, ShipRouteWrap b) =>
            a.Segment != b.Segment ? a.Segment.CompareTo(b.Segment) : a.Along.CompareTo(b.Along);

        // Telemetry and the near-detour rule: the start of the first arc the route flies round a wrap circle.
        private static Vector3? FindWrapEntry(ShipRoute route, List<ShipRouteWrap> wraps)
        {
            foreach (ShipRoutePiece piece in route.Pieces)
            {
                if (piece.Curvature == 0f) continue;
                float2 start = ShipRouteGeometry.Planar(piece.Start);
                float2 tangent = ShipRouteGeometry.Planar(piece.InitialTangent);
                float2 center = start + ShipRouteGeometry.Right(tangent) / piece.Curvature;
                foreach (ShipRouteWrap wrap in wraps)
                {
                    if (math.distance(center, wrap.Center) <= 1f &&
                        Mathf.Abs(1f / Mathf.Abs(piece.Curvature) - wrap.Radius) <= 1f)
                        return piece.Start;
                }
            }
            return null;
        }

        private readonly struct Candidate
        {
            public readonly ShipRoute Route;
            public readonly List<ShipRouteWrap> Wraps;
            // Its first wrap goes round a ship coming head-on.
            public readonly bool FirstIsOncoming;

            public Candidate(ShipRoute route, List<ShipRouteWrap> wraps, bool firstIsOncoming)
            {
                Route = route;
                Wraps = wraps;
                FirstIsOncoming = firstIsOncoming;
            }
        }

        private sealed class Search
        {
            private readonly IShipPathGraph _graph;
            private readonly IReadOnlyList<Vector3> _waypoints;
            private readonly Vector3 _forward;
            private readonly float _turnRadius;
            private readonly bool _allowEscape;
            private readonly ShipTangentFailureSnapshot.AgentContext _context;
            private readonly bool _pivotStart;
            private readonly IReadOnlyList<ShipRouteBlocker> _blockers;
            private readonly ShipDetourHull _hull;

            public readonly List<Candidate> Candidates = new List<Candidate>();
            // Telemetry: ways round dropped because no arcs fit, because they still met the hull, or because more
            // hulls than MAX_DEPTH lay on them.
            public int BuildFailures;
            public int StillHits;
            public int TooDeep;

            public Search(IShipPathGraph graph, IReadOnlyList<Vector3> waypoints, Vector3 forward, float turnRadius,
                bool allowEscape, ShipTangentFailureSnapshot.AgentContext context, bool pivotStart,
                IReadOnlyList<ShipRouteBlocker> blockers, in ShipDetourHull hull)
            {
                _graph = graph;
                _waypoints = waypoints;
                _forward = forward;
                _turnRadius = turnRadius;
                _allowEscape = allowEscape;
                _context = context;
                _pivotStart = pivotStart;
                _blockers = blockers;
                _hull = hull;
            }

            // A clear route is a candidate; one that meets a hull branches into passing it left and right, until
            // MAX_DEPTH hulls are wrapped.
            public void Expand(ShipRoute route, List<ShipRouteWrap> wraps, int depth, bool firstIsOncoming = false)
            {
                if (!ShipRouteSweep.FirstHit(route, _blockers, _hull.HalfLength, _hull.HalfWidth, _hull.Speed,
                        out int hit, out float hitDistance, out Vector2 heading))
                {
                    if (depth > 0) Candidates.Add(new Candidate(route, wraps, firstIsOncoming));
                    return;
                }
                if (depth >= MAX_DEPTH)
                {
                    TooDeep++;
                    return;
                }
                ShipRouteBlocker blocker = _blockers[hit];
                if (depth == 0) firstIsOncoming = blocker.KeepRight;
                // Right of the hull = a left turn round it (sign -1); an oncoming ship is passed keeping right.
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    if (blocker.KeepRight && sign > 0) continue;
                    // A hull close ahead may leave no room for wraps at the full turn radius: tighter wraps, flown
                    // slower, before none (two capitals head-on, battle 2026-12-13 12:20; a ship that stopped to fire
                    // less than a turn radius ahead, battle 2026-12-14 12:17: 24 % of the rammed standing hulls).
                    for (int share = WRAP_RADIUS_SHARES; share >= 1; share--)
                    {
                        float radius = _turnRadius * share / WRAP_RADIUS_SHARES;
                        var trial = new List<ShipRouteWrap>(wraps);
                        ShipRoute candidate = Wrap(trial, blocker, hitDistance, heading, sign, radius);
                        // A moving hull is somewhere else when the detour meets it (an oncoming bow closes in on the
                        // approach leg): wrap it again where the detour meets it, on the same side.
                        for (int rewrap = 0; candidate != null && blocker.IsMoving && rewrap < MAX_REWRAPS &&
                             ShipRouteSweep.FirstHit(candidate, new[] { blocker }, _hull.HalfLength, _hull.HalfWidth,
                                 _hull.Speed, out _, out float again, out Vector2 againHeading); rewrap++)
                            candidate = Wrap(trial, blocker, again, againHeading, sign, radius);
                        if (candidate == null)
                        {
                            BuildFailures++;
                            continue;
                        }
                        if (ShipRouteSweep.Hits(candidate, blocker, _hull.HalfLength, _hull.HalfWidth, _hull.Speed))
                        {
                            StillHits++;
                            continue;
                        }
                        Expand(candidate, trial, depth + 1, firstIsOncoming);
                        break;
                    }
                }
            }

            // T4: a flying ship is wrapped where it will be when this ship gets there (route distance hitDistance).
            private ShipRoute Wrap(List<ShipRouteWrap> trial, in ShipRouteBlocker blocker, float hitDistance,
                Vector2 heading, int sign, float radius)
            {
                ShipHullBox box = blocker.At(hitDistance / Mathf.Max(_hull.Speed, Mathf.Epsilon));
                FindSegment(_waypoints, box.Center, out int segment, out float along);
                ShipRouteSweep.AddWrap(trial, box, heading, sign, _hull.HalfWidth, radius, segment, along);
                trial.Sort(CompareWraps);
                return ShipTangentRouteBuilder.Build(_graph, _waypoints, _forward, _turnRadius, _allowEscape, _context,
                    _pivotStart, trial);
            }
        }
    }
}
