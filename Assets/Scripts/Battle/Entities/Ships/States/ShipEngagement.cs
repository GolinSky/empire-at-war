using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public static class ShipEngagement
    {
        /// <summary>Share of its engagement range an attacking ship flies to; group Attack slots use it too.</summary>
        public const float STANDOFF_RANGE_FACTOR = 0.65f;
        private const float SIEGE_CLEARANCE_MARGIN = 1f;
        /// <summary>
        /// A ship already holding on a target keeps holding while the target is within this multiple of its reach;
        /// without the margin a target drifting across the reach edge restarted the approach every few frames.
        /// </summary>
        public const float HELD_REACH_FACTOR = 1.1f;
        /// <summary>Team-vision search radius for threats; reach is checked afterwards per contact.</summary>
        public const float TEAM_THREAT_RADIUS = 1500f;
        // Seconds a target picked by the ship itself must stay picked before the hull turns to it. Guns fire at once;
        // an enemy passing through reach (a squadron, a ship flying by) never swings the hull.
        public const float FACING_DWELL_SECONDS = 2f;
        private const int STATION_ATTACKER_RANK = 2;
        private const int SELF_ATTACKER_RANK = 1;

        public static bool CanEngage(IEntity enemy, IShipMovement movement,
            IWeaponComponent weapon)
        {
            return !enemy.Status.IsDestroyed && enemy.Status.HasUnits &&
                   IsInReach(movement, weapon, enemy, enemy.GetFacade<IEntityTransformFacade>().Transform.position);
        }

        /// <summary>
        /// <see cref="CanEngage(IEntity, IShipMovement, IWeaponComponent)"/> with the leave margin when the ship
        /// already holds on the enemy and that enemy can move.
        /// </summary>
        public static bool CanEngage(IEntity enemy, IShipMovement movement, IWeaponComponent weapon, bool isHolding)
        {
            // No margin on a structure: it never drifts across the edge, but each destroyed hardpoint moves the nearest
            // standing one away, and inside the margin no gun may reach any (battle 2026-12-23, silent ships at a Golan).
            bool hasMargin = isHolding && (!IsStructure(enemy) || UsesCloseSiegeApproach(movement, weapon, enemy));
            return !enemy.Status.IsDestroyed && enemy.Status.HasUnits &&
                   IsInReach(movement, weapon, enemy, enemy.GetFacade<IEntityTransformFacade>().Transform.position,
                       hasMargin ? HELD_REACH_FACTOR : 1f);
        }

        /// <summary>
        /// Whether a ship that picks this enemy may fight from where it is instead of flying closer. A structure never
        /// comes closer, so it takes the firing distance (<see cref="IsInRange"/>), not the edge of reach: battle
        /// 2026-12-23, ships stopped at the edge had 0-1 hardpoints of a Golan III or an Empress in reach.
        /// </summary>
        public static bool IsCloseEnough(IEntity enemy, IShipMovement movement, IWeaponComponent weapon) =>
            IsStructure(enemy) ? IsAtFiringDistance(enemy, movement, weapon) : CanEngage(enemy, movement, weapon);

        /// <summary>
        /// Whether an attacking ship holds here. Against a structure a flying ship stops at firing distance; a ship at
        /// rest (holding, or its leg ended short on a crowded ring) stays while its guns reach.
        /// </summary>
        public static bool CanHoldOn(IEntity enemy, IShipMovement movement, IWeaponComponent weapon, bool isHolding) =>
            isHolding || !movement.IsMoving || !IsStructure(enemy) || UsesCloseSiegeApproach(movement, weapon, enemy)
                ? CanEngage(enemy, movement, weapon, isHolding)
                : IsAtFiringDistance(enemy, movement, weapon);

        /// <summary>A station, defense platform or mining facility: it never moves.</summary>
        public static bool IsStructure(IEntity entity) => entity.TryGetFacade(out IStructureKindFacade _);

        private static bool IsAtFiringDistance(IEntity enemy, IShipMovement movement, IWeaponComponent weapon) =>
            !enemy.Status.IsDestroyed && enemy.Status.HasUnits &&
            IsInRange(movement, weapon, enemy, enemy.GetFacade<IEntityTransformFacade>().Transform.position);

        /// <summary>
        /// Only anti-strikecraft escorts (corvettes and frigates with the anti-strikecraft role, not carriers: CR90,
        /// Tartan, CD-273, Carrack) pick squadrons as their own target. Every other ship leaves squadrons to its guns and
        /// never turns its hull for them (user 2026-12-01: 185 of 399 hull turns in one battle were at squadrons).
        /// </summary>
        public static bool PicksStrikecraft(UnitRole roles, ShipClass shipClass) =>
            (roles & UnitRole.AntiStrikecraft) != 0 && (roles & UnitRole.Carrier) == 0 &&
            shipClass.HullTier() <= ShipClass.Frigate.HullTier();

        // An enemy up to this far off the bow is "ahead": facing it costs a broadside ship at most a short turn.
        private const float AHEAD_HALF_ANGLE_DEGREES = 100f;

        /// <summary>Whether the enemy lies within <see cref="AHEAD_HALF_ANGLE_DEGREES"/> of the hull's bow.</summary>
        public static bool IsAhead(IEntity enemy, IShipMovement movement)
        {
            Vector3 bearing = PlanarGeometry.Flatten(
                enemy.GetFacade<IEntityTransformFacade>().Transform.position - movement.CurrentPosition);
            return bearing.sqrMagnitude <= Mathf.Epsilon ||
                   Vector3.Angle(PlanarGeometry.Flatten(movement.Forward), bearing) <= AHEAD_HALF_ANGLE_DEGREES;
        }

        /// <summary>A target the ship may pick itself: no strikecraft unless it <see cref="PicksStrikecraft"/>.</summary>
        public static bool MayPick(IEntity enemy, IShipThreatSense threats) =>
            threats.PicksStrikecraft || !enemy.Status.ShipClass.IsStrikecraft();

        /// <summary>A mobile ship of corvette size or bigger: no strikecraft, platform, satellite or mine.</summary>
        public static bool IsWarship(IEntity enemy) =>
            enemy.Status.ShipClass.HullTier() > 0 && enemy.TryGetFacade(out IUnitOrderObserverFacade _);

        /// <summary>The nearest non-strikecraft enemy on radar inside held weapon reach; false when none.</summary>
        public static bool TryGetNearestInHeldReach(IRadarComponent radar, IShipMovement movement,
            IWeaponComponent weapon, out Vector3 enemyPosition)
        {
            enemyPosition = default;
            float nearest = float.PositiveInfinity;
            var enemies = radar.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                IEntity enemy = enemies[i];
                if (enemy.Status.ShipClass.IsStrikecraft() ||
                    !CanEngage(enemy, movement, weapon, isHolding: true)) continue;
                Vector3 position = enemy.GetFacade<IEntityTransformFacade>().Transform.position;
                float range = movement.GetRange(position);
                if (range >= nearest) continue;
                nearest = range;
                enemyPosition = position;
            }

            return !float.IsPositiveInfinity(nearest);
        }

        /// <summary>2 = attacks a team station, 1 = attacks this ship, 0 = neither.</summary>
        public static int ThreatRank(IEntity enemy, IShipThreatSense threats) =>
            threats.IsAttackingTeamStation(enemy) ? STATION_ATTACKER_RANK :
            threats.IsAttackingSelf(enemy) ? SELF_ATTACKER_RANK : 0;

        /// <summary>
        /// Zone macro rule 2 (user 2026-12-07): an anti-strikecraft escort (<see cref="IShipThreatSense.PicksStrikecraft"/>)
        /// focuses squadrons first: 2 = a strikecraft attacking a team strikecraft, 1 = any other strikecraft, 0 = not
        /// a strikecraft, or the ship does not pick them or its guns defer them (<see cref="DefersStrikecraft"/>).
        /// </summary>
        public static int StrikecraftFocus(IEntity enemy, IShipThreatSense threats, IWeaponComponent weapon)
        {
            if (!threats.PicksStrikecraft || !enemy.Status.ShipClass.IsStrikecraft() ||
                DefersStrikecraft(enemy, weapon)) return 0;
            return threats.IsAttackingTeamStrikecraft(enemy) ? 2 : 1;
        }

        /// <summary>
        /// A ship built for ships fights ships and structures before any strikecraft, whatever the threat: its heavy
        /// guns skip strikecraft while a ship is near, so lasers and point defense handle squadrons.
        /// </summary>
        public static bool DefersStrikecraft(IEntity enemy, IWeaponComponent weapon) =>
            weapon.PreferredTarget == TargetPreference.Ships && enemy.Status.ShipClass.IsStrikecraft();

        /// <summary>
        /// Main-target choice for ships without an attack order: strikecraft only for ships that
        /// <see cref="IShipThreatSense.PicksStrikecraft"/>; an enemy with a free focus fire slot before a full one
        /// (a full one only when nothing else is in reach); then the higher <see cref="StrikecraftFocus"/> (an
        /// anti-strikecraft escort takes squadrons first, those attacking team squadrons before the rest); then for a
        /// ship built for ships any non-strikecraft enemy
        /// (<see cref="DefersStrikecraft"/>); then one ahead of the hull (<see cref="IsAhead"/>) before one behind it;
        /// then attacker of a team station, then attacker of this ship, then what the loadout prefers, then the biggest
        /// hull class, then the nearest. Dead or cloaked candidates are skipped; null when none is left.
        /// </summary>
        public static IEntity SelectThreat(IReadOnlyList<IEntity> candidates, IShipMovement movement,
            IWeaponComponent weapon, IShipThreatSense threats, IFocusFireClaim focusFire)
        {
            IEntity best = null;
            bool bestOpen = false;
            int bestFocus = 0;
            int bestRank = -1;
            bool bestDeferred = false;
            bool bestAhead = false;
            bool bestPreferred = false;
            int bestTier = -1;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < candidates.Count; i++)
            {
                IEntity enemy = candidates[i];
                if (enemy.IsCloaked() || enemy.Status.IsDestroyed || !enemy.Status.HasUnits ||
                    !MayPick(enemy, threats)) continue;
                bool open = focusFire.HasSlot(enemy);
                if (best != null && bestOpen && !open) continue;
                bool replacesFull = best != null && !bestOpen && open;
                int focus = StrikecraftFocus(enemy, threats, weapon);
                if (!replacesFull && best != null && focus < bestFocus) continue;
                // A higher strikecraft focus replaces the pick whatever the later keys, as an open slot does.
                replacesFull |= best != null && focus > bestFocus;
                bool deferred = DefersStrikecraft(enemy, weapon);
                if (!replacesFull && best != null && deferred && !bestDeferred) continue;
                // An open enemy replaces a full pick, and a first non-deferred enemy a deferred pick, whatever the rank.
                bool replacesDeferred = replacesFull || best != null && bestDeferred && !deferred;
                bool ahead = IsAhead(enemy, movement);
                if (!replacesDeferred && best != null && deferred == bestDeferred && bestAhead && !ahead) continue;
                // A first enemy ahead replaces one behind the hull whatever the rank.
                replacesDeferred |= best != null && deferred == bestDeferred && !bestAhead && ahead;
                int rank = ThreatRank(enemy, threats);
                if (!replacesDeferred && rank < bestRank) continue;
                bool preferred = IsPreferred(enemy, weapon);
                int tier = enemy.Status.ShipClass.HullTier();
                float distance = movement.GetRange(enemy.GetFacade<IEntityTransformFacade>().Transform.position);
                if (!replacesDeferred && rank == bestRank)
                {
                    if (bestPreferred && !preferred) continue;
                    if (preferred == bestPreferred)
                    {
                        if (tier < bestTier) continue;
                        if (tier == bestTier && distance >= bestDistance) continue;
                    }
                }

                best = enemy;
                bestOpen = open;
                bestFocus = focus;
                bestRank = rank;
                bestDeferred = deferred;
                bestAhead = ahead;
                bestPreferred = preferred;
                bestTier = tier;
                bestDistance = distance;
            }

            return best;
        }

        /// <summary>
        /// Whether a fresh <see cref="SelectThreat"/> pick should replace the held target: a higher
        /// <see cref="StrikecraftFocus"/>, a ship over deferred
        /// strikecraft (<see cref="DefersStrikecraft"/>), a higher threat rank, or the same rank and a preferred enemy
        /// over one the loadout is not built for.
        /// </summary>
        public static bool Outranks(IEntity candidate, IEntity held, IWeaponComponent weapon,
            IShipThreatSense threats)
        {
            int candidateFocus = StrikecraftFocus(candidate, threats, weapon);
            int heldFocus = StrikecraftFocus(held, threats, weapon);
            if (candidateFocus != heldFocus) return candidateFocus > heldFocus;
            bool candidateDeferred = DefersStrikecraft(candidate, weapon);
            bool heldDeferred = DefersStrikecraft(held, weapon);
            if (candidateDeferred != heldDeferred) return heldDeferred;
            int candidateRank = ThreatRank(candidate, threats);
            int heldRank = ThreatRank(held, threats);
            if (candidateRank != heldRank) return candidateRank > heldRank;
            return IsPreferred(candidate, weapon) && !IsPreferred(held, weapon);
        }

        public static bool IsInRange(IShipMovement movement, IWeaponComponent weapon, IEntity target,
            Vector3 targetPosition)
        {
            float centerDistance = movement.GetRange(targetPosition);
            if (UsesCloseSiegeApproach(movement, weapon, target))
            {
                return centerDistance <=
                       SiegeStandoffDistance(movement, target, targetPosition) + SIEGE_CLEARANCE_MARGIN;
            }

            float distance = GunDistance(centerDistance, movement.CurrentPosition, target, out bool toHardPoint);
            return weapon.HasEnoughRange(distance, ReachFloor(movement, target, toHardPoint),
                target.Status.ShipClass);
        }

        /// <summary>
        /// Full-reach test: an ordered ship holds while this is true and resumes only when it fails.
        /// <paramref name="reachFactor"/> scales every reach (<see cref="HELD_REACH_FACTOR"/> for a held ship).
        /// </summary>
        public static bool IsInReach(IShipMovement movement, IWeaponComponent weapon, IEntity target,
            Vector3 targetPosition, float reachFactor = 1f)
        {
            float centerDistance = movement.GetRange(targetPosition);
            if (UsesCloseSiegeApproach(movement, weapon, target))
            {
                return centerDistance / reachFactor <=
                       SiegeStandoffDistance(movement, target, targetPosition) + SIEGE_CLEARANCE_MARGIN;
            }

            float distance = GunDistance(centerDistance, movement.CurrentPosition, target, out bool toHardPoint) /
                             reachFactor;
            if (weapon is IArtilleryCapability artillery)
            {
                float artilleryRange = artillery.GetArtilleryRange(target.Status.ShipClass);
                if (artilleryRange > 0f && distance <= artilleryRange)
                {
                    return true;
                }
            }

            return weapon.IsWithinReach(distance, ReachFloor(movement, target, toHardPoint), target.Status.ShipClass);
        }

        /// <summary>Whether the ship's guns would reach the target from <paramref name="origin"/>.</summary>
        public static bool IsInReachFrom(Vector3 origin, IShipMovement movement, IWeaponComponent weapon,
            IEntity target)
        {
            float centerDistance = PlanarGeometry.Distance(origin,
                target.GetFacade<IEntityTransformFacade>().Transform.position);
            float distance = GunDistance(centerDistance, origin, target, out bool toHardPoint);
            if (weapon is IArtilleryCapability artillery)
            {
                float artilleryRange = artillery.GetArtilleryRange(target.Status.ShipClass);
                if (artilleryRange > 0f && distance <= artilleryRange)
                {
                    return true;
                }
            }

            return weapon.IsWithinReach(distance, ReachFloor(movement, target, toHardPoint), target.Status.ShipClass);
        }

        /// <summary>An enemy the ship's loadout is built for; AI target searches take these before the others.</summary>
        public static bool IsPreferred(IEntity enemy, IWeaponComponent weapon) =>
            weapon.PreferredTarget.Prefers(enemy.Status.ShipClass);

        /// <summary>
        /// The nearest live radar contact, best tier first: the previous target's class, then what the loadout
        /// prefers, then anything. With <paramref name="inRangeOnly"/> only contacts the guns already reach count.
        /// Null when none qualifies.
        /// </summary>
        public static IEntity FindNearestEnemy(IRadarComponent radar, IShipMovement movement, IWeaponComponent weapon,
            bool inRangeOnly, ShipClass? previousClass = null)
        {
            IEntity best = null;
            int bestTier = -1;
            float bestDistance = float.PositiveInfinity;
            // Indexed: ObservableList boxes its enumerator.
            for (int i = 0; i < radar.Enemies.Count; i++)
            {
                IEntity enemy = radar.Enemies[i];
                if (inRangeOnly && !CanEngage(enemy, movement, weapon)) continue;
                Offer(enemy, movement, weapon, previousClass, ref best, ref bestTier, ref bestDistance);
            }

            return best;
        }

        /// <summary>Same choice as the radar overload, over an explicit candidate list (team contacts).</summary>
        public static IEntity FindNearestEnemy(IReadOnlyList<IEntity> candidates, IShipMovement movement,
            IWeaponComponent weapon, ShipClass? previousClass = null)
        {
            IEntity best = null;
            int bestTier = -1;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < candidates.Count; i++)
                Offer(candidates[i], movement, weapon, previousClass, ref best, ref bestTier, ref bestDistance);
            return best;
        }

        private static void Offer(IEntity enemy, IShipMovement movement, IWeaponComponent weapon,
            ShipClass? previousClass, ref IEntity best, ref int bestTier, ref float bestDistance)
        {
            if (enemy.IsCloaked() || enemy.Status.IsDestroyed || !enemy.Status.HasUnits) return;
            int tier = previousClass.HasValue && enemy.Status.ShipClass == previousClass.Value ? 2 :
                IsPreferred(enemy, weapon) ? 1 : 0;
            if (tier < bestTier) return;
            float distance = movement.GetRange(enemy.GetFacade<IEntityTransformFacade>().Transform.position);
            if (tier == bestTier && distance >= bestDistance) return;
            best = enemy;
            bestTier = tier;
            bestDistance = distance;
        }

        /// <summary>
        /// Closest center distance navigation allows between the ship and the target.
        /// Targets without a footprint (squadrons, platforms) do not block hulls.
        /// </summary>
        public static float ContactDistance(IShipMovement movement, IEntity target)
        {
            // A station's footprint radius is its map keep-out ring; navigation blocks only its hull box, so ships close
            // to the hull (user 2026-12-05). Battle 2026-12-05: a Mandator held at the ring, 744 from a Separatist
            // station whose hull reaches 124 (ring 261), and its aft main batteries never reached.
            if (target.TryGetFacade(out IStationHullFacade hull))
                return movement.NavigationRadius +
                       hull.GetHullRadius(target.GetFacade<IEntityTransformFacade>().Transform.position);
            float targetRadius = target.TryGetFacade(out INavigationFootprintFacade footprint)
                ? footprint.NavigationRadius
                : 0f;
            return movement.NavigationRadius + targetRadius;
        }


        /// <summary>
        /// The one range measure: planar distance from <paramref name="origin"/> to the target's nearest standing
        /// hardpoint (hardpoints sit on the hull, so this is the gap to the hull the guns shoot at). Measured to the
        /// center, every attacker stood at a different gap from each target, depending on the target's size and layout
        /// (user 2026-12-10, 2026-12-17). A target with no standing hardpoint is measured to its center.
        /// </summary>
        public static float GunDistance(float centerDistance, Vector3 origin, IEntity target) =>
            GunDistance(centerDistance, origin, target, out _);

        // toHardPoint: false when the target has no standing hardpoint and the center distance is returned.
        private static float GunDistance(float centerDistance, Vector3 origin, IEntity target, out bool toHardPoint)
        {
            toHardPoint = false;
            if (!target.TryGetFacade(out IHardPointsFacade facade))
            {
                return centerDistance;
            }

            IReadOnlyList<IHardPointStatus> hardPoints = facade.HardPoints;
            float nearestSquared = float.PositiveInfinity;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                IHardPointStatus hardPoint = hardPoints[i];
                if (!hardPoint.IsInstalled || hardPoint.IsDestroyed)
                {
                    continue;
                }

                nearestSquared = Mathf.Min(nearestSquared, PlanarGeometry.DistanceSquared(origin, hardPoint.Position));
            }

            if (float.IsPositiveInfinity(nearestSquared))
            {
                return centerDistance;
            }

            toHardPoint = true;
            return Mathf.Sqrt(nearestSquared);
        }

        // Closest stop the guns ask for: the own hull when measured to a hardpoint on the target's hull; both hulls
        // when measured to the target's center.
        private static float ReachFloor(IShipMovement movement, IEntity target, bool toHardPoint) =>
            toHardPoint ? movement.NavigationRadius : ContactDistance(movement, target);

        /// <summary>
        /// Commits to one firing-range approach until arrival or a new target.
        /// </summary>
        public static void Pursue(IShipMovement movement, IWeaponComponent weapon,
            IEntity target, bool newTarget = false)
        {
            if (!newTarget && movement.IsMoving) return;
            movement.MoveToPosition(GetStandoffPosition(movement, weapon, target), preserveCourse: !newTarget);
        }

        public static Vector3 GetStandoffPosition(IShipMovement movement,
            IWeaponComponent weapon, IEntity target, Vector3 formationOffset = default,
            float standoffFactor = STANDOFF_RANGE_FACTOR)
        {
            Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            float distance = UsesCloseSiegeApproach(movement, weapon, target)
                ? SiegeStandoffDistance(movement, target, targetPosition)
                : Mathf.Max(weapon.GetEngagementRange(target.Status.ShipClass) * standoffFactor,
                    ContactDistance(movement, target));
            Vector3 fromTarget = movement.CurrentPosition - targetPosition;
            fromTarget.y = 0f;
            return targetPosition + PlanarGeometry.NormalizeDirection(formationOffset, fromTarget) * distance;
        }

        // The point on the line to the fight where the ship would sit at engagement range; the ship's own position
        // when it is already that close.
        public static Vector3 FireRangePoint(Vector3 position, Vector3 fight, float range)
        {
            Vector3 offset = position - fight;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance <= range) return position;
            Vector3 approach = fight + offset * (range / distance);
            approach.y = position.y;
            return approach;
        }

        // A footprint larger than nominal weapon reach makes the normal contact slack a substantial loss
        // of mount coverage. Only ships that are already contact-limited need to close against structures.
        private static bool UsesCloseSiegeApproach(IShipMovement movement, IWeaponComponent weapon, IEntity target) =>
            weapon.CanUseSiegeApproach(target) &&
            !weapon.HasEnoughRange(movement.NavigationRadius, 0f, target.Status.ShipClass);

        private static float SiegeStandoffDistance(IShipMovement movement, IEntity target, Vector3 center)
        {
            // The station's map generation keep-out radius can be much larger than its live navigation obstacle.
            if (target.TryGetFacade(out IStationHullFacade hull))
                return movement.NavigationRadius + hull.GetHullRadius(center) + SIEGE_CLEARANCE_MARGIN;

            return ContactDistance(movement, target) + SIEGE_CLEARANCE_MARGIN;
        }
    }
}
