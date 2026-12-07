using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.EnemyAi
{
    internal sealed class EnemyTeamRequest
    {
        public TacticalMarker Marker { get; }
        public string Reason { get; }
        public IEntity Target { get; }
        public bool IsAllyDefense { get; }

        public bool IsRetreat => Marker.Type == TacticalMarkerType.Retreat;
        public bool IsIntercept => Marker.Type == TacticalMarkerType.Attack;

        public EnemyTeamAnswerKind AnswerKind => IsAllyDefense ? EnemyTeamAnswerKind.AllyDefense :
            IsIntercept ? EnemyTeamAnswerKind.Intercept : EnemyTeamAnswerKind.Hold;

        public EnemyTeamRequest(TacticalMarker marker, string reason, IEntity target, bool isAllyDefense)
        {
            Marker = marker;
            Reason = reason;
            Target = target;
            IsAllyDefense = isAllyDefense;
        }
    }
}
