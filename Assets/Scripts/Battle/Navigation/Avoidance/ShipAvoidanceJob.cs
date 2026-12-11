using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Far layer of ship avoidance while moving (plan Ship_Height_Avoidance, rules 1–17): a flying ship rolls its
    /// route steering and one bend per side forward and takes the motion with the least contact time with the ships
    /// it yields to. The route stays; only the steering bends.
    /// </summary>
    [BurstCompile]
    internal struct ShipAvoidanceJob : IJobParallelFor
    {
        // Work limits, not behaviour: neighbours kept per ship (nearest first), steps per rolled motion, obstacles
        // tested per bend (more → bends blocked, as without avoidance).
        internal const int MAX_NEIGHBOURS = 16;
        internal const int ROLLOUT_STEPS = 32;
        internal const int MAX_OBSTACLES = 16;
        // Bend sizes tried per side: equal shares of the largest bend, smallest first.
        internal const int BEND_SAMPLES = 4;
        // Geometry: a bend never points behind the route's beam (rule 11).
        private const float BEAM_DEGREES = 90f;
        private const int RIGHT = 1;
        private const int LEFT = -1;

        [ReadOnly] public NativeArray<ShipAvoidanceInput> Inputs;
        [ReadOnly] public NativeParallelHashMap<int2, int2> Ranges;
        [ReadOnly] public NativeArray<int> Occupants;
        [ReadOnly] public NativeArray<ShipAvoidanceObstacle> Obstacles;
        [WriteOnly] public NativeArray<ShipAvoidanceResult> Results;
        public float CellSize;
        public float MaxRadius;
        public float MaxSpeed;
        /// <summary>Seconds between snapshots: a result acts one snapshot late (rule 7).</summary>
        public float Latency;

        public void Execute(int index)
        {
            ShipAvoidanceInput own = Inputs[index];
            var result = new ShipAvoidanceResult { Revision = own.Revision };
            if (!own.Valid)
            {
                Results[index] = result;
                return;
            }
            result.InContact = IsInContact(index, own);
            // Rule 8: a paused order or a hull that cannot turn does not yield.
            if (!own.CanBend || own.RouteSpeed <= 0f || own.RotationSpeed <= 0f || own.TurnAcceleration <= 0f)
            {
                Results[index] = result;
                return;
            }

            float searchHorizon = Horizon(own.Radius + MaxRadius, own, Latency);
            var neighbours = new FixedList128Bytes<int>();
            var distances = new FixedList128Bytes<float>();
            result.Saturated = Gather(index, own, searchHorizon, ref neighbours, ref distances);
            if (neighbours.Length == 0)
            {
                Results[index] = result;
                return;
            }
            var pairHorizons = new FixedList128Bytes<float>();
            for (int i = 0; i < neighbours.Length; i++)
            {
                pairHorizons.Add(math.min(searchHorizon,
                    Horizon(own.Radius + Inputs[neighbours[i]].Radius, own, Latency)));
            }

            var noObstacles = new FixedList128Bytes<int>();
            float routeContact = Contact(ShipAvoidanceRollout.FollowRoute(own), own, searchHorizon, neighbours,
                pairHorizons, noObstacles, out int firstContact);
            if (routeContact <= 0f)
            {
                Results[index] = result;
                return;
            }

            var obstacles = new FixedList128Bytes<int>();
            bool obstaclesFit = GatherObstacles(own, searchHorizon, ref obstacles);
            result.Saturated |= !obstaclesFit;
            float2 aim = ShipAvoidanceRollout.Direction(own.AimPoint - own.Position, own.Forward);
            // Rule 11: up to the heading a full-rate turn reaches within the horizon, never behind the beam. Smaller
            // bends are tried first: a full 90° bend slowed slow-turning hulls to a crawl for their turn (battle
            // 2026-12-11 16:15: an ISD II moved 55 units sideways in 20 s and still met the Chimaera).
            float maxYaw = math.min(own.RotationSpeed * searchHorizon, BEAM_DEGREES);
            float bestContact = routeContact;
            for (int sample = 1; sample <= BEND_SAMPLES && bestContact > 0f; sample++)
            {
                float yaw = maxYaw * sample / BEND_SAMPLES;
                float2 right = ShipAvoidanceRollout.Rotate(aim, yaw);
                float2 left = ShipAvoidanceRollout.Rotate(aim, -yaw);
                float rightContact = obstaclesFit
                    ? Contact(ShipAvoidanceRollout.Bend(own, right), own, searchHorizon, neighbours, pairHorizons,
                        obstacles, out _)
                    : float.PositiveInfinity;
                float leftContact = obstaclesFit
                    ? Contact(ShipAvoidanceRollout.Bend(own, left), own, searchHorizon, neighbours, pairHorizons,
                        obstacles, out _)
                    : float.PositiveInfinity;
                int side = PickSide(own, aim, rightContact, leftContact, firstContact);
                float contact = side == RIGHT ? rightContact : leftContact;
                // Rule 15: a bend only when it meets less contact than the route steering; the smallest such wins.
                if (contact >= bestContact) continue;
                bestContact = contact;
                result.Side = side;
                result.Heading = side == RIGHT ? right : left;
            }
            result.Blocked = result.Side == 0;
            Results[index] = result;
        }

        /// <summary>
        /// Rule 7: side-step time at full turn rate for a contact distance, plus turn spin-up and one snapshot of
        /// result latency. Route speed, not current speed.
        /// </summary>
        internal static float Horizon(float contactDistance, in ShipAvoidanceInput own, float latency)
        {
            float turnRate = math.radians(own.RotationSpeed);
            return math.sqrt(2f * contactDistance / (own.RouteSpeed * turnRate)) +
                own.RotationSpeed / own.TurnAcceleration + latency;
        }

        /// <summary>Rule 3: of two flying ships the smaller radius yields; tie → the later registration.</summary>
        internal static bool YieldsTo(in ShipAvoidanceInput own, in ShipAvoidanceInput other)
        {
            if (!other.Flying) return true;
            return own.Radius < other.Radius ||
                own.Radius == other.Radius && own.RegistrationId > other.RegistrationId;
        }

        private static float ContactDistance(in ShipAvoidanceInput own, in ShipAvoidanceInput other) =>
            (own.Radius + other.Radius) * (1f - ShipSpacingJob.MIN_PENETRATION_FRACTION);

        private static bool SharesLayer(in ShipAvoidanceInput own, float bottom, float top) =>
            own.Bottom < top && bottom < own.Top;

        // CellSize >= twice the largest radius: every ship in contact is in these cells.
        private bool IsInContact(int index, in ShipAvoidanceInput own)
        {
            int2 center = (int2)math.floor(own.Position / CellSize);
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
            {
                if (!Ranges.TryGetValue(center + new int2(x, z), out int2 range)) continue;
                for (int i = 0; i < range.y; i++)
                {
                    int otherIndex = Occupants[range.x + i];
                    if (otherIndex == index) continue;
                    ShipAvoidanceInput other = Inputs[otherIndex];
                    if (!other.Valid || !SharesLayer(own, other.Bottom, other.Top)) continue;
                    float contact = ContactDistance(own, other);
                    if (math.distancesq(own.Position, other.Position) < contact * contact) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Rules 4, 5, 9, 10, 14: ring by ring outward, the nearest ships on this layer that this ship yields to and
        /// that can reach it within the horizon. Returns true when the budget dropped a ship.
        /// </summary>
        private bool Gather(int index, in ShipAvoidanceInput own, float horizon, ref FixedList128Bytes<int> neighbours,
            ref FixedList128Bytes<float> distances)
        {
            bool saturated = false;
            float reach = (own.RouteSpeed + MaxSpeed) * horizon + own.Radius + MaxRadius;
            int rings = (int)math.ceil(reach / CellSize);
            int2 center = (int2)math.floor(own.Position / CellSize);
            for (int ring = 0; ring <= rings; ring++)
            {
                // A ship in this ring is at least (ring - 1) cells away: none can beat a full nearest set.
                if (neighbours.Length == MAX_NEIGHBOURS && (ring - 1) * CellSize > Farthest(distances)) break;
                for (int z = -ring; z <= ring; z++)
                {
                    int step = math.abs(z) == ring || ring == 0 ? 1 : 2 * ring;
                    for (int x = -ring; x <= ring; x += step)
                    {
                        if (!Ranges.TryGetValue(center + new int2(x, z), out int2 range)) continue;
                        for (int i = 0; i < range.y; i++)
                        {
                            int otherIndex = Occupants[range.x + i];
                            if (otherIndex != index && Consider(own, otherIndex, horizon, ref neighbours,
                                    ref distances)) saturated = true;
                        }
                    }
                }
            }
            return saturated;
        }

        // Returns true when the budget dropped a ship (this one or a farther one it replaced).
        private bool Consider(in ShipAvoidanceInput own, int otherIndex, float horizon,
            ref FixedList128Bytes<int> neighbours, ref FixedList128Bytes<float> distances)
        {
            ShipAvoidanceInput other = Inputs[otherIndex];
            if (!other.Valid || !SharesLayer(own, other.Bottom, other.Top) || !YieldsTo(own, other)) return false;
            float contactRadius = own.Radius + other.Radius;
            // Rule 5: ordered next to it (hardpoint approach, stacked slots) → not avoided.
            if (math.distancesq(other.Position, own.Destination) < contactRadius * contactRadius) return false;
            float distance = math.distance(own.Position, other.Position);
            if (distance - contactRadius > (own.RouteSpeed + other.Speed) * horizon) return false;
            if (neighbours.Length < MAX_NEIGHBOURS)
            {
                neighbours.Add(otherIndex);
                distances.Add(distance);
                return false;
            }
            int farthest = 0;
            for (int i = 1; i < distances.Length; i++)
            {
                if (distances[i] > distances[farthest]) farthest = i;
            }
            if (distance < distances[farthest])
            {
                neighbours[farthest] = otherIndex;
                distances[farthest] = distance;
            }
            return true;
        }

        private static float Farthest(in FixedList128Bytes<float> distances)
        {
            float farthest = 0f;
            for (int i = 0; i < distances.Length; i++) farthest = math.max(farthest, distances[i]);
            return farthest;
        }

        // Rule 16: map obstacles on this layer that a bend could reach. False: more than the budget.
        private bool GatherObstacles(in ShipAvoidanceInput own, float horizon, ref FixedList128Bytes<int> obstacles)
        {
            float travel = own.RouteSpeed * horizon;
            for (int i = 0; i < Obstacles.Length; i++)
            {
                ShipAvoidanceObstacle obstacle = Obstacles[i];
                if (!SharesLayer(own, obstacle.Bottom, obstacle.Top)) continue;
                if (math.distance(own.Position, obstacle.Position) - obstacle.Radius - own.Radius > travel) continue;
                if (obstacles.Length == MAX_OBSTACLES) return false;
                obstacles.Add(i);
            }
            return true;
        }

        /// <summary>
        /// Rules 12–14, 16: contact time of one rolled motion with the neighbours, each inside its pair horizon;
        /// others fly on their current velocity until their route ends. Infinite when the motion meets an obstacle.
        /// </summary>
        private float Contact(ShipAvoidanceRollout rollout, in ShipAvoidanceInput own, float horizon,
            in FixedList128Bytes<int> neighbours, in FixedList128Bytes<float> pairHorizons,
            in FixedList128Bytes<int> obstacles, out int firstContact)
        {
            firstContact = -1;
            float deltaTime = horizon / ROLLOUT_STEPS;
            float contact = 0f;
            for (int step = 1; step <= ROLLOUT_STEPS; step++)
            {
                rollout.Step(own, deltaTime);
                float time = step * deltaTime;
                for (int i = 0; i < obstacles.Length; i++)
                {
                    ShipAvoidanceObstacle obstacle = Obstacles[obstacles[i]];
                    float clearance = obstacle.Radius + own.Radius;
                    if (math.distancesq(rollout.Position, obstacle.Position) < clearance * clearance)
                        return float.PositiveInfinity;
                }
                bool touching = false;
                for (int i = 0; i < neighbours.Length; i++)
                {
                    if (time > pairHorizons[i]) continue;
                    ShipAvoidanceInput other = Inputs[neighbours[i]];
                    float travel = math.min(other.Speed * time, other.TravelLeft);
                    float2 otherPosition = other.Position + other.Forward * travel;
                    float distance = ContactDistance(own, other);
                    if (math.distancesq(rollout.Position, otherPosition) >= distance * distance) continue;
                    touching = true;
                    if (firstContact < 0) firstContact = neighbours[i];
                }
                if (touching) contact += deltaTime;
            }
            return contact;
        }

        // Rule 14 ties: the side flown last, else away from the ship in the way, else right.
        private int PickSide(in ShipAvoidanceInput own, float2 aim, float rightContact, float leftContact,
            int firstContact)
        {
            if (rightContact < leftContact) return RIGHT;
            if (leftContact < rightContact) return LEFT;
            if (own.LastSide != 0) return own.LastSide;
            if (firstContact >= 0)
            {
                float2 offset = Inputs[firstContact].Position - own.Position;
                // + : the ship in the way lies to the right of the route.
                float lateral = aim.y * offset.x - aim.x * offset.y;
                if (lateral > 0f) return LEFT;
            }
            return RIGHT;
        }
    }
}
