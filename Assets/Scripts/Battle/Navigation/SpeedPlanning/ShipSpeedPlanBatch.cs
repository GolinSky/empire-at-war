using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// O4 owner of the Burst speed planner (plan Ship_Speed_Planning_SIPP): copies a <see cref="ShipReservationTable"/>
    /// into native arrays as it grows, collects one band of <see cref="ShipSpeedRequest"/>s, runs
    /// <see cref="ShipSpeedPlanJob"/> over them (scheduled and completed in the same call) and turns the results into
    /// <see cref="ShipSpeedProfile"/>s equal to <see cref="ShipSpeedPlanner.Plan"/>'s. Host only; buffers are persistent
    /// and freed in <see cref="Dispose"/>.
    /// </summary>
    internal sealed class ShipSpeedPlanBatch : IDisposable
    {
        private static readonly ProfilerMarker _runMarker = new ProfilerMarker("Battle.Avoidance.BurstPlan");

        private readonly Dictionary<ShipRoute, int> _routeIndex = new Dictionary<ShipRoute, int>();
        private readonly List<ShipSpeedRequest> _managedRequests = new List<ShipSpeedRequest>();
        private readonly List<Result> _results = new List<Result>();
        private NativeList<ShipRoutePiece> _routePieces;
        private NativeList<float> _routeStarts;
        private NativeList<ShipPlanRoute> _routes;
        private NativeList<ShipSpeedProfilePiece> _profilePieces;
        private NativeList<ShipPlanReservation> _reservations;
        private NativeList<ShipPlanRequest> _requests;
        private NativeArray<ShipPlanPrimitive> _primitives;
        private NativeArray<int2> _levels;
        private NativeArray<int> _enter;
        private NativeArray<int> _leave;
        private int _synced;

        public ShipSpeedPlanBatch()
        {
            _routePieces = new NativeList<ShipRoutePiece>(Allocator.Persistent);
            _routeStarts = new NativeList<float>(Allocator.Persistent);
            _routes = new NativeList<ShipPlanRoute>(Allocator.Persistent);
            _profilePieces = new NativeList<ShipSpeedProfilePiece>(Allocator.Persistent);
            _reservations = new NativeList<ShipPlanReservation>(Allocator.Persistent);
            _requests = new NativeList<ShipPlanRequest>(Allocator.Persistent);
            CopyPrimitives();
        }

        public int Count => _managedRequests.Count;

        /// <summary>Starts a planning tick: the table was cleared.</summary>
        public void Clear()
        {
            _routeIndex.Clear();
            _routePieces.Clear();
            _routeStarts.Clear();
            _routes.Clear();
            _profilePieces.Clear();
            _reservations.Clear();
            _synced = 0;
            ClearRequests();
        }

        /// <summary>Copies the reservations made since the last sync.</summary>
        public void Sync(ShipReservationTable table)
        {
            IReadOnlyList<ShipReservation> reservations = table.Reservations;
            for (; _synced < reservations.Count; _synced++)
            {
                ShipReservation reservation = reservations[_synced];
                ShipSpeedProfile profile = reservation.Profile;
                int route = -1;
                int first = _profilePieces.Length;
                int count = 0;
                float startDistance = 0f;
                float startSpeed = 0f;
                if (profile != null)
                {
                    route = RouteIndex(profile.Route);
                    count = profile.PieceCount;
                    for (int i = 0; i < count; i++) _profilePieces.Add(profile.GetPiece(i));
                    startDistance = profile.StartDistance;
                    startSpeed = profile.StartSpeed;
                }
                _reservations.Add(new ShipPlanReservation(reservation.Owner, reservation.Order, profile != null,
                    reservation.IsHeld, ShipPlanBox.From(reservation.Box), reservation.HalfLength, reservation.HalfWidth,
                    reservation.Span.Bottom, reservation.Span.Top, route, first, count, startDistance, startSpeed,
                    reservation.Age));
            }
        }

        /// <summary>Adds a request to the band; returns its index for the results.</summary>
        public int Add(in ShipSpeedRequest request)
        {
            _requests.Add(new ShipPlanRequest(request, RouteIndex(request.Route)));
            _managedRequests.Add(request);
            return _managedRequests.Count - 1;
        }

        /// <summary>Plans every request of the band against the synced reservations.</summary>
        public void Run()
        {
            _results.Clear();
            int count = _requests.Length;
            if (count == 0) return;
            using (_runMarker.Auto())
            {
                var results = new NativeArray<ShipPlanResult>(count, Allocator.TempJob);
                var stream = new NativeStream(count, Allocator.TempJob);
                try
                {
                    new ShipSpeedPlanJob
                    {
                        RoutePieces = _routePieces.AsArray(), RouteStarts = _routeStarts.AsArray(),
                        Routes = _routes.AsArray(), ProfilePieces = _profilePieces.AsArray(),
                        Reservations = _reservations.AsArray(), Primitives = _primitives, PrimitiveLevels = _levels,
                        Enter = _enter, Leave = _leave, Requests = _requests.AsArray(), Results = results,
                        Output = stream.AsWriter()
                    }.Schedule(count, 1).Complete();
                    Read(results, stream);
                }
                finally
                {
                    results.Dispose();
                    stream.Dispose();
                }
            }
        }

        /// <summary>The plan of request <paramref name="index"/>; null when no safe timing was found.</summary>
        public ShipSpeedProfile Profile(int index) => _results[index].Profile;
        public bool SawTraffic(int index) => _results[index].SawTraffic;
        public int Expansions(int index) => _results[index].Expansions;
        /// <summary>Why request <paramref name="index"/> failed, as <see cref="ShipSpeedPlanner.LastFailure"/>.</summary>
        public string Failure(int index) => _results[index].Failure;
        /// <summary>Who blocked it, as <see cref="ShipReservationTable.LastBlockers"/>.</summary>
        public IReadOnlyList<Vector2Int> Blockers(int index) => _results[index].Blockers;

        public void ClearRequests()
        {
            _requests.Clear();
            _managedRequests.Clear();
            _results.Clear();
        }

        public void Dispose()
        {
            _routePieces.Dispose();
            _routeStarts.Dispose();
            _routes.Dispose();
            _profilePieces.Dispose();
            _reservations.Dispose();
            _requests.Dispose();
            _primitives.Dispose();
            _levels.Dispose();
            _enter.Dispose();
            _leave.Dispose();
        }

        private void Read(NativeArray<ShipPlanResult> results, NativeStream stream)
        {
            NativeStream.Reader reader = stream.AsReader();
            for (int i = 0; i < results.Length; i++)
            {
                ShipPlanResult result = results[i];
                ShipSpeedRequest request = _managedRequests[i];
                reader.BeginForEachIndex(i);
                ShipSpeedProfile profile = null;
                if (result.Found)
                {
                    profile = new ShipSpeedProfile(request.Route, request.StartDistance, result.StartSpeed);
                    for (int p = 0; p < result.PieceCount; p++)
                    {
                        float2 piece = reader.Read<float2>();
                        profile.Add(piece.x, piece.y);
                    }
                }
                var blockers = new Vector2Int[result.BlockerCount];
                for (int b = 0; b < blockers.Length; b++)
                {
                    int2 blocker = reader.Read<int2>();
                    blockers[b] = new Vector2Int(blocker.x, blocker.y);
                }
                reader.EndForEachIndex();
                string failure = result.Failure == ShipPlanResult.FAILURE_BUDGET ? ShipSpeedPlanner.FAILURE_BUDGET
                    : result.Failure == ShipPlanResult.FAILURE_EXHAUSTED ? ShipSpeedPlanner.FAILURE_EXHAUSTED
                    : null;
                _results.Add(new Result(profile, failure, result.SawTraffic, result.Expansions, blockers));
            }
        }

        private int RouteIndex(ShipRoute route)
        {
            if (_routeIndex.TryGetValue(route, out int index)) return index;
            int first = _routePieces.Length;
            for (int i = 0; i < route.Pieces.Count; i++)
            {
                _routePieces.Add(route.Pieces[i]);
                _routeStarts.Add(route.GetPieceStartDistance(i));
            }
            index = _routes.Length;
            _routes.Add(new ShipPlanRoute(first, route.Pieces.Count, route.Length));
            _routeIndex.Add(route, index);
            return index;
        }

        // The managed planner's primitive table, flattened.
        private void CopyPrimitives()
        {
            List<ShipSpeedPlanner.Primitive>[] table = ShipSpeedPlanner.CreatePrimitives();
            var primitives = new List<ShipPlanPrimitive>();
            var enter = new List<int>();
            var leave = new List<int>();
            _levels = new NativeArray<int2>(table.Length, Allocator.Persistent);
            for (int level = 0; level < table.Length; level++)
            {
                _levels[level] = new int2(primitives.Count, table[level].Count);
                foreach (ShipSpeedPlanner.Primitive primitive in table[level])
                {
                    primitives.Add(new ShipPlanPrimitive(primitive.ToLevel, primitive.Segments, primitive.Duration,
                        enter.Count));
                    enter.AddRange(primitive.Enter);
                    leave.AddRange(primitive.Leave);
                }
            }
            _primitives = new NativeArray<ShipPlanPrimitive>(primitives.ToArray(), Allocator.Persistent);
            _enter = new NativeArray<int>(enter.ToArray(), Allocator.Persistent);
            _leave = new NativeArray<int>(leave.ToArray(), Allocator.Persistent);
        }

        private readonly struct Result
        {
            public readonly ShipSpeedProfile Profile;
            public readonly string Failure;
            public readonly bool SawTraffic;
            public readonly int Expansions;
            public readonly Vector2Int[] Blockers;

            public Result(ShipSpeedProfile profile, string failure, bool sawTraffic, int expansions,
                Vector2Int[] blockers)
            {
                Profile = profile;
                Failure = failure;
                SawTraffic = sawTraffic;
                Expansions = expansions;
                Blockers = blockers;
            }
        }
    }
}
