using System;
using EmpireAtWar.Components.Radar;
using EmpireAtWar.Components.Ship.Movement;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.Orders;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Patterns.StateMachine;
using EmpireAtWar.Utils;
using UnityEngine;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;

namespace EmpireAtWar.Entities.Ship.StateMachine
{
    /// <summary>
    /// The destination marks the enemy area, not a place to fly into. The ship flies toward its slot in the group's
    /// formation and stops as soon as an enemy (not strikecraft) is in its own weapon reach; it fights from there and
    /// never chases. Front rows stop first, rear rows close until they reach range. When nothing stays in reach while
    /// the group still sees enemies, it flies on toward the slot. Its guns are spread over the enemies
    /// (<see cref="IWeaponComponent.SetSpreadFire"/>): no enemy is made the main target. Stopped, it holds and turns
    /// toward the enemy the shared <see cref="AttackMoveEngagement"/> gives it: enemies in weapon reach first, then the
    /// loadout's preferred enemies, then threat, then the one fewest of the group face; it keeps that enemy while it
    /// stays in held reach, and turns only once it held it for <see cref="ShipEngagement.FACING_DWELL_SECONDS"/>.
    /// Holding with no enemy in its own reach for a while, it closes to firing range of the enemy it faces, and goes
    /// back to its slot when nothing is left to face. The order ends once the group reports no enemy. G6 transit (<see cref="AttackMoveEngagement.IsTransit"/>): away from the destination the
    /// ship flies on past contacts and fires in passing; only a force in reach ahead that blocks the route stops it.
    /// </summary>
    public sealed class AttackMoveState : IBaseState
    {
        // Seconds between facing-target searches, with a random first delay. A whole attack-move group otherwise
        // searches and claims on the order's frame (~28 ms for 178 ships) and again when their shared targets die.
        private const float SEARCH_INTERVAL = 0.25f;
        // A stop within this many navigation radii of the slot is the arrival: the planner moves an occupied slot
        // up to two candidate rings (2 radii apart) away. Farther, the plan failed or fell back near the start
        // (battle 2026-11-27: a VenatorII held 1,292 away, a fresh Rothana 894 away).
        private const float ARRIVAL_RADIUS_FACTOR = 5f;
        // Seconds between new tries to reach a slot the last plan did not reach.
        private const float MOVE_RETRY_INTERVAL = 2f;
        // Seconds an arrived ship waits with no enemy in its own reach before it closes to firing range of the enemy it
        // faces. Rear rows otherwise sat behind a stopped front row for the whole fight (battle 2026-12-01: 15 s+ at
        // 420 short of the slot, facing an enemy out of reach). Longer than the facing dwell: it turns first.
        private const float CLOSE_IN_DELAY_SECONDS = 4f;
        // The preferred class is part of the ship facing rank (AttackMoveEngagement.ShipFacingRank), not a filter.
        private static readonly Func<IEntity, bool> NOT_PREFERRED = _ => false;

        private readonly IShipMovement _movement;
        private readonly IWeaponComponent _weapon;
        private readonly IRadarComponent _radar;
        private readonly Func<IEntity, float> _rangeTo;
        private readonly Func<IEntity, bool> _isInHeldReach;
        private readonly Func<bool> _hasEnemyInHeldReach;
        private readonly Func<IEntity, int> _priority;
        private readonly Func<IEntity, bool> _mayPick;
        private readonly IShipThreatSense _threats;
        private AttackMoveEngagement _nextEngagement;
        private AttackMoveEngagement _engagement;
        // The enemy the ship turns to on its slot; its guns pick their own targets.
        private IEntity _facingTarget;

        private Vector3 _destination;
        // Where the ship heads now: its slot, moved back when a group member ahead stopped short.
        private Vector3 _goal;
        private int _member;
        private float _nextSearchTime;
        private float _nextMoveRetryTime;
        // A search ran since the ship stopped on its slot; until then the order is not finished.
        private bool _hasSearched;
        private bool _hasArrived;
        // Stopped before the slot because an enemy came into reach; flies on once none stays in reach.
        private bool _isStoppedShort;
        // Flying to firing range of the facing target, off the slot; back to the slot once nothing is left to face.
        private bool _isClosing;
        private readonly ShipFacingDwell _facingDwell = new ShipFacingDwell();
        // The hull aims its guns at the facing target (true) or faces it bow-on. Entering takes plain reach, leaving
        // takes held reach: one check for both flipped the hull ±90° every frame for an enemy at the edge of reach.
        private bool _isFacingWithGuns;
        private IEntity _gunFacingTarget;
        // Seconds the arrived ship has had no enemy in its own reach while facing one.
        private float _outOfReachAge;

        public bool IsComplete => _hasArrived && _hasSearched && _facingTarget == null && !_movement.IsMoving &&
                                  !_isClosing;
        public bool IsEngaging => _facingTarget != null;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal IEntity EngagementTarget => _facingTarget;
        private string _pendingEvent;

        /// <summary>Telemetry only: the goal, stop and facing-target changes since the last call, or null.</summary>
        public string TakeAttackMoveEvent()
        {
            string pending = _pendingEvent;
            _pendingEvent = null;
            return pending;
        }
#endif

        // Telemetry only: goal = where the ship heads now; several events of one tick are joined with " | ".
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void Note(string what)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string entry = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} goal=({1:F0},{2:F0}) goalDist={3:F0} slotDist={4:F0} stoppedShort={5} arrived={6}", what, _goal.x,
                _goal.z, _movement.GetRange(_goal), _movement.GetRange(_destination), _isStoppedShort ? 1 : 0,
                _hasArrived ? 1 : 0);
            _pendingEvent = _pendingEvent == null ? entry : _pendingEvent + " | " + entry;
#endif
        }

        public AttackMoveState(IShipMovement movement, IWeaponComponent weapon, IRadarComponent radar,
            IShipThreatSense threats)
        {
            _movement = movement;
            _weapon = weapon;
            _radar = radar;
            _threats = threats;
            _rangeTo = enemy => _movement.GetRange(enemy.GetFacade<IEntityTransformFacade>().Transform.position);
            _isInHeldReach = enemy => ShipEngagement.CanEngage(enemy, _movement, _weapon, isHolding: true);
            _hasEnemyInHeldReach = HasEnemyInHeldReach;
            _priority = enemy => AttackMoveEngagement.ShipFacingRank(
                ShipEngagement.CanEngage(enemy, _movement, _weapon), ShipEngagement.IsAhead(enemy, _movement),
                ShipEngagement.IsPreferred(enemy, _weapon), ShipEngagement.ThreatRank(enemy, threats));
            _mayPick = enemy => ShipEngagement.MayPick(enemy, _threats);
        }

        public void SetData(Vector3 destination, AttackMoveEngagement engagement)
        {
            _destination = destination;
            // Applied on Enter: SetData runs before Exit, which must leave the engagement it joined.
            _nextEngagement = engagement;
        }

        public void Enter()
        {
            _engagement = _nextEngagement;
            _facingTarget = null;
            _hasArrived = false;
            _isStoppedShort = false;
            _isClosing = false;
            _isFacingWithGuns = false;
            _gunFacingTarget = null;
            _facingDwell.Reset();
            _outOfReachAge = 0f;
            _hasSearched = false;
            _member = _engagement.Join();
            _weapon.SetSpreadFire(true);
            _goal = GetGoal();
            if (ShouldHold())
            {
                // Already in reach of an enemy: it fights from here, even when its slot is behind it (a new order
                // turned whole groups around to fly back to their rows). No pull-back: it may stand past its slot.
                if (_movement.IsMoving) _movement.Stop();
                _hasArrived = true;
                _isStoppedShort = !IsOnGoal();
                Note("enter:hold");
            }
            // A ship on its goal stays put: a re-plan this short only loops around it. A pulled-back goal is never
            // behind the ship, so a ship already past it stops where it is.
            else if (_movement.GetRange(_goal) > _movement.NavigationRadius)
            {
                _movement.MoveToPosition(_goal);
                Note("enter:move");
            }
            else
            {
                if (_movement.IsMoving) _movement.Stop();
                Note("enter:stay");
            }
            _nextMoveRetryTime = Time.time + MOVE_RETRY_INTERVAL;
            _nextSearchTime = Time.time + UnityEngine.Random.value * SEARCH_INTERVAL;
        }

        public void Tick(float deltaTime)
        {
            _engagement.Report(_member, _radar.Enemies);
            bool isSearchDue = Time.time >= _nextSearchTime;
            if (!_isStoppedShort && !_isClosing && isSearchDue && FollowPullBack()) return;
            if (!_hasArrived)
            {
                if (_movement.IsMoving)
                {
                    // Flying with the group until an enemy is in this ship's own firing range: it fights from there.
                    if (!isSearchDue || !ShouldStop()) return;
                    _movement.Stop();
                    StopShort();
                    Note("stop:enemyInRange");
                }
                else if (IsOnGoal())
                {
                    _hasArrived = true;
                    Note("arrived");
                }
                else if (ShouldStop())
                {
                    StopShort();
                    Note("stop:enemyInRangeAtRest");
                }
                // An anchored ship cannot leave: it only turns toward its contacts below.
                else if (!_movement.IsAnchored && Time.time >= _nextMoveRetryTime)
                {
                    // Stopped short of the slot: try again instead of holding where the failed plan left it.
                    _nextMoveRetryTime = Time.time + MOVE_RETRY_INTERVAL;
                    _movement.MoveToPosition(_goal);
                    Note("move:retry");
                    return;
                }
            }
            else if (_isStoppedShort && isSearchDue && !ShouldHold())
            {
                // The enemies in range are gone or out of it: close in toward the slot again, never past it.
                _isStoppedShort = false;
                _engagement.ClearPullBack(_member);
                _goal = GetGoal();
                if (!IsOnGoal())
                {
                    _hasArrived = false;
                    _facingTarget = null;
                    _movement.MoveToPosition(_goal);
                    Note("move:closeIn");
                    return;
                }
                Note("closeIn:onGoal");
            }

            if (isSearchDue)
            {
                _nextSearchTime = Time.time + SEARCH_INTERVAL;
                _hasSearched = true;
                // Sticky: a facing target is kept until it dies or leaves the group's contacts; an in-reach one also
                // until it leaves reach, an out-of-reach one until another enemy comes into reach.
                IEntity next = _engagement.KeepsFacing(_facingTarget, _isInHeldReach, _hasEnemyInHeldReach)
                    ? _facingTarget
                    : _engagement.SelectTarget(_member, _rangeTo, NOT_PREFERRED, _mayPick, _priority);
                if (next == null && _facingTarget != null) _movement.CancelCombatHold();
                if (next != _facingTarget)
                {
                    Note(string.Format(System.Globalization.CultureInfo.InvariantCulture, "facing:{0}->{1} inReach={2}",
                        _facingTarget?.Id ?? 0L, next?.Id ?? 0L,
                        next != null && _isInHeldReach(next) ? 1 : 0));
                }
                _facingTarget = next;
                if (_facingTarget == null && _isClosing && ResumeSlot()) return;
            }

            bool mayTurn = _facingDwell.Advance(_facingTarget, deltaTime);
            if (_facingTarget == null)
            {
                _outOfReachAge = 0f;
                return;
            }
            bool facingInReach = ShipEngagement.CanEngage(_facingTarget, _movement, _weapon, isHolding: true);
            _isFacingWithGuns = _isFacingWithGuns && _gunFacingTarget == _facingTarget
                ? facingInReach
                : ShipEngagement.CanEngage(_facingTarget, _movement, _weapon);
            _gunFacingTarget = _facingTarget;
            if (ShouldCloseIn(facingInReach, deltaTime, isSearchDue))
            {
                CloseIn();
                return;
            }
            // Short of the slot the ship only turns: a hold would stop the next try.
            if (_hasArrived) _movement.HoldPosition(_facingTarget);
            // Its guns fire at once; the hull waits out the dwell, so an enemy passing through never swings it.
            if (!mayTurn) return;
            // Guns aim the hull only at an enemy they reach; one beyond reach is faced bow-on, so a waiting
            // formation does not swing broadside to targets it cannot hit.
            if (_isFacingWithGuns)
                _movement.LookAtTarget(_facingTarget);
            else
                _movement.LookInDirection(
                    _facingTarget.GetFacade<IEntityTransformFacade>().Transform.position - _movement.CurrentPosition);
        }

        // An arrived ship that has faced only enemies beyond its own reach for CLOSE_IN_DELAY_SECONDS closes in.
        // Transit and anchored ships never do: one flies on, the other cannot leave.
        private bool ShouldCloseIn(bool facingInReach, float deltaTime, bool isSearchDue)
        {
            if (!_hasArrived || facingInReach || _movement.IsMoving || _movement.IsAnchored || InTransit())
            {
                _outOfReachAge = 0f;
                return false;
            }
            _outOfReachAge += deltaTime;
            return _outOfReachAge >= CLOSE_IN_DELAY_SECONDS && isSearchDue && !HasEnemyInHeldReach();
        }

        // Flies to firing range of the facing target on the line from it to the ship; the next enemy in range on the
        // way stops it (stop:enemyInRange) like any approach.
        private void CloseIn()
        {
            Vector3 target = _facingTarget.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 position = _movement.CurrentPosition;
            Vector3 offset = PlanarGeometry.Flatten(position - target);
            float distance = offset.magnitude;
            float range = _weapon.GetEngagementRange(_facingTarget.HealthModel.ShipClass);
            _outOfReachAge = 0f;
            if (distance <= range) return;
            _goal = target + offset * (range / distance);
            _goal.y = position.y;
            _hasArrived = false;
            _isStoppedShort = false;
            _isClosing = true;
            _engagement.ClearPullBack(_member);
            _movement.CancelCombatHold();
            _movement.MoveToPosition(_goal);
            Note("move:closeToRange");
        }

        // Nothing left to face after closing in: back to the slot (or where the rows ahead hold it).
        private bool ResumeSlot()
        {
            _isClosing = false;
            _goal = GetGoal();
            if (IsOnGoal()) return false;
            _hasArrived = false;
            _movement.MoveToPosition(_goal);
            Note("move:resumeSlot");
            return true;
        }

        private void StopShort()
        {
            _hasArrived = true;
            _isStoppedShort = true;
            _isClosing = false;
            Vector3 position = _movement.CurrentPosition;
            _engagement.SetPullBack(_member, _destination.x, _destination.z, position.y,
                _destination.x - position.x, _destination.z - position.z);
        }

        // A ship ahead stopped short: this slot moves back by the same amount, so rows keep their spacing.
        private bool FollowPullBack()
        {
            // Only flying ships follow it. A ship already stopped and facing an enemy holds where it is: a shrinking or
            // cleared pull-back otherwise sent it to a slot off its bow (18:56 battle: Dauntless pivoted -119°
            // to a slot 785 away, then was pulled back again 2.8 s later).
            if (_hasArrived && _facingTarget != null && !_movement.IsMoving) return false;
            Vector3 goal = GetGoal();
            if (PlanarGeometry.Distance(goal, _goal) <= _movement.NavigationRadius) return false;
            _goal = goal;
            // The pulled-back goal is where the ship already is (it is past it): it waits here, no turn-back.
            if (_movement.GetRange(_goal) <= _movement.NavigationRadius)
            {
                if (_movement.IsMoving) _movement.Stop();
                Note("pullBack:stay");
                return false;
            }

            if (_hasArrived)
            {
                _hasArrived = false;
                _movement.CancelCombatHold();
            }

            _movement.MoveToPosition(_goal);
            Note("move:pullBack");
            return true;
        }

        private bool IsOnGoal() =>
            _movement.GetRange(_goal) <= _movement.NavigationRadius * ARRIVAL_RADIUS_FACTOR;

        private Vector3 GetGoal()
        {
            Vector3 position = _movement.CurrentPosition;
            if (!_engagement.TryGetPullBack(_member, _destination.x, _destination.z, position.y, out float pullX,
                    out float pullZ)) return _destination;
            AttackMoveEngagement.GetPulledGoal(position.x, position.z, _destination.x, _destination.z, pullX, pullZ,
                out float goalX, out float goalZ);
            return new Vector3(goalX, _destination.y, goalZ);
        }

        private bool InTransit() => _engagement.IsTransit(Time.time) &&
            _movement.GetRange(_destination) > _weapon.AttackDistance;

        private bool ShouldStop() => InTransit() ? IsRouteBlocked(isHolding: false) : HasEnemyInRange();

        private bool ShouldHold() => InTransit() ? IsRouteBlocked(isHolding: true) : HasEnemyInHeldReach();

        // G6: enemies in reach ahead (toward the destination) block a transit. N2: an enemy in reach that shoots this ship
        // ends the transit for the whole group, from any side.
        private bool IsRouteBlocked(bool isHolding)
        {
            Vector3 position = _movement.CurrentPosition;
            Vector3 heading = _destination - position;
            var enemies = _radar.Enemies;
            int ahead = 0;
            bool capitalAhead = false;
            for (int i = 0; i < enemies.Count; i++)
            {
                IEntity enemy = enemies[i];
                ShipClass enemyClass = enemy.HealthModel.ShipClass;
                if (enemyClass.IsStrikecraft() || enemy.HealthModel.IsDestroyed || !enemy.HealthModel.HasUnits) continue;
                Vector3 enemyPosition = enemy.GetFacade<IEntityTransformFacade>().Transform.position;
                bool inReach = isHolding
                    ? ShipEngagement.CanEngage(enemy, _movement, _weapon, isHolding: true)
                    : ShipEngagement.IsInRange(_movement, _weapon, enemy, enemyPosition);
                if (!inReach) continue;
                if (_threats.IsAttackingSelf(enemy))
                {
                    _engagement.EndTransit();
                    return true;
                }
                Vector3 offset = enemyPosition - position;
                if (offset.x * heading.x + offset.z * heading.z <= 0f) continue;
                ahead++;
                capitalAhead |= enemyClass.HullTier() >= ShipClass.Capital.HullTier();
            }
            bool blocked = AttackMoveEngagement.TransitBlocks(ahead, capitalAhead);
            if (blocked) _engagement.ReportTransitBlocked(Time.time);
            return blocked;
        }

        // An enemy (not strikecraft) inside firing range with the main batteries reaching it bow-on: most guns fire.
        private bool HasEnemyInRange()
        {
            var enemies = _radar.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                IEntity enemy = enemies[i];
                // Strikecraft swarm everywhere; they never stop a warship's approach.
                if (enemy.HealthModel.ShipClass.IsStrikecraft() || enemy.HealthModel.IsDestroyed ||
                    !enemy.HealthModel.HasUnits) continue;
                if (ShipEngagement.IsInRange(_movement, _weapon, enemy,
                        enemy.GetFacade<IEntityTransformFacade>().Transform.position) &&
                    _weapon.MainBatteryReaches(enemy, ShipEngagement.ContactDistance(_movement, enemy), 1f, false))
                    return true;
            }

            return false;
        }

        // Reach with the leave margin: the ship keeps its stop while any enemy stays this close.
        private bool HasEnemyInHeldReach()
        {
            var enemies = _radar.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                IEntity enemy = enemies[i];
                if (!enemy.HealthModel.ShipClass.IsStrikecraft() &&
                    ShipEngagement.CanEngage(enemy, _movement, _weapon, isHolding: true)) return true;
            }

            return false;
        }

        public void Exit()
        {
            _movement.CancelCombatHold();
            _isStoppedShort = false;
            _isClosing = false;
            _engagement.Leave(_member);
            _facingTarget = null;
            _weapon.SetSpreadFire(false);
        }
    }
}
