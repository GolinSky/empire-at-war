using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// One <see cref="WeaponComponent"/>'s target candidates in priority order, the per-group eligibility the
    /// selection batch reads, and the version that makes stale selections fall back at commit.
    /// </summary>
    internal sealed class WeaponCandidateTable
    {
        // Candidates in priority order: a hardpoint slot in the coordinator's target table and an index into
        // _candidateGroups. A group's candidates are contiguous; groups without candidates are not listed.
        private readonly List<TargetGroup> _candidateGroups = new List<TargetGroup>();
        private int[] _candidateSlots = new int[16];
        private int[] _candidateGroupIndices = new int[16];
        private int _candidateCount;
        private byte[] _groupEligibility = new byte[8];
        // Groups whose target still had live hardpoints at the last rebuild. Destroyed hardpoints drop out
        // lazily, so a group turning into a wreck needs one more rebuild to aim at its dead hardpoints.
        private readonly HashSet<TargetGroup> _liveGroupsAtRebuild = new HashSet<TargetGroup>();
        // Scratch for re-sorting listed groups by distance.
        private readonly List<TargetGroup> _sortedGroups = new List<TargetGroup>();
        private readonly List<float> _groupDistances = new List<float>();
        private int[] _groupStarts = new int[8];
        private int[] _groupCounts = new int[8];
        private int[] _sortSlots = new int[16];
        private int[] _sortGroupIndices = new int[16];
        private int _targetVersion;
        // Target changes only mark candidates stale; the next reader rebuilds once for all of them.
        private bool _candidatesDirty;

        internal int Version => _targetVersion;
        internal int Count => _candidateCount;
        internal List<TargetGroup> Groups => _candidateGroups;
        // Sorting swaps these arrays with their scratch twins: read them again on every call, never cache them.
        internal int[] Slots => _candidateSlots;
        internal int[] GroupIndices => _candidateGroupIndices;
        internal byte[] Eligibility => _groupEligibility;
        internal bool IsDirty => _candidatesDirty;

        // The first candidate group is the main target's own block, added ahead of the listed groups.
        internal bool HasMainBlock { get; set; }

        internal void Bump() => _targetVersion++;

        internal void MarkDirty() => _candidatesDirty = true;

        internal void ClearDirty() => _candidatesDirty = false;

        internal bool WasLiveAtRebuild(TargetGroup group) => _liveGroupsAtRebuild.Contains(group);

        internal void ClearLiveGroups() => _liveGroupsAtRebuild.Clear();

        internal bool Prepend(TargetGroup group, TargetSelectionCapture targets)
        {
            int first = _candidateCount;
            int groupCount = _candidateGroups.Count;
            Add(group, targets);
            if (_candidateGroups.Count == groupCount) return false;

            for (int i = 0; i < first; i++) _candidateGroupIndices[i]++;
            for (int i = first; i < _candidateCount; i++) _candidateGroupIndices[i] = 0;
            _candidateGroups.RemoveAt(groupCount);
            _candidateGroups.Insert(0, group);
            MoveBlockToStart(_candidateSlots, 0, first, _candidateCount);
            MoveBlockToStart(_candidateGroupIndices, 0, first, _candidateCount);
            return true;
        }

        internal void RemoveFirst(TargetSelectionCapture targets)
        {
            int blockEnd = 0;
            while (blockEnd < _candidateCount && _candidateGroupIndices[blockEnd] == 0)
            {
                targets.Release(_candidateSlots[blockEnd]);
                blockEnd++;
            }

            int remaining = _candidateCount - blockEnd;
            Array.Copy(_candidateSlots, blockEnd, _candidateSlots, 0, remaining);
            Array.Copy(_candidateGroupIndices, blockEnd, _candidateGroupIndices, 0, remaining);
            for (int i = 0; i < remaining; i++) _candidateGroupIndices[i]--;
            _candidateCount = remaining;
            _candidateGroups.RemoveAt(0);
        }

        /// <summary>
        /// A new contact joins the candidates without rebuilding the others. It ranks right after the main target,
        /// where a rebuild would place the newest group.
        /// </summary>
        internal void InsertAfterMain(TargetGroup group, TargetSelectionCapture targets)
        {
            int insertGroup = HasMainBlock ? 1 : 0;
            int insertAt = 0;
            while (insertAt < _candidateCount && _candidateGroupIndices[insertAt] < insertGroup) insertAt++;
            int first = _candidateCount;
            Add(group, targets);
            if (_candidateCount == first) return;

            for (int i = 0; i < first; i++)
                if (_candidateGroupIndices[i] >= insertGroup) _candidateGroupIndices[i]++;
            for (int i = first; i < _candidateCount; i++) _candidateGroupIndices[i] = insertGroup;
            _candidateGroups.RemoveAt(_candidateGroups.Count - 1);
            _candidateGroups.Insert(insertGroup, group);
            MoveBlockToStart(_candidateSlots, insertAt, first, _candidateCount);
            MoveBlockToStart(_candidateGroupIndices, insertAt, first, _candidateCount);
        }

        /// <summary>
        /// Orders the listed groups nearest first behind the main target's block, so a ship without orders fires at
        /// its closest enemy. Candidates keep their slots; only their order changes, so no target is re-acquired.
        /// </summary>
        internal void SortByDistance(Transform view)
        {
            if (_candidatesDirty) return;
            int firstListed = HasMainBlock ? 1 : 0;
            int groupCount = _candidateGroups.Count;
            if (groupCount - firstListed < 2) return;

            Vector3 origin = view.position;
            _sortedGroups.Clear();
            _groupDistances.Clear();
            bool sorted = true;
            for (int g = firstListed; g < groupCount; g++)
            {
                TargetGroup group = _candidateGroups[g];
                // Destroyed groups wait for a lazy rebuild and their transforms may already be gone: sort them last.
                float distance = float.PositiveInfinity;
                if (!group.IsDestroyed)
                {
                    Vector3 offset = group.TargetEntity.GetFacade<IEntityTransformFacade>().Transform.position - origin;
                    // Planar, like weapon range: ships on different height tiers sort by map distance.
                    distance = offset.x * offset.x + offset.z * offset.z;
                }
                // Insertion sort: groups are few and usually still in order from the last sort.
                int at = _groupDistances.Count;
                while (at > 0 && _groupDistances[at - 1] > distance) at--;
                if (at != _groupDistances.Count) sorted = false;
                _groupDistances.Insert(at, distance);
                _sortedGroups.Insert(at, group);
            }

            if (sorted) return;

            if (_groupStarts.Length < groupCount)
            {
                Array.Resize(ref _groupStarts, groupCount * 2);
                Array.Resize(ref _groupCounts, groupCount * 2);
            }
            Array.Clear(_groupCounts, 0, groupCount);
            for (int i = _candidateCount - 1; i >= 0; i--)
            {
                _groupStarts[_candidateGroupIndices[i]] = i;
                _groupCounts[_candidateGroupIndices[i]]++;
            }

            if (_sortSlots.Length < _candidateCount)
            {
                Array.Resize(ref _sortSlots, _candidateSlots.Length);
                Array.Resize(ref _sortGroupIndices, _candidateSlots.Length);
            }

            int write = firstListed == 1 ? _groupCounts[0] : 0;
            Array.Copy(_candidateSlots, _sortSlots, write);
            Array.Copy(_candidateGroupIndices, _sortGroupIndices, write);
            for (int s = 0; s < _sortedGroups.Count; s++)
            {
                int oldIndex = _candidateGroups.IndexOf(_sortedGroups[s], firstListed);
                int newIndex = firstListed + s;
                Array.Copy(_candidateSlots, _groupStarts[oldIndex], _sortSlots, write, _groupCounts[oldIndex]);
                for (int i = 0; i < _groupCounts[oldIndex]; i++) _sortGroupIndices[write + i] = newIndex;
                write += _groupCounts[oldIndex];
            }

            (_candidateSlots, _sortSlots) = (_sortSlots, _candidateSlots);
            (_candidateGroupIndices, _sortGroupIndices) = (_sortGroupIndices, _candidateGroupIndices);
            for (int s = 0; s < _sortedGroups.Count; s++) _candidateGroups[firstListed + s] = _sortedGroups[s];
            // Selections captured against the old order fall back at commit.
            _targetVersion++;
        }

        internal void Add(TargetGroup group, TargetSelectionCapture targets)
        {
            group.RefreshStaleUnits();
            if (group.TargetHealth.HasLiveHardPoints) _liveGroupsAtRebuild.Add(group);
            int groupIndex = _candidateGroups.Count;
            int firstCandidate = _candidateCount;
            List<IHardPointTarget> units = group.Units;
            for (int i = 0; i < units.Count; i++)
            {
                IHardPointTarget unit = units[i];
                if (!group.CanTarget(unit)) continue;
                if (_candidateCount == _candidateSlots.Length)
                {
                    Array.Resize(ref _candidateSlots, _candidateCount * 2);
                    Array.Resize(ref _candidateGroupIndices, _candidateCount * 2);
                }
                _candidateSlots[_candidateCount] = targets.Acquire(unit, group.TargetHealth);
                _candidateGroupIndices[_candidateCount] = groupIndex;
                _candidateCount++;
            }

            if (_candidateCount == firstCandidate) return;
            _candidateGroups.Add(group);
            if (_groupEligibility.Length < _candidateGroups.Count)
                Array.Resize(ref _groupEligibility, _groupEligibility.Length * 2);
        }

        internal void ReleaseAll(TargetSelectionCapture targets)
        {
            for (int i = 0; i < _candidateCount; i++) targets.Release(_candidateSlots[i]);
            _candidateCount = 0;
            _candidateGroups.Clear();
            HasMainBlock = false;
        }

        // Moves values[middle..end) in front of values[start..middle).
        private static void MoveBlockToStart(int[] values, int start, int middle, int end)
        {
            Array.Reverse(values, start, middle - start);
            Array.Reverse(values, middle, end - middle);
            Array.Reverse(values, start, end - start);
        }
    }
}
