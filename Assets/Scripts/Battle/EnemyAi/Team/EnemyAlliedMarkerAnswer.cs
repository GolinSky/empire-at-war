using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Any group takes up a tactical marker its allies posted and it accepted (<see cref="AllyAiMarkerSource"/>). A
    /// retreat is taken at once; any other marker only when the way to it is safe. A retreat order is never deferred.
    /// </summary>
    internal sealed class EnemyAlliedMarkerAnswer : EnemyTeamAnswer
    {
        private readonly AllyAiMarkerSource _markers;
        private readonly TeamAiPicture _teamPicture;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly EnemyGroupForces _group;

        public EnemyAlliedMarkerAnswer(AllyAiMarkerSource markers, TeamAiPicture teamPicture,
            EnemyRouteSafety routeSafety, EnemyGroupForces group)
        {
            _markers = markers;
            _teamPicture = teamPicture;
            _routeSafety = routeSafety;
            _group = group;
        }

        /// <summary>An allied marker is not a team answer: the allocator may still move the group's ships.</summary>
        public override bool IsTeamAnswer => false;

        public override EnemyTeamRequest Select(EnemyStrategicContext context, EnemyStrategicState planned, float now)
        {
            TacticalMarker marker = _markers.SelectRequest(context, context.Snapshot.RecoveryMode);
            return marker != null && (marker.Type == TacticalMarkerType.Retreat || IsApproachSafe(marker.Point))
                ? new EnemyTeamRequest(this, marker, null, null)
                : null;
        }

        public override bool CanDefer(EnemyTeamRequest request) => !request.IsRetreat;

        public override EnemyStrategicDecision Decide(EnemyTeamRequest request, int shipCount) =>
            new EnemyStrategicDecision($"Accepted allied {request.Marker.Type} request.",
                request.IsRetreat ? EnemyStrategicState.RetreatValue : EnemyStrategicState.Hold, shipCount);

        /// <summary>An Attack marker on a hostile unit attacks that unit while it lives.</summary>
        public override void Execute(EnemyTaskForceExecutor executor, EnemyTeamRequest request,
            EnemyStrategicContext context) =>
            executor.ExecuteMarker(request.Marker,
                _markers.TryGetAttackTarget(request.Marker, out IEntity attackTarget) ? attackTarget : null, context,
                request.Reason);

        private bool IsApproachSafe(Vector3 point)
        {
            _teamPicture.EnsureRefreshed(BattleClock.CurrentElapsed);
            return _routeSafety.IsObjectiveSafe(ToVector(EnemyStrategicContextBuilder.CalculateFleetCenter(_group.OwnShips)),
                point, AllyAiMarkerRange.REQUEST_RADIUS, false);
        }
    }
}
