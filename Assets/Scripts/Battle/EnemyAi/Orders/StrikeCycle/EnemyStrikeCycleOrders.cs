using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using BattleSlots = EmpireAtWar.Battle.EnemyAi.EnemyTaskForceMemory.BattleSlots;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Orders of the hit-and-run strike ships by the phase of the cycle. They keep their own battle slots, so a state
    /// strike on another target does not re-slot them. One per <see cref="EnemyTaskForceExecutor"/>.
    /// </summary>
    internal sealed class EnemyStrikeCycleOrders
    {
        private readonly EnemyTaskForceMemory _memory;
        private readonly EnemyStrikeOrders _strike;
        private readonly IUnitOrderService _unitOrderService;
        // Hit-and-run strike ships keep their own battle slots, so a state strike on another target does not re-slot them.
        private readonly BattleSlots _cycleSlots = new BattleSlots();
        private readonly HashSet<IShipEntity> _cycleShips = new HashSet<IShipEntity>();
        private readonly Dictionary<IShipEntity, Vector3> _cycleRetreatPoints = new Dictionary<IShipEntity, Vector3>();

        internal EnemyStrikeCycleOrders(EnemyTaskForceMemory memory, EnemyStrikeOrders strike,
            IUnitOrderService unitOrderService)
        {
            _memory = memory;
            _strike = strike;
            _unitOrderService = unitOrderService;
        }

        /// <summary>
        /// Orders the hit-and-run strike ships by the phase of the cycle. Strike: attack the target together. Pull
        /// back: one retreat order per ship to the safe point. Recover: no order; the retreat ended and the ships
        /// wait. A ship that left the strike group is forgotten, so the state places it afresh.
        /// </summary>
        internal void Apply(EnemyStrategicContext context)
        {
            _memory.LostShips.Clear();
            foreach (IShipEntity ship in _cycleShips)
            {
                if (!IsStriker(context, ship))
                {
                    _memory.LostShips.Add(ship);
                }
            }

            foreach (IShipEntity ship in _memory.LostShips)
            {
                _cycleShips.Remove(ship);
                _cycleRetreatPoints.Remove(ship);
                _memory.ForgetShip(ship);
            }
            if (context.StrikePhase == EnemyStrikePhase.Idle)
            {
                _cycleSlots.Clear();
                return;
            }
            foreach (IShipEntity ship in context.Strikers)
            {
                if (_cycleShips.Add(ship))
                {
                    _memory.ForgetShip(ship);
                }
            }

            switch (context.StrikePhase)
            {
                case EnemyStrikePhase.Strike:
                    _cycleRetreatPoints.Clear();
                    _strike.IssueStrike(context, context.Strikers, context.StrikeTarget, _cycleSlots, keepTargets: false,
                        path: "path=strike;");
                    break;
                case EnemyStrikePhase.PullBack:
                    Vector3 point = context.StrikeFallbackPoint.Value;
                    List<IEntity> receivers = null;
                    foreach (IShipEntity ship in context.Strikers)
                    {
                        if (_cycleRetreatPoints.TryGetValue(ship, out Vector3 previous) &&
                            EnemyZoneGeometry.PlanarDistance(previous, point) <= EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE)
                        {
                            continue;
                        }

                        _cycleRetreatPoints[ship] = point;
                        _memory.StrikeTargets.Remove(ship);
                        _memory.OverflowTargets.Remove(ship);
                        (receivers ??= new List<IEntity>()).Add(context.Receivers[ship]);
                    }
                    if (receivers != null)
                    {
                        using (ShipOrderTelemetry.Detail("path=strikePullBack"))
                        {
                            _unitOrderService.IssueRetreat(receivers, point);
                        }
                    }

                    break;
            }
        }

        private static bool IsStriker(EnemyStrategicContext context, IShipEntity ship)
        {
            for (int i = 0; i < context.Strikers.Count; i++)
            {
                if (context.Strikers[i] == ship)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
