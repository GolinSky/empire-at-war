using UnityEngine;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>A point of interest; lanes connect all but free pads and the dock. Neutral relays and mines away from
    /// a home station get an asteroid pocket.</summary>
    public sealed class MapNode
    {
        public MapNodeKind Kind { get; }
        public Vector3 Center { get; }
        public float Radius { get; }
        public PlayerId Owner { get; }
        public int PointId { get; }
        public bool IsMain { get; set; }
        public bool IsHomeSite { get; set; }
        public bool HasPocket => !IsHomeSite && Kind != MapNodeKind.DefaultZone && Kind != MapNodeKind.SatelliteSite &&
            Kind != MapNodeKind.DockSite;
        /// <summary>Index of the paired node; the central relay and unpaired homes use their own index.</summary>
        public int Mirror { get; set; }

        public MapNode(MapNodeKind kind, Vector3 center, PlayerId owner, float radius, int pointId = -1)
        {
            Kind = kind;
            Center = center;
            Radius = radius;
            Owner = owner;
            PointId = pointId;
            Mirror = -1;
        }
    }
}
