using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    public sealed class ShipDestinationRegistry
    {
        private const int MAX_SPATIAL_QUERY_VISITS = 256;
        private const int MAX_SPATIAL_QUERY_CELLS = 64;
        // World units added to every side of the asking hull for a stop: room for small turns toward the target. Not for
        // a full turn: the circle a long hull sweeps is what refused free stops beside it.
        private const float STOP_HULL_MARGIN = 10f;
        private readonly Dictionary<int, Entry> _entries =
            new Dictionary<int, Entry>();
        private readonly Dictionary<(int X, int Z), int> _spatialCells = new Dictionary<(int, int), int>();
        private readonly List<List<SpatialPoint>> _spatialBuckets = new List<List<SpatialPoint>>();
        private int _spatialBucketCount;
        private bool _spatialQueries;
        private bool _spatialDirty;
        private float _maximumRadius;
        private float _spatialCellSize;

        public int SpatialQuerySaturations { get; private set; }

        private int _nextRegistrationId;
        private int _version;

        // Unlike Version, this never scans live positions. Changes conservatively wake failed spacing work.
        public int ReservationVersion { get; private set; }

        public int Version
        {
            get
            {
                foreach (Entry entry in _entries.Values)
                {
                    FormationPoint current = entry.CurrentPosition();
                    if (PositionsEqual(current, entry.LastPosition)) continue;
                    entry.LastPosition = current;
                    _version++;
                }
                return _version;
            }
        }

        /// <summary><paramref name="currentHullSpan"/>: where the hull is now (live height); <paramref name="baseHullSpan"/>:
        /// the hull at base height, where its slots are. A ship with a hull box also gives its half extents and
        /// <paramref name="currentHeading"/> (unit, x and z; null while not known); without them its navigation circle
        /// counts.</summary>
        public int Register(
            Func<FormationPoint> currentPosition,
            float navigationRadius,
            Func<ShipHullSpan> currentHullSpan,
            ShipHullSpan baseHullSpan,
            FormationPoint initialFinalPosition,
            float hullHalfLength = 0f,
            float hullHalfWidth = 0f,
            Func<Vector2?> currentHeading = null)
        {

            // Spawn points are validated by the spawner's hull check; navigation radii may overlap.
            ValidateRadius(navigationRadius);
            int registrationId = _nextRegistrationId++;
            _entries.Add(registrationId, new Entry(
                currentPosition: currentPosition,
                navigationRadius: navigationRadius,
                currentHullSpan: currentHullSpan,
                baseHullSpan: baseHullSpan,
                activeFinalPosition: initialFinalPosition,
                hullHalfLength: hullHalfLength,
                hullHalfWidth: hullHalfWidth,
                currentHeading: currentHeading));
            _spatialDirty = true;
            _version++;
            ReservationVersion++;
            return registrationId;
        }

        public void Unregister(int registrationId)
        {
            GetEntry(registrationId);
            _entries.Remove(registrationId);
            _spatialDirty = true;
            _version++;
            ReservationVersion++;
        }

        public bool HasClearance(
            FormationPoint position,
            float navigationRadius)
        {
            return IsPositionClear(position, navigationRadius, ShipHullSpan.Unbounded, null, countLeavingHulls: true);
        }

        /// <summary>Clearance for ship <paramref name="registrationId"/>'s own slot. A ship with a slot elsewhere is leaving:
        /// only its slot blocks, not where it is now. Two capitals ordered onto each other's start each stopped two radii
        /// short of the order (plan Ship_Speed_Planning_SIPP; speed planning times the pass).</summary>
        public bool HasClearance(
            int registrationId,
            FormationPoint position,
            float navigationRadius)
        {
            Entry entry = GetEntry(registrationId);
            // A slot is where the ship will park: at base height.
            return IsPositionClear(position, navigationRadius, entry.BaseHullSpan, registrationId,
                countLeavingHulls: false);
        }

        /// <summary>Clearance for a ship that wants to stop where it flies, on hull boxes: its own at its current heading
        /// plus a margin, a slot's at the heading its ship arrives with (the circle around the hull while that is not
        /// known). <paramref name="navigationRadius"/> counts only for a ship without a hull box. Navigation circles
        /// passed wide hulls that overlapped and refused free spots beside long thin ones. Standing hulls and reserved
        /// slots always block. A hull still flying blocks only when it registered first: of two ships flying side by side
        /// the first stops and the second flies on. With both blocking each other the pair flew on together to the end of
        /// its leg (battle 2026-12-11: 26 of 39 Attack-Move waits had a flying blocker).</summary>
        public bool HasStopClearance(
            int registrationId,
            FormationPoint position,
            float navigationRadius)
        {
            ValidateRadius(navigationRadius);
            // It stops where it flies and then settles to base height: both heights count.
            Entry asking = GetEntry(registrationId);
            ShipHullSpan hullSpan = asking.BaseHullSpan.Union(asking.CurrentHullSpan());
            StopFootprint own = asking.HasHull
                ? StopFootprint.Hull(position, asking.CurrentHeading(), asking.HullHalfLength + STOP_HULL_MARGIN,
                    asking.HullHalfWidth + STOP_HULL_MARGIN)
                : StopFootprint.Circle(position, navigationRadius);
            foreach (KeyValuePair<int, Entry> pair in _entries)
            {
                Entry entry = pair.Value;
                if (pair.Key == registrationId) continue;
                FormationPoint current = entry.CurrentPosition();
                bool isOnSlot = entry.ActiveFinalPosition.HasValue &&
                    PositionsEqual(entry.ActiveFinalPosition.Value, current);
                bool fliesOn = pair.Key > registrationId && !isOnSlot;
                if (!fliesOn && entry.CurrentHullSpan().Overlaps(hullSpan) &&
                    own.Reaches(current, entry.StopRadius) && own.Overlaps(entry.CurrentFootprint(current)))
                    return false;
                if (!entry.BaseHullSpan.Overlaps(hullSpan)) continue;
                // A ship standing on its slot may have turned since it arrived: its heading now counts.
                if (entry.ActiveFinalPosition.HasValue &&
                    own.Reaches(entry.ActiveFinalPosition.Value, entry.StopRadius) &&
                    own.Overlaps(isOnSlot
                        ? entry.CurrentFootprint(current)
                        : entry.SlotFootprint(entry.ActiveFinalPosition.Value, entry.ArrivalHeading)))
                    return false;
                // A pending slot is planned again before the ship flies there: its heading is not known yet.
                if (entry.PendingFinalPosition.HasValue &&
                    own.Reaches(entry.PendingFinalPosition.Value, entry.StopRadius) &&
                    own.Overlaps(entry.SlotFootprint(entry.PendingFinalPosition.Value, null)))
                    return false;
            }

            return true;
        }

        public void CommitActiveFinalPosition(
            int registrationId,
            FormationPoint position,
            bool requireClearance = true,
            Vector2? arrivalHeading = null)
        {
            Entry entry = GetEntry(registrationId);
            if (requireClearance && !HasClearance(registrationId, position, entry.NavigationRadius))
            {
                throw new InvalidOperationException(
                    "The ship's final position is already occupied.");
            }

            if (!entry.ActiveFinalPosition.HasValue || !PositionsEqual(entry.ActiveFinalPosition.Value, position) ||
                entry.PendingFinalPosition.HasValue)
            {
                _version++;
                ReservationVersion++;
            }
            entry.ActiveFinalPosition = position;
            entry.ArrivalHeading = arrivalHeading;
            entry.PendingFinalPosition = null;
            entry.HasQueuedOrder = false;
            _spatialDirty = true;
        }

        public void ReservePendingFinalPosition(
            int registrationId,
            FormationPoint position,
            bool requireClearance = true)
        {
            Entry entry = GetEntry(registrationId);
            if (requireClearance && !HasClearance(registrationId, position, entry.NavigationRadius))
            {
                throw new InvalidOperationException(
                    "The ship's deferred final position is already occupied.");
            }

            if (!entry.PendingFinalPosition.HasValue || !PositionsEqual(entry.PendingFinalPosition.Value, position))
            {
                _version++;
                ReservationVersion++;
            }
            entry.PendingFinalPosition = position;
            entry.HasQueuedOrder = false;
            _spatialDirty = true;
        }

        public void CancelPendingFinalPosition(int registrationId)
        {
            Entry entry = GetEntry(registrationId);
            if (entry.PendingFinalPosition.HasValue)
            {
                _version++;
                ReservationVersion++;
            }
            entry.PendingFinalPosition = null;
            _spatialDirty = true;
        }

        /// <summary>A new order for the ship waits to be planned: until it commits, defers or stops, the spot it stands
        /// on blocks no other ship's slot. Ships ordered on one frame are planned in turn; the first saw the others as
        /// standing and stopped short of their spots.</summary>
        public void NoteQueuedOrder(int registrationId)
        {
            Entry entry = GetEntry(registrationId);
            if (entry.HasQueuedOrder) return;
            entry.HasQueuedOrder = true;
            _version++;
            ReservationVersion++;
            _spatialDirty = true;
        }

        public void Stop(int registrationId)
        {
            Entry entry = GetEntry(registrationId);
            FormationPoint position = entry.CurrentPosition();
            if (!entry.ActiveFinalPosition.HasValue || !PositionsEqual(entry.ActiveFinalPosition.Value, position) ||
                entry.PendingFinalPosition.HasValue)
            {
                _version++;
                ReservationVersion++;
            }
            entry.ActiveFinalPosition = position;
            entry.ArrivalHeading = null;
            entry.PendingFinalPosition = null;
            entry.HasQueuedOrder = false;
            _spatialDirty = true;
        }

        /// <summary>Snapshots occupancy for one synchronous correction plan. Do not span movement updates.</summary>
        public void BeginSpatialQueries()
        {
            if (_spatialQueries) throw new InvalidOperationException("Spatial query scope is already active.");
            _spatialQueries = true;
            _spatialDirty = true;
            SpatialQuerySaturations = 0;
        }

        public void EndSpatialQueries()
        {
            _spatialQueries = false;
            for (int i = 0; i < _spatialBucketCount; i++) _spatialBuckets[i].Clear();
            _spatialBucketCount = 0;
            _spatialCells.Clear();
        }

        private void RebuildSpatialIndex()
        {
            _spatialCells.Clear();
            for (int i = 0; i < _spatialBucketCount; i++) _spatialBuckets[i].Clear();
            _spatialBucketCount = 0;
            _maximumRadius = 1f;
            foreach (Entry entry in _entries.Values)
                _maximumRadius = Math.Max(_maximumRadius, entry.NavigationRadius);
            _spatialCellSize = _maximumRadius * 2f;
            foreach (KeyValuePair<int, Entry> pair in _entries)
            {
                Entry entry = pair.Value;
                FormationPoint current = entry.CurrentPosition();
                // The hull where it is now at its live span; its slots at base height.
                AddSpatialPoint(pair.Key, entry, current, entry.CurrentHullSpan(), IsLeaving(entry, current));
                if (entry.ActiveFinalPosition.HasValue)
                    AddSpatialPoint(pair.Key, entry, entry.ActiveFinalPosition.Value, entry.BaseHullSpan,
                        IsLeavingSlot(entry, current));
                if (entry.PendingFinalPosition.HasValue)
                    AddSpatialPoint(pair.Key, entry, entry.PendingFinalPosition.Value, entry.BaseHullSpan, false);
            }
            _spatialDirty = false;
        }

        private void AddSpatialPoint(int registrationId, Entry entry, FormationPoint position, ShipHullSpan hullSpan,
            bool isLeavingHull)
        {
            var cell = ((int)Math.Floor(position.X / _spatialCellSize),
                (int)Math.Floor(position.Z / _spatialCellSize));
            if (!_spatialCells.TryGetValue(cell, out int bucket))
            {
                bucket = _spatialBucketCount++;
                if (bucket == _spatialBuckets.Count) _spatialBuckets.Add(new List<SpatialPoint>());
                _spatialCells.Add(cell, bucket);
            }
            _spatialBuckets[bucket].Add(new SpatialPoint(registrationId, entry, position, hullSpan, isLeavingHull));
        }

        private bool IsSpatialPositionClear(FormationPoint position, float radius,
            ShipHullSpan hullSpan, int? ignoredRegistrationId, bool countLeavingHulls)
        {
            if (_spatialDirty) RebuildSpatialIndex();
            float extent = radius + _maximumRadius;
            int minX = (int)Math.Floor((position.X - extent) / _spatialCellSize);
            int maxX = (int)Math.Floor((position.X + extent) / _spatialCellSize);
            int minZ = (int)Math.Floor((position.Z - extent) / _spatialCellSize);
            int maxZ = (int)Math.Floor((position.Z + extent) / _spatialCellSize);
            int cells = 0;
            int visits = 0;
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (++cells > MAX_SPATIAL_QUERY_CELLS)
                    {
                        SpatialQuerySaturations++;
                        return false;
                    }
                    if (!_spatialCells.TryGetValue((x, z), out int bucket)) continue;
                    List<SpatialPoint> points = _spatialBuckets[bucket];
                    for (int i = 0; i < points.Count; i++)
                    {
                        if (++visits > MAX_SPATIAL_QUERY_VISITS)
                        {
                            SpatialQuerySaturations++;
                            return false;
                        }
                        SpatialPoint point = points[i];
                        if (point.RegistrationId == ignoredRegistrationId ||
                            !countLeavingHulls && point.IsLeavingHull ||
                            !point.HullSpan.Overlaps(hullSpan)) continue;
                        if (!FormationLayout.HasClearance(position, radius,
                                point.Position, point.Entry.NavigationRadius))
                            return false;
                    }
                }
            }
            return true;
        }

        private readonly struct SpatialPoint
        {
            public readonly int RegistrationId;
            public readonly Entry Entry;
            public readonly FormationPoint Position;
            // Live span for the hull's current place, base span for a slot.
            public readonly ShipHullSpan HullSpan;
            // The hull of a leaving ship (IsLeaving), or the slot it is leaving (IsLeavingSlot).
            public readonly bool IsLeavingHull;

            public SpatialPoint(int registrationId, Entry entry, FormationPoint position, ShipHullSpan hullSpan,
                bool isLeavingHull)
            {
                RegistrationId = registrationId;
                Entry = entry;
                Position = position;
                HullSpan = hullSpan;
                IsLeavingHull = isLeavingHull;
            }
        }

        private bool IsPositionClear(
            FormationPoint position,
            float navigationRadius,
            ShipHullSpan hullSpan,
            int? ignoredRegistrationId,
            bool countLeavingHulls)
        {
            ValidateRadius(navigationRadius);
            if (_spatialQueries)
                return IsSpatialPositionClear(position, navigationRadius, hullSpan, ignoredRegistrationId,
                    countLeavingHulls);
            foreach (KeyValuePair<int, Entry> pair in _entries)
            {
                Entry entry = pair.Value;
                if (pair.Key == ignoredRegistrationId)
                {
                    continue;
                }

                // Ships whose hulls cannot touch vertically pass over each other: the hull at its live span, its
                // slots at base height.
                FormationPoint current = entry.CurrentPosition();
                if ((countLeavingHulls || !IsLeaving(entry, current)) &&
                    entry.CurrentHullSpan().Overlaps(hullSpan) &&
                    !FormationLayout.HasClearance(
                        position,
                        navigationRadius,
                        current,
                        entry.NavigationRadius))
                {
                    return false;
                }

                if (!entry.BaseHullSpan.Overlaps(hullSpan))
                {
                    continue;
                }

                if (entry.ActiveFinalPosition.HasValue &&
                    (countLeavingHulls || !IsLeavingSlot(entry, current)) &&
                    !FormationLayout.HasClearance(
                        position,
                        navigationRadius,
                        entry.ActiveFinalPosition.Value,
                        entry.NavigationRadius))
                {
                    return false;
                }

                if (entry.PendingFinalPosition.HasValue &&
                    !FormationLayout.HasClearance(
                        position,
                        navigationRadius,
                        entry.PendingFinalPosition.Value,
                        entry.NavigationRadius))
                {
                    return false;
                }
            }

            return true;
        }

        // A new order not planned yet, or a slot elsewhere than the hull: the ship flies away from where it is.
        private static bool IsLeaving(Entry entry, FormationPoint current) =>
            entry.HasQueuedOrder ||
            entry.ActiveFinalPosition.HasValue && !PositionsEqual(entry.ActiveFinalPosition.Value, current);

        // The spot a standing ship holds as its slot, while a new order for it waits to be planned.
        private static bool IsLeavingSlot(Entry entry, FormationPoint current) =>
            entry.HasQueuedOrder && entry.ActiveFinalPosition.HasValue &&
            PositionsEqual(entry.ActiveFinalPosition.Value, current);

        private Entry GetEntry(int registrationId)
        {
            if (!_entries.TryGetValue(registrationId, out Entry entry))
            {
                throw new InvalidOperationException(
                    "The ship destination registration does not exist.");
            }

            return entry;
        }

        private static void ValidateRadius(float navigationRadius)
        {
            if (navigationRadius <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(navigationRadius));
            }
        }

        private static bool PositionsEqual(FormationPoint first, FormationPoint second) =>
            first.X == second.X && first.Z == second.Z;

        private sealed class Entry
        {
            public Func<FormationPoint> CurrentPosition { get; }
            public float NavigationRadius { get; }
            // Where the hull is now (base height + offset).
            public Func<ShipHullSpan> CurrentHullSpan { get; }
            // The hull at base height: its slots.
            public ShipHullSpan BaseHullSpan { get; }
            public float HullHalfLength { get; }
            public float HullHalfWidth { get; }
            // Asked only for a ship with a hull box; null: not known (still in its hyperspace jump).
            public Func<Vector2?> CurrentHeading { get; }
            public bool HasHull { get; }
            // The circle around the hull at any heading; the navigation circle without a hull box.
            public float StopRadius { get; }
            public FormationPoint? ActiveFinalPosition { get; set; }
            // The heading the ship arrives with on its active slot; null: not known.
            public Vector2? ArrivalHeading { get; set; }
            public FormationPoint? PendingFinalPosition { get; set; }
            public FormationPoint LastPosition { get; set; }
            /// <summary>A new order waits in the plan queue; cleared once it commits, defers or stops.</summary>
            public bool HasQueuedOrder { get; set; }

            public Entry(
                Func<FormationPoint> currentPosition,
                Func<ShipHullSpan> currentHullSpan,
                ShipHullSpan baseHullSpan,
                FormationPoint activeFinalPosition,
                float navigationRadius,
                float hullHalfLength,
                float hullHalfWidth,
                Func<Vector2?> currentHeading)
            {
                CurrentPosition = currentPosition;
                NavigationRadius = navigationRadius;
                CurrentHullSpan = currentHullSpan;
                BaseHullSpan = baseHullSpan;
                HullHalfLength = hullHalfLength;
                HullHalfWidth = hullHalfWidth;
                CurrentHeading = currentHeading;
                HasHull = hullHalfLength > 0f && hullHalfWidth > 0f;
                StopRadius = HasHull
                    ? new ShipHullBox(default, Vector2.up, hullHalfLength, hullHalfWidth).BoundingRadius
                    : navigationRadius;
                ActiveFinalPosition = activeFinalPosition;
                LastPosition = currentPosition();
            }

            public StopFootprint CurrentFootprint(FormationPoint current) =>
                SlotFootprint(current, HasHull ? CurrentHeading() : null);

            public StopFootprint SlotFootprint(FormationPoint slot, Vector2? heading) => HasHull
                ? StopFootprint.Hull(slot, heading, HullHalfLength, HullHalfWidth)
                : StopFootprint.Circle(slot, NavigationRadius);
        }

        /// <summary>What a ship covers where it stops: its hull box, or a circle while its heading is not known and for
        /// an agent without a hull box.</summary>
        private readonly struct StopFootprint
        {
            private readonly Vector2 _center;
            // The circle around the box, or the circle itself.
            private readonly float _radius;
            private readonly bool _isBox;
            private readonly ShipHullBox _box;

            private StopFootprint(Vector2 center, float radius, bool isBox, ShipHullBox box)
            {
                _center = center;
                _radius = radius;
                _isBox = isBox;
                _box = box;
            }

            public static StopFootprint Circle(FormationPoint center, float radius) =>
                new StopFootprint(new Vector2(center.X, center.Z), radius, false, default);

            public static StopFootprint Hull(FormationPoint center, Vector2? heading, float halfLength, float halfWidth)
            {
                var box = new ShipHullBox(new Vector2(center.X, center.Z), heading ?? Vector2.up, halfLength, halfWidth);
                return new StopFootprint(box.Center, box.BoundingRadius, heading.HasValue, box);
            }

            /// <summary>Cheap reject before <see cref="Overlaps"/>: whether the circles around both touch.</summary>
            public bool Reaches(FormationPoint center, float radius)
            {
                float x = center.X - _center.x;
                float z = center.Z - _center.y;
                float reach = _radius + radius;
                return x * x + z * z < reach * reach;
            }

            /// <summary>Asked only after <see cref="Reaches"/>: two circles that touch overlap.</summary>
            public bool Overlaps(in StopFootprint other)
            {
                if (_isBox && other._isBox) return ShipHullBox.Overlaps(_box, other._box);
                if (_isBox) return _box.OverlapsDisc(other._center, other._radius);
                return !other._isBox || other._box.OverlapsDisc(_center, _radius);
            }
        }
    }
}
