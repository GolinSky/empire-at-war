using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The group's local target: the closest visible hostile ship within <see cref="LOCAL_ENGAGEMENT_RADIUS"/>, ranked by
    /// distance² ÷ priority², kept while it stays in the fight; the focus-fire queue behind it and the local switch
    /// memory (its time also holds a squadron target). One per <see cref="EnemyTargetFinder"/>.
    /// </summary>
    internal sealed class EnemyLocalThreatPicker
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        /// <summary>A hostile ship at or below this share of its full hull + shields counts as damaged.</summary>
        private const float DAMAGED_SHARE = 0.6f;
        /// <summary>How much a damaged ship's missing durability raises its priority while finishing.</summary>
        private const float FINISH_WEIGHT = 3f;
        private const float MIN_DPS_RATIO = 0.25f;
        private const float MAX_DPS_RATIO = 4f;
        internal const int LOCAL_FOCUS_QUEUE = 4;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyGroupForces _group;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly EnemyTargetRecorder _recorder;
        private readonly EnemyTargetFinder _targets;
        private readonly List<IEntity> _focusQueue = new List<IEntity>();
        private readonly List<(IEntity Entity, float Score)> _focusCandidates = new List<(IEntity, float)>();
        // Per FindLocalThreat call: mean damage of the local hostile ships against the group's main class, and
        // whether one of them is damaged (then finishing damaged ships goes first).
        private float _localMeanDps;
        private bool _localFinishing;
        private ShipClass _localOwnClass;
        private long _localSwitchId;
        private float _localSwitchAt;

        internal EnemyLocalThreatPicker(PlayerSlot owner, IPlayerRoster playerRoster, HostileIntelModel intel,
            IVisionService vision, IEntityLocator entityLocator, EnemyGroupForces group, EnemyRouteSafety routeSafety,
            ForceCompositionBuilder forceBuilder, EnemyTargetRecorder recorder, EnemyTargetFinder targets)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _intel = intel;
            _vision = vision;
            _entityLocator = entityLocator;
            _group = group;
            _routeSafety = routeSafety;
            _forceBuilder = forceBuilder;
            _recorder = recorder;
            _targets = targets;
        }

        // Targets stay picked while still valid: a new pick re-orders every committed ship, and each order makes
        // the ship's weapons re-sort their candidates.
        internal IEntity LocalThreat { get; set; }

        /// <summary>
        /// Multi-target focus fire (user 2026-12-07): the next visible hostile ships of the last
        /// <see cref="FindLocalThreat"/> in pick order (distance² ÷ priority²), the picked one left out; at most
        /// <see cref="LOCAL_FOCUS_QUEUE"/>.
        /// </summary>
        internal IReadOnlyList<IEntity> FocusQueue => _focusQueue;

        /// <summary>
        /// The group fights at a station (its own or a team station under pressure, or a hostile base it assaults):
        /// <see cref="EnemyTargetFinder.GetSiegeWeight"/> raises the heavy ships. Set by the context builder before each
        /// local pick.
        /// </summary>
        internal bool SiegeFight { get; set; }

        /// <summary>
        /// The closest visible hostile within <see cref="LOCAL_ENGAGEMENT_RADIUS"/>; ships win over squadrons.
        /// The previous pick stays while visible in range and no ship replaces a squadron pick.
        /// </summary>
        internal IEntity FindLocalThreat(Vector3 origin, float now)
        {
            IEntity closest = null;
            bool closestIsShip = false;
            bool keepsPrevious = false;
            bool previousIsShip = false;
            float closestDistance = float.MaxValue;
            float radiusSquared = LOCAL_ENGAGEMENT_RADIUS * LOCAL_ENGAGEMENT_RADIUS;
            // P1c: the previous pick stays while it is inside the fight; the rating origin moving to a death spot and
            // back re-picked the target every cycle (battle 145834: 110 group retargets in EngageLocal).
            const float KEEP_RADIUS_SQUARED = EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS *
                EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS;
            // Telemetry: why the previous pick was not kept (domain=local rows).
            EnemyTargetDropCause previousDrop = LocalThreat == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Removed;
            bool insideHostileBase = _targets.IsNearHostileBase(origin);
            PrepareLocalPriority(origin, now);
            _focusCandidates.Clear();
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                // User 2026-12-07 (battle 20261207_171735): squadrons and heroes are never the group's target. 121 of
                // 297 Rebel local switches went to squadrons (23 to Boba Fett): every non-escort ship attack-moved after
                // a fast wing and turned with it. Anti-strikecraft escorts and wings deal with squadrons on their own.
                if (sighting.UnitTypeId.IsSquadron)
                {
                    continue;
                }

                Vector3 position = ToVector(sighting.Position);
                bool isPrevious = LocalThreat != null && sighting.EntityId == LocalThreat.Id;
                if (!insideHostileBase && _targets.IsNearHostileBase(position))
                {
                    if (isPrevious)
                    {
                        previousDrop = EnemyTargetDropCause.NearBase;
                    }

                    continue;
                }
                Vector3 offset = position - origin;
                offset.y = 0f;
                float distance = offset.sqrMagnitude;
                bool isShip = sighting.UnitTypeId.IsShip;
                float score = _targets.GetTargetScore(origin, ToVector(sighting.Position));
                // User 2026-12-07: ships are picked by priority as well as distance (see GetLocalPriority).
                if (isShip)
                {
                    float priority = GetLocalPriority(sighting);
                    score /= priority * priority;
                }
                if (!_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) ||
                    entity.Status.IsDestroyed || !entity.Status.HasUnits || entity.IsCloaked() ||
                    !_vision.IsVisible(_owner.Id, entity))
                {
                    if (isPrevious)
                    {
                        previousDrop = entity == null || entity.Status.IsDestroyed || !entity.Status.HasUnits
                            ? EnemyTargetDropCause.Destroyed
                            : entity.IsCloaked() ? EnemyTargetDropCause.Cloaked : EnemyTargetDropCause.NotVisible;
                    }

                    continue;
                }

                if (ReferenceEquals(entity, LocalThreat))
                {
                    previousDrop = distance > KEEP_RADIUS_SQUARED ? EnemyTargetDropCause.OutOfFight :
                        _intel.GetConfidence(sighting, now) <= 0f ? EnemyTargetDropCause.NoIntel :
                        _routeSafety.AvoidsIonFight(ToVector(sighting.Position), EnemyTargetFinder.ShieldShare(sighting))
                            ? EnemyTargetDropCause.IonStorm : EnemyTargetDropCause.Kept;
                    keepsPrevious = previousDrop == EnemyTargetDropCause.Kept;
                    previousIsShip = isShip;
                }

                if (isShip && distance <= radiusSquared && _intel.GetConfidence(sighting, now) > 0f)
                {
                    _focusCandidates.Add((entity, score));
                }

                if (distance > radiusSquared ||
                    closestIsShip && !isShip ||
                    isShip == closestIsShip && score >= closestDistance ||
                    _intel.GetConfidence(sighting, now) <= 0f)
                {
                    continue;
                }

                closest = entity;
                closestIsShip = isShip;
                closestDistance = score;
            }

            // Review 2026-12-06: a kept squadron target yields to a ship only after the minimum hold (shipOverSquadron
            // re-sent the whole group 68 / 75 times per battle).
            bool squadronHeld = keepsPrevious && !previousIsShip && closestIsShip &&
                                now - _localSwitchAt < EnemyTargetCommitment.MIN_TARGET_SECONDS;
            IEntity picked = keepsPrevious && (previousIsShip || !closestIsShip || squadronHeld) ? LocalThreat : closest;
            if (keepsPrevious && picked != LocalThreat)
            {
                previousDrop = EnemyTargetDropCause.ShipOverSquadron;
            }

            FillFocusQueue(picked);
            RecordLocalSwitch(picked, previousDrop, now);
            return picked;
        }

        // The next candidates in pick order, the picked one left out.
        private void FillFocusQueue(IEntity picked)
        {
            _focusCandidates.Sort((left, right) => left.Score.CompareTo(right.Score));
            _focusQueue.Clear();
            foreach ((IEntity entity, float _) in _focusCandidates)
            {
                if (_focusQueue.Count >= LOCAL_FOCUS_QUEUE)
                {
                    break;
                }

                if (!ReferenceEquals(entity, picked))
                {
                    _focusQueue.Add(entity);
                }
            }
        }

        // The local target's switch memory: its time also holds a squadron target (squadronHeld); a change writes
        // the objectiveSwitch domain=local row.
        private void RecordLocalSwitch(IEntity picked, EnemyTargetDropCause previousDrop, float now)
        {
            long pickedId = picked == null ? 0L : picked.Id;
            if (pickedId == _localSwitchId)
            {
                return;
            }

            if (_localSwitchId != 0L || pickedId != 0L)
            {
                _recorder.LocalSwitch(_localSwitchId, pickedId, now - _localSwitchAt, previousDrop);
            }

            _localSwitchId = pickedId;
            _localSwitchAt = now;
        }

        /// <summary>
        /// Reads the local hostile ships once per pick: the group's main class (most hull), the hostiles' mean damage
        /// against it, and whether one of them is damaged (<see cref="DAMAGED_SHARE"/>).
        /// </summary>
        private void PrepareLocalPriority(Vector3 origin, float now)
        {
            _localOwnClass = ShipClass.Capital;
            float bestHull = 0f;
            foreach (ShipClass shipClass in ForceComposition.Classes)
            {
                float hull = _group.LocalOwnForce.Hull(shipClass);
                if (hull <= bestHull)
                {
                    continue;
                }

                bestHull = hull;
                _localOwnClass = shipClass;
            }
            float dpsSum = 0f;
            int ships = 0;
            _localFinishing = false;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    EnemyZoneGeometry.PlanarDistance(origin, ToVector(sighting.Position)) > LOCAL_ENGAGEMENT_RADIUS)
                {
                    continue;
                }

                UnitCombatProfile profile = _forceBuilder.GetProfile(sighting.UnitTypeId);
                dpsSum += GetDps(profile, sighting);
                ships++;
                _localFinishing |= GetDurabilityShare(profile, sighting) <= DAMAGED_SHARE;
            }
            _localMeanDps = ships > 0 ? dpsSum / ships : 0f;
        }

        /// <summary>
        /// User 2026-12-07. When a local hostile ship is damaged, the more it lacks the higher it ranks (finish it),
        /// softened by its damage. When the fleets have just met, the ships dealing the most damage (anchors, line,
        /// artillery) rank first. 1 = average; distance still counts (the score is divided by the square).
        /// </summary>
        private float GetLocalPriority(HostileSighting sighting)
        {
            UnitCombatProfile profile = _forceBuilder.GetProfile(sighting.UnitTypeId);
            float dpsRatio = _localMeanDps > 0f
                ? Mathf.Clamp(GetDps(profile, sighting) / _localMeanDps, MIN_DPS_RATIO, MAX_DPS_RATIO)
                : 1f;
            float siege = SiegeFight ? EnemyTargetFinder.GetSiegeWeight(profile) : 1f;
            if (!_localFinishing)
            {
                return dpsRatio * siege;
            }

            float share = GetDurabilityShare(profile, sighting);
            float finish = share <= DAMAGED_SHARE ? 1f + FINISH_WEIGHT * (1f - share) : 1f;
            return finish * Mathf.Sqrt(dpsRatio) * siege;
        }

        private float GetDps(UnitCombatProfile profile, HostileSighting sighting) =>
            (profile.HullDps(_localOwnClass) + profile.ShieldDps(_localOwnClass) + profile.PiercingDps(_localOwnClass)) *
            sighting.OffenseScale;

        private static float GetDurabilityShare(UnitCombatProfile profile, HostileSighting sighting)
        {
            float full = profile.Hull + profile.Shields;
            return full > 0f ? Mathf.Clamp01((sighting.Hull + sighting.Shields) / full) : 1f;
        }
    }
}
