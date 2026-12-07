using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The raid and sabotage target: the closest visible hostile structure away from hostile bases and defenders, mines
    /// first, a target the hostile fleet reaches first rated worse. Kept through its commitment. One per
    /// <see cref="EnemyTargetFinder"/>.
    /// </summary>
    internal sealed class EnemyRaidTargetPicker
    {
        private const float RAID_CONTEST_RADIUS = 2500f;
        private const float RAID_CONTESTED_SCORE_FACTOR = 4f;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyTargetCommitment _raidCommitment = new EnemyTargetCommitment();

        internal EnemyRaidTargetPicker(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            TeamAiPicture teamPicture, HostileIntelModel intel, IVisionService vision, EnemyRouteSafety routeSafety,
            EnemyTargetFinder targets)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPicture;
            _intel = intel;
            _vision = vision;
            _routeSafety = routeSafety;
            _targets = targets;
        }

        internal IEntity RaidTarget { get; set; }

        /// <summary>
        /// The closest visible hostile structure (not a base), with no known hostile ship within
        /// <see cref="EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS"/> of it.
        /// </summary>
        internal IEntity FindRaidTarget(Vector3 origin, float now)
        {
            _teamPicture.EnsureRefreshed(now);
            IEntity closest = null;
            bool closestIsMine = false;
            float closestDistance = float.MaxValue;
            float previousDistance = 0f;
            EnemyTargetDropCause previousInvalid = RaidTarget == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Removed;
            IReadOnlyList<AiWorldSnapshot.Entry> raidStructures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < raidStructures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = raidStructures[i];
                bool isPrevious = ReferenceEquals(entry.Entity, RaidTarget);
                if (!_playerRoster.IsHostile(_owner.Id, entry.Owner) || entry.Entity.Status.IsDestroyed)
                {
                    if (isPrevious)
                    {
                        previousInvalid = entry.Entity.Status.IsDestroyed
                            ? EnemyTargetDropCause.Destroyed : EnemyTargetDropCause.NotHostile;
                    }

                    continue;
                }

                Vector3 position = entry.Position;
                bool isMine = entry.IsMiningFacility;
                if (!_vision.IsVisible(_owner.Id, entry.Entity))
                {
                    if (!isMine || !_intel.TryGetMine(entry.Id, out HostileSighting known) ||
                        known.Owner != entry.Owner)
                    {
                        if (isPrevious)
                        {
                            previousInvalid = EnemyTargetDropCause.NotVisible;
                        }

                        continue;
                    }
                    position = ToVector(known.Position);
                }
                if (_targets.IsNearHostileBase(position))
                {
                    if (isPrevious)
                    {
                        previousInvalid = EnemyTargetDropCause.NearBase;
                    }

                    continue;
                }
                if (_routeSafety.IsDefended(entry.Id, position, now, kept: isPrevious))
                {
                    if (isPrevious)
                    {
                        previousInvalid = EnemyTargetDropCause.Defended;
                    }

                    continue;
                }
                float distance = _targets.GetTargetScore(origin, position);
                // A target the hostile fleet reaches before this one is a race the raid loses.
                if (HostileReachesFirst(origin, position, now))
                {
                    distance *= RAID_CONTESTED_SCORE_FACTOR;
                }

                if (isPrevious)
                {
                    // Structures rely on nothing the storm takes but shields: share 0 counts them as shieldless.
                    previousInvalid = _routeSafety.AvoidsIonFight(position, 0f)
                        ? EnemyTargetDropCause.IonStorm : EnemyTargetDropCause.Kept;
                    previousDistance = distance;
                }
                if (closest != null && (closestIsMine && !isMine ||
                    closestIsMine == isMine && distance >= closestDistance))
                {
                    continue;
                }

                closest = entry.Entity;
                closestIsMine = isMine;
                closestDistance = distance;
            }

            // P1 (2026-12-05): through EnemyTargetCommitment; a mining target still replaces any other raid at once.
            if (previousInvalid == EnemyTargetDropCause.Kept && closestIsMine &&
                !RaidTarget.TryGetFacade(out IMiningFacilityFacade _))
            {
                previousInvalid = EnemyTargetDropCause.MineAvailable;
            }

            return _targets.Commit("raid", _raidCommitment, closest, closestDistance, RaidTarget, previousDistance,
                previousInvalid, now);
        }

        private bool HostileReachesFirst(Vector3 origin, Vector3 position, float now)
        {
            float ownDistance = EnemyZoneGeometry.PlanarDistance(origin, position);
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner) || _intel.GetConfidence(sighting, now) <= 0f)
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(position, ToVector(sighting.Position));
                if (distance <= RAID_CONTEST_RADIUS && distance < ownDistance)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
