using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Picks the own units a new ship spawns beside (round 5 E1d, round 6 G3): ships landed this tick first, then
    /// every candidate by distance to the ship's task (kind only breaks ties); the spawn beacon leads only within
    /// <see cref="BEACON_LEAD_RADIUS"/> of the nearest other candidate. Rejected: a unit with a known hostile ship,
    /// platform, satellite or station within <see cref="HOSTILE_CLEAR_RADIUS"/>; a deep unit (nearer a hostile station
    /// or relay than any own one) without <see cref="DEEP_ESCORT_SHIPS"/> own ships near; for a capital, any unit
    /// without <see cref="CAPITAL_ESCORT_SHIPS"/> own ships near. Ships move away from the known hostile ships' center,
    /// else from the map center. A planned attack wave (<see cref="CollectPlannedWave"/>, W68) skips both escort filters.
    /// P6 (user 2026-12-05): a pathfinder holding its staging point for the same task (within
    /// <see cref="BEACON_LEAD_RADIUS"/>) leads every other anchor, landed ships included; it skips the deep escort filter
    /// (it stands there alone by design) but keeps the hostile clearance and the capital escort rule.
    /// </summary>
    public sealed class EnemyForwardSpawnAnchors : IEnemyForwardSpawnAnchors
    {
        public const float HOSTILE_CLEAR_RADIUS = 800f;
        public const int MAX_ANCHORS = 3;
        public const float BEACON_LEAD_RADIUS = 1000f;
        public const float ESCORT_RADIUS = 600f;
        public const int DEEP_ESCORT_SHIPS = 3;
        public const int CAPITAL_ESCORT_SHIPS = 4;
        public const float FLANK_TASK_RADIUS = 2500f;
        public const float FLANK_FIGHT_RADIUS = 1500f;
        public const int FLANK_MIN_SHIPS = 3;

        public const int LANDED = 0;
        public const int BEACON = 1;
        public const int WING = 2;
        public const int SHIP = 3;
        public const int STRUCTURE = 4;
        public const int PATHFINDER = 5;

        private static readonly string[] KINDS = { "landed", "beacon", "wing", "ship", "structure", "pathfinder" };
        private static readonly Vector3[] NO_LANDED_SHIPS = new Vector3[0];

        private readonly AiWorldSnapshot _world;
        private readonly HostileIntelModel _intel;
        private readonly IPlayerRoster _players;
        private readonly IMapModelObserver _map;
        private readonly IEnemySquadronCommander _squadrons;
        private readonly IReinforcementZoneSource _zones;
        private readonly IVisionService _vision;
        private readonly PlayerSlot _owner;
        private readonly List<Vector3> _hostileShips = new List<Vector3>();
        private readonly AnchorPicture _picture = new AnchorPicture();

        public EnemyForwardSpawnAnchors(AiWorldSnapshot world, TeamIntelRegistry intel, IPlayerRoster players,
            IMapModelObserver map, IEnemySquadronCommander squadrons, IReinforcementZoneSource zones,
            IVisionService vision, PlayerSlot owner)
        {
            _world = world;
            _intel = intel.Get(owner.Team);
            _players = players;
            _map = map;
            _squadrons = squadrons;
            _zones = zones;
            _vision = vision;
            _owner = owner;
        }

        /// <param name="landedShips">Ships placed earlier in this tick, not yet in the world snapshot.</param>
        /// <param name="capital">The ship is an assault capital: it needs an escorted anchor.</param>
        public bool Collect(Vector3 task, IReadOnlyList<Vector3> landedShips, bool capital,
            List<ForwardSpawnAnchor> anchors, out Vector3 awayFrom)
        {
            FillPicture(landedShips, task, true, out awayFrom);
            return Select(_picture, task, capital, anchors);
        }

        /// <summary>
        /// Flank landing (user 2026-12-07: "never seen the AI spawn ships behind my armada that fights its front"):
        /// own and allied ships (a team station counts as <see cref="FLANK_MIN_SHIPS"/>) within
        /// <see cref="FLANK_TASK_RADIUS"/> of the task with a known hostile ship within <see cref="FLANK_FIGHT_RADIUS"/>,
        /// nearest the task first; at least <see cref="FLANK_MIN_SHIPS"/>.
        /// <paramref name="enemyCenter"/>: center of the hostile ships near those fighters.
        /// </summary>
        public bool CollectFlank(Vector3 task, List<Vector3> fighters, out Vector3 enemyCenter)
        {
            fighters.Clear();
            enemyCenter = default;
            CollectHostileShips(BattleClock.CurrentElapsed);
            if (_hostileShips.Count == 0)
            {
                return false;
            }

            Vector3 fightSum = Vector3.zero;
            // User 2026-12-07: the team's fight counts, allied ships included; a besieged team station anchors the
            // fight like FLANK_MIN_SHIPS ships, so a wave can land behind the armada that sieges it.
            foreach (PlayerSlot player in _players.Players)
            {
                if (player.Id != _owner.Id && !_players.IsAllied(player.Id, _owner.Id))
                {
                    continue;
                }

                IReadOnlyList<AiWorldSnapshot.Entry> owned = _world.GetOwnedUnits(player.Id);
                for (int i = 0; i < owned.Count; i++)
                {
                    AiWorldSnapshot.Entry entry = owned[i];
                    if (!entry.UnitTypeId.IsShip && !entry.IsPlayerBase ||
                        EnemyZoneGeometry.PlanarDistanceSquared(entry.Position, task) > FLANK_TASK_RADIUS * FLANK_TASK_RADIUS ||
                        !HasHostileShipWithin(entry.Position, FLANK_FIGHT_RADIUS))
                    {
                        continue;
                    }

                    int weight = entry.IsPlayerBase ? FLANK_MIN_SHIPS : 1;
                    for (int w = 0; w < weight; w++)
                    {
                        fighters.Add(entry.Position);
                    }

                    fightSum += entry.Position * weight;
                }
            }
            if (fighters.Count < FLANK_MIN_SHIPS)
            {
                return false;
            }

            Vector3 fight = fightSum / fighters.Count;
            Vector3 hostileSum = Vector3.zero;
            int hostiles = 0;
            foreach (Vector3 ship in _hostileShips)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(ship, fight) > 4f * FLANK_FIGHT_RADIUS * FLANK_FIGHT_RADIUS)
                {
                    continue;
                }

                hostileSum += ship;
                hostiles++;
            }
            if (hostiles == 0)
            {
                return false;
            }

            enemyCenter = hostileSum / hostiles;
            fighters.Sort((left, right) => EnemyZoneGeometry.PlanarDistanceSquared(left, task)
                .CompareTo(EnemyZoneGeometry.PlanarDistanceSquared(right, task)));
            return true;
        }

        private bool HasHostileShipWithin(Vector3 position, float radius)
        {
            foreach (Vector3 ship in _hostileShips)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(ship, position) <= radius * radius)
                {
                    return true;
                }
            }

            return false;
        }

        public bool CollectPlannedWave(Vector3 task, IReadOnlyList<Vector3> landedShips,
            List<ForwardSpawnAnchor> anchors, out Vector3 awayFrom)
        {
            FillPicture(landedShips, task, true, out awayFrom);
            return Select(_picture, task, false, anchors, plannedWave: true);
        }

        public bool IsFarTask(Vector3 task)
        {
            FillPicture(NO_LANDED_SHIPS, task, false, out _);
            return IsFar(_picture, task);
        }

        /// <summary>
        /// P6 far task: no anchor that a normal (non-capital) drop would accept stands within
        /// <see cref="BEACON_LEAD_RADIUS"/> of the task. Battle 145834: ships of every anchor kind spawned more than 2000
        /// from their rally point (ship 21% … landed 44%). A pathfinder never counts, so it does not end its own task.
        /// </summary>
        internal static bool IsFar(AnchorPicture picture, Vector3 task)
        {
            foreach ((Vector3 position, int kind) in picture.Candidates)
            {
                if (kind != PATHFINDER && !IsRejected(picture, position, kind, false, false) &&
                    EnemyZoneGeometry.PlanarDistanceSquared(position, task) <= BEACON_LEAD_RADIUS * BEACON_LEAD_RADIUS)
                {
                    return false;
                }
            }

            return true;
        }

        private void FillPicture(IReadOnlyList<Vector3> landedShips, Vector3 task, bool withPathfinder, out Vector3 awayFrom)
        {
            _picture.Clear();
            CollectHostileShips(BattleClock.CurrentElapsed);
            awayFrom = GetAwayPoint();
            CollectHostiles();
            CollectFronts();

            // P6: the pathfinder serves only the task it staged for.
            if (withPathfinder && _squadrons.TryGetPathfinder(out Vector3 pathfinder, out Vector3 pathfinderTask) &&
                EnemyZoneGeometry.PlanarDistanceSquared(pathfinderTask, task) <= BEACON_LEAD_RADIUS * BEACON_LEAD_RADIUS)
            {
                _picture.Candidates.Add((pathfinder, PATHFINDER));
            }

            if (_squadrons.TryGetSpawnBeacon(out Vector3 beacon))
            {
                _picture.Candidates.Add((beacon, BEACON));
            }

            IReadOnlyList<AiWorldSnapshot.Entry> owned = _world.GetOwnedUnits(_owner.Id);
            for (int i = 0; i < owned.Count; i++)
            {
                AiWorldSnapshot.Entry entry = owned[i];
                if (entry.UnitTypeId.IsSquadron)
                {
                    _picture.Candidates.Add((entry.Position, WING));
                }
                else if (entry.UnitTypeId.IsShip && !entry.IsPlayerBase)
                {
                    _picture.Candidates.Add((entry.Position, SHIP));
                    _picture.OwnShips.Add(entry.Position);
                }
            }
            for (int i = 0; i < landedShips.Count; i++)
            {
                _picture.Candidates.Add((landedShips[i], LANDED));
                _picture.OwnShips.Add(landedShips[i]);
            }
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _world.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                if (structures[i].Owner == _owner.Id)
                {
                    _picture.Candidates.Add((structures[i].Position, STRUCTURE));
                }
            }
        }

        /// <summary>The ranking and rejection rules on plain positions.</summary>
        /// <param name="plannedWave">A planned attack wave (W68): no deep or capital escort filter.</param>
        internal static bool Select(AnchorPicture picture, Vector3 task, bool capital, List<ForwardSpawnAnchor> anchors,
            bool plannedWave = false)
        {
            anchors.Clear();
            List<(Vector3 Position, int Kind, float Distance)> ranked = picture.Ranked;
            ranked.Clear();
            for (int i = 0; i < picture.Candidates.Count; i++)
            {
                (Vector3 position, int kind) = picture.Candidates[i];
                if (IsRejected(picture, position, kind, capital, plannedWave))
                {
                    continue;
                }

                ranked.Add((position, kind, EnemyZoneGeometry.PlanarDistanceSquared(position, task)));
            }

            // Landed ships first, then by distance to the task; kind breaks ties.
            ranked.Sort((a, b) =>
            {
                bool aLanded = a.Kind == LANDED;
                bool bLanded = b.Kind == LANDED;
                if (aLanded != bLanded)
                {
                    return aLanded ? -1 : 1;
                }

                int byDistance = a.Distance.CompareTo(b.Distance);
                return byDistance != 0 ? byDistance : a.Kind.CompareTo(b.Kind);
            });
            PromoteBeacon(ranked);
            PromotePathfinder(ranked);
            for (int i = 0; i < ranked.Count && anchors.Count < MAX_ANCHORS; i++)
            {
                anchors.Add(new ForwardSpawnAnchor(ranked[i].Position, KINDS[ranked[i].Kind]));
            }

            return anchors.Count > 0;
        }

        /// <summary>P6: the pathfinder holds a staging point picked for this task, so it leads every other anchor.</summary>
        private static void PromotePathfinder(List<(Vector3 Position, int Kind, float Distance)> ranked)
        {
            int pathfinder = ranked.FindIndex(entry => entry.Kind == PATHFINDER);
            if (pathfinder <= 0)
            {
                return;
            }

            var entry = ranked[pathfinder];
            ranked.RemoveAt(pathfinder);
            ranked.Insert(0, entry);
        }

        /// <summary>The beacon leads only when it stands within <see cref="BEACON_LEAD_RADIUS"/> of the best other anchor.</summary>
        private static void PromoteBeacon(List<(Vector3 Position, int Kind, float Distance)> ranked)
        {
            int beacon = ranked.FindIndex(entry => entry.Kind == BEACON);
            if (beacon <= 0)
            {
                return;
            }

            int first = ranked[0].Kind == LANDED ? -1 : 0;
            if (first < 0 || EnemyZoneGeometry.PlanarDistanceSquared(ranked[beacon].Position, ranked[first].Position) >
                BEACON_LEAD_RADIUS * BEACON_LEAD_RADIUS)
            {
                return;
            }

            var entry = ranked[beacon];
            ranked.RemoveAt(beacon);
            ranked.Insert(0, entry);
        }

        private static bool IsRejected(AnchorPicture picture, Vector3 position, int kind, bool capital, bool plannedWave)
        {
            foreach (Vector3 hostile in picture.Hostiles)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(hostile, position) <= HOSTILE_CLEAR_RADIUS * HOSTILE_CLEAR_RADIUS)
                {
                    return true;
                }
            }

            if (plannedWave)
            {
                return false;
            }

            int escorts = CountWithin(picture.OwnShips, position, ESCORT_RADIUS);
            if (capital && escorts < CAPITAL_ESCORT_SHIPS)
            {
                return true;
            }

            return kind != PATHFINDER && IsDeep(picture, position) && escorts < DEEP_ESCORT_SHIPS;
        }

        /// <summary>Nearer a hostile station or relay than any own station or relay.</summary>
        private static bool IsDeep(AnchorPicture picture, Vector3 position)
        {
            float hostile = NearestSquared(picture.HostileFronts, position);
            return hostile < NearestSquared(picture.OwnFronts, position);
        }

        private static float NearestSquared(List<Vector3> points, Vector3 position)
        {
            float nearest = float.PositiveInfinity;
            foreach (Vector3 point in points)
            {
                nearest = Mathf.Min(nearest, EnemyZoneGeometry.PlanarDistanceSquared(point, position));
            }

            return nearest;
        }

        private static int CountWithin(List<Vector3> points, Vector3 position, float radius)
        {
            int count = 0;
            foreach (Vector3 point in points)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(point, position) <= radius * radius)
                {
                    count++;
                }
            }

            return count;
        }

        private void CollectHostileShips(float now)
        {
            _hostileShips.Clear();
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.UnitTypeId.IsShip && _players.IsHostile(_owner.Id, sighting.Owner) &&
                    _intel.GetConfidence(sighting, now) > 0f)
                {
                    _hostileShips.Add(ToVector(sighting.Position));
                }
            }
        }

        /// <summary>Known hostile ships, armed structures seen or remembered, and every hostile station.</summary>
        private void CollectHostiles()
        {
            _picture.Hostiles.AddRange(_hostileShips);
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _world.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (entry.IsMiningFacility || !_players.IsHostile(_owner.Id, entry.Owner))
                {
                    continue;
                }

                if (_vision.IsVisible(_owner.Id, entry.Entity))
                {
                    _intel.RememberStructure(entry.Id);
                }
                else if (!_intel.IsStructureKnown(entry.Id))
                {
                    continue;
                }

                _picture.Hostiles.Add(entry.Position);
            }
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _world.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (_players.IsHostile(_owner.Id, bases[i].Owner))
                {
                    _picture.Hostiles.Add(bases[i].Position);
                }
            }
        }

        private void CollectFronts()
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _world.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (_players.IsAllied(_owner.Id, bases[i].Owner))
                {
                    _picture.OwnFronts.Add(bases[i].Position);
                }
                else if (_players.IsHostile(_owner.Id, bases[i].Owner))
                {
                    _picture.HostileFronts.Add(bases[i].Position);
                }
            }
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (_players.IsAllied(_owner.Id, zone.Owner))
                {
                    _picture.OwnFronts.Add(zone.Center);
                }
                else if (_players.IsHostile(_owner.Id, zone.Owner))
                {
                    _picture.HostileFronts.Add(zone.Center);
                }
            }
        }

        private Vector3 GetAwayPoint()
        {
            if (_hostileShips.Count == 0)
            {
                Vector2 center = (_map.SizeRange.Min + _map.SizeRange.Max) * 0.5f;
                return new Vector3(center.x, 0f, center.y);
            }
            Vector3 sum = Vector3.zero;
            foreach (Vector3 ship in _hostileShips)
            {
                sum += ship;
            }

            return sum / _hostileShips.Count;
        }

        /// <summary>Plain positions the anchor rules read; reused between calls.</summary>
        public sealed class AnchorPicture
        {
            public readonly List<(Vector3 Position, int Kind)> Candidates = new List<(Vector3, int)>();
            public readonly List<Vector3> Hostiles = new List<Vector3>();
            public readonly List<Vector3> OwnShips = new List<Vector3>();
            public readonly List<Vector3> OwnFronts = new List<Vector3>();
            public readonly List<Vector3> HostileFronts = new List<Vector3>();
            internal readonly List<(Vector3 Position, int Kind, float Distance)> Ranked =
                new List<(Vector3, int, float)>();

            public void Clear()
            {
                Candidates.Clear();
                Hostiles.Clear();
                OwnShips.Clear();
                OwnFronts.Clear();
                HostileFronts.Clear();
                Ranked.Clear();
            }
        }
    }
}
