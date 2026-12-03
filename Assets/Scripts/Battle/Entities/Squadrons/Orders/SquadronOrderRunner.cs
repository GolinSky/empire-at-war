using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// Turns the squadron's order into pilot commands and target picks; owns the squadron's pace.
    /// <see cref="Squadron"/> calls it from its lifecycle and plays the order audio it reports.
    /// </summary>
    public sealed class SquadronOrderRunner
    {
        // Idle and guarding squadrons scan every enemy in range; spacing those scans keeps large air battles cheap.
        private const float TARGET_SEARCH_INTERVAL = 0.25f;

        private readonly UnitOrderModel _orders;
        private readonly SquadronPilot _pilot;
        private readonly SquadronTargetSelector _targetSelector;
        private readonly IFocusFireClaim _focusFire;
        private readonly ShipAbilityService _abilities;
        private readonly IAbilityCasterFacade _abilityCaster;
        private readonly IWeaponComponent _weapon;
        private readonly ITargetGroupFactory _attackDataFactory;
        private readonly IRadarComponent _radar;
        private readonly ISquadronFlightComponent _flight;
        private readonly UnitOrderSettings _orderSettings;
        private readonly SquadronData _data;
        private readonly SquadronPace _pace;
        private readonly bool _isReplica;

        private IEntity _engaged;
        private ShipAbilityId _pendingAbilityId;
        private float _huntRetargetTimer;
        private float _targetSearchTimer;
        private float _pendingAbilityRange;
        private float _guardedRadius;
        // An attack-move flies to its point without breaking off for fights on the way; set on first arrival.
        private bool _hasReachedAttackMovePoint;
        // Where an escort on an attack order found the strikecraft it chases; the chase leash is measured from here.
        private Vector3 _coverAnchor;
        private float _coverRadius;

        /// <summary>A new move-type order with its destination: the squadron plays its move sound and voice line.</summary>
        public event Action<Vector3> MoveOrdered;

        /// <summary>A new attack order on this target: the squadron plays its attack voice line.</summary>
        public event Action<IEntity> AttackOrdered;

        public SquadronOrderRunner(UnitOrderModel orders, SquadronPilot pilot, SquadronTargetSelector targetSelector,
            IFocusFireClaim focusFire, ShipAbilityService abilities, IAbilityCasterFacade abilityCaster,
            IWeaponComponent weapon, ITargetGroupFactory attackDataFactory, IRadarComponent radar,
            ISquadronFlightComponent flight, UnitOrderSettings orderSettings, SquadronData data,
            CombatModifiers modifiers, IMatchSession session)
        {
            _orders = orders;
            _pilot = pilot;
            _targetSelector = targetSelector;
            _focusFire = focusFire;
            _abilities = abilities;
            _abilityCaster = abilityCaster;
            _weapon = weapon;
            _attackDataFactory = attackDataFactory;
            _radar = radar;
            _flight = flight;
            _orderSettings = orderSettings;
            _data = data;
            _isReplica = !session.IsAuthority;
            _pace = new SquadronPace(orders, pilot, flight, modifiers, data);
        }

        public IEntity Engaged => _engaged;

        public float PaceSpeed => _pace.PaceSpeed;

        public bool IsEngaging => SquadronTargetSelector.IsAlive(_engaged) && !_engaged.IsCloaked();

        public float IdleLeashRadius => _data.GuardRadius * _orderSettings.SquadronLeashFactor;

        /// <summary>A hangar issues its guard order right after creation, before the fighters have spawned.</summary>
        public void Start()
        {
            if (_orders.Current == UnitOrderType.Guard) EscortGuarded();
            else _pilot.Loiter(_flight.Centroid + _flight.Heading * _data.LoiterRadius);
        }

        /// <summary>Staggered so squadrons launched together do not all search in the same frame.</summary>
        public void StaggerTargetSearch()
        {
            _targetSearchTimer = UnityEngine.Random.Range(0f, TARGET_SEARCH_INTERVAL);
        }

        /// <summary>
        /// Order searches are budgeted, but the pilot reads target views every frame: retire dead targets before
        /// their cached hardpoint transforms can be read.
        /// </summary>
        public void RetireLostTargets()
        {
            if ((_orders.Current == UnitOrderType.Attack || _orders.Current == UnitOrderType.Guard) &&
                !SquadronTargetSelector.IsAlive(_orders.Target))
                Stop();
            else if (_engaged != null && !SquadronTargetSelector.IsAlive(_engaged))
            {
                Disengage();
                ResumeCourse();
            }
        }

        public void UpdatePace(float deltaTime) => _pace.Update(deltaTime, _engaged);

        public void LeavePace() => _pace.Leave();

        /// <summary>Clears the order and the engagement; the pace is left first through <see cref="LeavePace"/>.</summary>
        public void Release()
        {
            _orders.Clear();
            _engaged = null;
            _focusFire.Release();
        }

        public void MoveTo(Vector3 worldPosition, PaceCluster pace = null)
        {
            if (_orders.Matches(UnitOrderType.Move, ToPoint(worldPosition)))
            {
                _pace.Join(pace);
                return;
            }
            _orders.Replace(UnitOrderType.Move, ToPoint(worldPosition));
            MoveOrdered?.Invoke(worldPosition);
            Disengage();
            _pilot.FlyTo(worldPosition);
            _pace.Join(pace);
        }

        public void Attack(IEntity target, Vector3 formationOffset, PaceCluster pace = null)
        {
            // Fighters swarm the target, so a formation offset has no meaning for squadrons.
            if (!SquadronTargetSelector.IsAlive(target) || target.IsCloaked()) return;
            if (!_orders.Matches(UnitOrderType.Attack, target: target))
            {
                _orders.Replace(UnitOrderType.Attack, target: target);
                AttackOrdered?.Invoke(target);
                Engage(target);
            }

            _pace.Join(_pilot.IsInAttackZone ? null : pace);
        }

        public void CastAbility(ShipAbilityId id, IEntity target, float range)
        {
            _pace.Leave();
            _pendingAbilityId = id;
            _pendingAbilityRange = range;
            _orders.Replace(UnitOrderType.UseAbility, target: target);
            Engage(target);
        }

        public void AttackMoveTo(Vector3 worldPosition, PaceCluster pace)
        {
            if (_orders.Matches(UnitOrderType.AttackMove, ToPoint(worldPosition)))
            {
                _pace.Join(_engaged == null ? pace : null);
                return;
            }
            _orders.Replace(UnitOrderType.AttackMove, ToPoint(worldPosition));
            _hasReachedAttackMovePoint = false;
            MoveOrdered?.Invoke(worldPosition);
            Disengage();
            _pilot.FlyTo(worldPosition);
            _pace.Join(pace);
        }

        public void Guard(IEntity friendly)
        {
            if (!SquadronTargetSelector.IsAlive(friendly) ||
                _orders.Matches(UnitOrderType.Guard, target: friendly)) return;
            _pace.Leave();
            _orders.Replace(UnitOrderType.Guard, target: friendly);
            Disengage();
            EscortGuarded();
        }

        public void MoveAlong(IReadOnlyList<Vector3> waypoints)
        {
            if (waypoints.Count == 0) return;
            List<FormationPoint> points = new List<FormationPoint>(waypoints.Count);
            foreach (Vector3 waypoint in waypoints) points.Add(ToPoint(waypoint));
            if (_orders.MatchesWaypoints(points)) return;
            _pace.Leave();
            _orders.Replace(UnitOrderType.WaypointMove, points[0], waypoints: points);
            MoveOrdered?.Invoke(waypoints[0]);
            Disengage();
            _pilot.FlyTo(waypoints[0]);
        }

        public void Hunt()
        {
            if (_orders.Current == UnitOrderType.Hunt) return;
            _pace.Leave();
            _orders.Replace(UnitOrderType.Hunt);
            _huntRetargetTimer = 0f;
        }

        public void Retreat(Vector3 destination)
        {
            if (_orders.Matches(UnitOrderType.Retreat, ToPoint(destination))) return;
            _pace.Leave();
            _orders.Replace(UnitOrderType.Retreat, ToPoint(destination));
            MoveOrdered?.Invoke(destination);
            Disengage();
            _pilot.FlyTo(destination);
        }

        public void Stop()
        {
            _pace.Leave();
            _orders.Clear();
            Disengage();
            _pilot.Loiter(_flight.Centroid);
        }

        internal void UpdateOrder(float elapsed)
        {
            // Online clients do not pick their own fights: the host's squadron is followed (SquadronReplicaAnchor)
            // and only a replayed attack drives the fighters.
            if (_isReplica)
            {
                if (_orders.Current == UnitOrderType.Attack &&
                    (!SquadronTargetSelector.IsAlive(_orders.Target) || _orders.Target.IsCloaked())) Stop();
                return;
            }

            switch (_orders.Current)
            {
                case UnitOrderType.Attack:
                    if (!SquadronTargetSelector.IsAlive(_orders.Target) || _orders.Target.IsCloaked())
                    {
                        Stop();
                        break;
                    }

                    // Bombers strike the target; the others clear enemy strikecraft around the strike first.
                    if (!_targetSelector.PrefersShips) CoverStrike(elapsed);
                    break;
                case UnitOrderType.Hunt:
                    UpdateHunt(elapsed);
                    break;
                case UnitOrderType.UseAbility:
                    UpdateAbilityCast();
                    break;
                case UnitOrderType.Guard:
                    if (!SquadronTargetSelector.IsAlive(_orders.Target))
                    {
                        Stop();
                        break;
                    }

                    // Fighters orbit one side of the guarded unit, so the whole guard area is
                    // searched in what the team sees rather than in the squadron's own radar.
                    // The area reaches past the guarded unit's guns, so escorts join the fight it is in.
                    Vector3 guardedPosition = _orders.Target.GetFacade<IEntityTransformFacade>().Transform.position;
                    float guardRadius = Mathf.Max(_guardedRadius + _data.GuardRadius,
                        _orderSettings.SquadronGuardEngageRadius);
                    if (!IsGuardedUnitTarget(_engaged) && BreakOffBeyondLeash(guardedPosition, guardRadius)) break;
                    if (ShouldSearchTargets(elapsed))
                        DefendArea(_targetSelector.SelectGuardTarget(_orders.Target, guardedPosition, guardRadius));
                    break;
                case UnitOrderType.AttackMove:
                    if (!_hasReachedAttackMovePoint && _pilot.HasArrived)
                    {
                        _hasReachedAttackMovePoint = true;
                        // Search on arrival, before the empty-handed order clears below.
                        _targetSearchTimer = 0f;
                    }
                    // Fighters search on the way too: escorting ships stop at their firing range, short of the
                    // squadron's point, so an arrival-only search left squadrons idle beside the formation
                    // (battle 2026-11-27: no target 73% of attack-move samples).
                    // Bombers on an attack-move strike ships only; the others take strikecraft first, then ships.
                    if (ShouldSearchTargets(elapsed))
                    {
                        IEntity enemy = _targetSelector.SelectNear(_radar, _flight.Centroid, _data.GuardRadius);
                        DefendArea(_targetSelector.PrefersShips ? _targetSelector.OnRoleOrNull(enemy) : enemy);
                    }
                    if (_engaged == null && _pilot.HasArrived) _orders.Clear();
                    break;
                case UnitOrderType.Move:
                case UnitOrderType.Retreat:
                    if (_pilot.HasArrived) _orders.Clear();
                    break;
                case UnitOrderType.WaypointMove:
                    if (!_pilot.HasArrived) break;
                    if (_orders.AdvanceWaypoint(out FormationPoint next)) _pilot.FlyTo(ToVector(next));
                    else _orders.Clear();
                    break;
                default:
                    if (BreakOffBeyondLeash(_pilot.LoiterCenter, _data.GuardRadius)) break;
                    if (ShouldSearchTargets(elapsed))
                        DefendArea(_targetSelector.SelectNear(_radar, _pilot.LoiterCenter, _data.GuardRadius));
                    break;
            }
        }

        /// <summary>
        /// Guard and idle only: a target chased farther than the engage radius times the leash factor from
        /// <paramref name="anchor"/> is dropped and the squadron returns to its post or escort.
        /// Reacquiring needs the target back inside the engage radius, so the gap between both radii stops flip-flops.
        /// </summary>
        private bool BreakOffBeyondLeash(Vector3 anchor, float engageRadius)
        {
            if (!IsEngaging) return false;
            float leash = engageRadius * _orderSettings.SquadronLeashFactor;
            Vector3 target = _engaged.GetFacade<IEntityTransformFacade>().Transform.position;
            if ((target - anchor).sqrMagnitude <= leash * leash) return false;
            Disengage();
            ResumeCourse();
            return true;
        }

        /// <summary>The guarded unit's guns already bound the distance to its own target, so no leash applies.</summary>
        private bool IsGuardedUnitTarget(IEntity target) =>
            target != null && _orders.Target.TryGetFacade(out IUnitCombatObserverFacade combat) &&
            ReferenceEquals(combat.Target, target);

        /// <summary>
        /// Fighters, interceptors and heroes on an attack order fight enemy strikecraft around the target, then near
        /// themselves, and attack the target only when none is left. A chase beyond the leash from where the threat
        /// was found is dropped.
        /// </summary>
        private void CoverStrike(float elapsed)
        {
            IEntity target = _orders.Target;
            if (!ReferenceEquals(_engaged, target) && BreakOffBeyondLeash(_coverAnchor, _coverRadius)) return;
            if (!ShouldSearchTargets(elapsed)) return;
            _coverAnchor = target.GetFacade<IEntityTransformFacade>().Transform.position;
            _coverRadius = _orderSettings.SquadronGuardEngageRadius;
            IEntity threat = _targetSelector.OnRoleOrNull(_targetSelector.SelectSeen(_coverAnchor, _coverRadius));
            if (threat == null)
            {
                _coverAnchor = _flight.Centroid;
                _coverRadius = _data.GuardRadius;
                threat = _targetSelector.OnRoleOrNull(_targetSelector.SelectNear(_radar, _coverAnchor, _coverRadius));
            }

            Engage(threat ?? target);
        }

        private void UpdateAbilityCast()
        {
            IEntity target = _orders.Target;
            if (!SquadronTargetSelector.IsAlive(target) || target.IsCloaked())
            {
                Stop();
                return;
            }

            if (!ShipAbilityRange.IsInRange(_abilityCaster, target, _pendingAbilityRange)) return;
            // The squadron keeps engaging the target after the cast.
            _orders.Replace(UnitOrderType.Attack, target: target);
            _abilities.TryActivate(_abilityCaster, _pendingAbilityId, target);
        }

        private void UpdateHunt(float elapsed)
        {
            _huntRetargetTimer -= elapsed;
            if (SquadronTargetSelector.IsAlive(_engaged) && !_engaged.IsCloaked() && _huntRetargetTimer > 0f) return;
            _huntRetargetTimer = _orderSettings.HuntRetargetInterval;
            IEntity target = _targetSelector.SelectAnywhere(_flight.Centroid);
            if (target != null) Engage(target);
            else if (_engaged != null)
            {
                Disengage();
                _pilot.Loiter(_flight.Centroid);
            }
        }

        /// <summary>
        /// A lost target is replaced at once; with no target the search runs on an interval.
        /// A squadron fighting the wrong kind of target keeps searching on the interval: bombers for a ship,
        /// the others for strikecraft.
        /// </summary>
        private bool ShouldSearchTargets(float elapsed)
        {
            _targetSearchTimer -= elapsed;
            if (IsEngaging && !_targetSelector.IsOffRole(_engaged)) return false;
            if ((_engaged == null || IsEngaging) && _targetSearchTimer > 0f) return false;
            // Jittered: squadrons that lost one shared target search in the same frame and would otherwise stay in step.
            _targetSearchTimer = UnityEngine.Random.Range(0.5f, 1f) * TARGET_SEARCH_INTERVAL;
            return true;
        }

        /// <summary>Engages <paramref name="enemy"/> if any and resumes the order once enemies are gone.</summary>
        private void DefendArea(IEntity enemy)
        {
            if (enemy != null)
            {
                // A squadron already fighting breaks off only for its own kind of target.
                if (IsEngaging && _targetSelector.IsOffRole(enemy)) return;
                Engage(enemy);
                return;
            }

            if (_engaged == null || IsEngaging) return;
            Disengage();
            ResumeCourse();
        }

        private void ResumeCourse()
        {
            switch (_orders.Current)
            {
                case UnitOrderType.Guard:
                    EscortGuarded();
                    break;
                case UnitOrderType.AttackMove:
                    _pilot.FlyTo(ToVector(_orders.Destination));
                    break;
                case UnitOrderType.Attack:
                    // Escorts return to the ordered target once a threat is gone or out of reach.
                    Engage(_orders.Target);
                    break;
                case UnitOrderType.None:
                    // Idle squadrons return to their post instead of loitering where the fight ended.
                    _pilot.FlyTo(_pilot.LoiterCenter);
                    break;
                default:
                    _pilot.Loiter(_flight.Centroid);
                    break;
            }
        }

        private void EscortGuarded()
        {
            IEntity friendly = _orders.Target;
            // Fighters orbit outside the guarded hull, so the guard area grows with its size.
            _guardedRadius = SquadronPilot.GetRadius(friendly);
            _pilot.Escort(friendly.GetFacade<IEntityTransformFacade>().Transform, _guardedRadius);
        }

        private void Engage(IEntity target)
        {
            // Attack-move fights and ability casts claim no focus fire slot; every other main target tries to.
            if (_orders.Current == UnitOrderType.AttackMove || _orders.Current == UnitOrderType.UseAbility)
                _focusFire.Release();
            else _focusFire.TryClaim(target);
            if (ReferenceEquals(_engaged, target)) return;
            _engaged = target;
            _weapon.ResetTarget();
            _weapon.AddTarget(_attackDataFactory.ConstructData(target), AttackType.MainTarget);
            _pilot.Engage(target);
        }

        private void Disengage()
        {
            if (_engaged == null) return;
            _engaged = null;
            _focusFire.Release();
            _weapon.ResetTarget();
        }
    }
}
