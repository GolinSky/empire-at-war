using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Players;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Vision
{
    /// <summary>
    /// Runs every radar due this frame as one Burst batch over entity positions.
    /// Due radars are counted per fixed step (staggered so they never all scan together) but scanned once per frame in
    /// <see cref="Tick"/>, so a low frame rate does not rebuild the snapshot once per fixed step.
    /// Detected = hostile, not destroyed, has units, not cloaked, planar center within range; a station counts from
    /// its hull edge.
    /// </summary>
    public sealed class RadarScanService : IInitializable, IFixedTickable, ITickable, IOrderedDisposable
    {
        private const int INITIAL_CAPACITY = 256;
        private const int BITS_PER_WORD = 64;
        private const int TRANSFORM_BATCH_SIZE = 64;
        private const int DETECTION_BATCH_SIZE = 4;

        private readonly IEntityLocator _entityLocator;
        private readonly IPlayerRelations _relations;

        private readonly List<RadarRegistration> _radars = new List<RadarRegistration>();
        private readonly Dictionary<IRadarScanner, RadarRegistration> _registrations =
            new Dictionary<IRadarScanner, RadarRegistration>();
        private readonly List<RadarRegistration> _dueRadars = new List<RadarRegistration>();

        // Target indices are read while scan results are delivered, so entity changes wait for the next step.
        private readonly List<IEntity> _targets = new List<IEntity>();
        private readonly Dictionary<IEntity, int> _targetIndices = new Dictionary<IEntity, int>();
        // Applied in arrival order: a pooled unit can leave and rejoin between two radar steps.
        private readonly List<(IEntity Entity, bool IsAdded)> _pendingChanges = new List<(IEntity Entity, bool IsAdded)>();

        private readonly Dictionary<PlayerId, int> _ownerSlots = new Dictionary<PlayerId, int>();
        private readonly List<PlayerId> _slotOwners = new List<PlayerId>();
        private readonly List<IEntity> _detected = new List<IEntity>();
        // Stations among the targets, with their hulls at the same index (see DetectStationHulls).
        private readonly List<IEntity> _stations = new List<IEntity>();
        private readonly List<IStationHullFacade> _stationHulls = new List<IStationHullFacade>();

        private TransformAccessArray _targetTransforms;
        private NativeList<float> _targetPositionX;
        private NativeList<float> _targetPositionZ;
        private NativeList<RadarTarget> _targetStates;
        private NativeList<RadarQuery> _queries;
        private NativeList<byte> _hostility;
        private NativeList<ulong> _eligibleBits;
        private NativeList<ulong> _detectedBits;

        private int _registrationCount;

        public RadarScanService(IEntityLocator entityLocator, IPlayerRelations relations)
        {
            _entityLocator = entityLocator;
            _relations = relations;
        }

        public void Initialize()
        {
            _targetTransforms = new TransformAccessArray(INITIAL_CAPACITY);
            _targetPositionX = new NativeList<float>(INITIAL_CAPACITY, Allocator.Persistent);
            _targetPositionZ = new NativeList<float>(INITIAL_CAPACITY, Allocator.Persistent);
            _targetStates = new NativeList<RadarTarget>(INITIAL_CAPACITY, Allocator.Persistent);
            _queries = new NativeList<RadarQuery>(INITIAL_CAPACITY, Allocator.Persistent);
            _hostility = new NativeList<byte>(INITIAL_CAPACITY, Allocator.Persistent);
            _eligibleBits = new NativeList<ulong>(INITIAL_CAPACITY, Allocator.Persistent);
            _detectedBits = new NativeList<ulong>(INITIAL_CAPACITY, Allocator.Persistent);

            foreach (IEntity entity in _entityLocator.Entities) HandleEntityAdded(entity);
            _entityLocator.EntityAdded += HandleEntityAdded;
            _entityLocator.EntityRemoved += HandleEntityRemoved;
        }

        public void Dispose()
        {
            _entityLocator.EntityAdded -= HandleEntityAdded;
            _entityLocator.EntityRemoved -= HandleEntityRemoved;
            if (_targetTransforms.isCreated) _targetTransforms.Dispose();
            if (_targetPositionX.IsCreated) _targetPositionX.Dispose();
            if (_targetPositionZ.IsCreated) _targetPositionZ.Dispose();
            if (_targetStates.IsCreated) _targetStates.Dispose();
            if (_queries.IsCreated) _queries.Dispose();
            if (_hostility.IsCreated) _hostility.Dispose();
            if (_eligibleBits.IsCreated) _eligibleBits.Dispose();
            if (_detectedBits.IsCreated) _detectedBits.Dispose();
        }

        public void Register(IRadarScanner scanner)
        {
            // Matches the old strict "time > start + delay" timer at the fixed step rate.
            int intervalSteps = Mathf.FloorToInt(scanner.Delay / Time.fixedDeltaTime) + 1;
            RadarRegistration registration = new RadarRegistration(
                scanner, intervalSteps, 1 + _registrationCount++ % intervalSteps);
            _registrations.Add(scanner, registration);
            _radars.Add(registration);
        }

        public void Unregister(IRadarScanner scanner)
        {
            RadarRegistration registration = _registrations[scanner];
            _registrations.Remove(scanner);
            registration.IsRegistered = false;
            int index = _radars.IndexOf(registration);
            int last = _radars.Count - 1;
            _radars[index] = _radars[last];
            _radars.RemoveAt(last);
        }

        public void FixedTick() => CollectDueRadars();

        public void Tick()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.RadarScan.Auto())
            {
#endif
            ApplyPendingTargets();
            if (_dueRadars.Count > 0)
            {
                ScanDueRadars();
                _dueRadars.Clear();
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
        }

        private void ScanDueRadars()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.RadarSnapshot.Auto())
#endif
            {
                PrepareScan();
            }

            JobHandle handle = default;
            int wordsPerQuery;
            try
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (BattleProfilerMarkers.RadarJob.Auto())
#endif
                {
                    handle = new RadarPositionJob
                    {
                        PositionX = _targetPositionX.AsArray(),
                        PositionZ = _targetPositionZ.AsArray()
                    }.ScheduleReadOnly(_targetTransforms, TRANSFORM_BATCH_SIZE);
                    JobHandle.ScheduleBatchedJobs();
                }

                // Live entity/scanner reads are finished. Only independent snapshot buffers
                // are touched while workers own the position arrays.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (BattleProfilerMarkers.RadarSnapshot.Auto())
#endif
                {
                    wordsPerQuery = PrepareResults();
                }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (BattleProfilerMarkers.RadarJob.Auto())
#endif
                {
                    handle = ScheduleDetection(wordsPerQuery, handle);
                }
            }
            finally
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (BattleProfilerMarkers.RadarJob.Auto())
#endif
                {
                    handle.Complete();
                }
            }

            DetectStationHulls(wordsPerQuery);
            DeliverResults(wordsPerQuery);
        }

        private void PrepareScan()
        {
            int targetCount = _targets.Count;
            _targetStates.ResizeUninitialized(targetCount);
            _targetPositionX.ResizeUninitialized(targetCount);
            _targetPositionZ.ResizeUninitialized(targetCount);
            for (int i = 0; i < targetCount; i++)
            {
                IEntity target = _targets[i];
                _targetStates[i] = new RadarTarget(GetOwnerSlot(target.Owner), target.IsDetectable());
            }

            _queries.Clear();
            for (int i = 0; i < _dueRadars.Count; i++)
            {
                IRadarScanner scanner = _dueRadars[i].Scanner;
                Vector3 center = scanner.ScanCenter;
                float range = scanner.Range;
                _queries.Add(new RadarQuery(new float2(center.x, center.z), range * range,
                    GetOwnerSlot(scanner.Owner)));
            }

            BuildHostility(_slotOwners.Count);
        }

        private int PrepareResults()
        {
            int wordsPerQuery = (_targets.Count + BITS_PER_WORD - 1) / BITS_PER_WORD;
            _eligibleBits.ResizeUninitialized(_slotOwners.Count * wordsPerQuery);
            BuildEligibility(_targetStates.AsArray(), _hostility.AsArray(), _slotOwners.Count,
                wordsPerQuery, _eligibleBits.AsArray());
            _detectedBits.ResizeUninitialized(_dueRadars.Count * wordsPerQuery);
            return wordsPerQuery;
        }

        private JobHandle ScheduleDetection(int wordsPerQuery, JobHandle positions)
        {
            return new RadarDetectionJob
            {
                Queries = _queries.AsArray(),
                PositionX = _targetPositionX.AsArray(),
                PositionZ = _targetPositionZ.AsArray(),
                EligibleBits = _eligibleBits.AsArray(),
                DetectedBits = _detectedBits.AsArray(),
                WordsPerQuery = wordsPerQuery
            }.Schedule(_dueRadars.Count, DETECTION_BATCH_SIZE, positions);
        }


        // The Burst pass tests target centers. A station is hundreds of units wide, so a radar also detects it when
        // its hull edge is in range. Stations are few: this pass costs (stations × due radars) on the main thread and
        // leaves the job's data layout alone.
        private void DetectStationHulls(int wordsPerQuery)
        {
            for (int station = 0; station < _stations.Count; station++)
            {
                int target = _targetIndices[_stations[station]];
                int word = target / BITS_PER_WORD;
                ulong bit = 1ul << (target % BITS_PER_WORD);
                float x = _targetPositionX[target];
                float z = _targetPositionZ[target];
                // Read on the first radar that may detect the station: a destroyed one is eligible for none.
                float hullRadius = -1f;
                for (int query = 0; query < _queries.Length; query++)
                {
                    RadarQuery radar = _queries[query];
                    int result = query * wordsPerQuery + word;
                    if ((_eligibleBits[radar.OwnerSlot * wordsPerQuery + word] & bit) == 0 ||
                        (_detectedBits[result] & bit) != 0)
                    {
                        continue;
                    }

                    if (hullRadius < 0f)
                    {
                        hullRadius = _stationHulls[station].GetHullRadius(new Vector3(x, 0f, z));
                    }

                    float gap = math.distance(new float2(x, z), radar.Center) - hullRadius;
                    if (gap <= 0f || gap * gap <= radar.RangeSquared)
                    {
                        _detectedBits[result] = _detectedBits[result] | bit;
                    }
                }
            }
        }

        private void DeliverResults(int wordsPerQuery)
        {
            for (int query = 0; query < _dueRadars.Count; query++)
            {
                RadarRegistration registration = _dueRadars[query];
                registration.IsQueued = false;
                // A delivered scan can release another radar (unit death); skip it this step.
                if (!registration.IsRegistered)
                {
                    continue;
                }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (BattleProfilerMarkers.RadarApply.Auto())
#endif
                {
                    DeliverResult(registration.Scanner, query * wordsPerQuery, wordsPerQuery);
                }
            }
        }

        private void DeliverResult(IRadarScanner scanner, int offset, int wordsPerQuery)
        {
            _detected.Clear();
            for (int word = 0; word < wordsPerQuery; word++)
            {
                ulong bits = _detectedBits[offset + word];
                while (bits != 0)
                {
                    _detected.Add(_targets[word * BITS_PER_WORD + math.tzcnt(bits)]);
                    bits &= bits - 1;
                }
            }

            scanner.ApplyScan(_detected);
        }

        private void CollectDueRadars()
        {
            for (int i = 0; i < _radars.Count; i++)
            {
                RadarRegistration registration = _radars[i];
                if (--registration.StepsUntilScan > 0)
                {
                    continue;
                }

                registration.StepsUntilScan = registration.IntervalSteps;
                if (!registration.IsQueued)
                {
                    registration.IsQueued = true;
                    _dueRadars.Add(registration);
                }
            }
        }

        private void HandleEntityAdded(IEntity entity) => _pendingChanges.Add((entity, true));

        private void HandleEntityRemoved(IEntity entity) => _pendingChanges.Add((entity, false));

        private void ApplyPendingTargets()
        {
            for (int i = 0; i < _pendingChanges.Count; i++)
            {
                (IEntity entity, bool isAdded) = _pendingChanges[i];
                if (isAdded) AddTarget(entity);
                else RemoveTarget(entity);
            }

            _pendingChanges.Clear();
        }

        private void AddTarget(IEntity entity)
        {
            _targetIndices.Add(entity, _targets.Count);
            _targets.Add(entity);
            _targetTransforms.Add(entity.GetFacade<IEntityTransformFacade>().Transform);
            if (entity.TryGetFacade(out IStationHullFacade hull))
            {
                _stations.Add(entity);
                _stationHulls.Add(hull);
            }
        }

        private void RemoveTarget(IEntity entity)
        {
            int index = _targetIndices[entity];
            _targetIndices.Remove(entity);
            int last = _targets.Count - 1;
            IEntity moved = _targets[last];
            _targets[index] = moved;
            _targets.RemoveAt(last);
            _targetTransforms.RemoveAtSwapBack(index);
            if (index != last)
            {
                _targetIndices[moved] = index;
            }

            int station = _stations.IndexOf(entity);
            if (station >= 0)
            {
                _stations.RemoveAt(station);
                _stationHulls.RemoveAt(station);
            }
        }

        internal static void BuildEligibility(NativeArray<RadarTarget> targets, NativeArray<byte> hostility,
            int slotCount, int wordsPerOwner, NativeArray<ulong> eligibleBits)
        {
            for (int owner = 0; owner < slotCount; owner++)
            {
                int hostilityRow = owner * slotCount;
                for (int word = 0; word < wordsPerOwner; word++)
                {
                    ulong bits = 0;
                    int first = word * BITS_PER_WORD;
                    int last = Math.Min(first + BITS_PER_WORD, targets.Length);
                    for (int i = first; i < last; i++)
                    {
                        RadarTarget target = targets[i];
                        if (target.IsDetectable && hostility[hostilityRow + target.OwnerSlot] != 0)
                            bits |= 1ul << (i - first);
                    }
                    eligibleBits[owner * wordsPerOwner + word] = bits;
                }
            }
        }

        private void BuildHostility(int slotCount)
        {
            _hostility.ResizeUninitialized(slotCount * slotCount);
            for (int row = 0; row < slotCount; row++)
            {
                for (int column = 0; column < slotCount; column++)
                {
                    _hostility[row * slotCount + column] =
                        (byte)(_relations.IsHostile(_slotOwners[row], _slotOwners[column]) ? 1 : 0);
                }
            }
        }

        private int GetOwnerSlot(PlayerId owner)
        {
            if (_ownerSlots.TryGetValue(owner, out int slot))
            {
                return slot;
            }

            slot = _slotOwners.Count;
            _ownerSlots.Add(owner, slot);
            _slotOwners.Add(owner);
            return slot;
        }

    }
}
