using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public sealed class PlayerUnitOrders : IPlayerUnitOrders
    {
        private readonly IPlayerCommandSink _commands;
        private readonly ILocalPlayer _localPlayer;

        public PlayerUnitOrders(IPlayerCommandSink commands, ILocalPlayer localPlayer)
        {
            _commands = commands;
            _localPlayer = localPlayer;
        }

        public void IssueMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation) =>
            Submit(UnitOrderAction.Move, receivers, point, pace: pace);

        public void IssueAttackMove(IReadOnlyList<IEntity> receivers, Vector3 point,
            MovePace pace = MovePace.Formation) =>
            Submit(UnitOrderAction.AttackMove, receivers, point, pace: pace);

        public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target,
            MovePace pace = MovePace.Formation) =>
            Submit(UnitOrderAction.Attack, receivers, target: target, pace: pace);

        public void IssueHardPointAttack(IReadOnlyList<IEntity> receivers, IEntity target, int hardPointId,
            MovePace pace = MovePace.Formation) =>
            Submit(UnitOrderAction.Attack, receivers, target: target, targetHardPointId: hardPointId, pace: pace);

        public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly) =>
            Submit(UnitOrderAction.Guard, receivers, target: friendly);

        public void IssueWaypointMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> waypoints) =>
            Submit(UnitOrderAction.WaypointMove, receivers, waypoints: waypoints);

        public void IssueStop(IReadOnlyList<IEntity> receivers) => Submit(UnitOrderAction.Stop, receivers);

        public void IssueHunt(IReadOnlyList<IEntity> receivers) => Submit(UnitOrderAction.Hunt, receivers);

        public void IssueRetreat(IReadOnlyList<IEntity> receivers) => Submit(UnitOrderAction.Retreat, receivers);

        private void Submit(UnitOrderAction action, IReadOnlyList<IEntity> receivers, Vector3 point = default,
            IEntity target = null, int targetHardPointId = UnitOrderModel.NO_HARD_POINT,
            IReadOnlyList<Vector3> waypoints = null, MovePace pace = MovePace.Formation) =>
            _commands.Submit(UnitOrderCommand.Create(_localPlayer.Id, action, receivers, point, target,
                targetHardPointId, waypoints, pace));
    }
}
