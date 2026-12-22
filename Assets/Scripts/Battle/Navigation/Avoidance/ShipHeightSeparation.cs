using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Plan Ship_Height_Separation (HS3): which ship changes height when two hulls meet, to which side, and when it
    /// returns. Ships that cannot yield (standing ones too) keep their height; the flying ones decide from the largest hull to
    /// the smallest, each against every ship decided before it, so a larger ship never yields to a smaller one that can.
    /// The order never depends on who flies: a ship that stops mid-pass keeps its rank, so its partner does not shift
    /// too. Host only, one call per planning tick; no allocations after warm-up.
    /// </summary>
    internal sealed class ShipHeightSeparation
    {
        internal const float SEPARATION_MARGIN = 2f;
        internal const float SAMPLE_SECONDS = 2f * ShipAvoidanceCoordinator.SNAPSHOT_INTERVAL;
        private const float NO_CONFLICT = float.PositiveInfinity;
        private const float NOT_MEASURED = -1f;
        // World units taken off the gap between two hulls before it is turned into a time: float error and route joints.
        private const float GAP_SLACK = 1f;
        private static readonly ObstacleContact[] _noObstacles = new ObstacleContact[0];

        private readonly List<ShipHeightSeparationResult> _results = new List<ShipHeightSeparationResult>();
        private readonly List<int> _order = new List<int>();
        private readonly YieldOrder _yieldOrder;
        // Per ship of the call, by index: hull box now and the radius around it, center of its first sample, its plan's
        // top speed, how far it can fly in the tested window (NOT_MEASURED until asked), planned heights as decided so
        // far, decided, blocker of the ship being decided, turning in place (it counts with the circle it sweeps).
        private ShipHullBox[] _boxes = new ShipHullBox[0];
        private bool[] _isTurning = new bool[0];
        private float[] _radii = new float[0];
        private Vector2[] _starts = new Vector2[0];
        private float[] _maxSpeeds = new float[0];
        private float[] _reach = new float[0];
        private ShipHullSpan[] _planned = new ShipHullSpan[0];
        private bool[] _isDecided = new bool[0];
        private bool[] _isBlocker = new bool[0];
        // The ship being decided against every other ship: first meeting time found so far, and the samples done with
        // (0: pair not looked at yet).
        private float[] _conflicts = new float[0];
        private int[] _compared = new int[0];
        // Sample boxes, _sampleCount per ship, each made when a pair first needs it.
        private ShipHullBox[] _samples = new ShipHullBox[0];
        private bool[] _isSampled = new bool[0];
        private int _sampleCount;
        private IReadOnlyList<ShipHeightSeparationShip> _ships;
        private IReadOnlyList<ObstacleContact> _obstacles;
        private float _floor;
        private float _maxThickness;

        public ShipHeightSeparation()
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
                _boxes[i] = ship.Box;
                _isTurning[i] = ship.IsTurning;
                _planned[i] = Planned(ship, ship.Target);
                _reach[i] = NOT_MEASURED;
                _radii[i] = ship.Box.BoundingRadius;
                _maxSpeeds[i] = MaxSpeed(ship.Profile);
                _isDecided[i] = !ship.CanYield;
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
            int samples = count * _sampleCount;
            if (_samples.Length < samples)
            {
                _samples = new ShipHullBox[samples];
                _isSampled = new bool[samples];
            }
            Array.Clear(_isSampled, 0, samples);
            for (int i = 0; i < count; i++) _starts[i] = Sample(i, 0).Center;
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
            BeginConflicts();
            ShipHeightSeparationShip ship = _ships[yielding];
            ShipHullSpan baseSpan = ship.BaseSpan;
            ShipHullSpan column = Column(ship);
            float horizon = Horizon(yielding);
            float up = float.NegativeInfinity;
            float down = float.PositiveInfinity;
            int partner = -1;
            float lead = NO_CONFLICT;
            int count = _ships.Count;
            for (int j = 0; j < count; j++)
            {
                _isBlocker[j] = false;
                if (j == yielding || !_isDecided[j]) continue;
                ShipHullSpan planned = _planned[j];
                if (!planned.Overlaps(column)) continue;
                float upShift = planned.Top - baseSpan.Bottom + SEPARATION_MARGIN;
                float downShift = -(baseSpan.Top - planned.Bottom + SEPARATION_MARGIN);
                // Held shift: the partner counts until it is out of the whole window (hysteresis).
                float limit = ship.Target != 0f
                    ? horizon
                    : Mathf.Min(upShift, -downShift) / ship.ClimbRate + ShipAvoidanceCoordinator.SNAPSHOT_INTERVAL;
                float conflict = Conflict(yielding, j, limit);
                if (conflict > limit) continue;
                _isBlocker[j] = true;
                up = Mathf.Max(up, upShift);
                down = Mathf.Min(down, downShift);
                if (conflict < lead)
                {
                    lead = conflict;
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
            _planned[yielding] = Planned(_ships[yielding], wanted);
            _results[yielding] = new ShipHeightSeparationResult(wanted, ShipHeightOutcome.Extended, partner, lead);
        }

        // Rules 10–11: the smaller free shift (equal → up); no free side → no shift.
        private void Shift(int yielding, float up, float down, int partner, float lead)
        {
            // The longer side is checked only when the shorter one is taken.
            float target = up <= -down ? up : down;
            if (!IsFree(yielding, 0f, target))
            {
                target = up <= -down ? down : up;
                if (!IsFree(yielding, 0f, target))
                {
                    _results[yielding] = new ShipHeightSeparationResult(0f, ShipHeightOutcome.NoSide, partner, lead);
                    return;
                }
            }
            _planned[yielding] = Planned(_ships[yielding], target);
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
            int count = _ships.Count;
            for (int j = 0; j < count; j++)
            {
                if (j == shifted || !_planned[j].Overlaps(column)) continue;
                float conflict = Conflict(shifted, j, window);
                if (conflict > window || conflict >= lead) continue;
                lead = conflict;
                partner = j;
            }
            if (partner >= 0)
            {
                _results[shifted] = new ShipHeightSeparationResult(ship.Target, ShipHeightOutcome.Held, partner, lead);
                return;
            }
            _planned[shifted] = Planned(ship, 0f);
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
            int count = _ships.Count;
            for (int j = 0; j < count; j++)
            {
                if (j == yielding || _isBlocker[j] || !_planned[j].Overlaps(span)) continue;
                if (Conflict(yielding, j, horizon) <= horizon) return false;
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

        // Before the first Conflict of the next deciding ship.
        private void BeginConflicts() => Array.Clear(_compared, 0, _ships.Count);

        // First time the two hulls meet, looked for up to `limit` only: 0 when they overlap now, else the first sample
        // whose boxes overlap; above the limit when they do not meet by then. A later call with a longer limit goes on
        // where this one stopped. Callers test heights first: the pair costs nothing when its heights do not matter.
        private float Conflict(int deciding, int other, float limit)
        {
            if (_compared[other] == 0)
            {
                float radii = _radii[deciding] + _radii[other];
                bool touches = (_boxes[other].Center - _boxes[deciding].Center).sqrMagnitude <= radii * radii &&
                    Meets(deciding, _boxes[deciding], other, _boxes[other]);
                _conflicts[other] = touches ? 0f : NO_CONFLICT;
                _compared[other] = touches ? _sampleCount : FirstPossibleSample(deciding, other);
            }
            int next = _compared[other];
            if (next >= _sampleCount || next * SAMPLE_SECONDS > limit) return _conflicts[other];
            if (!IsInReach(deciding, other))
            {
                _compared[other] = _sampleCount;
                return NO_CONFLICT;
            }
            for (int k = next; k < _sampleCount && k * SAMPLE_SECONDS <= limit; k++)
            {
                _compared[other] = k + 1;
                if (!Meets(deciding, Sample(deciding, k), other, Sample(other, k))) continue;
                _conflicts[other] = k * SAMPLE_SECONDS;
                _compared[other] = _sampleCount;
                break;
            }
            return _conflicts[other];
        }

        // Whether two hulls touch; one turning in place counts with the circle its corners sweep, so its neighbours clear
        // the heights before it swings into them.
        private bool Meets(int a, in ShipHullBox boxA, int b, in ShipHullBox boxB)
        {
            if (_isTurning[a])
            {
                if (!_isTurning[b]) return boxB.OverlapsDisc(boxA.Center, _radii[a]);
                float radii = _radii[a] + _radii[b];
                return (boxB.Center - boxA.Center).sqrMagnitude <= radii * radii;
            }
            return _isTurning[b] ? boxA.OverlapsDisc(boxB.Center, _radii[b]) : ShipHullBox.Overlaps(boxA, boxB);
        }

        // No sample before this one can overlap: the circles around the two stretched hulls close at most at the sum of
        // the ships' top speeds. The sample count when they never can: two ships that stay where they are and do not
        // touch now never will.
        private int FirstPossibleSample(int a, int b)
        {
            if (_ships[a].Profile == null && _ships[b].Profile == null) return _sampleCount;
            float closing = SAMPLE_SECONDS * (_maxSpeeds[a] + _maxSpeeds[b]);
            float gap = (_starts[b] - _starts[a]).magnitude - _radii[a] - _radii[b] - 0.5f * closing - GAP_SLACK;
            if (gap <= 0f) return 0;
            return gap >= closing * _sampleCount ? _sampleCount : Mathf.CeilToInt(gap / closing);
        }

        // Top speed of a ship's plan (its speed is linear inside a piece, so the piece ends hold the maximum).
        private static float MaxSpeed(ShipSpeedProfile profile)
        {
            if (profile == null) return 0f;
            float speed = profile.StartSpeed;
            for (int i = 0; i < profile.PieceCount; i++)
            {
                ShipSpeedProfilePiece piece = profile.GetPiece(i);
                speed = Mathf.Max(speed, piece.StartSpeed + Mathf.Max(0f, piece.Acceleration * piece.Duration));
            }
            return speed;
        }

        // Whether the two hulls can touch at all in the tested window (cheap reject before sampling).
        private bool IsInReach(int a, int b)
        {
            if (_reach[a] == NOT_MEASURED) _reach[a] = Reach(_ships[a]);
            if (_reach[b] == NOT_MEASURED) _reach[b] = Reach(_ships[b]);
            float reach = _radii[a] + _radii[b] + _reach[a] + _reach[b];
            return (_boxes[b].Center - _boxes[a].Center).sqrMagnitude <= reach * reach;
        }

        // Sample boxes stretched by the distance flown in half a sample, so the samples cover the sweep
        // (ShipReservationTable.AddMoving); a ship without a plan keeps its box.
        private ShipHullBox Sample(int index, int sample)
        {
            int slot = index * _sampleCount + sample;
            if (_isSampled[slot]) return _samples[slot];
            ShipHeightSeparationShip ship = _ships[index];
            ShipHullBox box = ship.Box;
            if (ship.Profile != null)
            {
                float time = sample * SAMPLE_SECONDS + ship.Age;
                ship.Profile.Evaluate(time, out _, out float speed);
                box = ship.Profile.HullAt(time, ship.HalfLength + 0.5f * SAMPLE_SECONDS * speed, ship.HalfWidth);
            }
            _isSampled[slot] = true;
            _samples[slot] = box;
            return box;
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
        private static ShipHullSpan Planned(in ShipHeightSeparationShip ship, float target) =>
            ship.BaseSpan.Union(ship.LiveSpan).Union(ship.BaseSpan.Shifted(target));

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
            if (_boxes.Length >= count) return;
            int size = Math.Max(count, 2 * _boxes.Length);
            _boxes = new ShipHullBox[size];
            _isTurning = new bool[size];
            _radii = new float[size];
            _starts = new Vector2[size];
            _maxSpeeds = new float[size];
            _reach = new float[size];
            _planned = new ShipHullSpan[size];
            _isDecided = new bool[size];
            _isBlocker = new bool[size];
            _conflicts = new float[size];
            _compared = new int[size];
        }

        private sealed class YieldOrder : IComparer<int>
        {
            private readonly ShipHeightSeparation _owner;

            public YieldOrder(ShipHeightSeparation owner) => _owner = owner;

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
