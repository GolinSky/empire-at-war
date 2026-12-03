using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// The squadron's membership in its order's pace cluster. Ships set the pace and squadrons escort them;
    /// squadrons alone approach at their slowest squadron's speed.
    /// </summary>
    public sealed class SquadronPace
    {
        // An escort holds the ship's flank this share of the ship's radius behind its centre, never ahead of it.
        private const float ESCORT_TRAIL_SHARE = 0.5f;

        private readonly UnitOrderModel _orders;
        private readonly SquadronPilot _pilot;
        private readonly ISquadronFlightComponent _flight;
        private readonly CombatModifiers _modifiers;
        private readonly SquadronData _data;
        // Host-only and not saved, like the ships' pace.
        private PaceCluster _pace;
        private int _paceMember;
        private float _stragglerTimer;
        private bool _isEscorting;

        public SquadronPace(UnitOrderModel orders, SquadronPilot pilot, ISquadronFlightComponent flight,
            CombatModifiers modifiers, SquadronData data)
        {
            _orders = orders;
            _pilot = pilot;
            _flight = flight;
            _modifiers = modifiers;
            _data = data;
        }

        // Approach speed for the pace cluster; a squadron that cannot fly never holds the cluster back.
        public float PaceSpeed
        {
            get
            {
                float speed = _flight.Data.CombatSpeed * _modifiers.SpeedMultiplier;
                return _modifiers.IsIonDisabled || speed <= 0f ? float.PositiveInfinity : speed;
            }
        }

        // A repeated order joins its new cluster; the squadron leaves the old one first.
        public void Join(PaceCluster pace)
        {
            Leave();
            if (pace == null || !IsPacedOrder(_orders.Current)) return;
            SamplePaceGeometry(out System.Numerics.Vector2 position, out float remaining,
                out System.Numerics.Vector2 heading);
            _pace = pace;
            _paceMember = pace.Join(PaceSpeed, remaining, position, _data.NavigationRadius, heading, isEscort: true);
        }

        public void Leave()
        {
            _stragglerTimer = 0f;
            if (_pace == null) return;
            _pace.Leave(_paceMember);
            _pace = null;
            _flight.SetSpeedCap(float.PositiveInfinity);
            if (!_isEscorting) return;
            _isEscorting = false;
            ResumeEscortedCourse();
        }

        // Fighters break away freely once in the attack zone or engaging.
        public void Update(float deltaTime, IEntity engaged)
        {
            if (_pace == null) return;
            if (!IsPacedOrder(_orders.Current) || _pilot.HasArrived ||
                (_orders.Current == UnitOrderType.Attack &&
                 (_pilot.IsInAttackZone || !ReferenceEquals(engaged, _orders.Target))) ||
                (_orders.Current == UnitOrderType.AttackMove && engaged != null))
            {
                Leave();
                return;
            }

            float ownSpeed = PaceSpeed;
            if (_pace.IsBelowStragglerSpeed(ownSpeed))
            {
                Leave();
                return;
            }

            SamplePaceGeometry(out System.Numerics.Vector2 position, out float remaining,
                out System.Numerics.Vector2 heading);
            _pace.Report(_paceMember, ownSpeed, remaining, position, heading);
            if (_pace.TryGetEscortAnchor(position, out System.Numerics.Vector2 anchorPosition,
                    out System.Numerics.Vector2 anchorHeading, out float anchorRadius))
            {
                EscortShip(anchorPosition, anchorHeading, anchorRadius);
                return;
            }

            if (_isEscorting)
            {
                Leave();
                return;
            }

            if (!_pace.TryGetSpeedCap(remaining, deltaTime, ref _stragglerTimer, out float cap))
            {
                Leave();
                return;
            }

            _flight.SetSpeedCap(cap);
        }

        // Escorting ended (ships arrived, engaged or left, or a new order): the squadron flies its own order again.
        // A pilot already engaging or given a new course keeps it.
        private void ResumeEscortedCourse()
        {
            if (!_pilot.IsFollowing) return;
            switch (_orders.Current)
            {
                case UnitOrderType.Attack when SquadronTargetSelector.IsAlive(_orders.Target):
                    _pilot.Engage(_orders.Target);
                    break;
                case UnitOrderType.Move:
                case UnitOrderType.AttackMove:
                    _pilot.FlyTo(ToVector(_orders.Destination));
                    break;
                default:
                    _pilot.Loiter(_flight.Centroid);
                    break;
            }
        }

        // A squadron sharing a cluster with ships flies beside the nearest one, on its flank and slightly behind,
        // instead of slowing down ahead of the group where it meets the enemy alone.
        private void EscortShip(System.Numerics.Vector2 anchorPosition, System.Numerics.Vector2 anchorHeading,
            float anchorRadius)
        {
            _isEscorting = true;
            _flight.SetSpeedCap(float.PositiveInfinity);
            Vector3 center = new Vector3(anchorPosition.X, 0f, anchorPosition.Y);
            Vector3 forward = new Vector3(anchorHeading.X, 0f, anchorHeading.Y);
            Vector3 fromShip = _flight.Centroid - center;
            fromShip.y = 0f;
            float standOff = anchorRadius + _flight.Data.LoiterRadius;
            Vector3 point;
            if (forward.sqrMagnitude > 1e-6f)
            {
                Vector3 side = new Vector3(forward.z, 0f, -forward.x);
                if (Vector3.Dot(fromShip, side) < 0f) side = -side;
                point = center + side * standOff - forward * (anchorRadius * ESCORT_TRAIL_SHARE);
            }
            else
            {
                point = center + (fromShip.sqrMagnitude > 1e-6f ? fromShip.normalized : Vector3.right) * standOff;
            }

            float pace = _pace.Pace;
            _pilot.Follow(point, forward, float.IsPositiveInfinity(pace) ? _flight.Data.CruiseSpeed : pace);
        }

        private static bool IsPacedOrder(UnitOrderType order) =>
            order == UnitOrderType.Move || order == UnitOrderType.Attack || order == UnitOrderType.AttackMove;

        private void SamplePaceGeometry(out System.Numerics.Vector2 position, out float remaining,
            out System.Numerics.Vector2 heading)
        {
            Vector3 current = _flight.Centroid;
            position = new System.Numerics.Vector2(current.x, current.z);
            Vector3 goal;
            if (_orders.Current == UnitOrderType.Attack)
            {
                IEntity target = _orders.Target;
                if (!SquadronTargetSelector.IsAlive(target))
                {
                    remaining = float.NaN;
                    heading = default;
                    return;
                }

                goal = target.GetFacade<IEntityTransformFacade>().Transform.position;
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
