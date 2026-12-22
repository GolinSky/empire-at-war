using System;
using System.Collections.Generic;
using System.Reflection;
using DG.Tweening;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Movement
{
    /// <summary>
    /// Plan Ship_Avoidance_NOrca, L4: the sandbox scenarios flown by the real route follower and movement player, steered
    /// by the real N:ORCA coordinator, with movement values read from the ShipData assets. Avoidance on vs off.
    /// </summary>
    [Category("Navigation")]
    public sealed class ShipAvoidanceScenarioTests
    {
        private const string EMPIRE = "Assets/Settings/Data/Ship/Empire/";
        private const string REPUBLIC = "Assets/Settings/Data/Ship/Republic/";
        private const float FRAME = 0.02f;
        private const float TIME_LIMIT = 240f;
        private const float MAP_HALF_SIZE = 3000f;
        // ShipMoveComponent.HEIGHT_TOLERANCE.
        private const float HEIGHT_TOLERANCE = 0.5f;
        // A pair overlaps when their hull boxes, shrunk to this share, still touch (grazing is not a collision).
        private const float OVERLAP_FRACTION = 0.9f;
        // Turning while slower than the pivot speed: one turn to the safe side is at most a half turn; more is the hull
        // spinning in place (battle 2026-12-11 17:36).
        private const float MAX_IN_PLACE_TURN_DEGREES = 180f;
        // One side lane: out, along, back, onto the route again, each corner with a settle.
        private const int MAX_TURN_REVERSALS = 6;
        // Same as the battle telemetry (ShipMovementTweenPlayer REVERSAL_EVENT_DEGREES).
        private const float REVERSAL_DEGREES = 5f;

        private readonly List<SimShip> _ships = new List<SimShip>();
        private bool _writeBattleLogFiles;
        private bool _detailedConsoleLogs;

        // The coordinator logs _avoidance.csv rows; outside a battle there is no telemetry file to write them to.
        [SetUp]
        public void SetUp()
        {
            _writeBattleLogFiles = DiagnosticsSwitches.WriteBattleLogFiles;
            _detailedConsoleLogs = DiagnosticsSwitches.DetailedConsoleLogs;
            DiagnosticsSwitches.Apply(false, _detailedConsoleLogs);
        }

        [TearDown]
        public void TearDown()
        {
            DisposeShips();
            DiagnosticsSwitches.Apply(_writeBattleLogFiles, _detailedConsoleLogs);
        }

        private void DisposeShips()
        {
            foreach (SimShip ship in _ships) ship.Dispose();
            _ships.Clear();
        }

        [Test]
        public void CorvettesHeadOn_PassWithoutOverlapOrSpin()
        {
            ShipData tartan = Load(EMPIRE + "TartanShipData.asset");
            Result on = Run(true, () =>
            {
                Add("Tartan A", tartan, new Vector2(-300f, 0f), new Vector2(300f, 0f));
                Add("Tartan B", tartan, new Vector2(300f, 0f), new Vector2(-300f, 0f));
            });

            AssertClean(on);
        }

        [Test]
        public void CapitalsHeadOn_PassWithoutOverlapOrSpin()
        {
            ShipData isd = Load(EMPIRE + "ISDIIShipData.asset");
            ShipData chimaera = Load(EMPIRE + "ChimaeraShipData.asset");
            Action build = () =>
            {
                Add("ISD II", isd, new Vector2(-600f, 0f), new Vector2(600f, 0f));
                Add("Chimaera", chimaera, new Vector2(600f, 0f), new Vector2(-600f, 0f));
            };
            Result off = Run(false, build);
            Result on = Run(true, build);

            Assert.That(on.OverlapSeconds, Is.LessThan(off.OverlapSeconds));
            AssertClean(on);
            // Each order is the other ship's start: it has left by then, so each ends there, not a slot short.
            foreach (SimShip ship in _ships)
                Assert.That(ship.MissedOrderBy, Is.LessThan(ship.NavigationRadius), ship.Name + "\n" + on.Report);
        }

        // The battle that spun (2026-12-11 17:36): two Star Destroyers ordered at each other from rest, close.
        [Test]
        public void StarDestroyersHeadOnFromRestClose_DoNotSpin()
        {
            ShipData tector = Load(EMPIRE + "TectorShipData.asset");
            ShipData imperator = Load(REPUBLIC + "ImperatorShipData.asset");
            Result on = Run(true, () =>
            {
                Add("Tector", tector, new Vector2(0f, -400f), new Vector2(0f, 250f));
                Add("Imperator", imperator, new Vector2(0f, 0f), new Vector2(0f, -600f));
            });

            AssertNoSpin(on);
            Assert.That(on.AllArrived, Is.True, on.Report);
        }

        [Test]
        public void CorvetteGroupsCrossing_OverlapLessThanWithoutAvoidance_NoSpin()
        {
            ShipData tartan = Load(EMPIRE + "TartanShipData.asset");
            Action build = () =>
            {
                AddBlock("East", tartan, new Vector2(-400f, 0f), new Vector2(800f, 0f));
                AddBlock("North", tartan, new Vector2(0f, -400f), new Vector2(0f, 800f));
            };
            Result off = Run(false, build);
            Result on = Run(true, build);

            Assert.That(on.OverlapSeconds, Is.LessThan(off.OverlapSeconds), on.Report);
            Assert.That(on.AllArrived, Is.True, on.Report);
            AssertNoSpin(on);
        }

        [Test]
        public void HeavyCruisersAcrossCapital_PassWithoutOverlapOrSpin()
        {
            ShipData isd = Load(EMPIRE + "ISDIIShipData.asset");
            ShipData gladiator = Load(EMPIRE + "GladiatorShipData.asset");
            Result on = Run(true, () =>
            {
                Add("ISD II", isd, new Vector2(-500f, 0f), new Vector2(500f, 0f));
                AddColumn("Gladiator", gladiator, 4);
            });

            AssertClean(on);
        }

        [Test]
        public void ShipsOnOtherHeights_FlyExactlyAsWithAvoidanceOff()
        {
            ShipData isd = Load(EMPIRE + "ISDIIShipData.asset");
            ShipData tartan = Load(EMPIRE + "TartanShipData.asset");
            Assume.That(SharesLayer(isd, tartan), Is.False, "The data no longer puts these ships on different layers.");
            Action build = () =>
            {
                Add("ISD II", isd, new Vector2(-300f, 0f), new Vector2(500f, 0f));
                AddColumn("Tartan", tartan, 6);
            };
            Result off = Run(false, build);
            Result on = Run(true, build);

            Assert.That(on.FinalPositions, Is.EqualTo(off.FinalPositions));
        }

        // Plan Ship_Height_Separation HS4: a save can hold two hulls inside each other; loaded ships skip landing clearance.
        [Test]
        public void LoadedInsideEachOther_OneShiftsClearOfTheOther()
        {
            ShipData isd = Load(EMPIRE + "ISDIIShipData.asset");
            Stand("Yields", isd, Vector2.zero);
            Stand("Stays", isd, new Vector2(0f, 0.5f * isd.HullHalfLength));

            RunStanding(true, 20f);

            Assert.That(_ships[0].HeightOffset, Is.Not.EqualTo(0f));
            Assert.That(_ships[1].HeightOffset, Is.EqualTo(0f), "Only one of the two shifts.");
            Assert.That(_ships[0].NavigationHullSpan.Overlaps(_ships[1].NavigationHullSpan), Is.False);
        }

        [Test]
        public void LoadedWhileShifted_KeepsItsHeightWhileTheOtherHullStaysUnderIt()
        {
            ShipData isd = Load(EMPIRE + "ISDIIShipData.asset");
            float offset = isd.HullTop - isd.HullBottom + ShipHeightSeparation.SEPARATION_MARGIN;
            Stand("Shifted", isd, Vector2.zero, offset);
            Stand("Under it", isd, new Vector2(0f, 0.5f * isd.HullHalfLength));

            RunStanding(true, 5f);

            Assert.That(_ships[0].HeightOffset, Is.EqualTo(offset).Within(0.01f));
            Assert.That(_ships[1].HeightOffset, Is.EqualTo(0f));
        }

        // The base place is free, or height separation is off (it then releases every shifted ship once).
        [TestCase(true)]
        [TestCase(false)]
        public void LoadedWhileShifted_Alone_ReturnsToBaseHeight(bool heightSeparation)
        {
            ShipData isd = Load(EMPIRE + "ISDIIShipData.asset");
            Stand("Shifted", isd, Vector2.zero, isd.HullTop - isd.HullBottom);

            RunStanding(heightSeparation, 20f);

            Assert.That(_ships[0].HeightOffset, Is.EqualTo(0f));
        }

        [Test]
        public void StandingShipTurnsIntoItsNeighbour_TheNeighbourLeavesTheHeightBeforeTheHullsTouch()
        {
            ShipData isd = Load(EMPIRE + "ISDIIShipData.asset");
            Stand("Neighbour", isd, Vector2.zero);
            Stand("Turning", isd, new Vector2(2f * isd.HullHalfWidth + 10f, 0f));
            _ships[1].TurnToward(Vector3.right);

            bool touchedUnshifted = false;
            RunStanding(true, 60f, () => touchedUnshifted |= _ships[0].HeightOffsetTarget == 0f &&
                ShipHullBox.Overlaps(_ships[0].Hull(1f), _ships[1].Hull(1f)));

            Assert.That(touchedUnshifted, Is.False);
            Assert.That(ShipHullBox.Overlaps(_ships[0].Hull(1f), _ships[1].Hull(1f)), Is.True,
                "The turn must end over the neighbour, or the test proves nothing.");
            Assert.That(_ships[0].NavigationHullSpan.Overlaps(_ships[1].NavigationHullSpan), Is.False);
            Assert.That(_ships[1].HeightOffset, Is.EqualTo(0f));
        }

        // Steps standing ships only: no routes, no orders.
        private void RunStanding(bool heightSeparation, float seconds, Action stepped = null)
        {
            var clock = new BattleClock(new SkirmishStateModel());
            var service = new ShipNavigationService(new NoMapObstacles(), new TestHazards(),
                new OfflineSession(TestPlayers.Human), clock) { IsHeightSeparationEnabled = heightSeparation };
            try
            {
                foreach (SimShip ship in _ships) service.Register(ship, ship.NavigationPosition);
                for (float time = 0f; time < seconds; time += FRAME)
                {
                    clock.Restore(time);
                    service.TickAvoidance();
                    foreach (SimShip ship in _ships) ship.Step(FRAME);
                    stepped?.Invoke();
                }
            }
            finally
            {
                service.Dispose();
            }
        }

        // A ship standing at a place, facing north, loaded with a height offset. Equal hulls: the first one added yields.
        private void Stand(string name, ShipData data, Vector2 position, float savedOffset = 0f) =>
            _ships.Add(new SimShip(name, data, position, position, savedOffset));

        private void AssertClean(Result result)
        {
            Assert.That(result.OverlapSeconds, Is.EqualTo(0f), result.Report);
            Assert.That(result.AllArrived, Is.True, result.Report);
            AssertNoSpin(result);
        }

        private static void AssertNoSpin(Result result)
        {
            Assert.That(result.MaxInPlaceTurn, Is.LessThanOrEqualTo(MAX_IN_PLACE_TURN_DEGREES), result.Report);
            Assert.That(result.MaxReversals, Is.LessThanOrEqualTo(MAX_TURN_REVERSALS), result.Report);
        }

        // The battle's navigation service plans every route (blockers, hull detours, slots) and steps speed planning; the
        // ships fly with the real movement player.
        private Result Run(bool avoidance, Action build)
        {
            DisposeShips();
            build();
            var trace = new TraceView();
            var clock = new BattleClock(new SkirmishStateModel());
            var service = new ShipNavigationService(new NoMapObstacles(), new TestHazards(),
                new OfflineSession(TestPlayers.Human), clock)
            {
                IsAvoidanceEnabled = avoidance,
                AvoidanceDebugView = avoidance ? trace : null
            };
            Vector2Range mapRange = MapRange(MAP_HALF_SIZE);
            try
            {
                foreach (SimShip ship in _ships) service.Register(ship, ship.NavigationPosition);
                // Every ship ordered on the same frame (ShipMoveComponent.SetTargetPosition notes each order): the plan
                // queue plans them in turn.
                foreach (SimShip ship in _ships)
                    if (!ship.Arrived) service.NoteQueuedOrder(ship);
                foreach (SimShip ship in _ships) ship.Plan(service, mapRange, false);
                float overlap = 0f;
                float time = 0f;
                for (; time < TIME_LIMIT && !AllSettled(); time += FRAME)
                {
                    clock.Restore(time);
                    service.TickAvoidance();
                    foreach (SimShip ship in _ships) ship.PlanIfDue(service, mapRange);
                    bool eventful = false;
                    foreach (ShipAvoidanceDebugShip ship in trace.Ships)
                        eventful |= ship.State == ShipAvoidanceDebugState.Blocked ||
                            ship.State == ShipAvoidanceDebugState.Rerouted;
                    if (avoidance && (Mathf.Repeat(time, 5f) < FRAME || eventful && Mathf.Repeat(time, 0.2f) < FRAME))
                    {
                        var line = new System.Text.StringBuilder($"TRACE t={time:F0}");
                        for (int i = 0; i < _ships.Count; i++)
                            line.Append($" | {_ships[i].Name} ({trace.Ships[i].Hull.Center.x:F0},{trace.Ships[i].Hull.Center.y:F0}) v={_ships[i].NavigationCurrentSpeed:F1} {trace.Ships[i].State}{_ships[i].Flags} {trace.Ships[i].Note}");
                        TestContext.WriteLine(line.ToString());
                    }
                    foreach (SimShip ship in _ships) ship.Step(FRAME);
                    overlap += OverlappingShips() * FRAME;
                }
                return new Result(avoidance, time, overlap, _ships);
            }
            finally
            {
                service.Dispose();
            }
        }

        // Arrived, or stopped for good by a stationary plan (a failure the result reports).
        private bool AllSettled()
        {
            foreach (SimShip ship in _ships)
            {
                if (!ship.Arrived && !ship.IsStranded) return false;
            }
            return true;
        }

        private static Vector2Range MapRange(float halfSize)
        {
            var range = new Vector2Range();
            Type type = typeof(Vector2Range).BaseType;
            type.GetField("<Min>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(range, new Vector2(-halfSize, -halfSize));
            type.GetField("<Max>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(range, new Vector2(halfSize, halfSize));
            return range;
        }

        private sealed class NoMapObstacles : IMapObstacleContactProvider
        {
            public float FloorHeight => float.NegativeInfinity;
            public void CopyContacts(List<ObstacleContact> destination) => destination.Clear();
        }

        private int OverlappingShips()
        {
            int count = 0;
            for (int i = 0; i < _ships.Count; i++)
            {
                for (int j = 0; j < _ships.Count; j++)
                {
                    if (i == j || !SharesLayer(_ships[i].Data, _ships[j].Data)) continue;
                    if (ShipHullBox.Overlaps(_ships[i].Hull(OVERLAP_FRACTION), _ships[j].Hull(OVERLAP_FRACTION)))
                    {
                        count++;
                        break;
                    }
                }
            }
            return count;
        }

        private static bool SharesLayer(IShipMoveData a, IShipMoveData b) =>
            a.Height + a.HullBottom < b.Height + b.HullTop && b.Height + b.HullBottom < a.Height + a.HullTop;

        private void Add(string name, ShipData data, Vector2 start, Vector2 destination) =>
            _ships.Add(new SimShip(name, data, start, destination));

        // 3 x 2 ships flying side by side.
        private void AddBlock(string name, ShipData data, Vector2 center, Vector2 travel)
        {
            float spacing = data.NavigationRadius * 3f;
            Vector2 forward = travel.normalized;
            var side = new Vector2(forward.y, -forward.x);
            for (int row = 0; row < 2; row++)
            {
                for (int file = -1; file <= 1; file++)
                {
                    Vector2 start = center - forward * (row * spacing) + side * (file * spacing);
                    Add(name + " " + row + file, data, start, start + travel);
                }
            }
        }

        // Ships in a line ahead, flying north across the x axis.
        private void AddColumn(string name, ShipData data, int count)
        {
            float spacing = data.NavigationRadius * 3f;
            for (int i = 0; i < count; i++)
            {
                var start = new Vector2(0f, -700f - i * spacing);
                Add(name + " " + i, data, start, start + new Vector2(0f, 1400f));
            }
        }

        private static ShipData Load(string path)
        {
            ShipData data = AssetDatabase.LoadAssetAtPath<ShipData>(path);
            Assert.That(data, Is.Not.Null, path);
            return data;
        }

        private sealed class TraceView : IShipAvoidanceDebugView
        {
            public readonly List<ShipAvoidanceDebugShip> Ships = new List<ShipAvoidanceDebugShip>();

            public void Draw(IReadOnlyList<ShipAvoidanceDebugShip> ships)
            {
                Ships.Clear();
                Ships.AddRange(ships);
            }

            public void Hide() { }
        }

        private sealed class Result
        {
            public readonly float OverlapSeconds;
            public readonly bool AllArrived;
            public readonly float MaxInPlaceTurn;
            public readonly int MaxReversals;
            public readonly Vector3[] FinalPositions;
            public readonly string Report;

            public Result(bool avoidance, float time, float overlapSeconds, List<SimShip> ships)
            {
                OverlapSeconds = overlapSeconds;
                AllArrived = true;
                FinalPositions = new Vector3[ships.Count];
                var report = new System.Text.StringBuilder();
                report.AppendFormat("avoidance={0} time={1:F1}s overlap={2:F1} ship-s", avoidance ? "on" : "off", time,
                    overlapSeconds);
                for (int i = 0; i < ships.Count; i++)
                {
                    SimShip ship = ships[i];
                    AllArrived &= ship.Arrived;
                    MaxInPlaceTurn = Mathf.Max(MaxInPlaceTurn, ship.InPlaceTurn);
                    MaxReversals = Math.Max(MaxReversals, ship.Reversals);
                    FinalPositions[i] = ship.NavigationPosition;
                    report.AppendFormat("\n  {0}: arrived={1} missed={5:F0} turned={2:F0}° inPlace={3:F0}° reversals={4}",
                        ship.Name, ship.Arrived, ship.TotalTurn, ship.InPlaceTurn, ship.Reversals, ship.MissedOrderBy);
                }
                Report = report.ToString();
                TestContext.WriteLine(Report);
            }
        }

        private sealed class SimShip : IShipAvoidanceAgent, IDisposable
        {
            public readonly string Name;
            public readonly ShipData Data;
            private readonly GameObject _root;
            private readonly ShipMovementTweenPlayer _motion;
            // Height offset only; the root stays at base height.
            private readonly ShipMoveModel _model;
            private readonly Vector3 _destination;
            private int _turnSide;
            private float _turnThisSide;
            private bool _isRerouteDue;
            private bool _isDeferred;
            private bool _isPlanDue;

            public bool Arrived { get; private set; }
            /// <summary>A stationary plan stopped the ship short of its order.</summary>
            public bool IsStranded { get; private set; }
            public float TotalTurn { get; private set; }
            public float InPlaceTurn { get; private set; }
            public int Reversals { get; private set; }

            public SimShip(string name, ShipData data, Vector2 start, Vector2 destination, float savedOffset = 0f)
            {
                Name = name;
                Data = data;
                _model = new ShipMoveModel(data, new CombatModifiers());
                _model.RestoreHeight(data.Height + savedOffset);
                var position = new Vector3(start.x, data.Height, start.y);
                var end = new Vector3(destination.x, data.Height, destination.y);
                _destination = end;
                Vector3 facing = end - position;
                _root = new GameObject(name);
                _root.transform.SetPositionAndRotation(position,
                    Quaternion.LookRotation(facing.sqrMagnitude > 0f ? facing : Vector3.forward));
                var body = new GameObject("Body");
                body.transform.SetParent(_root.transform, false);
                _motion = new ShipMovementTweenPlayer(_root.transform, _root.AddComponent<LineRenderer>(), Ease.Linear);
                Arrived = facing.sqrMagnitude <= 0f;
            }

            // ShipMoveComponent.Plan without hyperspace arrival, anchors and the arrival correction.
            public void Plan(ShipNavigationService service, Vector2Range mapRange, bool preserveCourse)
            {
                if (Arrived) return;
                bool isReroute = _isRerouteDue;
                _isRerouteDue = false;
                ShipNavigationPlan plan = service.Plan(this, _root.transform.forward, _destination,
                    Array.Empty<ObstacleContact>(), HEIGHT_TOLERANCE, NavigationRadius, mapRange,
                    preserveCourse && _motion.CurrentPathTangent.HasValue);
                if (isReroute && plan.IsShipBlocked && _motion.HasRoute && !plan.IsStationary) return;
                if (plan.IsStationary)
                {
                    _motion.StopPath();
                    service.Stop(this);
                    IsStranded = true;
                    return;
                }
                if (plan.IsDeferred)
                {
                    _isDeferred = true;
                    return;
                }
                _motion.PlayPath(plan, Data.Speed, Data.RotationSpeed, Data.TurnAcceleration,
                    () =>
                    {
                        // A deferred order is planned once the current route ends, as ShipMoveComponent does.
                        if (_isDeferred)
                        {
                            _isDeferred = false;
                            _isPlanDue = true;
                            return;
                        }
                        Arrived = true;
                    });
            }

            /// <summary>Plans asked since the last frame: a T6 rebuild (keeps its course) or a deferred order.</summary>
            public void PlanIfDue(ShipNavigationService service, Vector2Range mapRange)
            {
                if (_isRerouteDue) Plan(service, mapRange, true);
                else if (_isPlanDue)
                {
                    _isPlanDue = false;
                    Plan(service, mapRange, false);
                }
            }

            public Vector3 NavigationPosition => _root.transform.position;
            /// <summary>Planar distance from the ordered destination.</summary>
            public float MissedOrderBy => PlanarGeometry.Distance(NavigationPosition, _destination);
            public float NavigationHeight => Data.Height;
            public ShipHullSpan NavigationHullSpan => NavigationBaseHullSpan.Shifted(_model.HeightOffset);
            public ShipHullSpan NavigationBaseHullSpan =>
                new ShipHullSpan(Data.Height + Data.HullBottom, Data.Height + Data.HullTop);
            public ShipHullSpan SweptHullSpan => NavigationBaseHullSpan.Union(NavigationHullSpan)
                .Union(NavigationBaseHullSpan.Shifted(_model.HeightOffsetTarget));
            public float HeightOffset => _model.HeightOffset;
            public float HeightOffsetTarget => _model.HeightOffsetTarget;
            public float NavigationRadius => Mathf.Max(Data.NavigationRadius, ShipMoveComponent.MINIMUM_NAVIGATION_RADIUS);
            // Each scenario ship has its own order: they plan around each other.
            public int OrderGroup => 0;
            public long EntityId => 0L;
            public ShipGroupFormation OrderFormation => default;
            public float ClimbRate => Data.ClimbRate;
            public float HullHalfLength => Data.HullHalfLength;
            public float HullHalfWidth => Data.HullHalfWidth;

            public ShipHullBox Hull(float scale)
            {
                Vector3 position = NavigationPosition;
                Vector3 forward = _root.transform.forward;
                return new ShipHullBox(new Vector2(position.x, position.z), new Vector2(forward.x, forward.z).normalized,
                    HullHalfLength * scale, HullHalfWidth * scale);
            }
            public float NavigationSpeed => Data.Speed;
            public float NavigationCurrentSpeed => _motion.CurrentSpeed;
            public float NavigationRotationSpeed => Data.RotationSpeed;
            public bool IgnoresMapObstacles => false;

            // ShipMoveComponent.TryGetAvoidanceState without anchors and ion.
            public bool TryGetAvoidanceState(out ShipAvoidanceState state)
            {
                bool hasRoute = _motion.HasRoute;
                bool isFlying = hasRoute && !_motion.IsBraking && !_motion.IsTurningToRoute;
                state = new ShipAvoidanceState(_motion.AvoidanceRevision, isFlying, _root.transform.forward,
                    _motion.CurrentSpeed, _motion.RouteSpeed, _motion.RouteAcceleration, _motion.ActiveRoute,
                    hasRoute ? _motion.RouteDistance : 0f, isTurningInPlace: _motion.IsTurningToRoute ||
                        !hasRoute && Mathf.Abs(_motion.AngularVelocity) >= 1f);
                return true;
            }

            public void SetSpeedPlan(int revision, ShipSpeedProfile profile) => _motion.SetSpeedPlan(revision, profile);

            public void SetHeightOffsetTarget(float target) => _model.SetHeightOffsetTarget(target);

            /// <summary>Turns on the spot, as a standing ship does toward its target.</summary>
            public void TurnToward(Vector3 direction) =>
                _motion.PlayLookAt(direction, Data.RotationSpeed, Data.TurnAcceleration);

            // Trace: why a ship does not plan (pivoting, braking, no route).
            public string Flags => $" yaw={_root.transform.eulerAngles.y:F0}" + (_motion.IsTurningToRoute ? " pivot" : "") + (_motion.IsBraking ? " brake" : "") +
                (_motion.HasRoute ? "" : " noRoute") + (Reroutes > 0 ? $" reroutes={Reroutes}" : "") +
                (IsStranded ? " stranded" : "");

            // ShipMoveComponent.Reroute (T6): the same destination planned again next frame, keeping the course.
            public void Reroute(int revision)
            {
                if (revision != _motion.AvoidanceRevision || !_motion.HasRoute) return;
                _isRerouteDue = true;
                Reroutes++;
            }

            public int Reroutes { get; private set; }

            public void Step(float deltaTime)
            {
                float yawBefore = _root.transform.eulerAngles.y;
                bool wasMoving = _motion.HasRoute;
                _motion.Tick(deltaTime);
                _model.StepHeightOffset(deltaTime);
                // Yaw only (the root never pitches or rolls). Quaternion.Angle reads a turn under ~0.08° per frame as 0:
                // slow turns, slow spins too, went uncounted.
                float signedTurn = Mathf.DeltaAngle(yawBefore, _root.transform.eulerAngles.y);
                float turned = Mathf.Abs(signedTurn);
                TotalTurn += turned;
                if (wasMoving && _motion.CurrentSpeed <= ShipPursuitFollower.PIVOT_SPEED) InPlaceTurn += turned;
                // A reversal: the turn changes side after at least REVERSAL_DEGREES one way (steering noise is less).
                if (Mathf.Abs(signedTurn) < Mathf.Epsilon) return;
                int side = signedTurn > 0f ? 1 : -1;
                if (side != _turnSide)
                {
                    if (_turnSide != 0 && _turnThisSide >= REVERSAL_DEGREES) Reversals++;
                    _turnSide = side;
                    _turnThisSide = 0f;
                }
                _turnThisSide += Mathf.Abs(signedTurn);
            }

            public void Dispose()
            {
                _motion.Release();
                Object.DestroyImmediate(_root);
            }
        }
    }
}
