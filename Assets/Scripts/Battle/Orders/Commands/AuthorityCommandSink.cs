using EmpireAtWar.Battle.Health;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Runs commands on the machine that owns the simulation. Ids are resolved here; receivers not owned by the
    /// issuer are dropped, and per-player rules (money, cooldowns, site ownership) are checked by the handlers.
    /// </summary>
    public sealed class AuthorityCommandSink : IPlayerCommandSink
    {
        private readonly IEntityLocator _entities;
        private readonly IUnitOrderService _orders;
        private readonly PlayerCommandHandlers _handlers;
        private readonly SkirmishStateModel _battle;
        private readonly IPlayerRoster _players;

        public AuthorityCommandSink(IEntityLocator entities, IUnitOrderService orders, PlayerCommandHandlers handlers,
            SkirmishStateModel battle, IPlayerRoster players)
        {
            _entities = entities;
            _orders = orders;
            _handlers = handlers;
            _battle = battle;
            _players = players;
        }

        public void Submit(UnitOrderCommand command)
        {
            List<IEntity> receivers = OwnedEntities(command.ReceiverIds, command.Issuer);
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command, receivers.Count));

            IEntity target = null;
            if (receivers.Count == 0 ||
                command.TargetId != UnitOrderCommand.NO_TARGET && !_entities.TryGetEntity(command.TargetId, out target))
                return;

            switch (command.Action)
            {
                case UnitOrderAction.Move:
                    _orders.IssueMove(receivers, command.Point, command.Pace);
                    break;
                case UnitOrderAction.AttackMove:
                    _orders.IssueAttackMove(receivers, command.Point, command.Pace);
                    break;
                case UnitOrderAction.Attack when command.TargetHardPointId != UnitOrderModel.NO_HARD_POINT:
                    _orders.IssueHardPointAttack(receivers, target, command.TargetHardPointId, command.Pace);
                    break;
                case UnitOrderAction.Attack:
                    _orders.IssueAttack(receivers, target, command.Pace);
                    break;
                case UnitOrderAction.Guard:
                    _orders.IssueGuard(receivers, target);
                    break;
                case UnitOrderAction.WaypointMove:
                    _orders.IssueWaypointMove(receivers, command.Waypoints);
                    break;
                case UnitOrderAction.Stop:
                    _orders.IssueStop(receivers);
                    break;
                case UnitOrderAction.Hunt:
                    _orders.IssueHunt(receivers);
                    break;
                case UnitOrderAction.Retreat:
                    _orders.IssueRetreat(receivers);
                    break;
                default:
                    throw new System.ArgumentOutOfRangeException(nameof(command), command.Action, "Unknown unit action.");
            }
        }

        // Issuer validation: a player can only command its own units.
        private List<IEntity> OwnedEntities(long[] ids, PlayerId issuer)
        {
            List<IEntity> owned = new List<IEntity>(ids.Length);
            foreach (long id in ids)
            {
                if (_entities.TryGetEntity(id, out IEntity entity) && entity.Owner == issuer)
                    owned.Add(entity);
            }
            return owned;
        }

        // Battle log only: outside Play Mode (EditMode tests) nothing is written and the roster is not read. A command
        // without an issuer is dropped by its handler and has no player row.
        private void RecordAction(PlayerId issuer, string text)
        {
            if (!UnityEngine.Application.isPlaying || issuer.IsNone) return;
            AiTelemetryLog.RecordEvent(issuer, _players.Get(issuer).Faction, PlayerActionTelemetry.KIND, text);
        }

        public void Submit(PlaceMarkerCommand command)
        {
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command));
            _handlers.TacticalMarkers.TryPlace(command);
        }

        public void Submit(PurchaseUnitCommand command)
        {
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command));
            _handlers.GetProduction(command.Issuer).Purchase(command);
        }

        public void Submit(CancelPurchaseCommand command)
        {
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command));
            _handlers.GetProduction(command.Issuer).Cancel(command);
        }

        public void Submit(BuildSiteFacilityCommand command)
        {
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command));
            _handlers.SiteConstruction.TryStartAlliedConstruction(command.SiteIndex, command.Issuer, command.FacilityType);
        }

        public void Submit(ShipAbilityCommand command)
        {
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command));
            List<IEntity> casters = OwnedEntities(command.CasterIds, command.Issuer);
            IEntity target = null;
            if (casters.Count == 0 ||
                command.TargetId != UnitOrderCommand.NO_TARGET && !_entities.TryGetEntity(command.TargetId, out target))
                return;
            _handlers.Abilities.Execute(casters, command.AbilityId, target, command.Cancel, command.Automatic);
        }

        public void Submit(DeployReinforcementCommand command)
        {
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command));
            _handlers.GetReinforcements(command.Issuer).Deploy(command);
        }

        public void Submit(FireSuperWeaponCommand command)
        {
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command));
            if (_entities.TryGetEntity(command.TargetId, out IEntity target))
                _handlers.GetSuperWeapons(command.Issuer).Fire(command.Type, target);
        }

        public void Submit(DestroyShipCommand command)
        {
            RecordAction(command.Issuer, PlayerActionTelemetry.Describe(command));
            if (_battle.State is not (BattleState.Running or BattleState.Paused) || command.Issuer.IsNone ||
                !_entities.TryGetEntity(command.TargetId, out IEntity ship) || ship.Owner != command.Issuer ||
                !ship.IsShip() || ship.Status.IsDestroyed ||
                !ship.TryGetFacade(out IDestroyFacade destroyFacade))
                return;

            destroyFacade.Destroy();
        }
    }
}
