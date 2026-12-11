using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;
using UnityEngine;

namespace EmpireAtWar.Utils
{
    /// <summary>
    /// Debug cheat "Show speed-planning hulls": each registered ship's hull box (baked half-length × half-width, the
    /// shape others plan around) at its navigation height, colored by what speed planning did with it.
    /// </summary>
    public sealed class ShipSpeedPlanDebugBoxes : IShipAvoidanceDebugView
    {
        private const int CORNERS = 4;
        // Thin enough to see the hull through, scaled up for capitals so the box stays visible when zoomed out.
        private const float WIDTH_PER_HALF_WIDTH = 0.03f;
        private const float MIN_WIDTH = 1.5f;
        private static readonly Color _standing = Color.grey;
        private static readonly Color _free = Color.green;
        private static readonly Color _delayed = Color.yellow;
        private static readonly Color _blocked = Color.red;
        private static readonly Color _rerouted = Color.cyan;

        private readonly DebugRangeCircleFactory _factory;
        private readonly Transform _root;
        private readonly List<LineRenderer> _boxes = new List<LineRenderer>();

        public ShipSpeedPlanDebugBoxes(DebugRangeCircleFactory factory)
        {
            _factory = factory;
            _root = new GameObject(nameof(ShipSpeedPlanDebugBoxes)).transform;
        }

        public void Draw(IReadOnlyList<ShipAvoidanceDebugShip> ships)
        {
            _root.gameObject.SetActive(true);
            for (int i = 0; i < ships.Count; i++)
            {
                while (_boxes.Count <= i) _boxes.Add(_factory.CreateRing("SpeedPlanHull", _root));
                Place(_boxes[i], ships[i]);
            }
            for (int i = ships.Count; i < _boxes.Count; i++) _boxes[i].enabled = false;
        }

        public void Hide() => _root.gameObject.SetActive(false);

        private static void Place(LineRenderer line, in ShipAvoidanceDebugShip ship)
        {
            ShipHullBox hull = ship.Hull;
            Color color = ColorOf(ship.State);
            line.enabled = true;
            line.startColor = color;
            line.endColor = color;
            line.widthMultiplier = Mathf.Max(MIN_WIDTH, hull.HalfWidth * WIDTH_PER_HALF_WIDTH);
            line.positionCount = CORNERS;
            Vector2 forward = hull.Forward * hull.HalfLength;
            Vector2 side = new Vector2(hull.Forward.y, -hull.Forward.x) * hull.HalfWidth;
            line.SetPosition(0, Point(hull.Center + forward + side, ship.Height));
            line.SetPosition(1, Point(hull.Center + forward - side, ship.Height));
            line.SetPosition(2, Point(hull.Center - forward - side, ship.Height));
            line.SetPosition(3, Point(hull.Center - forward + side, ship.Height));
        }

        private static Vector3 Point(Vector2 planar, float height) => new Vector3(planar.x, height, planar.y);

        private static Color ColorOf(ShipAvoidanceDebugState state)
        {
            switch (state)
            {
                case ShipAvoidanceDebugState.Free: return _free;
                case ShipAvoidanceDebugState.Delayed: return _delayed;
                case ShipAvoidanceDebugState.Blocked: return _blocked;
                case ShipAvoidanceDebugState.Rerouted: return _rerouted;
                default: return _standing;
            }
        }
    }
}
