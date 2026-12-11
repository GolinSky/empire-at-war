using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// O4: one speed plan per request of a band (<see cref="ShipSpeedPlanBatch"/>), all against the same reservations.
    /// Request i writes result i and stream index i only, so the output does not depend on worker scheduling. Strict float
    /// mode keeps the managed operation order; high precision keeps sin/cos within 1 ulp of <c>Mathf</c>. Compiled
    /// synchronously in the Editor so the first plans (and the equality test) run the Burst code, not the managed copy.
    /// </summary>
    [BurstCompile(FloatPrecision.High, FloatMode.Strict, CompileSynchronously = true)]
    internal struct ShipSpeedPlanJob : IJobParallelFor
    {
        // Scratch sizes per worker; the lists grow when a plan needs more.
        private const int NODE_CAPACITY = 1024;
        private const int SEGMENT_CAPACITY = 64;

        [ReadOnly] public NativeArray<ShipRoutePiece> RoutePieces;
        [ReadOnly] public NativeArray<float> RouteStarts;
        [ReadOnly] public NativeArray<ShipPlanRoute> Routes;
        [ReadOnly] public NativeArray<ShipSpeedProfilePiece> ProfilePieces;
        [ReadOnly] public NativeArray<ShipPlanReservation> Reservations;
        [ReadOnly] public NativeArray<ShipPlanPrimitive> Primitives;
        [ReadOnly] public NativeArray<int2> PrimitiveLevels;
        [ReadOnly] public NativeArray<int> Enter;
        [ReadOnly] public NativeArray<int> Leave;
        [ReadOnly] public NativeArray<ShipPlanRequest> Requests;
        [WriteOnly] public NativeArray<ShipPlanResult> Results;
        public NativeStream.Writer Output;

        public void Execute(int index)
        {
            var kernel = new ShipSpeedPlanKernel
            {
                RoutePieces = RoutePieces, RouteStarts = RouteStarts, Routes = Routes, ProfilePieces = ProfilePieces,
                Reservations = Reservations, Primitives = Primitives, PrimitiveLevels = PrimitiveLevels, Enter = Enter,
                Leave = Leave,
                Segments = new NativeList<ShipPlanBox>(SEGMENT_CAPACITY, Allocator.Temp),
                Raw = new NativeList<int3>(SEGMENT_CAPACITY, Allocator.Temp),
                Intervals = new NativeList<int2>(SEGMENT_CAPACITY, Allocator.Temp),
                Lists = new NativeList<int2>(SEGMENT_CAPACITY, Allocator.Temp),
                Nodes = new NativeList<ShipSpeedPlanKernel.Node>(NODE_CAPACITY, Allocator.Temp),
                Open = new NativeList<int>(NODE_CAPACITY, Allocator.Temp),
                Closed = new NativeHashMap<long, int>(NODE_CAPACITY, Allocator.Temp),
                Current = new NativeList<int2>(SEGMENT_CAPACITY, Allocator.Temp),
                Next = new NativeList<int2>(SEGMENT_CAPACITY, Allocator.Temp),
                PathIds = new NativeList<int>(SEGMENT_CAPACITY, Allocator.Temp),
                PathDepartures = new NativeList<int>(SEGMENT_CAPACITY, Allocator.Temp),
                Pieces = new NativeList<float2>(SEGMENT_CAPACITY, Allocator.Temp),
                Blockers = new NativeList<int2>(SEGMENT_CAPACITY, Allocator.Temp)
            };
            bool found = kernel.Plan(Requests[index], out float startSpeed);
            int pieces = found ? kernel.Pieces.Length : 0;
            Output.BeginForEachIndex(index);
            for (int i = 0; i < pieces; i++) Output.Write(kernel.Pieces[i]);
            for (int i = 0; i < kernel.Blockers.Length; i++) Output.Write(kernel.Blockers[i]);
            Output.EndForEachIndex();
            Results[index] = new ShipPlanResult(found, kernel.Failure, kernel.SawTraffic, kernel.Expansions, startSpeed,
                pieces, kernel.Blockers.Length);
            kernel.Segments.Dispose();
            kernel.Raw.Dispose();
            kernel.Intervals.Dispose();
            kernel.Lists.Dispose();
            kernel.Nodes.Dispose();
            kernel.Open.Dispose();
            kernel.Closed.Dispose();
            kernel.Current.Dispose();
            kernel.Next.Dispose();
            kernel.PathIds.Dispose();
            kernel.PathDepartures.Dispose();
            kernel.Pieces.Dispose();
            kernel.Blockers.Dispose();
        }
    }
}
