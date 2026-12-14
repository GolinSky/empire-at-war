using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// How far one <see cref="WeaponComponent"/>'s guns reach and which hull facing brings the most firepower to bear.
    /// Owns the facing solver and its scratch; hardpoints, modifiers, the view transform and the targets come per call.
    /// </summary>
    internal sealed class WeaponReach
    {
        // The ship stops a bit inside its range so hardpoints on the far side of the hull still reach.
        private const float ENGAGE_RANGE_FACTOR = 0.8f;
        // A hull too large for its range stops near hull contact, give or take navigation slack.
        private const float CONTACT_ENGAGE_FACTOR = 1.15f;
        private const float HARD_POINT_APPROACH_RANGE_FACTOR = 0.95f;
        // Without a main battery: the share of reachable gun weight that must reach bow-on is 1 / divisor.
        private const int SECONDARY_REACH_DIVISOR = 2;
        private const int HELD_SECONDARY_REACH_DIVISOR = 3;
        // Facing weights are DPS in tenths, so the solver keeps integer scores.
        private const float FACING_WEIGHT_SCALE = 10f;

        private readonly List<Vector3> _facingTargetPositions = new List<Vector3>();
        private readonly List<Vector3> _approachPoints = new List<Vector3>();
        private readonly List<IHardPointTarget> _facingTargetUnits = new List<IHardPointTarget>();
        private IEntity _facingHealthEntity;
        private IHealthModelObserver _facingHealth;
        // Index = hardpoint: its firepower share when choosing the hull facing.
        private int[] _facingWeights = Array.Empty<int>();
        private readonly WeaponFacingSolver _facingSolver = new WeaponFacingSolver();

        internal void AllocateFacingWeights(int hardPointCount) => _facingWeights = new int[hardPointCount];

        internal void SetFacingWeight(int index, float damagePerSecond) =>
            _facingWeights[index] = Mathf.Max(1, Mathf.RoundToInt(damagePerSecond * FACING_WEIGHT_SCALE));

        internal float GetEngagementRange(WeaponModel model, CombatModifiers modifiers, ShipClass targetClass) =>
            model.GetEngagementRange(targetClass) * modifiers.VisionMultiplier;

        internal bool HasEnoughRange(WeaponModel model, CombatModifiers modifiers, float distance,
            float contactDistance, ShipClass targetClass)
        {
            return distance <= GetEnoughRangeDistance(model, modifiers, contactDistance, targetClass);
        }

        // The distance a ship stops at for a target: a bit inside its engagement range, or near hull contact.
        private float GetEnoughRangeDistance(WeaponModel model, CombatModifiers modifiers, float contactDistance,
            ShipClass targetClass)
        {
            return Mathf.Max(GetEngagementRange(model, modifiers, targetClass) * ENGAGE_RANGE_FACTOR,
                contactDistance * CONTACT_ENGAGE_FACTOR);
        }

        internal bool IsWithinReach(WeaponModel model, CombatModifiers modifiers, float distance,
            float contactDistance, ShipClass targetClass)
        {
            return distance <= Mathf.Max(GetEngagementRange(model, modifiers, targetClass),
                contactDistance * CONTACT_ENGAGE_FACTOR);
        }

        internal bool MainBatteryReaches(IEntity target, float contactDistance, float reachFactor, bool isHolding,
            Transform view, List<WeaponHardPoint> hardPoints, WeaponModel model, CombatModifiers modifiers,
            WeaponTargets targets)
        {
            Vector3 pivot = view.position;
            Vector3 bearing = PlanarGeometry.Flatten(target.GetFacade<IEntityTransformFacade>().Transform.position - pivot);
            if (bearing.sqrMagnitude <= Mathf.Epsilon) return true;
            // How far the target would move toward the ship if the hulls closed to contact.
            float bearingDistance = bearing.magnitude;
            Vector3 toContact = bearing / bearingDistance * Mathf.Max(0f, bearingDistance - contactDistance);

            TargetGroup main = targets.Main;
            IHardPointTarget focusedHardPoint = main != null && main.IsFocused &&
                main.TargetEntity == target ? main.Units[0] : null;
            CollectFacingTargets(target, FacingHealth(target), _facingTargetPositions, _facingTargetUnits,
                focusedHardPoint);
            if (_facingTargetPositions.Count == 0) return true;

            // Main batteries share a forward sector: place each one where it sits with the bow turned at the target.
            // Every main battery whose arc covers the target bow-on must reach it, so the ship closes until the whole
            // forward battery fires. Mains that cannot bear bow-on, or would stay short even hull to hull, gain
            // nothing from closing in and are skipped. A ship already holding keeps holding while the mains that reach
            // carry at least half of the bearing main weight: one main dropping out at the range edge must not restart
            // the approach every tick.
            Quaternion bowOnTarget = Quaternion.FromToRotation(PlanarGeometry.Flatten(view.forward), bearing);
            ShipClass targetClass = target.Status.ShipClass;
            bool hasMainBattery = false;
            bool anyBearing = false;
            bool anyReach = false;
            // A main whose arc never covers the target bow-on: only its reach at the current heading can decide.
            bool anyUnbearing = false;
            int bearingWeight = 0;
            int reachingWeight = 0;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                WeaponHardPoint mount = hardPoints[i];
                if (!mount.IsMainBattery || !mount.CanContributeToFacing(targetClass, modifiers) ||
                    targetClass.IsStrikecraft() && targets.IgnoresStrikecraft(mount)) continue;

                hasMainBattery = true;
                Transform mountTransform = mount.transform;
                Vector3 origin = pivot + bowOnTarget * (mountTransform.position - pivot);
                Quaternion parentRotation = bowOnTarget * mountTransform.parent.rotation;
                float range = mount.MaxAttackDistance * reachFactor;
                bool bears = false;
                bool reaches = false;
                bool reachesAtContact = false;
                for (int j = 0; j < _facingTargetPositions.Count; j++)
                {
                    Vector3 point = _facingTargetPositions[j];
                    bool inRange = PlanarGeometry.DistanceSquared(origin, point) <= range * range;
                    anyReach |= inRange;
                    if (!WeaponTargetSelector.TryCalculateAim(point, origin, parentRotation, float.PositiveInfinity,
                            mount.MinYaw, mount.MaxYaw, out _, out _)) continue;
                    bears = true;
                    reaches |= inRange;
                    reachesAtContact |= PlanarGeometry.DistanceSquared(origin, point - toContact) <= range * range;
                    if (reaches) break;
                }

                anyUnbearing |= !bears;
                if (!bears || !reachesAtContact && !reaches) continue;
                anyBearing = true;
                if (!reaches && !isHolding) return false;
                bearingWeight += _facingWeights[i];
                if (reaches) reachingWeight += _facingWeights[i];
            }

            if (anyBearing) return reachingWeight * 2 >= bearingWeight;
            if (!hasMainBattery)
            {
                float stopDistance = GetEnoughRangeDistance(model, modifiers, contactDistance, targetClass);
                Vector3 toStop = bearing / bearingDistance * Mathf.Max(0f, bearingDistance - stopDistance);
                return SecondariesReach(pivot, bowOnTarget, toStop, reachFactor, isHolding, targetClass, hardPoints,
                    modifiers, targets);
            }
            // No main gains from closing bow-on. Mains that bear but stay short even hull to hull cannot hold the ship
            // back (battle 2026-12-05: a Mandator at hull contact with a station retried 20° side-steps, turning in
            // place each time). Mains that never bear bow-on fall back to any main reaching the target.
            return !anyUnbearing || anyReach;
        }

        // A loadout with no live main battery (battle 2026-12-14: Mediator and Nebula stopped at the edge of reach
        // with under half their guns in range and turned broadside to pull the aft mounts in). Of the gun weight that
        // would reach from the ship's stop point, half must reach with the bow turned at the target; a ship already
        // holding keeps holding on a third, so one gun at the range line does not restart the approach. Only range
        // counts: closing in cannot change an arc. Guns short even from the stop point are left out, so the ship is
        // never asked closer than HasEnoughRange. Reads _facingTargetPositions as MainBatteryReaches collected them.
        private bool SecondariesReach(Vector3 pivot, Quaternion bowOnTarget, Vector3 toStop, float reachFactor,
            bool isHolding, ShipClass targetClass, List<WeaponHardPoint> hardPoints, CombatModifiers modifiers,
            WeaponTargets targets)
        {
            int divisor = isHolding ? HELD_SECONDARY_REACH_DIVISOR : SECONDARY_REACH_DIVISOR;
            bool isStrikecraftTarget = targetClass.IsStrikecraft();
            int totalWeight = 0;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                WeaponHardPoint mount = hardPoints[i];
                if (mount.CanContributeToFacing(targetClass, modifiers) &&
                    !(isStrikecraftTarget && targets.IgnoresStrikecraft(mount)))
                {
                    totalWeight += _facingWeights[i];
                }
            }

            int reachableWeight = 0;
            int reachingWeight = 0;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                WeaponHardPoint mount = hardPoints[i];
                if (!mount.CanContributeToFacing(targetClass, modifiers) ||
                    isStrikecraftTarget && targets.IgnoresStrikecraft(mount))
                {
                    continue;
                }

                Vector3 origin = pivot + bowOnTarget * (mount.transform.position - pivot);
                float range = mount.MaxAttackDistance * reachFactor;
                float rangeSquared = range * range;
                bool reaches = false;
                bool reachesFromStop = false;
                for (int j = 0; j < _facingTargetPositions.Count; j++)
                {
                    Vector3 point = _facingTargetPositions[j];
                    if (PlanarGeometry.DistanceSquared(origin, point) <= rangeSquared)
                    {
                        reaches = true;
                        break;
                    }
                    reachesFromStop |= PlanarGeometry.DistanceSquared(origin, point - toStop) <= rangeSquared;
                }

                if (!reaches && !reachesFromStop)
                {
                    continue;
                }
                reachableWeight += _facingWeights[i];
                if (!reaches)
                {
                    continue;
                }
                reachingWeight += _facingWeights[i];
                // Enough weight reaches whatever the remaining mounts add: a holding ship stops scanning here.
                if (reachingWeight * divisor >= totalWeight)
                {
                    return true;
                }
            }

            return reachingWeight * divisor >= reachableWeight;
        }

        internal bool TryGetHardPointApproach(TargetGroup target, List<WeaponHardPoint> hardPoints, out Vector3 offset)
        {
            offset = Vector3.zero;
            target.RefreshStaleUnits();
            ShipClass targetClass = target.TargetClass;
            float closestGap = float.PositiveInfinity;
            // Target points are read once: a capital pair is over a hundred mounts against as many points.
            _approachPoints.Clear();
            foreach (IHardPointTarget point in target.Units)
                if (target.CanTarget(point)) _approachPoints.Add(point.Position);
            foreach (WeaponHardPoint weapon in hardPoints)
            {
                if (weapon.IsDestroyed || weapon.StrikecraftOnly || !weapon.CanEngage(targetClass)) continue;
                float range = weapon.MaxAttackDistance;
                Vector3 origin = weapon.transform.position;
                for (int i = 0; i < _approachPoints.Count; i++)
                {
                    Vector3 direction = _approachPoints[i] - origin;
                    direction.y = 0f;
                    float distanceSquared = direction.sqrMagnitude;
                    if (distanceSquared <= range * range)
                    {
                        offset = Vector3.zero;
                        return true;
                    }

                    float closestDistance = range + closestGap;
                    if (distanceSquared >= closestDistance * closestDistance) continue;
                    float distance = Mathf.Sqrt(distanceSquared);
                    closestGap = distance - range;
                    offset = direction * ((distance - range * HARD_POINT_APPROACH_RANGE_FACTOR) / distance);
                }
            }

            return closestGap < float.PositiveInfinity;
        }

        internal bool CanUseSiegeApproach(ShipClass attackerClass, IEntity target) =>
            (attackerClass == ShipClass.BattleCruiser || attackerClass == ShipClass.Dreadnought) &&
            target.TryGetFacade(out IStructureKindFacade structure) &&
            SiegeDamage.IsEligibleTarget(structure.Kind);

        internal bool CanEngageMainWeapon(List<WeaponHardPoint> hardPoints, ShipClass targetClass, Vector3 position)
        {
            foreach (WeaponHardPoint weapon in hardPoints)
                if (!weapon.IsDestroyed && !weapon.StrikecraftOnly && weapon.CanEngage(targetClass) &&
                    PlanarGeometry.Distance(position, weapon.transform.position) <= weapon.MaxAttackDistance)
                    return true;
            return false;
        }

        internal float GetFiringTurnAngle(IEntity target, Vector3 pivot, float? targetBearing, float? preferredTurn,
            List<WeaponHardPoint> hardPoints, CombatModifiers modifiers, WeaponTargets targets)
        {
            if (modifiers.IsIonDisabled || modifiers.IsCloaked || target.IsCloaked()) return 0f;

            _facingSolver.Clear();
            TargetGroup main = targets.Main;
            IHardPointTarget focusedHardPoint = main != null && main.IsFocused &&
                main.TargetEntity == target ? main.Units[0] : null;
            CollectFacingTargets(target, FacingHealth(target), _facingTargetPositions, _facingTargetUnits,
                focusedHardPoint);
            for (int i = 0; i < _facingTargetPositions.Count; i++)
                _facingSolver.AddTarget(_facingTargetPositions[i] - pivot);

            ShipClass targetClass = target.Status.ShipClass;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                WeaponHardPoint mount = hardPoints[i];
                if (!mount.CanContributeToFacing(targetClass, modifiers) ||
                    targetClass.IsStrikecraft() && targets.IgnoresStrikecraft(mount)) continue;

                Transform mountTransform = mount.transform;
                _facingSolver.AddMount(mountTransform.position - pivot, mountTransform.parent.rotation,
                    mount.MaxAttackDistance, mount.MinYaw, mount.MaxYaw, _facingWeights[i], mount.IsMainBattery);
            }

            return _facingSolver.FindTurn(out _, targetBearing, preferredTurn);
        }

        internal string DescribeLastFacingSolve() => _facingSolver.DescribeLastSolve();

        private static void CollectFacingTargets(IEntity target, IHealthModelObserver health, List<Vector3> positions,
            List<IHardPointTarget> units, IHardPointTarget focusedHardPoint = null)
        {
            positions.Clear();
            if (health.IsDestroyed) return;
            if (focusedHardPoint != null && !focusedHardPoint.IsDestroyed)
            {
                positions.Add(focusedHardPoint.Position);
                return;
            }

            if (target.TryGetFacade(out IHardPointsFacade facade) && facade.HardPoints.Count > 0)
            {
                IReadOnlyList<IHardPointStatus> hardPoints = facade.HardPoints;
                bool hasLiveHardPoints = health.HasLiveHardPoints;
                for (int i = 0; i < hardPoints.Count; i++)
                {
                    IHardPointStatus point = hardPoints[i];
                    if (point.IsInstalled && (!point.IsDestroyed || !hasLiveHardPoints))
                        positions.Add(point.Position);
                }
                return;
            }

            health.CopyShipUnits(units);
            for (int i = 0; i < units.Count; i++) positions.Add(units[i].Position);
            units.Clear();
        }

        // One-entry cache: facing solves ask about the same target every tick (Q7 P18, no per-read facade scan).
        // Pooled entities keep their health observer, so the cached pair stays valid across respawns.
        private IHealthModelObserver FacingHealth(IEntity target)
        {
            if (!ReferenceEquals(target, _facingHealthEntity))
            {
                _facingHealthEntity = target;
                _facingHealth = target.Health();
            }
            return _facingHealth;
        }

        // Native sweep buffers; a reused view reallocates them on its next Burst solve.
        internal void Dispose() => _facingSolver.Dispose();
    }
}
