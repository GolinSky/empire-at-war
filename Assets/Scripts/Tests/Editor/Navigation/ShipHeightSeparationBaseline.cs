using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    /// <summary>
    /// <see cref="ShipHeightSeparation"/> as it was before its cost was cut: every deciding ship measured against every
    /// ship over the whole window. Parity oracle of <see cref="ShipHeightSeparationTests"/>. A change of the rules
    /// (who shifts, when, where) must be made here too, or the parity test and this file removed.
    /// </summary>
    internal sealed class ShipHeightSeparationBaseline
    {
        private const float SEPARATION_MARGIN = ShipHeightSeparation.SEPARATION_MARGIN;
        private const float SAMPLE_SECONDS = ShipHeightSeparation.SAMPLE_SECONDS;
        private const float NO_CONFLICT = float.PositiveInfinity;
        private static readonly ObstacleContact[] _noObstacles = new ObstacleContact[0];

        private readonly List<ShipHeightSeparationResult> _results = new List<ShipHeightSeparationResult>();
        private readonly List<int> _order = new List<int>();
        private readonly YieldOrder _yieldOrder;
        // Per ship of the call, by index: target as decided so far, how far it can fly in the tested window, decided,
        // blocker of the ship being decided, sample boxes made.
        private float[] _targets = new float[0];
        private float[] _reach = new float[0];
        private bool[] _isDecided = new bool[0];
        private bool[] _isBlocker = new bool[0];
        private bool[] _isSampled = new bool[0];
        // First meeting time of the ship being decided with every other ship.
        private float[] _conflicts = new float[0];
        // Sample boxes, _sampleCount per ship.
        private ShipHullBox[] _samples = new ShipHullBox[0];
        private int _sampleCount;
        private IReadOnlyList<ShipHeightSeparationShip> _ships;
        private IReadOnlyList<ObstacleContact> _obstacles;
        private float _floor;
        private float _maxThickness;

        public ShipHeightSeparationBaseline()
        {
            _yieldOrder = new YieldOrder(this);
        }

        /// <summary>One result per ship of the last <see cref="Assign"/> call, same order.</summary>
        public IReadOnlyList<ShipHeightSeparationResult> Results => _results;

        /// <summary>
        /// Decides every ship's height target. <paramref name="obstacles"/> are the raw map contacts,
        /// <paramref name="floor"/> the lowest height a hull may reach.
        /// </summary>
        public void Assign(IReadOnlyList<ShipHeightSeparationShip> ships, IReadOnlyList<ObstacleContact> obstacles,
            float floor)
        {
            _ships = ships;
            _obstacles = obstacles;
            _floor = floor;
            int count = ships.Count;
            Prepare(count);
            _results.Clear();
            _order.Clear();
            _maxThickness = 0f;
            for (int i = 0; i < count; i++)
            {
                ShipHeightSeparationShip ship = ships[i];
                _maxThickness = Mathf.Max(_maxThickness, Thickness(ship));
                _targets[i] = ship.Target;
                _isDecided[i] = !ship.CanYield;
                _isSampled[i] = false;
                _results.Add(new ShipHeightSeparationResult(ship.Target, ShipHeightOutcome.None, -1, 0f));
                if (ship.CanYield) _order.Add(i);
            }
            // The tested window: the longest any ship's decision or way back needs.
            float window = 0f;
            for (int i = 0; i < count; i++)
            {
                ShipHeightSeparationShip ship = ships[i];
                if (ship.CanYield) window = Mathf.Max(window, Mathf.Max(Horizon(i), Back(ship)));
            }
            _sampleCount = Mathf.CeilToInt(window / SAMPLE_SECONDS) + 1;
            if (_samples.Length < count * _sampleCount) _samples = new ShipHullBox[count * _sampleCount];
            for (int i = 0; i < count; i++) _reach[i] = Reach(ships[i]);
            // Rule 3: larger hulls first; equal → higher entity id, then higher registration id (the lower id yields).
            _order.Sort(_yieldOrder);
            foreach (int index in _order)
            {
                Decide(index);
                _isDecided[index] = true;
            }
            _ships = null;
            _obstacles = null;
        }

        private void Decide(int yielding)
        {
            MeasureConflicts(yielding);
            ShipHeightSeparationShip ship = _ships[yielding];
            ShipHullSpan baseSpan = ship.BaseSpan;
            ShipHullSpan column = Column(ship);
            float horizon = Horizon(yielding);
            float up = float.NegativeInfinity;
            float down = float.PositiveInfinity;
            int partner = -1;
            float lead = NO_CONFLICT;
            for (int j = 0; j < _ships.Count; j++)
            {
                _isBlocker[j] = false;
                if (j == yielding || !_isDecided[j]) continue;
                ShipHullSpan planned = Planned(j);
                if (!planned.Overlaps(column)) continue;
                float upShift = planned.Top - baseSpan.Bottom + SEPARATION_MARGIN;
                float downShift = -(baseSpan.Top - planned.Bottom + SEPARATION_MARGIN);
                // Held shift: the partner counts until it is out of the whole window (hysteresis).
                float limit = ship.Target != 0f
                    ? horizon
                    : Mathf.Min(upShift, -downShift) / ship.ClimbRate + ShipAvoidanceCoordinator.SNAPSHOT_INTERVAL;
                if (_conflicts[j] > limit) continue;
                _isBlocker[j] = true;
                up = Mathf.Max(up, upShift);
                down = Mathf.Min(down, downShift);
                if (_conflicts[j] < lead)
                {
                    lead = _conflicts[j];
                    partner = j;
                }
            }
            if (partner < 0)
            {
                if (ship.Target != 0f) ReturnOrHold(yielding);
                return;
            }
            if (ship.Target != 0f) Extend(yielding, ship.Target > 0f ? up : down, partner, lead);
            else Shift(yielding, up, down, partner, lead);
        }

        // Rule 12: a held shift keeps its side and never shrinks; it grows only when the grown part is free.
        private void Extend(int yielding, float wanted, int partner, float lead)
        {
            float target = _ships[yielding].Target;
            bool grows = target > 0f ? wanted > target : wanted < target;
            if (!grows || !IsFree(yielding, target, wanted)) return;
            _targets[yielding] = wanted;
            _results[yielding] = new ShipHeightSeparationResult(wanted, ShipHeightOutcome.Extended, partner, lead);
        }

        // Rules 10–11: the smaller free shift (equal → up); no free side → no shift.
        private void Shift(int yielding, float up, float down, int partner, float lead)
        {
            bool isUpFree = IsFree(yielding, 0f, up);
            bool isDownFree = IsFree(yielding, 0f, down);
            if (!isUpFree && !isDownFree)
            {
                _results[yielding] = new ShipHeightSeparationResult(0f, ShipHeightOutcome.NoSide, partner, lead);
                return;
            }
            float target = isUpFree && (!isDownFree || up <= -down) ? up : down;
            _targets[yielding] = target;
            _results[yielding] = new ShipHeightSeparationResult(target,
                IsLate(yielding, partner) ? ShipHeightOutcome.Late : ShipHeightOutcome.Shifted, partner, lead);
        }

        // Rule 8: back to 0 when no ship is in the column within the time the way back takes; else hold.
        private void ReturnOrHold(int shifted)
        {
            ShipHeightSeparationShip ship = _ships[shifted];
            ShipHullSpan column = Column(ship);
            float window = Back(ship);
            int partner = -1;
            float lead = NO_CONFLICT;
            for (int j = 0; j < _ships.Count; j++)
            {
                if (j == shifted || _conflicts[j] > window || _conflicts[j] >= lead) continue;
                if (!Planned(j).Overlaps(column)) continue;
                lead = _conflicts[j];
                partner = j;
            }
            if (partner >= 0)
            {
                _results[shifted] = new ShipHeightSeparationResult(ship.Target, ShipHeightOutcome.Held, partner, lead);
                return;
            }
            _targets[shifted] = 0f;
            _results[shifted] = new ShipHeightSeparationResult(0f, ShipHeightOutcome.Released, -1, 0f);
        }

        // The climb from offset `from` to `to` and the hold there: no ship but the blockers in it within the horizon, no
        // map obstacle on the route stretch flown meanwhile, above the floor.
        private bool IsFree(int yielding, float from, float to)
        {
            ShipHeightSeparationShip ship = _ships[yielding];
            // Only the heights the hull newly enters: a ship already in its column meets it with or without the climb
            // (a smaller one yields to it later; a larger one is a blocker or out of the lead).
            ShipHullSpan span = to > from
                ? new ShipHullSpan(ship.BaseSpan.Top + from, ship.BaseSpan.Top + to)
                : new ShipHullSpan(ship.BaseSpan.Bottom + to, ship.BaseSpan.Bottom + from);
            float horizon = Horizon(yielding);
            for (int j = 0; j < _ships.Count; j++)
            {
                if (j == yielding || _isBlocker[j] || _conflicts[j] > horizon) continue;
                if (Planned(j).Overlaps(span)) return false;
            }
            // A ship that ignores map obstacles still respects the floor.
            IReadOnlyList<ObstacleContact> obstacles = ship.IgnoresMapObstacles ? _noObstacles : _obstacles;
            if (ship.Profile == null || ship.Route == null)
                return ShipClimbCheck.IsClear(ship.Box, span, obstacles, _floor);
            ship.Profile.Evaluate(ship.Age + horizon, out float end, out _);
            return ShipClimbCheck.IsClear(ship.Route, ship.RouteDistance, end, ship.HalfLength, ship.HalfWidth, span,
                obstacles, _floor);
        }

        private bool IsLate(int yielding, int partner)
        {
            ShipHeightSeparationShip ship = _ships[yielding];
            ShipHeightSeparationShip other = _ships[partner];
            return ShipHullBox.Overlaps(ship.Box, other.Box) && ship.LiveSpan.Overlaps(other.LiveSpan);
        }

        private void MeasureConflicts(int ship)
        {
            for (int j = 0; j < _ships.Count; j++) _conflicts[j] = j == ship ? NO_CONFLICT : Conflict(ship, j);
        }

        // First time the two hulls meet: 0 when they overlap now, else the first sample whose boxes overlap.
        private float Conflict(int a, int b)
        {
            ShipHullBox boxA = _ships[a].Box;
            ShipHullBox boxB = _ships[b].Box;
            if (Meets(a, boxA, b, boxB)) return 0f;
            float reach = boxA.BoundingRadius + boxB.BoundingRadius + _reach[a] + _reach[b];
            if ((boxB.Center - boxA.Center).sqrMagnitude > reach * reach) return NO_CONFLICT;
            Sample(a);
            Sample(b);
            int offsetA = a * _sampleCount;
            int offsetB = b * _sampleCount;
            for (int k = 0; k < _sampleCount; k++)
            {
                if (Meets(a, _samples[offsetA + k], b, _samples[offsetB + k])) return k * SAMPLE_SECONDS;
            }
            return NO_CONFLICT;
        }

        // A ship turning in place counts with the circle around its hull.
        private bool Meets(int a, in ShipHullBox boxA, int b, in ShipHullBox boxB)
        {
            bool isTurningA = _ships[a].IsTurning;
            bool isTurningB = _ships[b].IsTurning;
            float radiusA = _ships[a].Box.BoundingRadius;
            float radiusB = _ships[b].Box.BoundingRadius;
            if (isTurningA && isTurningB)
                return (boxB.Center - boxA.Center).sqrMagnitude <= (radiusA + radiusB) * (radiusA + radiusB);
            if (isTurningA) return boxB.OverlapsDisc(boxA.Center, radiusA);
            if (isTurningB) return boxA.OverlapsDisc(boxB.Center, radiusB);
            return ShipHullBox.Overlaps(boxA, boxB);
        }

        // Sample boxes stretched by the distance flown in half a sample, so the samples cover the sweep
        // (ShipReservationTable.AddMoving); a ship without a plan keeps its box.
        private void Sample(int index)
        {
            if (_isSampled[index]) return;
            _isSampled[index] = true;
            ShipHeightSeparationShip ship = _ships[index];
            int offset = index * _sampleCount;
            for (int k = 0; k < _sampleCount; k++)
            {
                if (ship.Profile == null)
                {
                    _samples[offset + k] = ship.Box;
                    continue;
                }
                float time = k * SAMPLE_SECONDS + ship.Age;
                ship.Profile.Evaluate(time, out _, out float speed);
                _samples[offset + k] =
                    ship.Profile.HullAt(time, ship.HalfLength + 0.5f * SAMPLE_SECONDS * speed, ship.HalfWidth);
            }
        }

        // How far the hull center and its stretch can move in the tested window (cheap reject before sampling).
        private float Reach(in ShipHeightSeparationShip ship)
        {
            if (ship.Profile == null) return 0f;
            float maxSpeed = 0f;
            for (int k = 0; k < _sampleCount; k++)
            {
                ship.Profile.Evaluate(k * SAMPLE_SECONDS + ship.Age, out _, out float speed);
                maxSpeed = Mathf.Max(maxSpeed, speed);
            }
            ship.Profile.Evaluate(ship.Age, out float start, out _);
            ship.Profile.Evaluate(ship.Age + (_sampleCount - 1) * SAMPLE_SECONDS, out float end, out _);
            return end - start + 0.5f * SAMPLE_SECONDS * maxSpeed;
        }

        // Every height the ship occupies or heads to: base, live, and base at its (new) target.
        private ShipHullSpan Planned(int index)
        {
            ShipHeightSeparationShip ship = _ships[index];
            return ship.BaseSpan.Union(ship.LiveSpan).Union(ship.BaseSpan.Shifted(_targets[index]));
        }

        // The heights the ship holds or returns through: base and base at its current target.
        private static ShipHullSpan Column(in ShipHeightSeparationShip ship) =>
            ship.BaseSpan.Union(ship.BaseSpan.Shifted(ship.Target));

        // Long enough to clear the thickest hull from any overlap, plus one planning tick.
        private float Horizon(int index)
        {
            ShipHeightSeparationShip ship = _ships[index];
            return (Thickness(ship) + _maxThickness + SEPARATION_MARGIN) / ship.ClimbRate +
                ShipAvoidanceCoordinator.SNAPSHOT_INTERVAL;
        }

        // The time the way back from the current target takes, plus one planning tick.
        private static float Back(in ShipHeightSeparationShip ship) =>
            Mathf.Abs(ship.Target) / ship.ClimbRate + ShipAvoidanceCoordinator.SNAPSHOT_INTERVAL;

        private static float Thickness(in ShipHeightSeparationShip ship) => ship.BaseSpan.Top - ship.BaseSpan.Bottom;

        private void Prepare(int count)
        {
            if (_targets.Length >= count) return;
            int size = Math.Max(count, 2 * _targets.Length);
            _targets = new float[size];
            _reach = new float[size];
            _isDecided = new bool[size];
            _isBlocker = new bool[size];
            _isSampled = new bool[size];
            _conflicts = new float[size];
        }

        private sealed class YieldOrder : IComparer<int>
        {
            private readonly ShipHeightSeparationBaseline _owner;

            public YieldOrder(ShipHeightSeparationBaseline owner) => _owner = owner;

            public int Compare(int a, int b)
            {
                ShipHeightSeparationShip first = _owner._ships[a];
                ShipHeightSeparationShip second = _owner._ships[b];
                if (first.HalfLength != second.HalfLength) return second.HalfLength.CompareTo(first.HalfLength);
                if (first.EntityId != second.EntityId) return second.EntityId.CompareTo(first.EntityId);
                return second.Id.CompareTo(first.Id);
            }
        }
    }
}
