using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>A team answer's request this cycle: its marker, reason and target, and the answer that owns it.</summary>
    internal sealed class EnemyTeamRequest
    {
        public EnemyTeamAnswer Answer { get; }
        public TacticalMarker Marker { get; }
        public string Reason { get; }
        public IEntity Target { get; }

        public bool IsRetreat => Marker.Type == TacticalMarkerType.Retreat;
        public bool IsIntercept => Marker.Type == TacticalMarkerType.Attack;

        public EnemyTeamRequest(EnemyTeamAnswer answer, TacticalMarker marker, string reason, IEntity target)
        {
            Answer = answer;
            Marker = marker;
            Reason = reason;
            Target = target;
        }
    }
}
