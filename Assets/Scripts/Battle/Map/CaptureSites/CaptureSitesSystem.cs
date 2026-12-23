using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using System;
using System.Collections.Generic;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Ui.Base;
using UnityEngine;
using VContainer;
using EmpireAtWar.Lifecycle;
using Unity.Profiling;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// Owns the generated capture sites of a map: ship- and squadron-driven capture, paid construction
    /// through each side's <see cref="ISiteFacilityBuilder"/>, and reset when the facility dies.
    /// </summary>
    public sealed class CaptureSitesSystem : MonoBehaviour, ICaptureSiteDirectory, ICaptureSiteEvents,
        ICaptureSitePresence, ICaptureSiteConstruction, ICaptureSiteSaveState, IInitializable, ITickable,
        ILateDisposable, IObserver<BattleMap>, ISiteConstructionCommandHandler, ICaptureSiteStatusEvents,
        IDockAccess
    {
        private const float SATELLITE_ORDER_RADIUS = 2f;
        private static readonly ProfilerMarker CaptureMarker = new ProfilerMarker("Battle.Capture.Site.Model");
        private static readonly ProfilerMarker RenderMarker = new ProfilerMarker("Battle.Capture.Site.Render");
        private static readonly ProfilerMarker VisibilityMarker = new ProfilerMarker("Battle.Capture.Site.Visibility");
        private readonly Dictionary<ICaptureSite, Func<Vector3, bool>> _siteAreas = new Dictionary<ICaptureSite, Func<Vector3, bool>>();
        private readonly Dictionary<PlayerId, Predicate<PlayerId>> _hostilityFilters = new Dictionary<PlayerId, Predicate<PlayerId>>();
        private IShipService _shipService;
        private ISquadronRegistry _squadronRegistry;
        private IVisionService _visionService;
        private IPlayerRegistry _playerRegistry;
        private IPlayerRoster _playerRoster;
        private ILocalPlayer _localPlayer;
        private INotifier<BattleMap> _battleMap;
        private PlayerCommandHandlers _commandHandlers;
        private CaptureSiteBuildSelection _buildSelection;

        private readonly List<CaptureSite> _sites = new List<CaptureSite>();
        private readonly List<Transform> _areaSources = new List<Transform>();
        private IBattleAreaWriter _areaWriter;
        private CaptureStrengthSampler _strengthSampler;
        private CaptureSiteData _data;
        private MapGenerationSettings _mapSettings;
        private bool _followsHost;

        public IReadOnlyList<ICaptureSite> Sites => _sites;
        public int MapVersion { get; private set; }
        /// <summary>In map layout order, so a seeded rebuild matches saved sites by index.</summary>
        public IReadOnlyList<CaptureSite> SitePresenters => _sites;
        public event Action SitesChanged;
        public event Action<PlayerId, PlayerId, SiteFacilityType> SiteCaptured;
        public event Action<PlayerId, SiteFacilityType> SiteLost;
        public event Action<PlayerId, SiteFacilityType> ConstructionStarted;
        public event Action<PlayerId, SiteFacilityType> ConstructionCompleted;
        public event Action<CaptureSiteStatusChange> StatusChanged;

        [Inject]
        private void Construct(
            IShipService shipService,
            ISquadronRegistry squadronRegistry,
            IVisionService visionService,
            IPlayerRegistry playerRegistry,
            IPlayerRoster playerRoster,
            ILocalPlayer localPlayer,
            INotifier<BattleMap> battleMap,
            CaptureSiteData data,
            MapGenerationSettings mapSettings,
            IBattleAreaWriter areaWriter,
            PlayerCommandHandlers commandHandlers,
            CaptureSiteBuildSelection buildSelection)
        {
            _commandHandlers = commandHandlers;
            _buildSelection = buildSelection;
            _areaWriter = areaWriter;
            _battleMap = battleMap;
            _shipService = shipService;
            _squadronRegistry = squadronRegistry;
            _data = data;
            _mapSettings = mapSettings;
            _visionService = visionService;
            _playerRegistry = playerRegistry;
            _playerRoster = playerRoster;
            _localPlayer = localPlayer;
            _strengthSampler = new CaptureStrengthSampler(shipService, squadronRegistry, playerRoster, data.SquadronCaptureWeight);
        }

        public void Initialize()
        {
            _buildSelection.Attach(_sites);
            _battleMap.AddObserver(this);
            _commandHandlers.RegisterSiteConstruction(this);
        }

        public void UpdateState(BattleMap battleMap)
        {
            ClearSites();
            MapVersion++;
            foreach (CaptureSiteComponent view in battleMap.SiteViews)
            {
                IReadOnlyList<SiteFacilityType> facilities = _data.GetAllowedFacilities(view.Kind);
                CaptureSiteModel model = new CaptureSiteModel(
                    captureDuration: view.CaptureDuration, captureSpeedPerNetShip: _data.CaptureSpeedPerNetShip, relations: _playerRoster, startingOwner: view.StartingOwner,
                    facilityType: facilities.Count > 0 ? facilities[0] : SiteFacilityType.None);
                CaptureSite site = new CaptureSite(model: model, view: view, data: _data, localPlayer: _localPlayer,
                    kind: view.Kind, pointId: view.PointId);
                _sites.Add(site);
                site.Captured += HandleSiteCaptured;
                site.Lost += HandleSiteLost;
                site.StatusChanged += HandleStatusChanged;
                Transform source = view.transform;
                _areaSources.Add(source);
                // The dock's capture range is far wider than its hull; only the hull blocks building and snaps orders.
                float footprintRadius = view.Kind switch
                {
                    CaptureSiteKind.Satellite => _mapSettings.SatelliteFootprintRadius,
                    CaptureSiteKind.Dock => view.HullRadius,
                    _ => site.Radius
                };
                _areaWriter.Register(BattleAreaLayer.StructureExclusion, PlayerId.None, source, footprintRadius);
                float orderRadius = view.Kind == CaptureSiteKind.Satellite ? SATELLITE_ORDER_RADIUS : footprintRadius;
                _areaWriter.Register(BattleAreaLayer.OrderSnap, PlayerId.None, source, orderRadius);
                site.ConstructionCompleted += HandleConstructionCompleted;
                Vector3 center = default;
                float radius = 0f;
                _strengthSampler.Add(position => PlanarGeometry.ContainsCircle(position, center, radius), () =>
                {
                    center = site.Center;
                    radius = site.CaptureRadius;
                });
            }
            SitesChanged?.Invoke();
        }

        public void LateDispose()
        {
            ClearSites();
            _battleMap.RemoveObserver(this);
            _buildSelection.Detach();
            _commandHandlers.UnregisterSiteConstruction();
        }

        private void ClearSites()
        {
            _buildSelection.ClearSelection();
            foreach (Transform source in _areaSources)
            {
                _areaWriter.Unregister(BattleAreaLayer.StructureExclusion, source);
                _areaWriter.Unregister(BattleAreaLayer.OrderSnap, source);
            }
            _areaSources.Clear();
            foreach (CaptureSite site in _sites)
            {
                site.Captured -= HandleSiteCaptured;
                site.Lost -= HandleSiteLost;
                site.StatusChanged -= HandleStatusChanged;
                site.ConstructionCompleted -= HandleConstructionCompleted;
            }

            _sites.Clear();
            _siteAreas.Clear();
            _hostilityFilters.Clear();
            _strengthSampler.Clear();
        }

        /// <summary>Online client: capture progress comes from the host; sites only render.</summary>
        public void FollowHost() => _followsHost = true;

        /// <summary>
        /// Online client: a host snapshot moved <paramref name="site"/> from the given previous values; raises the
        /// events the host raised, so announcements play. The host's payer is not replicated: the site owner stands in.
        /// </summary>
        public void ReplayHostChange(CaptureSite site, PlayerId previousOwner, CaptureSiteState previousState,
            SiteFacilityType previousType)
        {
            // A site without facilities is only ever neutralized, never destroyed.
            if (previousOwner != PlayerId.None && site.Owner == PlayerId.None && previousType != SiteFacilityType.None)
                SiteLost?.Invoke(previousOwner, previousType);
            if (site.Owner != PlayerId.None && site.Owner != previousOwner)
                SiteCaptured?.Invoke(previousOwner, site.Owner, site.FacilityType);
            if (site.State == CaptureSiteState.Constructing && previousState != CaptureSiteState.Constructing)
                ConstructionStarted?.Invoke(site.Owner, site.FacilityType);
            if (site.State == CaptureSiteState.Operational && previousState != CaptureSiteState.Operational)
                ConstructionCompleted?.Invoke(site.Owner, site.FacilityType);

            CaptureSiteStatusTransition transition;
            if (site.State == CaptureSiteState.Operational &&
                (previousState != CaptureSiteState.Operational || previousOwner != site.Owner))
                transition = CaptureSiteStatusTransition.Built;
            else if (site.Owner != previousOwner && site.Owner != PlayerId.None)
                transition = CaptureSiteStatusTransition.Captured;
            else if (site.Owner != previousOwner)
                transition = previousState is CaptureSiteState.Constructing or CaptureSiteState.Operational
                    ? CaptureSiteStatusTransition.Destroyed : CaptureSiteStatusTransition.OwnershipLost;
            else if (site.State == CaptureSiteState.Constructing && previousState != CaptureSiteState.Constructing)
                transition = CaptureSiteStatusTransition.ConstructionStarted;
            else
                return;
            StatusChanged?.Invoke(new CaptureSiteStatusChange(site, site.FacilityPosition, previousOwner, site.Owner, transition));
        }

        public void Tick()
        {
            float deltaTime = Time.deltaTime;
            if (!_followsHost) _strengthSampler.Tick(deltaTime);

            for (int i = 0; i < _sites.Count; i++)
            {
                CaptureSite site = _sites[i];
                if (!_followsHost)
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    using (CaptureMarker.Auto())
#endif
                    site.TickCapture(deltaTime, _strengthSampler[i]);
                }

                bool isVisible;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (VisibilityMarker.Auto())
#endif
                isVisible = _visionService.IsVisible(_localPlayer.Id, site.Center);
                if (isVisible)
                {
                    // Out of vision the ring keeps its last seen owner.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    using (RenderMarker.Auto())
#endif
                    site.Render();
                }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (VisibilityMarker.Auto())
#endif
                site.SetVisibility(isVisible);
            }
            _buildSelection.ClearIfUnselectable();
        }

        private void HandleSiteCaptured(PlayerId previousOwner, PlayerId owner, SiteFacilityType type) =>
            SiteCaptured?.Invoke(previousOwner, owner, type);

        private void HandleSiteLost(PlayerId owner, SiteFacilityType type) => SiteLost?.Invoke(owner, type);

        private void HandleStatusChanged(CaptureSiteStatusChange change)
        {
            if (change.PreviousOwner != change.Owner)
            {
                // Site index matches the AI objective ids (`site:{i}`); the point groups sites of one zone.
                int index = _sites.FindIndex(site => ReferenceEquals(site, change.Site));
                AiTelemetryLog.RecordZoneOwner(change.Owner, $"site:{index};point={change.Site.PointId}",
                    change.PreviousOwner, change.Owner, change.Site.Kind.ToString());
            }
            StatusChanged?.Invoke(change);
        }

        private void HandleConstructionCompleted(PlayerId owner, SiteFacilityType type) =>
            ConstructionCompleted?.Invoke(owner, type);

        public bool TryStartConstruction(int siteIndex, PlayerId owner, SiteFacilityType type)
        {
            CaptureSite site = _sites[siteIndex];
            return site.Owner == owner && !HasHostileUnits(site, owner) && TryStartConstruction(site, type, owner);
        }

        public bool TryStartAlliedConstruction(int siteIndex, PlayerId payer, SiteFacilityType facilityType) =>
            TryStartConstruction(_sites[siteIndex], facilityType, payer);

        private bool TryStartConstruction(CaptureSite site, SiteFacilityType facilityType, PlayerId payer)
        {
            if (!site.CanStartConstruction || !_playerRoster.IsAllied(site.Owner, payer) ||
                !_data.CanBuild(site.Kind, facilityType) || !GetBuilder(payer).TrySpend(site.GetCost(facilityType).Price))
            {
                return false;
            }

            _buildSelection.ClearIfSelected(site);
            site.StartConstruction(facilityType);
            ConstructionStarted?.Invoke(payer, facilityType);
            site.SetFacility(GetBuilder(site.Owner).Build(facilityType, site.FacilityPosition,
                site.ReleaseFacility, site.SetConstructionProgress));
            return true;
        }

        public (float Friendly, float Hostile) GetTeamStrengths(ICaptureSite site, PlayerId owner)
        {
            for (int i = 0; i < _sites.Count; i++)
                if (ReferenceEquals(_sites[i], site)) return _strengthSampler.GetTeamStrengths(i, owner);
            throw new ArgumentException("Capture site is not registered.", nameof(site));
        }

        public bool OwnsDock(PlayerId player)
        {
            foreach (CaptureSite site in _sites)
            {
                if (site.Kind == CaptureSiteKind.Dock && site.Owner == player)
                {
                    return true;
                }
            }

            return false;
        }

        public bool HasHostileUnits(ICaptureSite site, PlayerId owner)
        {
            foreach (IShipEntity ship in _shipService.Ships)
            {
                if (_playerRoster.IsHostile(owner, ship.Owner) && site.Contains(ship.WorldPosition))
                {
                    return true;
                }
            }

            if (!_siteAreas.TryGetValue(site, out Func<Vector3, bool> contains))
            {
                contains = CreateSiteArea(site);
                _siteAreas.Add(site, contains);
            }
            if (!_hostilityFilters.TryGetValue(owner, out Predicate<PlayerId> isHostile))
            {
                isHostile = CreateHostilityFilter(owner);
                _hostilityFilters.Add(owner, isHostile);
            }
            return _squadronRegistry.HasSquadronInside(contains, isHostile);
        }

        private static Func<Vector3, bool> CreateSiteArea(ICaptureSite site) => position => site.Contains(position);

        private Predicate<PlayerId> CreateHostilityFilter(PlayerId owner) =>
            squadronOwner => _playerRoster.IsHostile(owner, squadronOwner);

        private ISiteFacilityBuilder GetBuilder(PlayerId owner)
        {
            return _playerRegistry.GetSiteBuilder(owner);
        }
    }
}
