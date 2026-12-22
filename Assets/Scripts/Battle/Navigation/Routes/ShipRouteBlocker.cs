using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Another ship a new route must not run through (plan Ship_Speed_Planning_SIPP, T1/T4): its hull box where it will be
    /// when the new route gets there. A parked hull stays put. A flying ship follows its speed plan when it has one, else
    /// its route at its speed, and parks at the route's end: its slot blocks only from its arrival on. Planar (x, z).
    /// </summary>
    public readonly struct ShipRouteBlocker
    {
        // A flying hull is stretched by the distance it flies in this many seconds fore and aft: the own arrival time is
        // an estimate (constant speed), and the other ship's plan changes every planning tick.
        internal const float TIME_SLACK = 1f;
        // Headings within 30° are the same way.
        private const float SAME_WAY_COSINE = 0.866f;
        // Units per second: mates of one pace fly the same speed up to rounding.
        private const float SPEED_TOLERANCE = 0.01f;

        private readonly ShipSpeedProfile _profile;
        private readonly float _profileAge;
        private readonly ShipRoute _route;
        private readonly float _routeDistance;
        private readonly float _speed;

        /// <summary>The hull now.</summary>
        public ShipHullBox Box { get; }
        /// <summary>Oncoming along the route: pass it keeping right (both ships do), not on the shorter side.</summary>
        public bool KeepRight { get; }
        public bool IsMoving => _route != null || _profile != null;
        /// <summary>On its lane of the own group's path (T7): no obstacle for a ship on its own lane of that path.</summary>
        public bool IsLaneMate => IsMate && _route.IsGroupLane;
        // A ship of the same order on its way.
        private bool IsMate { get; }

        public ShipRouteBlocker(ShipHullBox box, bool keepRight)
            : this(box, keepRight, null, 0f, null, 0f, 0f)
        {
        }

        private ShipRouteBlocker(ShipHullBox box, bool keepRight, ShipSpeedProfile profile, float profileAge,
            ShipRoute route, float routeDistance, float speed, bool isMate = false)
        {
            IsMate = isMate;
            Box = box;
            KeepRight = keepRight;
            _profile = profile;
            _profileAge = profileAge;
            _route = route;
            _routeDistance = routeDistance;
            _speed = speed;
        }

        /// <summary>A ship flying <paramref name="route"/> from <paramref name="routeDistance"/> at
        /// <paramref name="speed"/>, without a speed plan.</summary>
        public static ShipRouteBlocker Flying(ShipHullBox now, ShipRoute route, float routeDistance, float speed,
            bool keepRight) =>
            new ShipRouteBlocker(now, keepRight, null, 0f, route, routeDistance, speed);

        /// <summary>A ship flying <paramref name="profile"/> (top speed <paramref name="routeSpeed"/>), planned
        /// <paramref name="age"/> seconds ago.</summary>
        public static ShipRouteBlocker Planned(ShipHullBox now, ShipSpeedProfile profile, float age, float routeSpeed,
            bool keepRight) =>
            new ShipRouteBlocker(now, keepRight, profile, age, null, 0f, routeSpeed);

        /// <summary>A ship of the same order on its way along <paramref name="route"/>. Its speed plan is not used: mates
        /// start together, and the route sweep flies the own ship at route speed at once, so against a mate still
        /// speeding up it would close a gap that stays open.</summary>
        public static ShipRouteBlocker Mate(ShipHullBox now, ShipRoute route, float routeDistance, float speed,
            bool keepRight) =>
            new ShipRouteBlocker(now, keepRight, null, 0f, route, routeDistance, speed, isMate: true);

        /// <summary>Everywhere the hull can be from now on: a cheap reject before the timed tests.</summary>
        public void Bounds(out Vector2 min, out Vector2 max)
        {
            float halfLength = Box.HalfLength + _speed * TIME_SLACK;
            float reach = Mathf.Sqrt(halfLength * halfLength + Box.HalfWidth * Box.HalfWidth);
            min = max = Box.Center;
            if (IsMoving)
            {
                ShipRouteSweep.Bounds((_profile != null ? _profile.Route : _route).Samples, out Vector2 low,
                    out Vector2 high);
                min = Vector2.Min(min, low);
                max = Vector2.Max(max, high);
            }
            min -= new Vector2(reach, reach);
            max += new Vector2(reach, reach);
        }

        /// <summary>The hull <paramref name="time"/> seconds from now (stretched by <see cref="TIME_SLACK"/> when it
        /// moves).</summary>
        public ShipHullBox At(float time) => At(time, TIME_SLACK, out _);

        /// <summary>
        /// Whether this is a mate of the same order flying the same way at least as fast as <paramref name="speed"/>,
        /// <paramref name="time"/> seconds from now. Then the gap between the two never closes by itself, so
        /// <paramref name="hull"/> (without the time slack) is what must not be touched: stretched, a mate close ahead
        /// in the same column was an obstacle and every ship behind it took a useless detour.
        /// </summary>
        public bool IsMateInStep(float time, Vector2 forward, float speed, out ShipHullBox hull)
        {
            hull = default;
            if (!IsMate) return false;
            hull = At(time, 0f, out float mateSpeed);
            return mateSpeed >= speed - SPEED_TOLERANCE && Vector2.Dot(forward, hull.Forward) >= SAME_WAY_COSINE;
        }

        private ShipHullBox At(float time, float slack, out float speed)
        {
            speed = 0f;
            if (!IsMoving) return Box;
            ShipRoute route;
            float distance;
            if (_profile != null)
            {
                route = _profile.Route;
                _profile.Evaluate(time + _profileAge, out distance, out speed);
            }
            else
            {
                route = _route;
                distance = Mathf.Min(_routeDistance + _speed * time, route.Length);
                speed = distance < route.Length ? _speed : 0f;
            }
            int piece = 0;
            Vector3 point = route.EvaluateDistance(distance, ref piece, out Vector3 tangent, out _);
            var forward = new Vector2(tangent.x, tangent.z);
            forward = forward.sqrMagnitude > float.Epsilon ? forward.normalized : Box.Forward;
            return new ShipHullBox(new Vector2(point.x, point.z), forward, Box.HalfLength + speed * slack,
                Box.HalfWidth);
        }
    }
}
