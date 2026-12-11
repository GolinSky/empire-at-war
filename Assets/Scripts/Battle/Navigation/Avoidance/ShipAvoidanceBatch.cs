using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One reusable avoidance snapshot, its grid and its asynchronous solve.</summary>
    internal sealed class ShipAvoidanceBatch : IDisposable
    {
        private static readonly ProfilerMarker _indexMarker = new ProfilerMarker("Battle.Avoidance.Index");
        private NativeArray<ShipAvoidanceInput> _inputs;
        private NativeArray<ShipAvoidanceResult> _results;
        private NativeArray<int> _occupants;
        private NativeParallelHashMap<int2, int2> _ranges;
        private NativeParallelHashMap<int2, int> _writeOffsets;
        private NativeList<ShipAvoidanceObstacle> _obstacles;
        private JobHandle _handle;

        public NativeArray<ShipAvoidanceInput> Inputs => _inputs;
        public NativeArray<ShipAvoidanceResult> Results => _results;
        public NativeList<ShipAvoidanceObstacle> Obstacles => _obstacles;
        public bool IsScheduled { get; private set; }
        public int Count { get; private set; }

        public void EnsureCapacity(int count)
        {
            if (!_obstacles.IsCreated) _obstacles = new NativeList<ShipAvoidanceObstacle>(16, Allocator.Persistent);
            if (_inputs.IsCreated && _inputs.Length >= count) return;
            Complete();
            ReleaseShipBuffers();
            int capacity = math.ceilpow2(math.max(16, count));
            _inputs = new NativeArray<ShipAvoidanceInput>(capacity, Allocator.Persistent);
            _results = new NativeArray<ShipAvoidanceResult>(capacity, Allocator.Persistent);
            _occupants = new NativeArray<int>(capacity, Allocator.Persistent);
            _ranges = new NativeParallelHashMap<int2, int2>(capacity, Allocator.Persistent);
            _writeOffsets = new NativeParallelHashMap<int2, int>(capacity, Allocator.Persistent);
        }

        public void Schedule(int count, float maxRadius, float maxSpeed, float latency)
        {
            if (IsScheduled) throw new InvalidOperationException("Consume the avoidance batch before rescheduling it.");
            Count = count;
            if (count == 0) return;
            float cellSize = math.max(1f, maxRadius * 2f);
            using (_indexMarker.Auto())
            {
                _ranges.Clear();
                _writeOffsets.Clear();
                for (int i = 0; i < count; i++)
                {
                    int2 cell = (int2)math.floor(_inputs[i].Position / cellSize);
                    _ranges.TryGetValue(cell, out int2 range);
                    _ranges[cell] = new int2(0, range.y + 1);
                }
                int start = 0;
                for (int i = 0; i < count; i++)
                {
                    int2 cell = (int2)math.floor(_inputs[i].Position / cellSize);
                    if (_writeOffsets.ContainsKey(cell)) continue;
                    int length = _ranges[cell].y;
                    _ranges[cell] = new int2(start, length);
                    _writeOffsets.Add(cell, start);
                    start += length;
                }
                for (int i = 0; i < count; i++)
                {
                    int2 cell = (int2)math.floor(_inputs[i].Position / cellSize);
                    int offset = _writeOffsets[cell];
                    _occupants[offset] = i;
                    _writeOffsets[cell] = offset + 1;
                }
            }
            _handle = new ShipAvoidanceJob
            {
                Inputs = _inputs, Results = _results, Ranges = _ranges, Occupants = _occupants,
                Obstacles = _obstacles.AsArray(), CellSize = cellSize, MaxRadius = maxRadius, MaxSpeed = maxSpeed,
                Latency = latency
            }.Schedule(count, 16);
            JobHandle.ScheduleBatchedJobs();
            IsScheduled = true;
        }

        public bool TryComplete()
        {
            if (!IsScheduled || !_handle.IsCompleted) return false;
            Complete();
            return true;
        }

        public void Dispose()
        {
            Complete();
            ReleaseShipBuffers();
            if (_obstacles.IsCreated) _obstacles.Dispose();
        }

        private void Complete()
        {
            if (!IsScheduled) return;
            _handle.Complete();
            IsScheduled = false;
        }

        private void ReleaseShipBuffers()
        {
            if (!_inputs.IsCreated) return;
            _inputs.Dispose();
            _results.Dispose();
            _occupants.Dispose();
            _ranges.Dispose();
            _writeOffsets.Dispose();
        }
    }
}
