using EmpireAtWar.Battle.Flow;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Assets;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyDefenseSnapshotBuilder
    {
        private const float THREAT_RADIUS = 1000f;
        /// <summary>A pad this close to an own station is a home pad (home pads sit on the station ring).</summary>
        private const float HOME_PAD_DISTANCE = 1000f;
        private readonly ICaptureSiteDirectory _sites;
        private readonly ICaptureSitePresence _presence;
        private readonly ForceCompositionBuilder _forces;
        private readonly HostileIntelModel _intel;
        private readonly IEntityLocator _entities;
        private readonly IPlayerRoster _players;
        private readonly PlayerSlot _owner;
        private readonly IEconomyModelObserver _money;
        private readonly EconomyService _economy;
        private readonly EconomyData _economyData;
        private readonly EnemyProductionStrategy _production;
        private readonly IEnemyAiDebugInfo _strategy;
        private readonly IAssetService _assets;
        private readonly CaptureSiteData _siteData;
        private readonly WeaponsData _weapons;
        private readonly DamageMatrixData _damage;
        private readonly IProductionAccess _productionAccess;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IReinforcementZoneSource _zones;
        private readonly ForceComposition _own = new ForceComposition();
        private readonly ForceComposition _hostile = new ForceComposition();
        private readonly List<EnemyDefenseOption> _options = new List<EnemyDefenseOption>();
        private readonly List<EnemyDefensePad> _pads = new List<EnemyDefensePad>();
        private readonly List<int> _padIndices = new List<int>();
        private readonly Dictionary<int, (int ProtectedMines, bool Threatened, List<SiteFacilityType> Existing, int MineSites, int SatellitePads)> _sitesByPoint =
            new Dictionary<int, (int, bool, List<SiteFacilityType>, int, int)>();
        private float _repairRadius;
        private readonly List<(Vector3 Position, bool Own, bool Hostile)> _bases =
            new List<(Vector3, bool, bool)>();

        public EnemyDefenseSnapshotBuilder(ICaptureSiteDirectory sites, ICaptureSitePresence presence, ForceCompositionBuilder forces,
            TeamIntelRegistry intel, IEntityLocator entities, IPlayerRoster players, PlayerSlot owner,
            IEconomyModelObserver money, EconomyService economy, EconomyData economyData,
            EnemyProductionStrategy production, IEnemyAiDebugInfo strategy,
            IAssetService assets, CaptureSiteData siteData, WeaponsData weapons, DamageMatrixData damage,
            IProductionAccess productionAccess, AiWorldSnapshot worldSnapshot, IReinforcementZoneSource zones)
        {
            _sites = sites;
            _presence = presence;
            _forces = forces;
            _intel = intel.Get(owner.Team);
            _entities = entities;
            _players = players;
            _owner = owner;
            _money = money;
            _economy = economy;
            _economyData = economyData;
            _production = production;
            _strategy = strategy;
            _assets = assets;
            _siteData = siteData;
            _weapons = weapons;
            _damage = damage;
            _productionAccess = productionAccess;
            _worldSnapshot = worldSnapshot;
            _zones = zones;
        }

        public bool IsReady => _strategy.HasDecision;

        public EnemyDefenseSnapshot Build()
        {
            float now = BattleClock.CurrentElapsed;
            _forces.Build(_own, entity => entity.Owner == _owner.Id);
            _forces.BuildKnown(_hostile, _intel, now, sighting => _players.IsHostile(_owner.Id, sighting.Owner));
            if (_options.Count == 0)
            {
                LoadOptions();
            }

            _pads.Clear();
            IReadOnlyList<ICaptureSite> sites = _sites.Sites;
            CapturePadPoints(sites);
            CaptureBases();
            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zones.Zones);
            foreach (int index in _padIndices)
            {
                ICaptureSite site = sites[index];
                var point = _sitesByPoint[site.PointId];
                float lastSeen = float.PositiveInfinity;
                foreach (HostileSighting sighting in _intel.Sightings)
                {
                    if (!_players.IsHostile(_owner.Id, sighting.Owner) || _intel.GetConfidence(sighting, now) <= 0f)
                    {
                        continue;
                    }

                    if ((ToVector(sighting.Position) - site.Center).sqrMagnitude <= THREAT_RADIUS * THREAT_RADIUS)
                    {
                        lastSeen = Mathf.Min(lastSeen, now - sighting.SeenAt);
                    }
                }
                float ownDistance = float.PositiveInfinity;
                float enemyDistance = float.PositiveInfinity;
                foreach (var station in _bases)
                {
                    float distance = Vector3.Distance(site.Center, station.Position);
                    if (station.Own)
                    {
                        ownDistance = Mathf.Min(ownDistance, distance);
                    }

                    if (station.Hostile)
                    {
                        enemyDistance = Mathf.Min(enemyDistance, distance);
                    }
                }
                float exposure = float.IsPositiveInfinity(enemyDistance) ? 0f : float.IsPositiveInfinity(ownDistance) ? 1f :
                    ownDistance / Mathf.Max(1f, ownDistance + enemyDistance);
                _pads.Add(new EnemyDefensePad(index, (float)point.ProtectedMines / PointOfInterestPlacer.SITES_PER_MINING_POINT,
                    exposure, lastSeen, _presence.HasHostileUnits(site, _owner.Id), point.Threatened || lastSeen <= 5f,
                    point.Existing, IsZonePoint(point.MineSites, point.SatellitePads),
                    center != null && EnemyZoneGeometry.IsInZone(center, site.Center),
                    point.SatellitePads, HasTeamStructureNear(site.Center, _repairRadius),
                    point.MineSites == 0 && point.SatellitePads == 1, ownDistance <= HOME_PAD_DISTANCE));
            }
            return new EnemyDefenseSnapshot(_money.Money, _economy.TotalIncome / _economyData.IncomeDelay,
                _production.DefenseReserve, _strategy.LastSnapshot, _own, _hostile, _pads, _options);
        }

        /// <summary>A team station, platform, mine or satellite within <paramref name="radius"/> of the pad.</summary>
        private bool HasTeamStructureNear(Vector3 pad, float radius)
        {
            float radiusSquared = radius * radius;
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                if (IsTeamStructureNear(structures[i], pad, radiusSquared))
                {
                    return true;
                }
            }

            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (IsTeamStructureNear(bases[i], pad, radiusSquared))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsTeamStructureNear(AiWorldSnapshot.Entry entry, Vector3 pad, float radiusSquared)
        {
            Vector3 offset = entry.Position - pad;
            offset.y = 0f;
            return offset.sqrMagnitude <= radiusSquared && _players.IsAllied(_owner.Id, entry.Owner) &&
                   !entry.Entity.Status.IsDestroyed;
        }

        // A relay has no mines; the center has more mine sites than an ordinary mining point. Both are held by satellites.
        // A lone pad without mines is a free lane pad, not a zone.
        private static bool IsZonePoint(int mineSites, int satellitePads) =>
            mineSites == 0 && satellitePads > 1 || mineSites > PointOfInterestPlacer.SITES_PER_MINING_POINT;

        private void CapturePadPoints(IReadOnlyList<ICaptureSite> sites)
        {
            _padIndices.Clear();
            _sitesByPoint.Clear();
            for (int i = 0; i < sites.Count; i++)
            {
                ICaptureSite site = sites[i];
                if (site.Kind != CaptureSiteKind.Satellite || site.Owner != _owner.Id || site.State != CaptureSiteState.Owned)
                {
                    continue;
                }

                _padIndices.Add(i);
                if (!_sitesByPoint.ContainsKey(site.PointId))
                {
                    _sitesByPoint.Add(site.PointId, (0, false, new List<SiteFacilityType>(), 0, 0));
                }
            }
            if (_padIndices.Count == 0)
            {
                return;
            }

            for (int i = 0; i < sites.Count; i++)
            {
                ICaptureSite site = sites[i];
                if (!_sitesByPoint.TryGetValue(site.PointId, out var point))
                {
                    continue;
                }

                if (site.Kind == CaptureSiteKind.Mining)
                {
                    point.MineSites++;
                }

                if (site.Kind == CaptureSiteKind.Satellite)
                {
                    point.SatellitePads++;
                }

                if (site.Owner != _owner.Id)
                {
                    _sitesByPoint[site.PointId] = point;
                    continue;
                }
                if (site.IsOperational && site.FacilityType == SiteFacilityType.Mining)
                {
                    point.ProtectedMines++;
                }

                if (site.Kind == CaptureSiteKind.Satellite &&
                    (site.State == CaptureSiteState.Constructing || site.IsOperational))
                {
                    point.Existing.Add(site.FacilityType);
                }

                if (!point.Threatened)
                {
                    point.Threatened = _presence.HasHostileUnits(site, _owner.Id);
                }

                _sitesByPoint[site.PointId] = point;
            }
        }

        private void CaptureBases()
        {
            _bases.Clear();
            if (_padIndices.Count == 0)
            {
                return;
            }

            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry entry = bases[i];
                bool own = entry.Owner == _productionAccess.ProductionHost;
                bool hostile = _players.IsHostile(_owner.Id, entry.Owner);
                if (own || hostile)
                {
                    _bases.Add((entry.Position, own, hostile));
                }
            }
        }

        private void LoadOptions()
        {
            DefendPlatformCatalog platforms = _assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog));
            foreach (SiteFacilityType type in _siteData.GetAllowedFacilities(CaptureSiteKind.Satellite))
            {
                DefendPlatformData data = _assets.Load<DefendPlatformData>(
                    platforms.GetDefinition(_siteData.GetCost(type).DefendPlatform).DataAddress);
                EntityComponentData components = data.ComponentData;
                if (type == SiteFacilityType.RepairSatellite)
                {
                    _repairRadius = data.RepairProfile.Radius;
                }

                UnitCombatProfile profile = UnitCombatProfileFactory.Create(components.ShipClass, components.Hull,
                    components.Shields, data.WeaponLoadout, _weapons, _damage, Array.Empty<UnitCombatProfile>());
                float range = 0f;
                foreach (WeaponLoadoutEntry entry in data.WeaponLoadout)
                {
                    range = Mathf.Max(range, _weapons.GetProfile(entry.WeaponType).Range);
                }
                // Stations only engage what their radar detects, so reach past it is never used.
                range = Mathf.Min(range, components.Range);
                _options.Add(new EnemyDefenseOption(type, _siteData.GetCost(type).Price, profile, range));
            }
        }
    }
}
