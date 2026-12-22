using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Ui.Base;
using UnityEngine;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.Shared;
using Utilities.ScriptUtils.Time;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Ui.Hud.Map
{
    public class MiniMapUiController : UiController,
        IInitializable, ILateTickable, ILateDisposable,
        ISkirmishUiRoute, IObserver<BattleMap>, IMiniMapPresenter, IMiniMapInputObserver, IMiniMapTargetMarker
    {
        public void ShowTarget(Vector3 worldPoint) => _miniMapView.ShowTarget(worldPoint);

        public void HideTarget() => _miniMapView.HideTarget();

        public event System.Action CameraMoved;
        public event System.Action MoveOrdered;

        public Vector2 WorldToScreenPoint(Vector3 worldPoint) => _miniMapView.WorldToScreenPoint(worldPoint);

        public bool TryGetWorldPoint(Vector2 screenPoint, out Vector3 worldPoint)
        {
            worldPoint = default;
            return _miniMapView != null && _miniMapView.IsVisible &&
                   _miniMapView.TryGetWorldPoint(screenPoint, out worldPoint);
        }

        private readonly ICameraService _cameraService;
        private readonly IInputLock _inputLock;
        private readonly ISkirmishRouteNavigation _routeNavigation;
        private readonly IPlayerOrderInputHandler _orderInput;
        private readonly IBattleAreaService _battleAreas;
        private readonly INotifier<BattleMap> _battleMap;
        private readonly IReadOnlyList<IMiniMapOverlaySource> _overlaySources;
        private MiniMapUi _miniMapView;
        public MiniMapUi View => _miniMapView;
        private readonly IPlayerColors _playerColors;
        private readonly PlayerDisplayNames _playerNames;

        private readonly MiniMapData _model;
        private readonly TimerPoolService _timerPoolService;
        private CustomCoroutine _unblockCoroutine;
        private readonly TooltipRequests _tooltips;
        private TooltipHoverSubscription _tooltipHover;

        private bool _hasMap;

        public MiniMapUiController(
            INotifier<BattleMap> battleMap,
            ICameraService cameraService,
            IInputLock inputLock,
            IUiService uiService,
            IUiCancelRouter cancelRouter,
            ISkirmishRouteNavigation routeNavigation,
            IPlayerOrderInputHandler orderInput,
            ITooltipService tooltipService,
            IReadOnlyList<IMiniMapOverlaySource> overlaySources,
            MiniMapData model,
            IPlayerColors playerColors,
            TimerPoolService timerPoolService, IBattleAreaService battleAreas, PlayerDisplayNames playerNames) : base(uiService, cancelRouter)
        {
            _battleMap = battleMap;
            _overlaySources = overlaySources;
            _cameraService = cameraService;
            _tooltips = new TooltipRequests(tooltipService);
            _model = model;
            _playerColors = playerColors;
            _playerNames = playerNames;
            _inputLock = inputLock;
            _timerPoolService = timerPoolService;
            _routeNavigation = routeNavigation;
            _orderInput = orderInput;
            _battleAreas = battleAreas;
        }

        public void Initialize()
        {
            _inputLock.LockChanged += UpdateBlockState;
            _battleMap.AddObserver(this);
        }

        public void LateDispose()
        {
            _inputLock.LockChanged -= UpdateBlockState;
            _battleMap.RemoveObserver(this);
            if (_tooltipHover != null) _tooltipHover.Dispose();
            if (!ReferenceEquals(_miniMapView, null)) _miniMapView.Dispose();
            if (_unblockCoroutine != null)
            {
                _unblockCoroutine.Release();
                _unblockCoroutine = null;
            }
            _tooltips.HideAll();
            _routeNavigation.UnregisterRoute(
                SkirmishUiRoutePosition.MiniMap,
                this);
        }

        public void UpdateState(BattleMap battleMap)
        {
            MapLayout layout = battleMap.Layout;
            _model.MapRange = layout.SizeRange;
            foreach (var hazard in layout.Hazards)
                _model.AddHazard(new MiniMapHazard(hazard));
            // Obstacles are spawned and scaled this frame; auto sync is off, so collider bounds are stale until synced.
            Physics.SyncTransforms();
            // A site's own hull stays off the minimap: it would show the dock before anyone scouted it.
            var siteHulls = new HashSet<MapObstacle>(battleMap.SiteViews.SelectMany(site => site.RockObstacles));
            foreach (MapObstacle obstacleSource in battleMap.Obstacles)
            {
                if (siteHulls.Contains(obstacleSource)) continue;
                Bounds bounds = obstacleSource.WorldBounds;
                _model.AddObstacle(new MiniMapObstacle(
                    bounds.center.x,
                    bounds.center.z,
                    bounds.extents.x,
                    bounds.extents.z));
            }

            _hasMap = true;
            LateTick();
            // The view reads the map once when created, so the route opens only now.
            _routeNavigation.RegisterRoute(
                SkirmishUiRoutePosition.MiniMap,
                this);
        }

        public void LateTick()
        {
            // The camera mark is clipped to the map, which exists once the battle map loads.
            if (!_hasMap)
            {
                return;
            }

            _model.CameraMark.Clear();
            var footprint = _cameraService.GetGroundFootprint(_model.MapRange.Min, _model.MapRange.Max);
            for (int i = 0; i < footprint.Count; i++)
            {
                Vector3 point = footprint[i];
                _model.CameraMark.AddVertex(point.x, point.z);
            }

            if (_miniMapView != null && _miniMapView.IsVisible)
                _miniMapView.RefreshSquadronClusters(UnityEngine.Time.unscaledTime);
        }

        public void Activate(bool isActive)
        {
            if (_miniMapView == null)
            {
                _miniMapView = CreateUi<MiniMapUi>();
                _miniMapView.AssignPresenter(this);
                _miniMapView.SetData(_model, _playerColors);
                _miniMapView.Initialize();
                _tooltipHover = new TooltipHoverSubscription(
                    _miniMapView.TooltipHover, HandleTooltipHover, _tooltips);
                if (_overlaySources.SingleOrDefault() is IMiniMapOverlaySource overlay)
                {
                    _miniMapView.SetFog(overlay.Mask);
                }
            }

            if (isActive)
            {
                _miniMapView.Show();
            }
            else
            {
                _miniMapView.Hide();
                _tooltips.HideAll();
            }
        }

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source)
        {
            if (key is MiniMapMarker marker)
            {
                _tooltips.Show(source, key, anchor, () => !_model.IsInputBlocked && marker.Visible,
                    () => new TooltipContent(title: marker.MarkType switch
                        {
                            MarkType.PlayerBase => "Friendly base",
                            MarkType.EnemyBase => "Enemy base",
                            MarkType.PlayerMining => "Friendly mine",
                            MarkType.EnemyMining => "Enemy mine",
                            MarkType.DefendPlatform => "Defense platform",
                            MarkType.MiningFacility => "Mining facility",
                            MarkType.ReinforcementZone => marker.IsContested ? "Contested reinforcement zone" : "Reinforcement zone",
                            MarkType.CaptureSite => CaptureSiteLabels.GetTitle(CaptureSiteKind.Mining),
                            MarkType.SatelliteSite => CaptureSiteLabels.GetTitle(CaptureSiteKind.Satellite),
                            MarkType.MerchantDock => CaptureSiteLabels.GetTitle(CaptureSiteKind.Dock),
                            MarkType.TibannaGasStation => "Tibanna Gas Station",
                            _ => TacticalMarkTypes.IsTactical(marker.MarkType)
                                ? $"{marker.MarkType.ToString().Replace("Tactical", "")} marker"
                                : marker.MarkType.ToString()
                        },
                        description: marker.MarkType switch
                        {
                            MarkType.ReinforcementZone => "Check ownership, visibility, and clearance before deploying.",
                            MarkType.CaptureSite or MarkType.SatelliteSite or MarkType.MerchantDock => "Bring ships or squadrons within capture range.",
                            _ => "Click to move the camera here."
                        },
                        status: $"Owner: {(marker.Owner.IsNone ? "Neutral" : _playerNames.Get(marker.Owner))}"));
                return;
            }
            _tooltips.Show(source, key, anchor, () => !_model.IsInputBlocked,
                () => new TooltipContent(title: key.ToString() == "Station" ? "Station" : "Minimap",
                    description: "Click or drag to move the camera. Right-click to issue a move order. Obstacles block move targets."));
        }

        public void MoveCamera(Vector3 worldPoint)
        {
            if (_inputLock.IsLocked) return;
            _cameraService.MoveTo(worldPoint);
            CameraMoved?.Invoke();
        }

        public void OrderMove(Vector3 worldPoint)
        {
            if (_inputLock.IsLocked) return;
            // Site rocks are valid approach targets; navigation finds a nearby reachable position.
            if (_model.IsObstacleAt(worldPoint) && !_battleAreas.TryGetOrderSnap(worldPoint, out _)) return;
            if (_orderInput.TryIssueMove(worldPoint))
            {
                _miniMapView.PlayMoveTarget(worldPoint);
                MoveOrdered?.Invoke();
            }
        }

        private void UpdateBlockState(bool isBlocked)
        {
            if (_unblockCoroutine != null)
            {
                _unblockCoroutine.Release();
                _unblockCoroutine = null;
            }
            if (!isBlocked)
            {
                // A finished timer returns to the shared pool; drop the handle so it is never released twice.
                _unblockCoroutine = _timerPoolService.Invoke(() =>
                {
                    _unblockCoroutine = null;
                    _model.IsInputBlocked = isBlocked;
                }, 1f);
            }
            else
            {
                _model.IsInputBlocked = isBlocked;
            }
        }
    }
}
