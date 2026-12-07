using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Where this AI's finished ships land, read by the economy and by the pathfinder pick: a defended station, a
    /// pressured group's base, the last-stand point, the main force's task, the zone that needs ships, any task.
    /// One per <see cref="EnemyUnitCommander"/>; no memory of its own.
    /// </summary>
    internal sealed class EnemyReinforcementRally
    {
        private readonly EnemyShipTaskGroupPlanner _taskGroups;
        private readonly EnemyDeploymentSafety _deploymentSafety;
        private readonly IEntityLocator _entityLocator;

        internal EnemyReinforcementRally(EnemyShipTaskGroupPlanner taskGroups, EnemyDeploymentSafety deploymentSafety,
            IEntityLocator entityLocator)
        {
            _taskGroups = taskGroups;
            _deploymentSafety = deploymentSafety;
            _entityLocator = entityLocator;
        }

        /// <summary>D2: the main force answers an allied station: finished ships land beside it.</summary>
        internal bool TryGetAllyDefenseLanding(out PlayerId host, out Vector3 station)
        {
            foreach (EnemyShipTaskGroup group in _taskGroups.Groups)
            {
                if (!group.IsMainForce || group.AllyDefenseRequester.IsNone || !group.MarkerPoint.HasValue)
                {
                    continue;
                }

                host = group.AllyDefenseRequester;
                station = group.MarkerPoint.Value;
                return true;
            }
            host = PlayerId.None;
            station = default;
            return false;
        }

        /// <param name="hasDecision">The commander has published a decision; before it only a defended station counts.</param>
        internal bool Resolve(bool hasDecision, out Vector3 rally, out bool defendHome, out bool plannedWave)
        {
            rally = default;
            plannedWave = false;
            defendHome = _deploymentSafety.TryGetDefendedStation(out rally);
            if (defendHome)
            {
                return true;
            }

            if (!hasDecision)
            {
                return false;
            }

            foreach (EnemyShipTaskGroup group in _taskGroups.Groups)
            {
                IEntity station = group.Context?.OwnBase;
                if (station == null || !group.Context.Snapshot.HasStationPressure ||
                    !_entityLocator.TryGetEntity(station.Id, out IEntity liveStation) ||
                    liveStation.Status.IsDestroyed)
                {
                    continue;
                }

                defendHome = true;
                rally = liveStation.GetFacade<IEntityTransformFacade>().Transform.position;
                return true;
            }
            // W48/W56: under a last stand every new ship lands at the gather point beside the team station.
            if (_taskGroups.IsLastStand && _taskGroups.LastStandPoint is Vector3 lastStand)
            {
                rally = lastStand;
                return true;
            }
            foreach (EnemyShipTaskGroup group in _taskGroups.Groups)
            {
                if (!group.IsMainForce || group.Context == null)
                {
                    continue;
                }

                if (TryGetTaskRally(group, out rally))
                {
                    return true;
                }
            }
            // Every force is out at a zone: a new ship arrives at the held relay or station nearest the zone that needs
            // ships most; without one it gathers for the next force instead of joining a fight alone. A rated zone
            // still to be taken gets them as one planned wave (W68).
            if ((_taskGroups.DeploymentPoint ?? _taskGroups.GatherPoint) is Vector3 gather)
            {
                rally = gather;
                plannedWave = _taskGroups.PlannedWaveTarget.HasValue && _taskGroups.DeploymentPoint.HasValue;
                return true;
            }
            foreach (EnemyShipTaskGroup group in _taskGroups.Groups)
            {
                if (TryGetTaskRally(group, out rally))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryGetTaskRally(EnemyShipTaskGroup group, out Vector3 rally)
        {
            rally = default;
            EnemyStrategicContext context = group.Context;
            if (context == null)
            {
                return false;
            }

            if (group.Decision.State == EnemyStrategicState.CaptureZone && context.CaptureObjective != null)
            {
                rally = context.CaptureTarget;
                return true;
            }
            // A group holding for a request (armada intercept, defend, allied call) gets its reinforcements where it
            // fights: 2026-11-27 they landed at a far mining site while the main force fought at the center.
            if (group.Decision.State == EnemyStrategicState.Hold && group.MarkerPoint is Vector3 marker)
            {
                rally = marker;
                return true;
            }
            if (group.Decision.State is (EnemyStrategicState.GuardSite or EnemyStrategicState.Consolidate) && context.GuardPosition is Vector3 guard)
            {
                rally = guard;
                return true;
            }
            IEntity target = group.Decision.State switch
            {
                EnemyStrategicState.RaidStructures => context.RaidTarget,
                EnemyStrategicState.EngageLocal => context.LocalThreatTarget,
                EnemyStrategicState.AssaultBase => context.EnemyBaseTarget,
                EnemyStrategicState.HuntFleet => context.EnemyFleetTarget,
                _ => null
            };
            if (target == null || !_entityLocator.TryGetEntity(target.Id, out IEntity liveTarget) ||
                liveTarget.Status.IsDestroyed)
            {
                return false;
            }

            rally = liveTarget.GetFacade<IEntityTransformFacade>().Transform.position;
            return true;
        }
    }
}
