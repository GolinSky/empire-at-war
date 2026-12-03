using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// The ship's membership in its order's pace cluster: caps its speed to the cluster and detaches it once
    /// arriving, engaging, damaged below the speed floor, straggling, or stuck.
    /// </summary>
    internal sealed class ShipOrderPace
    {
        private readonly IShipMovement _movement;
        private readonly UnitOrderModel _orders;
        // Host-only and not saved: a loaded order resumes at the ship's own speed.
        private PaceCluster _cluster;
        private int _member;
        private float _stragglerTimer;
        private float _stuckTimer;
        // A ship turning or accelerating at the start of its order is slow but not stuck.
        private bool _hasMoved;

        public ShipOrderPace(IShipMovement movement, UnitOrderModel orders)
        {
            _movement = movement;
            _orders = orders;
        }

        public bool IsJoined => _cluster != null;

        public PaceCluster Cluster => _cluster;

        // A repeated order joins its new cluster; the ship leaves the old one first.
        public void Join(PaceCluster pace)
        {
            Leave();
            if (pace == null || !IsPacedOrder(_orders.Current)) return;
            SamplePaceGeometry(out System.Numerics.Vector2 position, out float remaining,
                out System.Numerics.Vector2 heading);
            _cluster = pace;
            _member = pace.Join(_movement.PaceSpeed, remaining, position, _movement.NavigationRadius, heading,
                _movement.UndamagedPaceSpeed);
        }

        public void Leave()
        {
            _stragglerTimer = 0f;
            _stuckTimer = 0f;
            _hasMoved = false;
            if (_cluster == null) return;
            _cluster.Leave(_member);
            _cluster = null;
            _movement.SetSpeedCap(float.PositiveInfinity);
        }

        // The cluster approaches at its slowest member's speed with light lag correction.
        public void Update(float deltaTime, bool isPacingActive)
        {
            if (!isPacingActive || _movement.IsArriving)
            {
                Leave();
                return;
            }

            float ownSpeed = _movement.PaceSpeed;
            if (_cluster.IsBelowStragglerSpeed(ownSpeed))
            {
                Leave();
                return;
            }

            SamplePaceGeometry(out System.Numerics.Vector2 position, out float remaining,
                out System.Numerics.Vector2 heading);

            PaceClusterTuning tuning = _cluster.Tuning;
            bool isSlow = _movement.IsMoving && _movement.CurrentSpeed < tuning.StuckSpeed;
            if (!isSlow) _hasMoved = true;
            bool isStuck = isSlow && _hasMoved;
            if (isStuck)
            {
                _stuckTimer += deltaTime;
                if (_stuckTimer > tuning.StuckDetachTime)
                {
                    Leave();
                    return;
                }
            }
            else
            {
                _stuckTimer = 0f;
            }

            _cluster.Report(_member, isStuck ? float.PositiveInfinity : ownSpeed, remaining, position, heading);
            if (!_cluster.TryGetSpeedCap(remaining, deltaTime, ref _stragglerTimer, out float cap))
            {
                Leave();
                return;
            }

            _movement.SetSpeedCap(isStuck ? float.PositiveInfinity : cap);
        }

        private static bool IsPacedOrder(UnitOrderType order) =>
            order == UnitOrderType.Move || order == UnitOrderType.Attack || order == UnitOrderType.AttackMove;

        private void SamplePaceGeometry(out System.Numerics.Vector2 position, out float remaining,
            out System.Numerics.Vector2 heading)
        {
            Vector3 current = _movement.CurrentPosition;
            position = new System.Numerics.Vector2(current.x, current.z);
            Vector3 goal;
            if (_orders.Current == UnitOrderType.Attack)
            {
                IEntity target = _orders.Target;
                if (target == null || target.Status.IsDestroyed)
                {
                    remaining = float.NaN;
                    heading = default;
                    return;
                }

                goal = target.GetFacade<IEntityTransformFacade>().Transform.position + ToVector(_orders.Offset);
            }
            else
            {
                goal = ToVector(_orders.Destination);
            }

            System.Numerics.Vector2 delta = new System.Numerics.Vector2(goal.x - current.x, goal.z - current.z);
            float distSq = delta.LengthSquared();
            if (distSq > 1e-6f)
            {
                remaining = MathF.Sqrt(distSq);
                heading = delta / remaining;
            }
            else
            {
                remaining = 0f;
                heading = default;
            }
        }
    }
}
