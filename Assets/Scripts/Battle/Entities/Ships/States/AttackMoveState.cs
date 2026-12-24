using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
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
    public sealed class AttackMoveState : IShipState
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
        // A try that did not move the ship doubles the wait, up to this.
        private const float MOVE_RETRY_MAX_INTERVAL = 16f;
        // Seconds an arrived ship waits with no enemy in its own reach before it closes to firing range of the enemy it
        // faces. Rear rows otherwise sat behind a stopped front row for the whole fight (battle 2026-12-01: 15 s+ at
        // 420 short of the slot, facing an enemy out of reach). Longer than the facing dwell: it turns first.
        private const float CLOSE_IN_DELAY_SECONDS = 4f;
        // The preferred class is part of the ship facing rank (AttackMoveRules.ShipFacingRank), not a filter.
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
        private readonly BattleClock _clock;
        // User 2026-12-07: an AI ship's attack-move facing uses the focus fire slots (null: no limit, tests).
        private readonly IFocusFireClaim _focusFire;
        private readonly Func<IEntity, bool> _mayPickOpen;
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
        // The wait before the next try, and where the ship stood at the last one.
        private float _moveRetryInterval = MOVE_RETRY_INTERVAL;
        private Vector3 _moveRetryStart;
        // Refused a stop on a taken spot: it flies to a free spot ahead (its goal) or on along its leg.
        private bool _isSeekingStopSpot;
        // A search ran since the ship stopped on its slot; until then the order is not finished.
        private bool _hasSearched;
        private bool _hasArrived;
        // Stopped before the slot because an enemy came into reach; flies on once none stays in reach.
        private bool _isStoppedShort;
        // Flying to firing range of the facing target, off the slot; back to the slot once nothing is left to face.
        private bool _isClosing;
        // The last close-in: toward whom and from where. A ship that has not left that spot since, facing the same
        // enemy, had its close-in refused by the planner (it "arrived" in place): it stops asking every few seconds.
        private IEntity _closeInTarget;
        private Vector3 _closeInStart;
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
        private void Note(string what, bool atStop = false)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // clear (stop events only) = no other hull or reserved slot on the spot the ship stands on.
            string clear = !atStop ? "" : _movement.CanStopHere() ? " clear=1" : " clear=0";
            string entry = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} goal=({1:F0},{2:F0}) goalDist={3:F0} slotDist={4:F0} stoppedShort={5} arrived={6}{7}", what,
                _goal.x, _goal.z, _movement.GetRange(_goal), _movement.GetRange(_destination), _isStoppedShort ? 1 : 0,
                _hasArrived ? 1 : 0, clear);
            _pendingEvent = _pendingEvent == null ? entry : _pendingEvent + " | " + entry;
#endif
        }

        public AttackMoveState(IShipMovement movement, IWeaponComponent weapon, IRadarComponent radar,
            IShipThreatSense threats, BattleClock clock, IFocusFireClaim focusFire = null)
        {
            _focusFire = focusFire;
            _mayPickOpen = enemy => ShipEngagement.MayPick(enemy, _threats) && _focusFire.HasSlot(enemy);
            _movement = movement;
            _weapon = weapon;
            _radar = radar;
            _threats = threats;
            _clock = clock;
            _rangeTo = enemy => _movement.GetRange(enemy.GetFacade<IEntityTransformFacade>().Transform.position);
            _isInHeldReach = enemy => ShipEngagement.CanEngage(enemy, _movement, _weapon, isHolding: true);
            _hasEnemyInHeldReach = () => HasEnemyInHeldReach();
            _priority = enemy => AttackMoveRules.ShipFacingRank(
                ShipEngagement.CanEngage(enemy, _movement, _weapon), ShipEngagement.IsAhead(enemy, _movement),
                ShipEngagement.IsPreferred(enemy, _weapon),
                // Both 0–2: an anti-strikecraft escort faces squadrons attacking team squadrons first (zone macro).
                Mathf.Max(ShipEngagement.ThreatRank(enemy, threats),
                    ShipEngagement.StrikecraftFocus(enemy, threats, _weapon)));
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
            _isSeekingStopSpot = false;
            _closeInTarget = null;
            _isFacingWithGuns = false;
            _gunFacingTarget = null;
            _facingDwell.Reset();
            _outOfReachAge = 0f;
            _hasSearched = false;
            _member = _engagement.Join();
            _weapon.SetSpreadFire(true);
            _goal = _destination;
            bool shouldHold = InTransit() ? IsRouteBlocked(isHolding: true) : CanFightFromHere();
            if (shouldHold && (!_movement.IsMoving || _movement.CanStopHere()))
            {
                // Already in reach of an enemy: it fights from here, even when its slot is behind it (a new order
                // turned whole groups around to fly back to their rows). It may stand past its slot.
                if (_movement.IsMoving) _movement.Stop();
                _hasArrived = true;
                _isStoppedShort = !IsOnGoal();
                Note("enter:hold", atStop: true);
            }
            // In reach, flying, and the spot is taken: on to the free spot ahead instead of stopping inside a hull.
            else if (shouldHold && HeadForStopSpot("enter:spotTaken"))
            {
            }
            // A ship on its goal stays put: a re-plan this short only loops around it.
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
            _moveRetryInterval = MOVE_RETRY_INTERVAL;
            _moveRetryStart = _movement.CurrentPosition;
            _nextMoveRetryTime = _clock.Elapsed + MOVE_RETRY_INTERVAL;
            _nextSearchTime = _clock.Elapsed + UnityEngine.Random.value * SEARCH_INTERVAL;
        }

        public void Tick(float deltaTime)
        {
            _engagement.Report(_member, _radar.Enemies);
            bool isSearchDue = _clock.Elapsed >= _nextSearchTime;
            if (!_hasArrived)
            {
                if (_movement.IsMoving)
                {
                    // Flying with the group until an enemy is in this ship's own firing range: it fights from there.
                    if (!isSearchDue || !ShouldStop()) return;
                    // Never inside another hull or on a slot another ship flies to: it heads for the nearest free spot
                    // ahead and stops there, or on the first free spot on the way (battle 2026-12-14 12:17: stops on a
                    // taken spot started 3,833 s of standing overlap; the ships behind flew into them).
                    if (!_movement.CanStopHere())
                    {
                        _nextSearchTime = _clock.Elapsed + SEARCH_INTERVAL;
                        HeadForStopSpot("stop:spotTaken");
                        return;
                    }
                    _movement.Stop();
                    StopShort();
                    Note("stop:enemyInRange", atStop: true);
                }
                else if (IsOnGoal())
                {
                    _hasArrived = true;
                    // On the free spot it took instead of its stop: it closes in to the slot once the enemies are gone.
                    if (_isSeekingStopSpot) StopShort();
                    Note("arrived", atStop: true);
                }
                else if (ShouldStop())
                {
                    StopShort();
                    Note("stop:enemyInRangeAtRest", atStop: true);
                }
                // An anchored ship cannot leave: it only turns toward its contacts below.
                else if (!_movement.IsAnchored && _clock.Elapsed >= _nextMoveRetryTime)
                {
                    // Stopped short of the slot: try again instead of holding where the failed plan left it. A try
                    // that did not move the ship doubles the wait: the slot is taken or walled off, and 69 ships asked
                    // 3,033 times in one battle (2026-12-14 12:17).
                    Vector3 position = _movement.CurrentPosition;
                    _moveRetryInterval = PlanarGeometry.Distance(position, _moveRetryStart) < _movement.NavigationRadius
                        ? Mathf.Min(_moveRetryInterval * 2f, MOVE_RETRY_MAX_INTERVAL)
                        : MOVE_RETRY_INTERVAL;
                    _moveRetryStart = position;
                    _nextMoveRetryTime = _clock.Elapsed + _moveRetryInterval;
                    _movement.MoveToPosition(_goal);
                    Note("move:retry");
                    return;
                }
            }
            else if (_isStoppedShort && isSearchDue && !ShouldHold())
            {
                // The near side of a structure is shot away and its guns fall short: it goes on closing on the structure
                // instead of flying back to a slot that may lie farther off.
                if (_facingTarget != null && !_facingTarget.Status.IsDestroyed &&
                    ShipEngagement.IsStructure(_facingTarget) && !_movement.IsAnchored && !InTransit() && CloseIn())
                {
                    return;
                }
                // The enemies in range are gone or out of it: close in toward the slot again, never past it.
                _isStoppedShort = false;
                _isSeekingStopSpot = false;
                _goal = _destination;
                if (!IsOnGoal())
                {
                    _hasArrived = false;
                    if (_facingTarget != null && IsFocusLimited()) _focusFire.Release();
                    _facingTarget = null;
                    _movement.MoveToPosition(_goal);
                    Note("move:closeIn");
                    return;
                }
                Note("closeIn:onGoal");
            }

            if (isSearchDue)
            {
                _nextSearchTime = _clock.Elapsed + SEARCH_INTERVAL;
                _hasSearched = true;
                // Sticky: a facing target is kept until it dies or leaves the group's contacts; an in-reach one also
                // until it leaves reach, an out-of-reach one until another enemy comes into reach.
                // Battle 20261207_125225: AI attack-moves never asked the focus fire slots (11 ships on one MC80
                // Justice). An AI ship takes an enemy with a free slot while one is in its contacts.
                bool limited = IsFocusLimited() && HasOpenContact();
                IEntity next = _engagement.KeepsFacing(_facingTarget, _isInHeldReach, _hasEnemyInHeldReach)
                    ? _facingTarget
                    : _engagement.SelectTarget(_member, _rangeTo, NOT_PREFERRED, limited ? _mayPickOpen : _mayPick,
                        _priority);
                if (next != _facingTarget && IsFocusLimited())
                {
                    _focusFire.Release();
                    if (next != null) _focusFire.TryClaim(next);
                }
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
            _isFacingWithGuns = ShipEngagement.CanEngage(_facingTarget, _movement, _weapon,
                isHolding: _isFacingWithGuns && _gunFacingTarget == _facingTarget);
            _gunFacingTarget = _facingTarget;
            if (ShouldCloseIn(deltaTime, isSearchDue))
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

        // The nearest free spot ahead becomes the goal, once per stop: asked again only after the ship stopped or took
        // a new goal. None in reach: it flies on and stops on the first free spot of its leg, which ends on its slot.
        private bool HeadForStopSpot(string what)
        {
            if (_isSeekingStopSpot) return false;
            _isSeekingStopSpot = true;
            if (!_movement.TryFindStopSpot(out Vector3 spot)) return false;
            _goal = spot;
            _movement.MoveToPosition(_goal, preserveCourse: true);
            Note(what);
            return true;
        }

        // An arrived ship that has faced only enemies beyond its own reach for CLOSE_IN_DELAY_SECONDS closes in.
        // Transit and anchored ships never do: one flies on, the other cannot leave.
        private bool ShouldCloseIn(float deltaTime, bool isSearchDue)
        {
            bool isStructure = ShipEngagement.IsStructure(_facingTarget);
            // A structure at the edge of reach is worth one close-in; after it, the ship stays while its guns reach.
            bool canFight = !isStructure ? _isFacingWithGuns :
                _closeInTarget == _facingTarget
                    ? ShipEngagement.CanEngage(_facingTarget, _movement, _weapon)
                    : ShipEngagement.IsCloseEnough(_facingTarget, _movement, _weapon);
            if (!_hasArrived || canFight || _movement.IsMoving || _movement.IsAnchored || InTransit())
            {
                _outOfReachAge = 0f;
                return false;
            }
            _outOfReachAge += deltaTime;
            return _outOfReachAge >= CLOSE_IN_DELAY_SECONDS && isSearchDue &&
                   !HasEnemyInHeldReach(except: isStructure ? _facingTarget : null);
        }

        // Flies to firing range of the facing target on the line from it to the ship; the next enemy in range on the
        // way stops it (stop:enemyInRange) like any approach.
        private bool CloseIn()
        {
            Vector3 target = _facingTarget.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 position = _movement.CurrentPosition;
            Vector3 offset = PlanarGeometry.Flatten(position - target);
            float distance = offset.magnitude;
            float range = _weapon.GetEngagementRange(_facingTarget.Status.ShipClass);
            // The hardpoints left standing on a structure may be the ones on its far side.
            if (ShipEngagement.IsStructure(_facingTarget)) range *= ShipEngagement.STANDOFF_RANGE_FACTOR;
            _outOfReachAge = 0f;
            if (distance <= range) return false;
            // Battle 2026-12-01 18:04: a Gladiator re-sent the same refused close-in every 4 s without moving.
            if (_facingTarget == _closeInTarget &&
                PlanarGeometry.Distance(position, _closeInStart) < _movement.NavigationRadius) return false;
            _closeInTarget = _facingTarget;
            _closeInStart = position;
            _goal = target + offset * (range / distance);
            _goal.y = position.y;
            _hasArrived = false;
            _isStoppedShort = false;
            _isClosing = true;
            _movement.CancelCombatHold();
            _movement.MoveToPosition(_goal);
            Note("move:closeToRange");
            return true;
        }

        // Nothing left to face after closing in: back to the slot.
        private bool ResumeSlot()
        {
            _isClosing = false;
            _goal = _destination;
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
            _isSeekingStopSpot = false;
        }

        private bool IsOnGoal() =>
            _movement.GetRange(_goal) <= _movement.NavigationRadius * ARRIVAL_RADIUS_FACTOR;

        private bool InTransit() => _engagement.IsTransit(_clock.Elapsed) &&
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
                ShipClass enemyClass = enemy.Status.ShipClass;
                if (enemyClass.IsStrikecraft() || enemy.Status.IsDestroyed || !enemy.Status.HasUnits) continue;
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
            bool blocked = AttackMoveRules.TransitBlocks(ahead, capitalAhead);
            if (blocked) _engagement.ReportTransitBlocked(_clock.Elapsed);
            return blocked;
        }

        // An enemy (not strikecraft) inside firing range.
        private bool HasEnemyInRange()
        {
            var enemies = _radar.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                IEntity enemy = enemies[i];
                // Strikecraft swarm everywhere; they never stop a warship's approach.
                if (enemy.Status.ShipClass.IsStrikecraft() || enemy.Status.IsDestroyed ||
                    !enemy.Status.HasUnits) continue;
                if (ShipEngagement.IsInRange(_movement, _weapon, enemy,
                        enemy.GetFacade<IEntityTransformFacade>().Transform.position))
                    return true;
            }

            return false;
        }

        // Reach with the leave margin: the ship keeps its stop while any enemy stays this close.
        private bool HasEnemyInHeldReach(IEntity except = null)
        {
            var enemies = _radar.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                IEntity enemy = enemies[i];
                if (enemy != except && !enemy.Status.ShipClass.IsStrikecraft() &&
                    ShipEngagement.CanEngage(enemy, _movement, _weapon, isHolding: true)) return true;
            }

            return false;
        }

        // A new order keeps the ship where it is: an enemy ship in held reach, or a structure at firing distance.
        private bool CanFightFromHere()
        {
            var enemies = _radar.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                IEntity enemy = enemies[i];
                if (enemy.Status.ShipClass.IsStrikecraft()) continue;
                bool canFight = ShipEngagement.IsStructure(enemy)
                    ? ShipEngagement.IsCloseEnough(enemy, _movement, _weapon)
                    : ShipEngagement.CanEngage(enemy, _movement, _weapon, isHolding: true);
                if (canFight) return true;
            }

            return false;
        }

        public void Exit()
        {
            _movement.CancelCombatHold();
            _isStoppedShort = false;
            _isClosing = false;
            _engagement.Leave(_member);
            if (_facingTarget != null && IsFocusLimited()) _focusFire.Release();
            _facingTarget = null;
            _weapon.SetSpreadFire(false);
        }

        private bool IsFocusLimited() => _focusFire != null && _focusFire.AppliesToEveryPick;

        private bool HasOpenContact()
        {
            for (int i = 0; i < _radar.Enemies.Count; i++)
                if (_mayPickOpen(_radar.Enemies[i])) return true;
            return false;
        }
    }
}
