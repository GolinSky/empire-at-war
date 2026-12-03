using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    public readonly struct ObstacleContact
    {
        public Vector3 Position { get; }
        public float Radius { get; }
        public bool IsShip { get; }
        /// <summary>World-space vertical extent. Unbounded unless the source knows its height.</summary>
        public float Bottom { get; }
        public float Top { get; }

        public ObstacleContact(Vector3 position, float radius, bool isShip)
            : this(position, radius, isShip, float.NegativeInfinity, float.PositiveInfinity)
        {
        }

        public ObstacleContact(Vector3 position, float radius, bool isShip, float bottom, float top)
        {
            Position = position;
            Radius = radius;
            IsShip = isShip;
            Bottom = bottom;
            Top = top;
        }

        public static ObstacleContact FromBounds(Bounds bounds, bool isShip)
        {
            return new ObstacleContact(
                bounds.center,
                Mathf.Max(bounds.extents.x, bounds.extents.z),
                isShip,
                bounds.min.y,
                bounds.max.y);
        }
    }
}
