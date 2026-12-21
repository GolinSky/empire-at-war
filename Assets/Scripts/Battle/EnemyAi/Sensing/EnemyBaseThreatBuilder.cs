using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    internal sealed class EnemyBaseThreatBuilder
    {
        private const float DAMAGE_REVEAL_SECONDS = 5f;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly HostileIntelModel _intel;
        private readonly IEntityLocator _entityLocator;
        private readonly IVisionService _vision;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly HashSet<long> _threats = new HashSet<long>();
        private readonly List<AiWorldSnapshot.Entry> _teamAssets = new List<AiWorldSnapshot.Entry>();
        private readonly Predicate<HostileSighting> _isThreatSighting;
        private long _defenseTargetId;
        // J2: the station's defense target of the last Build; null when none.
        private IEntity _stationTarget;

        public IEntity DefendedAsset { get; private set; }

        /// <summary>J2: known attackers of the own station in the last <see cref="Build"/>, by kind (team assets not counted).</summary>
        public int StationAttackerShips { get; private set; }
        public int StationAttackerSquadrons { get; private set; }
        public int StationAttackerStructures { get; private set; }
        /// <summary>J2: planar distance of the nearest and farthest station attacker from the station center; 0 without one.</summary>
        public float NearestAttackerDistance { get; private set; }
        public float FarthestAttackerDistance { get; private set; }

        /// <summary>
        /// J2 telemetry (battle 20261211_095512: the player-build log had no attacker kinds or positions): the station's
        /// attackers by kind, their nearest and farthest distance and the defense target's unit type (or <c>none</c>).
        /// </summary>
        internal string AttackerFields => FormattableString.Invariant(
            $"ships={StationAttackerShips};squadrons={StationAttackerSquadrons};structures={StationAttackerStructures};nearest={NearestAttackerDistance:F0};farthest={FarthestAttackerDistance:F0};defenseTarget={StationTargetType()}");

        /// <summary>
        /// The known hostile force of the threats the last <see cref="Build"/> found, from the last
        /// <see cref="BuildThreatForce"/>.
        /// </summary>
        public ForceComposition ThreatForce { get; } = new ForceComposition();

        public EnemyBaseThreatBuilder(PlayerSlot owner, IPlayerRoster playerRoster, HostileIntelModel intel,
            IEntityLocator entityLocator, IVisionService vision, AiWorldSnapshot worldSnapshot,
            EnemyStationPressureTracker stationPressure, ForceCompositionBuilder forceBuilder)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _intel = intel;
            _entityLocator = entityLocator;
            _vision = vision;
            _worldSnapshot = worldSnapshot;
            _stationPressure = stationPressure;
            _forceBuilder = forceBuilder;
            _isThreatSighting = sighting => IsThreat(sighting.EntityId);
        }

        public bool IsThreat(long entityId) => _threats.Contains(entityId);

        /// <summary>Fills <see cref="ThreatForce"/> with the known hostiles the last <see cref="Build"/> marked as threats.</summary>
        public void BuildThreatForce(float now) => _forceBuilder.BuildKnown(ThreatForce, _intel, now, _isThreatSighting);

        public IEntity Build(IEntity ownBase)
        {
            _threats.Clear();
            StationAttackerShips = 0;
            StationAttackerSquadrons = 0;
            StationAttackerStructures = 0;
            NearestAttackerDistance = 0f;
            FarthestAttackerDistance = 0f;
            IEntity target = null;
            IEntity kept = null;
            int targetRank = int.MaxValue;
            int keptRank = int.MaxValue;
            float closest = float.MaxValue;
            float now = BattleClock.CurrentElapsed;
            if (ownBase != null)
            {
                bool recentlyDamaged = _stationPressure.WasDamagedRecently(ownBase.Id, now, DAMAGE_REVEAL_SECONDS);
                if (recentlyDamaged)
                {
                    RevealStationAttackers(ownBase, now);
                }

                Vector3 center = ownBase.GetFacade<IEntityTransformFacade>().Transform.position;
                float footprint = ownBase.GetFacade<INavigationFootprintFacade>().NavigationRadius;
                foreach (HostileSighting sighting in _intel.Sightings)
                {
                    if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                        _intel.GetConfidence(sighting, now) <= 0f ||
                        !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity hostile) ||
                        hostile.Status.IsDestroyed || !hostile.Status.HasUnits || hostile.IsCloaked() ||
                        !hostile.TryGetFacade(out IUnitCombatObserverFacade combat))
                    {
                        continue;
                    }

                    // Range first: the vision query walks every allied vision circle, and most sightings are out of reach
                    // (spectator 2026-12-21: 3 ms a frame). All filters here are side-effect free, so order does not change the result.
                    Vector3 position = hostile.GetFacade<IEntityTransformFacade>().Transform.position;
                    float hostileRadius = hostile.TryGetFacade(out INavigationFootprintFacade body) ? body.NavigationRadius : 0f;
                    float distance = EnemyZoneGeometry.PlanarDistance(position, center);
                    if (!CanThreatenStation(distance, footprint, hostileRadius, combat.WeaponRange))
                    {
                        continue;
                    }

                    bool attackingBase = combat.IsAttacking(ownBase);
                    if (!_vision.IsVisible(_owner.Id, hostile) && !(recentlyDamaged && attackingBase))
                    {
                        continue;
                    }
                    if (!attackingBase && distance > Mathf.Max(combat.WeaponRange, footprint + hostileRadius))
                    {
                        continue;
                    }

                    _threats.Add(hostile.Id);
                    CountStationAttacker(hostile, sighting.UnitTypeId, distance);
                    int rank = sighting.UnitTypeId.IsShip ? attackingBase ? 0 : 1 : 2;
                    if (hostile.Id == _defenseTargetId)
                    {
                        kept = hostile;
                        keptRank = rank;
                    }
                    if (rank < targetRank || rank == targetRank && distance < closest)
                    {
                        closest = distance;
                        target = hostile;
                        targetRank = rank;
                    }
                }
            }
            if (kept != null && (keptRank < 2 || targetRank == 2))
            {
                target = kept;
            }

            IEntity stationTarget = target;
            _stationTarget = stationTarget;
            IEntity assetTarget = AddTeamAssetThreats(ownBase, now, out IEntity threatenedAsset);
            target ??= assetTarget;
            DefendedAsset = stationTarget == null && assetTarget != null && !_stationPressure.HasPressure
                ? threatenedAsset : null;
            _defenseTargetId = target == null ? 0 : target.Id;
            if (ownBase == null)
            {
                _stationPressure.Reset();
            }
            else
            {
                IHealthModelObserver health = ownBase.Health();
                float maximum = ownBase.GetFacade<IStationDurabilityFacade>().MaximumDurability;
                _stationPressure.Update(ownBase.Id, health.Hull + health.Shields, maximum, now,
                    stationTarget == null ? 0 : stationTarget.Id);
                if (stationTarget != null)
                {
                    Vector3 knownPosition = stationTarget.GetFacade<IEntityTransformFacade>().Transform.position;
                    _stationPressure.ObserveThreatPosition(knownPosition.x, knownPosition.y, knownPosition.z);
                }
            }
            return target;
        }

        internal static bool CanThreatenStation(float distance, float stationRadius, float hostileRadius, float weaponRange)
        {
            return weaponRange > 0f && distance <= stationRadius + hostileRadius + weaponRange;
        }

        /// <summary>J2: counts one station attacker by kind and widens the attacker distance span.</summary>
        private void CountStationAttacker(IEntity hostile, UnitTypeId type, float distance)
        {
            bool first = StationAttackerShips + StationAttackerSquadrons + StationAttackerStructures == 0;
            if (hostile.TryGetFacade(out IStructureKindFacade _))
            {
                StationAttackerStructures++;
            }
            else if (type.IsSquadron)
            {
                StationAttackerSquadrons++;
            }
            else
            {
                StationAttackerShips++;
            }

            NearestAttackerDistance = first ? distance : Mathf.Min(NearestAttackerDistance, distance);
            FarthestAttackerDistance = first ? distance : Mathf.Max(FarthestAttackerDistance, distance);
        }

        /// <summary>J2: the station defense target's unit type, <c>structure</c>, or <c>none</c>.</summary>
        private string StationTargetType()
        {
            if (_stationTarget == null)
            {
                return "none";
            }

            if (_stationTarget.TryGetFacade(out IStructureKindFacade _))
            {
                return "structure";
            }

            return _stationTarget.TryGetFacade(out IUnitTypeFacade unit) ? unit.UnitTypeId.ToString() : "unknown";
        }

        private IEntity AddTeamAssetThreats(IEntity ownBase, float now, out IEntity threatenedAsset)
        {
            threatenedAsset = null;
            _teamAssets.Clear();
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsAllied(_owner.Id, station.Owner) || station.Entity.Status.IsDestroyed ||
                    ReferenceEquals(station.Entity, ownBase))
                {
                    continue;
                }

                _teamAssets.Add(station);
            }
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry platform = structures[i];
                if (_playerRoster.IsAllied(_owner.Id, platform.Owner) && !platform.Entity.Status.IsDestroyed &&
                    platform.Entity.TryGetFacade(out IStructureKindFacade structure) &&
                    structure.Kind == StructureKind.DefendPlatform && IsNearTeamStation(platform.Position))
                {
                    _teamAssets.Add(platform);
                }
            }
            if (_teamAssets.Count == 0)
            {
                return null;
            }

            IEntity target = null;
            IEntity kept = null;
            IEntity targetAsset = null;
            IEntity keptAsset = null;
            int targetRank = int.MaxValue;
            int keptRank = int.MaxValue;
            float closest = float.MaxValue;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner) || _intel.GetConfidence(sighting, now) <= 0f ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity hostile) ||
                    hostile.Status.IsDestroyed || !hostile.Status.HasUnits || hostile.IsCloaked() ||
                    !hostile.TryGetFacade(out IUnitCombatObserverFacade combat))
                {
                    continue;
                }

                // As in Build: range before the vision query and the attack check; side-effect free, same result.
                Vector3 position = hostile.GetFacade<IEntityTransformFacade>().Transform.position;
                float hostileRadius = hostile.TryGetFacade(out INavigationFootprintFacade body) ? body.NavigationRadius : 0f;
                bool threatens = false;
                bool attacking = false;
                float nearest = float.MaxValue;
                IEntity nearestAsset = null;
                foreach (AiWorldSnapshot.Entry asset in _teamAssets)
                {
                    float assetRadius = asset.Entity.TryGetFacade(out INavigationFootprintFacade footprint)
                        ? footprint.NavigationRadius : 0f;
                    float distance = EnemyZoneGeometry.PlanarDistance(position, asset.Position);
                    if (!CanThreatenStation(distance, assetRadius, hostileRadius, combat.WeaponRange))
                    {
                        continue;
                    }

                    bool attackingAsset = combat.IsAttacking(asset.Entity);
                    if (!attackingAsset && distance > Mathf.Max(combat.WeaponRange, assetRadius + hostileRadius))
                    {
                        continue;
                    }

                    threatens = true;
                    attacking |= attackingAsset;
                    if (distance < nearest)
                    {
                        nearest = distance;
                        nearestAsset = asset.Entity;
                    }
                }
                if (!threatens || !_vision.IsVisible(_owner.Id, hostile))
                {
                    continue;
                }

                _threats.Add(hostile.Id);
                int rank = sighting.UnitTypeId.IsShip ? attacking ? 0 : 1 : 2;
                if (hostile.Id == _defenseTargetId)
                {
                    kept = hostile;
                    keptRank = rank;
                    keptAsset = nearestAsset;
                }
                if (rank < targetRank || rank == targetRank && nearest < closest)
                {
                    closest = nearest;
                    target = hostile;
                    targetRank = rank;
                    targetAsset = nearestAsset;
                }
            }
            bool keep = kept != null && (keptRank < 2 || targetRank == 2);
            threatenedAsset = keep ? keptAsset : targetAsset;
            return keep ? kept : target;
        }

        private bool IsNearTeamStation(Vector3 position)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (_playerRoster.IsAllied(_owner.Id, bases[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(position, bases[i].Position) <=
                    EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }

        private void RevealStationAttackers(IEntity ownBase, float now)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> units = _worldSnapshot.LivingUnits;
            for (int i = 0; i < units.Count; i++)
            {
                AiWorldSnapshot.Entry entry = units[i];
                if (!entry.HasUnitType || !_playerRoster.IsHostile(_owner.Id, entry.Owner) ||
                    entry.Entity.Status.IsDestroyed || entry.Entity.IsCloaked() ||
                    !entry.Entity.TryGetFacade(out IUnitCombatObserverFacade combat) ||
                    !combat.IsAttacking(ownBase))
                {
                    continue;
                }

                _intel.Report(new HostileSighting(entry.Id, entry.UnitTypeId, entry.Owner, ToPoint(entry.Position),
                    entry.Hull, entry.Shields, entry.OffenseScale, now));
            }
        }
    }
}
