using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using DG.Tweening;
using EmpireAtWar.Ui.Base.Tooltip;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Hud.Map
{
    public class MarkView:MonoBehaviour
    {
        private const float STATION_SIZE = 26f;
        private const float TACTICAL_MARKER_SIZE = 24f;
        private const float SHIP_SIZE = 8f;
        private const float PLATFORM_SIZE = 14f;
        private const float TIBANNA_GAS_STATION_SIZE = 12f;
        private const float ZONE_SIZE_SCALE = 0.65f;
        private const float ZONE_ALPHA = 0.65f;
        private static readonly Color CONTESTED_ZONE_COLOR = new Color32(245, 192, 116, 255);
        private const float UNIT_TINT_BOOST = 0.28f;

        private MiniMapUi _miniMapPositionConvector;
        private IPlayerColors _playerColors;

        [SerializeField] private Image iconImage;
        [SerializeField] private RectTransform rectTransform;
        [SerializeField] private TooltipTrigger tooltipTrigger;
        [SerializeField] private Image arrivalRing;
        [SerializeField] private TacticalMarkerSettings tacticalMarkerSettings;
        [SerializeField] private Sprite contestedZoneSprite;
        private MiniMapMarker _marker;
        private Sprite _normalSprite;
        private float _fadeAlpha = 1f;
        private bool _clustered;
        private bool _wasVisible;
        private Vector2 _position;

        public TooltipTrigger TooltipTrigger => tooltipTrigger;

        public Image IconImage => iconImage;
        internal MiniMapMarker Marker => _marker;
        internal bool IsStation => _marker.MarkType is MarkType.PlayerBase or MarkType.EnemyBase;
        internal Vector2 Position => _position;

        public void SetData(
            MiniMapUi miniMapPositionConvector,
            IPlayerColors playerColors,
            Transform parent,
            MiniMapMarker marker,
            Sprite sprite)
        {
            _miniMapPositionConvector = miniMapPositionConvector;
            _playerColors = playerColors;
            rectTransform.SetParent(parent, false);
            _position = rectTransform.anchoredPosition;
            _normalSprite = sprite;
            iconImage.sprite = sprite;
            iconImage.raycastTarget = true;
            _marker = marker;
            _marker.Changed += Refresh;
            tooltipTrigger.SetKey(marker);
            rectTransform.sizeDelta = Vector2.one * (marker.MarkType switch
            {
                MarkType.Ship => SHIP_SIZE,
                MarkType.Squadron => MiniMapSquadronLayout.MARKER_SIZE,
                MarkType.PlayerBase or MarkType.EnemyBase => STATION_SIZE,
                MarkType.TacticalLook or MarkType.TacticalAttack or MarkType.TacticalCapture or
                    MarkType.TacticalDefend or MarkType.TacticalRally or MarkType.TacticalRetreat => TACTICAL_MARKER_SIZE,
                MarkType.TibannaGasStation => TIBANNA_GAS_STATION_SIZE,
                _ => PLATFORM_SIZE
            });
            Refresh();
            if (TacticalMarkTypes.TryGetTacticalType(marker.MarkType, out TacticalMarkerType tacticalType))
            {
                arrivalRing.gameObject.SetActive(true);
                arrivalRing.color = tacticalMarkerSettings.GetColor(tacticalType);
                arrivalRing.rectTransform.localScale = Vector3.one;
                arrivalRing.rectTransform.DOScale(2.4f, 0.6f).SetLink(gameObject);
                arrivalRing.DOFade(0f, 0.6f).SetLink(gameObject).OnComplete(() => arrivalRing.gameObject.SetActive(false));
            }
        }

        public void Release()
        {
            if (iconImage != null) iconImage.DOKill();
            if (arrivalRing != null)
            {
                arrivalRing.DOKill();
                arrivalRing.rectTransform.DOKill();
                arrivalRing.gameObject.SetActive(false);
            }
            if (_marker != null) _marker.Changed -= Refresh;
        }

        // Also covers scene teardown, which can destroy the view before its marker is removed.
        private void OnDestroy()
        {
            if (_marker != null)
            {
                _marker.Changed -= Refresh;
            }
        }

        internal void SetClustered(bool clustered)
        {
            if (_clustered == clustered) return;
            _clustered = clustered;
            if (!clustered) rectTransform.anchoredPosition = _position;
            iconImage.enabled = _marker.Visible && !_clustered;
        }

        internal void SetFadeAlpha(float alpha)
        {
            _fadeAlpha = alpha;
            Color color = iconImage.color;
            color.a = FadeAlpha;
            iconImage.color = color;
        }

        private float FadeAlpha => _marker.MarkType == MarkType.ReinforcementZone && !_marker.IsContested
            ? _fadeAlpha * ZONE_ALPHA : _fadeAlpha;

        public void Refresh()
        {
            var worldPosition = new Vector3(_marker.X, 0f, _marker.Z);
            // Zones show a real area, so they keep their true center and the frame mask clips them.
            Vector2 position = _marker.WorldDiameter > 0f
                ? _miniMapPositionConvector.GetPosition(worldPosition)
                : _miniMapPositionConvector.GetIconPosition(worldPosition, rectTransform.sizeDelta);
            bool moved = _position != position;
            bool visibilityChanged = _wasVisible != _marker.Visible;
            if (moved)
            {
                _position = position;
                if (!_clustered) rectTransform.anchoredPosition = position;
            }
            _wasVisible = _marker.Visible;
            if (_marker.WorldDiameter > 0f)
            {
                rectTransform.sizeDelta = _miniMapPositionConvector.GetSize(_marker.WorldDiameter) * ZONE_SIZE_SCALE;
            }

            Color color = TacticalMarkTypes.IsTactical(_marker.MarkType)
                ? Color.white : _playerColors.GetColor(_marker.Owner);
            if (_marker.MarkType is MarkType.PlayerBase or MarkType.EnemyBase or MarkType.Ship or MarkType.Squadron
                or MarkType.DefendPlatform or MarkType.MiningFacility or MarkType.TibannaGasStation)
            {
                color.r = Mathf.Min(1f, color.r + UNIT_TINT_BOOST);
                color.g = Mathf.Min(1f, color.g + UNIT_TINT_BOOST);
                color.b = Mathf.Min(1f, color.b + UNIT_TINT_BOOST);
            }
            if (_marker.MarkType == MarkType.ReinforcementZone)
            {
                iconImage.sprite = _marker.IsContested ? contestedZoneSprite : _normalSprite;
                if (_marker.IsContested) color = CONTESTED_ZONE_COLOR;
            }
            color.a = FadeAlpha;
            iconImage.color = color;
            iconImage.enabled = _marker.Visible && !_clustered;
            if (_marker.MarkType == MarkType.Squadron && (visibilityChanged || (moved && _wasVisible)))
                _miniMapPositionConvector.InvalidateSquadronClusters(visibilityChanged);
            else if (IsStation && (visibilityChanged || (moved && _wasVisible)))
                _miniMapPositionConvector.InvalidateSquadronClusters(true);
        }
    }
}
