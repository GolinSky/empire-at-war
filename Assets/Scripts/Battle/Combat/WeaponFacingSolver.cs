using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif
using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Combat
{
    // Samples actual firing solutions, including how each mount moves around the hull pivot.
    internal sealed class WeaponFacingSolver : IDisposable
    {
        private const int HEADING_COUNT = 360 / WeaponFacingSweepJob.TURN_STEP;
        private const int BURST_PAIR_THRESHOLD = 64;
        // A held ship keeps its heading for a turn this small unless the turn adds at least
        // FACING_SCORE_MARGIN of the battery's total weight; tiny gains made capitals swing back and forth.
        internal const float FACING_DEAD_ZONE_DEGREES = 10f;
        internal const float FACING_SCORE_MARGIN = 0.1f;
        // A swing to a far facing is scored with ranges scaled by this, so a gun right at its range line
        // cannot cause it.
        internal const float FACING_SWING_RANGE_FACTOR = 0.95f;
        // A best facing this close to the previous one is a same-side re-aim; the previous one may re-aim this far.
        internal const float PREFERRED_REAIM_DEGREES = 30f;
        // With a target bearing, main batteries only count with the target this close to the bow: they share a
        // forward firing sector, so a broadside turn leaves one side silent. Secondaries may turn the target abeam.
        internal const float MAIN_BATTERY_SECTOR_DEGREES = 15f;
        private const float SECONDARY_SECTOR_DEGREES = 90f;
        // Telemetry labels of DescribeLastSolve: the pass that chose the turn, and the rule that picked it.
        private const string PASS_NONE = "none";
        private const string PASS_MAIN = "main";
        private const string PASS_SECONDARY = "secondary";
        // No previous facing: the sweep's best.
        private const string PICK_BEST = "best";
        // The previous facing was kept.
        private const string PICK_KEPT = "kept";
        // The best facing sits inside the re-aim window and beat the previous one.
        private const string PICK_NEAR_BEST = "nearBest";
        // The previous facing failed; a nearby facing on the same side was taken.
        private const string PICK_REAIM = "reaim";
        // A far best facing won.
        private const string PICK_SWING = "swing";
        // The dead zone kept the current heading.
        private const string PICK_CURRENT = "current";
        private const int NOT_SCORED = -1;
        private static readonly Vector2[] _headingRotations = BuildHeadingRotations();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly ProfilerMarker<int, int> _mainMarker =
            new ProfilerMarker<int, int>("Battle.Ship.FacingSolve.Main", "Mounts", "Targets");
        private static readonly ProfilerMarker<int, int> _secondaryMarker =
            new ProfilerMarker<int, int>("Battle.Ship.FacingSolve.Secondary", "Mounts", "Targets");
        private static readonly ProfilerMarker<int, int, int> _sweepMarker =
            new ProfilerMarker<int, int, int>("Battle.Ship.FacingSolve.Sweep", "Headings", "Aim checks", "Early exit");
        private int _aimChecks;
        // Telemetry only: how the last solve chose its turn (DescribeLastSolve).
        private string _solvePass = PASS_NONE;
        private string _solvePick = PICK_BEST;
        private float _solveBestTurn;
        private int _solveBestScore;
        private int _solvePreferredScore = NOT_SCORED;
        private int _solveChallengerScore = NOT_SCORED;
        private int _solveMargin;
#endif
        private readonly List<Mount> _mainBatteries = new List<Mount>();
        private readonly List<Mount> _secondaryBatteries = new List<Mount>();
        private readonly List<Vector3> _targets = new List<Vector3>();
        private readonly List<float> _targetRadii = new List<float>();
        private readonly List<int> _reachableTargets = new List<int>();
        private Vector2[] _turnedTargets = Array.Empty<Vector2>();
        private int _preparedHeadings;
        // Burst sweep buffers live across solves; jobs see exact-length views of them.
        private NativeArray<Vector2> _sweepOffsets;
        private NativeArray<float> _sweepHeights;
        private NativeArray<Vector2> _sweepTargets;
        private NativeArray<int> _sweepIndices;
        private NativeArray<WeaponFacingSweepJob.Mount> _sweepMounts;
        private NativeArray<Vector2> _sweepRotations;
        private NativeArray<WeaponFacingSweepJob.Bounds> _sweepBounds;

        public void Dispose()
        {
            if (_sweepOffsets.IsCreated) _sweepOffsets.Dispose();
            if (_sweepHeights.IsCreated) _sweepHeights.Dispose();
            if (_sweepTargets.IsCreated) _sweepTargets.Dispose();
            if (_sweepIndices.IsCreated) _sweepIndices.Dispose();
            if (_sweepMounts.IsCreated) _sweepMounts.Dispose();
            if (_sweepRotations.IsCreated) _sweepRotations.Dispose();
            if (_sweepBounds.IsCreated) _sweepBounds.Dispose();
        }

        public void Clear()
        {
            _mainBatteries.Clear();
            _secondaryBatteries.Clear();
            _targets.Clear();
            _targetRadii.Clear();
            _reachableTargets.Clear();
        }

        public void AddTarget(Vector3 offset)
        {
            _targets.Add(offset);
            _targetRadii.Add(new Vector2(offset.x, offset.z).magnitude);
        }

        public void AddMount(Vector3 offset, Quaternion parentRotation, float range,
            float minYaw, float maxYaw, int weight, bool mainBattery)
        {
            float radius = new Vector2(offset.x, offset.z).magnitude;
            int start = _reachableTargets.Count;
            for (int i = 0; i < _targets.Count; i++)
                if (Mathf.Abs(_targetRadii[i] - radius) <= range)
                    _reachableTargets.Add(i);

            if (start == _reachableTargets.Count) return;
            List<Mount> mounts = mainBattery ? _mainBatteries : _secondaryBatteries;
            mounts.Add(new Mount(offset, parentRotation, range, minYaw, maxYaw, weight, start,
                _reachableTargets.Count));
        }

        public float FindTurn() => FindTurn(out _);

        internal float FindTurn(out int score, float? targetBearing = null, float? preferredTurn = null)
        {
            _preparedHeadings = 0;
            NotePass(PASS_NONE);
            NoteSweep(0f, 0);
            if (_mainBatteries.Count == 0 && _secondaryBatteries.Count == 0)
            {
                score = 0;
                return targetBearing.GetValueOrDefault();
            }
            int required = HEADING_COUNT * _targets.Count;
            if (_turnedTargets.Length < required)
                _turnedTargets = new Vector2[required];

            float turn;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (_mainMarker.Auto(_mainBatteries.Count, _targets.Count))
#endif
                turn = FindTurn(_mainBatteries, targetBearing, MAIN_BATTERY_SECTOR_DEGREES, preferredTurn, out score);
            if (score > 0)
            {
                NotePass(PASS_MAIN);
                return turn;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (_secondaryMarker.Auto(_secondaryBatteries.Count, _targets.Count))
#endif
                turn = FindTurn(_secondaryBatteries, targetBearing, SECONDARY_SECTOR_DEGREES, preferredTurn, out score);
            if (score > 0)
            {
                NotePass(PASS_SECONDARY);
                return turn;
            }
            return targetBearing.GetValueOrDefault();
        }

        private float FindTurn(List<Mount> mounts, float? targetBearing, float sectorHalfAngle, float? preferredTurn,
            out int bestScore)
        {
            bestScore = 0;
            if (mounts.Count == 0) return 0f;

            int maximumScore = 0;
            for (int i = 0; i < mounts.Count; i++) maximumScore += mounts[i].Weight;

            float bestTurn = 0f;
            if (_reachableTargets.Count >= BURST_PAIR_THRESHOLD)
            {
                bestTurn = FindTurnBurst(mounts, maximumScore, targetBearing, sectorHalfAngle, out bestScore);
                NoteSweep(bestTurn, bestScore);
                bestTurn = KeepPreferredHeading(mounts, targetBearing, sectorHalfAngle, preferredTurn, bestTurn,
                    ref bestScore);
                return KeepCurrentHeading(mounts, maximumScore, targetBearing, sectorHalfAngle, bestTurn,
                    ref bestScore);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _aimChecks = 0;
#endif
            // The closest sample wins ties, including the current heading when it already gives maximum coverage.
            int step = 0;
            for (; step < HEADING_COUNT; step++)
            {
                if (targetBearing.HasValue &&
                    !WeaponFacingSweepJob.KeepsTargetAhead(step, targetBearing.Value, sectorHalfAngle))
                    continue;
                int score = Score(mounts, step);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestTurn = WeaponFacingSweepJob.GetTurn(step);
                }

                if (score == maximumScore) break;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (_sweepMarker.Auto(Mathf.Min(step + 1, HEADING_COUNT), _aimChecks,
                       step < HEADING_COUNT - 1 ? 1 : 0)) { }
#endif
            NoteSweep(bestTurn, bestScore);
            bestTurn = KeepPreferredHeading(mounts, targetBearing, sectorHalfAngle, preferredTurn, bestTurn,
                ref bestScore);
            return KeepCurrentHeading(mounts, maximumScore, targetBearing, sectorHalfAngle, bestTurn,
                ref bestScore);
        }

        /// <summary>
        /// Sticky solve: the facing the previous solve on the same target chose is kept while it fires, stays inside the
        /// pass's sector and the best facing beats it by less than <see cref="FACING_SCORE_MARGIN"/> of the best score.
        /// A best facing more than <see cref="PREFERRED_REAIM_DEGREES"/> away is a swing: it must win with ranges cut to
        /// <see cref="FACING_SWING_RANGE_FACTOR"/>, and when the exact facing fails a nearby facing on the same side that
        /// still passes that test is taken first. Without it a long hull holding at the edge of reach swung from one
        /// broadside to the other as single mounts crossed the range line (battle 2026-12-04: a Mediator turned -92°,
        /// +98°, -70°, +126° in 8 s on one target).
        /// </summary>
        private float KeepPreferredHeading(List<Mount> mounts, float? targetBearing, float sectorHalfAngle,
            float? preferredTurn, float bestTurn, ref int bestScore)
        {
            if (!preferredTurn.HasValue)
            {
                return bestTurn;
            }
            float preferred = preferredTurn.Value;
            // Measured against what the best facing actually fires, not every mount that passed the reach filter.
            int margin = Mathf.Max(1, Mathf.CeilToInt(bestScore * FACING_SCORE_MARGIN));
            // The exact preferred turn, not its 2° sample: repeated solves must not creep the facing.
            bool preferredAllowed = !targetBearing.HasValue ||
                                    Mathf.Abs(Mathf.DeltaAngle(targetBearing.Value, preferred)) <= sectorHalfAngle;
            int preferredScore = preferredAllowed ? Score(mounts, GetStep(preferred), reuseRotation: false) : 0;
            NoteScores(preferredScore, NOT_SCORED, margin);

            if (Mathf.Abs(Mathf.DeltaAngle(bestTurn, preferred)) <= PREFERRED_REAIM_DEGREES)
            {
                // The best is a same-side re-aim, never a swing.
                if (preferredScore > 0 && bestScore - preferredScore < margin)
                {
                    NotePick(PICK_KEPT);
                    bestScore = preferredScore;
                    return preferred;
                }
                NotePick(PICK_NEAR_BEST);
                return bestTurn;
            }

            // A swing must win with shortened ranges, so a gun right at the range line cannot cause it.
            int challenger = Score(mounts, GetStep(bestTurn), reuseRotation: false,
                rangeSquaredScale: FACING_SWING_RANGE_FACTOR * FACING_SWING_RANGE_FACTOR);
            NoteScores(preferredScore, challenger, margin);
            int floor = challenger - margin;
            if (preferredScore > 0 && preferredScore > floor)
            {
                NotePick(PICK_KEPT);
                bestScore = preferredScore;
                return preferred;
            }
            // The exact facing failed: re-aim on the same side, nearest first, before swinging.
            for (int delta = WeaponFacingSweepJob.TURN_STEP; delta <= PREFERRED_REAIM_DEGREES;
                 delta += WeaponFacingSweepJob.TURN_STEP)
            {
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    int step = GetStep(preferred + sign * delta);
                    if (targetBearing.HasValue &&
                        !WeaponFacingSweepJob.KeepsTargetAhead(step, targetBearing.Value, sectorHalfAngle))
                    {
                        continue;
                    }
                    int score = Score(mounts, step, reuseRotation: false);
                    if (score > 0 && score > floor)
                    {
                        NotePick(PICK_REAIM);
                        bestScore = score;
                        return WeaponFacingSweepJob.GetTurn(step);
                    }
                }
            }
            NotePick(PICK_SWING);
            return bestTurn;
        }

        // Inverse of WeaponFacingSweepJob.GetTurn: the sampled heading nearest to the turn.
        private static int GetStep(float turn)
        {
            int sampled = Mathf.RoundToInt(Mathf.DeltaAngle(0f, turn) / WeaponFacingSweepJob.TURN_STEP) *
                          WeaponFacingSweepJob.TURN_STEP;
            if (sampled <= -180)
            {
                sampled = 180;
            }
            if (sampled == 0)
            {
                return 0;
            }
            return sampled > 0 ? sampled - 1 : -sampled;
        }

        /// <summary>
        /// Dead zone: the current heading (turn 0) wins over a best turn of at most
        /// <see cref="FACING_DEAD_ZONE_DEGREES"/> when it already fires and the turn gains less than the margin.
        /// </summary>
        private float KeepCurrentHeading(List<Mount> mounts, int maximumScore, float? targetBearing,
            float sectorHalfAngle, float bestTurn, ref int bestScore)
        {
            if (bestTurn == 0f || Mathf.Abs(bestTurn) > FACING_DEAD_ZONE_DEGREES) return bestTurn;
            if (targetBearing.HasValue &&
                !WeaponFacingSweepJob.KeepsTargetAhead(0, targetBearing.Value, sectorHalfAngle))
                return bestTurn;
            int currentScore = Score(mounts, 0, reuseRotation: false);
            int margin = Mathf.Max(1, Mathf.CeilToInt(maximumScore * FACING_SCORE_MARGIN));
            if (currentScore <= 0 || bestScore - currentScore >= margin) return bestTurn;
            NotePick(PICK_CURRENT);
            bestScore = currentScore;
            return 0f;
        }

        /// <summary>
        /// Telemetry only: pass, pick and scores of the last solve, for example
        /// <c>pass=secondary mains=0 pick=swing best=-64/310 preferredScore=120 challenger=290 margin=31</c>.
        /// <c>mains</c> counts the main batteries in reach (above 0 with <c>pass=secondary</c>: none of them could
        /// fire); a score of -1 was not evaluated.
        /// </summary>
        internal string DescribeLastSolve()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "pass={0} mains={1} pick={2} best={3:F0}/{4} preferredScore={5} challenger={6} margin={7}",
                _solvePass, _mainBatteries.Count, _solvePick, _solveBestTurn, _solveBestScore, _solvePreferredScore,
                _solveChallengerScore, _solveMargin);
#else
            return null;
#endif
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NotePass(string pass)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _solvePass = pass;
#endif
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NoteSweep(float bestTurn, int bestScore)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _solvePick = PICK_BEST;
            _solveBestTurn = bestTurn;
            _solveBestScore = bestScore;
            _solvePreferredScore = NOT_SCORED;
            _solveChallengerScore = NOT_SCORED;
            _solveMargin = 0;
#endif
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NoteScores(int preferredScore, int challengerScore, int margin)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _solvePreferredScore = preferredScore;
            _solveChallengerScore = challengerScore;
            _solveMargin = margin;
#endif
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NotePick(string pick)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _solvePick = pick;
#endif
        }

        private float FindTurnBurst(List<Mount> mounts, int maximumScore, float? targetBearing, float sectorHalfAngle,
            out int bestScore)
        {
            NativeArrayBuffer.EnsureCapacity(ref _sweepOffsets, _targets.Count);
            NativeArrayBuffer.EnsureCapacity(ref _sweepHeights, _targets.Count);
            NativeArrayBuffer.EnsureCapacity(ref _sweepTargets, _targets.Count);
            NativeArrayBuffer.EnsureCapacity(ref _sweepIndices, _reachableTargets.Count);
            NativeArrayBuffer.EnsureCapacity(ref _sweepMounts, mounts.Count);
            if (!_sweepRotations.IsCreated)
                _sweepRotations = new NativeArray<Vector2>(_headingRotations, Allocator.Persistent);
            if (!_sweepBounds.IsCreated)
                _sweepBounds = new NativeArray<WeaponFacingSweepJob.Bounds>(HEADING_COUNT, Allocator.Persistent);
            // The job loops over Offsets, Mounts and Scores by length, so it gets exact-length views.
            NativeArray<Vector2> targets = _sweepTargets.GetSubArray(0, _targets.Count);
            NativeArray<float> heights = _sweepHeights.GetSubArray(0, _targets.Count);
            NativeArray<int> indices = _sweepIndices.GetSubArray(0, _reachableTargets.Count);
            NativeArray<WeaponFacingSweepJob.Mount> input = _sweepMounts.GetSubArray(0, mounts.Count);
            NativeArray<Vector2> offsets = _sweepOffsets.GetSubArray(0, _targets.Count);
            NativeArray<Vector2> rotations = _sweepRotations;
            NativeArray<WeaponFacingSweepJob.Bounds> bounds = _sweepBounds;
            var job = new WeaponFacingSweepJob
            {
                Offsets = offsets, Rotations = rotations, Heights = heights, Targets = targets,
                Indices = indices, Mounts = input, Scores = bounds, MaximumScore = maximumScore,
                LimitToForwardSector = targetBearing.HasValue, TargetBearing = targetBearing.GetValueOrDefault(),
                SectorHalfAngle = sectorHalfAngle
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 target = _targets[i];
                job.Offsets[i] = new Vector2(target.x, target.z);
                job.Heights[i] = target.y;
            }
            for (int i = 0; i < indices.Length; i++) job.Indices[i] = _reachableTargets[i];
            for (int i = 0; i < input.Length; i++) job.Mounts[i] = mounts[i].ToJobMount();
            job.Run();

            bestScore = 0;
            int bestTurn = 0;
            int step = 0;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _aimChecks = 0;
#endif
            for (; step < HEADING_COUNT; step++)
            {
                var bound = bounds[step];
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _aimChecks += bound.AimChecks;
#endif
                if (bound.Upper > bestScore)
                {
                    // An uncertain pair can change the answer only if this heading can beat the current best.
                    int score = bound.Upper == bound.Lower ? bound.Upper : Score(mounts, step, reuseRotation: false);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestTurn = WeaponFacingSweepJob.GetTurn(step);
                    }
                }
                if (bestScore == maximumScore) break;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (_sweepMarker.Auto(Mathf.Min(step + 1, HEADING_COUNT), _aimChecks,
                       bestScore == maximumScore && step < HEADING_COUNT - 1 ? 1 : 0)) { }
#endif
            return bestTurn;
        }

        private int Score(List<Mount> mounts, int step, bool reuseRotation = true, float rangeSquaredScale = 1f)
        {
            // Counter-rotate the targets once per sample to keep the mounts in their current frame.
            int start = step * _targets.Count;
            if (!reuseRotation || step >= _preparedHeadings)
            {
                Vector2 rotation = _headingRotations[step];
                for (int i = 0; i < _targets.Count; i++)
                {
                    Vector3 target = _targets[i];
                    _turnedTargets[start + i] = new Vector2(
                        rotation.x * target.x + rotation.y * target.z,
                        -rotation.y * target.x + rotation.x * target.z);
                }
                // Only an unbroken run from step 0 is cached: sector-limited sweeps skip steps, and a later
                // sweep with a wider sector must not read those skipped steps as prepared.
                if (reuseRotation && step == _preparedHeadings) _preparedHeadings = step + 1;
            }

            int score = 0;
            for (int i = 0; i < mounts.Count; i++)
            {
                Mount mount = mounts[i];
                for (int j = mount.TargetStart; j < mount.TargetEnd; j++)
                {
                    int targetIndex = _reachableTargets[j];
                    Vector2 turned = _turnedTargets[start + targetIndex];
                    float dx = turned.x - mount.Offset.x;
                    float dz = turned.y - mount.Offset.z;
                    float distanceSquared = dx * dx + dz * dz;
                    if (distanceSquared > mount.RangeSquared * rangeSquaredScale) continue;
                    if (!mount.FullCircle)
                    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        _aimChecks++;
#endif
                        Vector3 target = new Vector3(turned.x, _targets[targetIndex].y, turned.y);
                        if (!mount.IsInArc(target, dx, dz, distanceSquared)) continue;
                    }
                    score += mount.Weight;
                    break;
                }
            }

            return score;
        }

        private static Vector2[] BuildHeadingRotations()
        {
            var rotations = new Vector2[HEADING_COUNT];
            for (int i = 0; i < rotations.Length; i++)
            {
                Quaternion rotation = Quaternion.AngleAxis(-WeaponFacingSweepJob.GetTurn(i), Vector3.up);
                // Use Unity's quaternion coefficients to preserve rounding at range boundaries.
                float doubleY = rotation.y * 2f;
                rotations[i] = new Vector2(1f - rotation.y * doubleY, rotation.w * doubleY);
            }
            return rotations;
        }

        private readonly struct Mount
        {
            public readonly Vector3 Offset;
            public readonly Quaternion ParentRotation;
            public readonly float Range;
            public readonly float RangeSquared;
            private readonly float _innerRangeSquared;
            public readonly float MinYaw;
            public readonly float MaxYaw;
            public readonly bool FullCircle;
            public readonly int Weight;
            public readonly int TargetStart;
            public readonly int TargetEnd;
            private readonly Vector3 _parentRight;
            private readonly Vector3 _parentForward;
            private readonly Vector2 _minEdge;
            private readonly Vector2 _maxEdge;
            private readonly bool _wideArc;
            private readonly bool _validArc;

            public Mount(Vector3 offset, Quaternion parentRotation, float range, float minYaw, float maxYaw,
                int weight, int targetStart, int targetEnd)
            {
                Offset = offset;
                ParentRotation = parentRotation;
                Range = range;
                RangeSquared = range * range;
                _innerRangeSquared = RangeSquared * (1f - 1e-6f);
                MinYaw = minYaw;
                MaxYaw = maxYaw;
                FullCircle = minYaw <= -180f && maxYaw >= 180f;
                Weight = weight;
                TargetStart = targetStart;
                TargetEnd = targetEnd;
                _parentRight = FullCircle ? default : parentRotation * Vector3.right;
                _parentForward = FullCircle ? default : parentRotation * Vector3.forward;
                _minEdge = Edge(minYaw);
                _maxEdge = Edge(maxYaw);
                _wideArc = maxYaw - minYaw > 180f;
                _validArc = minYaw >= -180f && maxYaw <= 180f && minYaw < maxYaw;
            }

            private static Vector2 Edge(float yaw)
            {
                float radians = yaw * Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            }

            public bool IsInArc(Vector3 target, float dx, float dz, float distanceSquared)
            {
                int result = ToJobMount().Classify(dx, target.y - Offset.y, dz, distanceSquared);
                if (result != 0) return result > 0;
                return WeaponTargetSelector.TryCalculateAim(target, Offset, ParentRotation, Range,
                    MinYaw, MaxYaw, out _, out _);
            }

            public WeaponFacingSweepJob.Mount ToJobMount() => new WeaponFacingSweepJob.Mount
            {
                Offset = Offset, Right = _parentRight, Forward = _parentForward, MinEdge = _minEdge,
                MaxEdge = _maxEdge, RangeSquared = RangeSquared, InnerRangeSquared = _innerRangeSquared,
                Weight = Weight, Start = TargetStart, End = TargetEnd, FullCircle = FullCircle,
                WideArc = _wideArc, ValidArc = _validArc
            };
        }
    }
}
