using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public readonly struct PlaceMarkerCommand
    {
        public PlayerId Issuer { get; }
        public TacticalMarkerType Type { get; }
        public Vector3 Point { get; }
        public long TargetId { get; }

        public PlaceMarkerCommand(PlayerId issuer, TacticalMarkerType type, Vector3 point,
            long targetId = TacticalMarkerTarget.NO_TARGET)
        {
            Issuer = issuer;
            Type = type;
            Point = point;
            TargetId = targetId;
        }
    }
}
