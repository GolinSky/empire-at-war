using EmpireAtWar.Battle.Players;
using System;
using System.Collections.Generic;
using DG.Tweening;
using EmpireAtWar.Core;
using EmpireAtWar.Ui.Base;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using EmpireAtWar.Ui.Base.Tooltip;

namespace EmpireAtWar.Ui.Hud.Map
{
    public class MiniMapUi : BaseUi, IPointerDownHandler, IDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private const float HIGHLIGHT_DURATION = 0.3f;
        private const float HIGHLIGHT_MAP_ALPHA = 1f;
        private const float HIGHLIGHT_MARK_ALPHA = 1f;
        private const float FADE_DURATION = 0.3f;
        private const float ORIGIN_MAP_ALPHA = 0.8f;
        private const int MAX_ALERTS = 8;
        private const float SQUADRON_MOVE_REFRESH_SECONDS = 0.1f;
        private static readonly Vector2Int[] BADGE_CELL_OFFSETS =
        {
            Vector2Int.zero, Vector2Int.up, Vector2Int.down, Vector2Int.right, Vector2Int.left,
            new Vector2Int(1, 1), new Vector2Int(-1, 1), new Vector2Int(1, -1), new Vector2Int(-1, -1),
            new Vector2Int(0, 2), new Vector2Int(0, -2), new Vector2Int(2, 0), new Vector2Int(-2, 0),
            new Vector2Int(1, 2), new Vector2Int(-1, 2), new Vector2Int(1, -2), new Vector2Int(-1, -2),
            new Vector2Int(2, 1), new Vector2Int(-2, 1), new Vector2Int(2, -1), new Vector2Int(-2, -1)
        };
        private const float COMBAT_ALERT_SECONDS = 3f;
        private const float COMBAT_DISC_ALPHA = 0.35f;
        private static readonly Color COMBAT_ALERT_COLOR = new Color(232f / 255f, 110f / 255f, 108f / 255f, 0.85f);

        [SerializeField] private RectTransform miniMapRectTransform;
        [SerializeField] private TooltipHoverView tooltipHover;
        [SerializeField] private Transform iconParent;
        [SerializeField] private Image mapImage;
        [SerializeField] private CameraFootprintView cameraFootprintView;
        [SerializeField] private MiniMapObstacleView obstacleView;
        [SerializeField] private MiniMapHazardView hazardView;
        [SerializeField] private MiniMapMoveTargetView moveTargetView;
        [SerializeField] private RawImage fogImage;
        [SerializeField] private MiniMapTargetView targetView;
        [SerializeField] private MiniMapAlertView alertTemplate;
        private readonly List<MiniMapAlertView> _alertViews = new List<MiniMapAlertView>(MAX_ALERTS);
        private readonly List<MarkView> _stationViews = new List<MarkView>();
        private readonly List<MarkView> _squadronViews = new List<MarkView>();
        private readonly MiniMapSquadronLayout _squadronLayout = new MiniMapSquadronLayout();
        private readonly List<(MarkView View, int Cluster)> _squadronAssignments = new List<(MarkView, int)>();
        private readonly List<(MarkView View, bool HasBadge)> _squadronLeaders =
            new List<(MarkView, bool)>();
        private readonly List<MiniMapSquadronBadge> _squadronBadges = new List<MiniMapSquadronBadge>();
        private readonly HashSet<Vector2Int> _badgeCells = new HashSet<Vector2Int>();
        private int _visibleBadgeCount;
        private bool _squadronClustersDirty;
        private bool _squadronClustersUrgent;
        private float _nextSquadronMoveRefresh;
        private readonly Dictionary<MiniMapMarker, MarkView> _markerViews =
            new Dictionary<MiniMapMarker, MarkView>();
        private Vector2Range _mapRange;
        private Tween _markerFade;

        private float _markerAlpha = HIGHLIGHT_MARK_ALPHA;

        private IMiniMapModelObserver _model;
        private IPlayerColors _playerColors;
        private IMiniMapPresenter _presenter;
        private bool _isInitialized;

        public override UiSlot Slot => UiSlot.MiniMap;

        public void SetData(IMiniMapModelObserver model, IPlayerColors playerColors)
        {
            _model = model;
            _playerColors = playerColors;
        }

        public void AssignPresenter(IMiniMapPresenter presenter)
        {
            if (_presenter != null) throw new InvalidOperationException("Minimap presenter is already assigned.");
            _presenter = presenter;
        }
        public TooltipHoverView TooltipHover => tooltipHover;
        public Transform StructureIconParent => alertTemplate.transform.parent;
        private Rect MiniMapRect => miniMapRectTransform.rect;

        public void Initialize()
        {
            if (_isInitialized) return;
            _isInitialized = true;
            _mapRange = _model.MapRange;
            fogImage.enabled = false;
            cameraFootprintView.SetData(_model.CameraMark, _model.MapRange);
            obstacleView.SetData(_model.Obstacles, _model.MapRange);
            hazardView.SetData(_model.Hazards, _model.MapRange);
            foreach (MiniMapMarker marker in _model.Markers)
            {
                AddMarker(marker);
            }
            _model.OnMarkerAdded += AddMarker;
            _model.OnMarkerRemoved += RemoveMarker;
            _model.OnAlertAdded += ShowAlert;
        }

        public void Dispose()
        {
            if (!_isInitialized) return;
            _isInitialized = false;
            _model.OnMarkerAdded -= AddMarker;
            _model.OnMarkerRemoved -= RemoveMarker;
            _model.OnAlertAdded -= ShowAlert;
            if (_markerFade != null) _markerFade.Kill();
            foreach (MarkView view in _markerViews.Values) view.Release();
            // Inactive prefabs may be destroyed without Unity invoking OnDestroy.
            if (this == null) return;
            for (int i = 0; i < _visibleBadgeCount; i++)
            {
                MiniMapSquadronBadge badge = _squadronBadges[i];
                if (badge != null) badge.Hide();
            }
            _visibleBadgeCount = 0;
            mapImage.DOKill();
            cameraFootprintView.DOKill();
            obstacleView.DOKill();
        }

        private void OnDestroy() => Dispose();

        // Markers only redraw when they change, so a resized minimap places them again.
        private void OnRectTransformDimensionsChange()
        {
            foreach (MarkView view in _markerViews.Values)
            {
                view.Refresh();
            }
            if (_squadronViews.Count > 0) InvalidateSquadronClusters(true);
        }

        public void SetFog(Texture mask)
        {
            fogImage.texture = mask;
            fogImage.enabled = true;
        }

        private void AddMarker(MiniMapMarker marker)
        {
            MarkView view = Instantiate(_model.MarkViewPrefab);
            view.SetData(this, _playerColors, iconParent, marker, _model.GetIcon(marker.MarkType));
            if (view.IsStation)
            {
                _stationViews.Add(view);
                InvalidateSquadronClusters(true);
            }
            else if (marker.WorldDiameter > 0f)
            {
                // Zones are known terrain: draw them over the fog layer, but under every other marker.
                view.transform.SetSiblingIndex(fogImage.transform.parent.GetSiblingIndex() + 1);
            }
            else
            {
                PutBelowStations(view.transform);
            }
            tooltipHover.Register(view.TooltipTrigger);
            _markerViews.Add(marker, view);
            view.SetFadeAlpha(_markerAlpha);
            if (marker.MarkType == MarkType.Squadron)
            {
                _squadronViews.Add(view);
                InvalidateSquadronClusters(true);
            }
        }

        private void RemoveMarker(MiniMapMarker marker)
        {
            if (!_markerViews.Remove(marker, out MarkView view))
            {
                return;
            }

            if (view.IsStation)
            {
                _stationViews.Remove(view);
                InvalidateSquadronClusters(true);
            }
            else if (marker.MarkType == MarkType.Squadron)
            {
                _squadronViews.Remove(view);
                InvalidateSquadronClusters(true);
            }
            view.Release();
            // Scene teardown can destroy the view before the marker presenter is disposed.
            if (view != null)
            {
                if (Application.isPlaying) Destroy(view.gameObject);
                else DestroyImmediate(view.gameObject);
            }
        }

        private void PutBelowStations(Transform marker)
        {
            if (_stationViews.Count > 0)
                marker.SetSiblingIndex(_stationViews[0].transform.GetSiblingIndex());
        }

        internal void InvalidateSquadronClusters(bool urgent)
        {
            _squadronClustersDirty = true;
            _squadronClustersUrgent |= urgent;
        }

        internal void RefreshSquadronClusters(float now)
        {
            if (!_squadronClustersDirty || (!_squadronClustersUrgent && now < _nextSquadronMoveRefresh)) return;
            _squadronClustersDirty = false;
            _squadronClustersUrgent = false;
            _nextSquadronMoveRefresh = now + SQUADRON_MOVE_REFRESH_SECONDS;

            _squadronLayout.Clear();
            _squadronAssignments.Clear();
            _squadronLeaders.Clear();
            foreach (MarkView view in _squadronViews)
            {
                if (!view.Marker.Visible) continue;
                int cluster = _squadronLayout.Add(view.Marker.SquadronTeam, view.Position);
                if (cluster == _squadronLeaders.Count) _squadronLeaders.Add((view, false));
                _squadronAssignments.Add((view, cluster));
            }

            _badgeCells.Clear();
            int badgeCount = 0;
            Vector2 size = default;
            for (int cluster = 0; cluster < _squadronLeaders.Count; cluster++)
            {
                int count = _squadronLayout.GetCount(cluster);
                if (count < 2) continue;
                if (size == Vector2.zero)
                {
                    size = _model.SquadronBadgePrefab.Size;
                    ReserveStationBadgeCells(size);
                }

                MarkView leader = _squadronLeaders[cluster].View;
                if (!TryPlaceSquadronBadge(leader.Position, size, out Vector2 position)) continue;
                if (badgeCount == _squadronBadges.Count)
                {
                    MiniMapSquadronBadge created = Instantiate(_model.SquadronBadgePrefab, iconParent, false);
                    PutBelowStations(created.transform);
                    _squadronBadges.Add(created);
                }

                _squadronBadges[badgeCount++].Show(position, leader.IconImage.color, count);
                _squadronLeaders[cluster] = (leader, true);
            }

            foreach (var (view, cluster) in _squadronAssignments)
                view.SetClustered(_squadronLeaders[cluster].HasBadge);

            for (int i = badgeCount; i < _visibleBadgeCount; i++) _squadronBadges[i].Hide();
            _visibleBadgeCount = badgeCount;
        }

        private void ReserveStationBadgeCells(Vector2 size)
        {
            Rect rect = MiniMapRect;
            int columns = Mathf.FloorToInt(rect.width / size.x);
            int rows = Mathf.FloorToInt(rect.height / size.y);
            foreach (MarkView station in _stationViews)
            {
                if (!station.Marker.Visible) continue;
                Vector2 half = station.IconImage.rectTransform.sizeDelta * 0.5f;
                Vector2 min = station.Position - half - rect.min;
                Vector2 max = station.Position + half - rect.min;
                int firstX = Mathf.Max(0, Mathf.FloorToInt(min.x / size.x));
                int endX = Mathf.Min(columns, Mathf.CeilToInt(max.x / size.x));
                int firstY = Mathf.Max(0, Mathf.FloorToInt(min.y / size.y));
                int endY = Mathf.Min(rows, Mathf.CeilToInt(max.y / size.y));
                for (int y = firstY; y < endY; y++)
                {
                    for (int x = firstX; x < endX; x++)
                        _badgeCells.Add(new Vector2Int(x, y));
                }
            }
        }

        private bool TryPlaceSquadronBadge(Vector2 anchor, Vector2 size, out Vector2 position)
        {
            position = default;
            Rect rect = MiniMapRect;
            int columns = Mathf.FloorToInt(rect.width / size.x);
            int rows = Mathf.FloorToInt(rect.height / size.y);
            if (columns == 0 || rows == 0) return false;

            Vector2 local = anchor - rect.min;
            var center = new Vector2Int(
                Mathf.Clamp(Mathf.FloorToInt(local.x / size.x), 0, columns - 1),
                Mathf.Clamp(Mathf.FloorToInt(local.y / size.y), 0, rows - 1));
            // Opposing clusters can share an anchor. Reserve separate nearby badge slots.
            foreach (Vector2Int offset in BADGE_CELL_OFFSETS)
            {
                Vector2Int cell = center + offset;
                if (cell.x < 0 || cell.x >= columns || cell.y < 0 || cell.y >= rows) continue;
                if (!_badgeCells.Add(cell)) continue;
                position = rect.min + new Vector2((cell.x + 0.5f) * size.x, (cell.y + 0.5f) * size.y);
                return true;
            }

            return false;
        }

        // Pooled: at most MAX_ALERTS pings at once; a new one reuses the oldest when all are playing.
        private void ShowAlert(MiniMapAlertType alertType, Vector3 worldPoint)
        {
            MiniMapAlertView view = GetAlertView();
            Vector2 position = GetPosition(worldPoint);
            switch (alertType)
            {
                case MiniMapAlertType.Combat:
                    view.Play(position, COMBAT_ALERT_COLOR, COMBAT_DISC_ALPHA, COMBAT_ALERT_SECONDS);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(alertType), alertType, "Unknown minimap alert.");
            }
        }

        private MiniMapAlertView GetAlertView()
        {
            MiniMapAlertView oldest = null;
            foreach (MiniMapAlertView view in _alertViews)
            {
                if (!view.IsPlaying) return view;
                if (oldest == null || view.Elapsed > oldest.Elapsed) oldest = view;
            }
            if (_alertViews.Count < MAX_ALERTS)
            {
                MiniMapAlertView created = Instantiate(alertTemplate, alertTemplate.transform.parent);
                _alertViews.Add(created);
                return created;
            }
            return oldest;
        }

        public void ShowTarget(Vector3 worldPoint) => targetView.Show(GetPosition(worldPoint));

        public void HideTarget() => targetView.Hide();

        public Vector2 GetPosition(Vector3 worldPos)
        {
            float x = Mathf.InverseLerp(_mapRange.Min.x, _mapRange.Max.x, worldPos.x);
            float y = Mathf.InverseLerp(_mapRange.Min.y, _mapRange.Max.y, worldPos.z);

            Vector2 miniMapPos = new Vector2
            {
                x = Mathf.Lerp(MiniMapRect.xMin, MiniMapRect.xMax, x),
                y = Mathf.Lerp(MiniMapRect.yMin, MiniMapRect.yMax, y),
            };

            return miniMapPos;
        }

        // An icon near the map edge moves inward, so all of it stays inside the frame.
        public Vector2 GetIconPosition(Vector3 worldPos, Vector2 iconSize)
        {
            Rect rect = MiniMapRect;
            Vector2 half = iconSize * 0.5f;
            Vector2 position = GetPosition(worldPos);
            position.x = Mathf.Clamp(position.x, rect.xMin + half.x, rect.xMax - half.x);
            position.y = Mathf.Clamp(position.y, rect.yMin + half.y, rect.yMax - half.y);
            return position;
        }

        public Vector2 WorldToScreenPoint(Vector3 worldPoint) => RectTransformUtility.WorldToScreenPoint(null,
            miniMapRectTransform.TransformPoint(GetPosition(worldPoint)));

        public Vector2 GetSize(float worldDiameter)
        {
            return new Vector2(
                MiniMapRect.width * worldDiameter / (_mapRange.Max.x - _mapRange.Min.x),
                MiniMapRect.height * worldDiameter / (_mapRange.Max.y - _mapRange.Min.y));
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            switch (eventData.button)
            {
                case PointerEventData.InputButton.Left:
                    MoveCamera(eventData);
                    break;
                case PointerEventData.InputButton.Right:
                    OrderMove(eventData);
                    break;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            MoveCamera(eventData);
        }

        private void MoveCamera(PointerEventData eventData)
        {
            if (_model.IsInputBlocked) return;
            if (!TryGetWorldPoint(eventData, out Vector3 worldPoint)) return;

            _presenter.MoveCamera(worldPoint);
        }

        private void OrderMove(PointerEventData eventData)
        {
            if (_model.IsInputBlocked) return;
            if (!TryGetWorldPoint(eventData, out Vector3 worldPoint)) return;

            _presenter.OrderMove(worldPoint);
        }

        public void PlayMoveTarget(Vector3 worldPoint)
        {
            moveTargetView.Play(GetPosition(worldPoint));
        }

        private bool TryGetWorldPoint(PointerEventData eventData, out Vector3 worldPoint)
            => TryGetWorldPoint(eventData.position, eventData.pressEventCamera, out worldPoint);

        public bool TryGetWorldPoint(Vector2 screenPoint, out Vector3 worldPoint)
            => TryGetWorldPoint(screenPoint, null, out worldPoint);

        private bool TryGetWorldPoint(Vector2 screenPoint, UnityEngine.Camera eventCamera, out Vector3 worldPoint)
        {
            worldPoint = default;
            if (!RectTransformUtility.RectangleContainsScreenPoint(miniMapRectTransform, screenPoint, eventCamera))
            {
                return false;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                miniMapRectTransform,
                screenPoint,
                eventCamera,
                out Vector2 localPoint);

            float x = Mathf.InverseLerp(MiniMapRect.xMin, MiniMapRect.xMax, localPoint.x);
            float y = Mathf.InverseLerp(MiniMapRect.yMin, MiniMapRect.yMax, localPoint.y);

            worldPoint = new Vector3
            {
                x = Mathf.Lerp(_mapRange.Min.x, _mapRange.Max.x, x),
                z = Mathf.Lerp(_mapRange.Min.y, _mapRange.Max.y, y)
            };
            return true;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if(_model.IsInputBlocked) return;

            DoFade(HIGHLIGHT_MARK_ALPHA, HIGHLIGHT_DURATION);
            mapImage.DOKill();
            mapImage.DOFade(HIGHLIGHT_MAP_ALPHA, HIGHLIGHT_DURATION).SetLink(gameObject);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            mapImage.DOKill();
            mapImage.DOFade(ORIGIN_MAP_ALPHA, FADE_DURATION).SetLink(gameObject);
            DoFade(ORIGIN_MAP_ALPHA, FADE_DURATION);
        }

        private void DoFade(float alpha, float duration)
        {
            cameraFootprintView.DOKill();
            obstacleView.DOKill();
            cameraFootprintView.DOFade(alpha, duration).SetLink(gameObject);
            obstacleView.DOFade(alpha, duration).SetLink(gameObject);
            if (_markerFade != null) _markerFade.Kill();
            _markerFade = DOTween.To(() => _markerAlpha, UpdateMarkerAlpha, alpha, duration)
                .SetLink(gameObject).OnKill(() => _markerFade = null);
        }

        private void UpdateMarkerAlpha(float alpha)
        {
            _markerAlpha = alpha;
            foreach (MarkView view in _markerViews.Values) view.SetFadeAlpha(alpha);
            for (int i = 0; i < _visibleBadgeCount; i++) _squadronBadges[i].SetAlpha(alpha);
        }
    }
}
