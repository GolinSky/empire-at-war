using EmpireAtWar.Battle.Players;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Battle.Map
{
    public sealed class CaptureSiteComponent : MonoBehaviour, ICaptureSiteComponent
    {
        [SerializeField] private CaptureRing captureRing;
        [SerializeField] private Transform asteroidRocks;
        [SerializeField] private MeshCollider[] pointerColliders;
        [SerializeField] private MapObstacle[] rockObstacles = Array.Empty<MapObstacle>();
        [SerializeField, Min(0f), Tooltip("Radius of a hull that blocks ships (Merchant Space Dock); 0 = the site has none.")]
        private float hullRadius;
        [SerializeField] private Canvas statusCanvas;
        [SerializeField] private Image progressFill;
        [SerializeField] private TMP_Text statusText;
        private Camera _camera;
        private RectTransform _canvasTransform;
        private (OwnerRelation, CaptureSiteState, string, OwnerRelation, int, int, bool) _statusKey;
        private bool _hasStatus;
        private bool _hasFacility;
        private bool _isVisible = true;

        private CaptureSiteSettings _settings;
        [SerializeField, Range(0.05f, 0.6f), Tooltip("Panel height as a fraction of the screen height.")]
        private float screenHeightFraction = 0.24f;

        public CaptureSiteKind Kind { get; private set; }
        public PlayerId StartingOwner { get; private set; }
        public int PointId { get; private set; } = -1;

        public void Configure(CaptureSiteKind kind, PlayerId owner, int pointId = -1)
        {
            Kind = kind;
            StartingOwner = owner;
            PointId = pointId;
        }

        public void ConfigureSettings(CaptureSiteSettings settings) => _settings = settings;

        public Vector3 Center => transform.position;
        public float Radius => _settings.Radius * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z));
        public float CaptureDuration => _settings.CaptureDuration;
        public Vector3 FacilityPosition => Center + Vector3.up * _settings.FacilityHeightOffset;
        public IReadOnlyList<MapObstacle> RockObstacles => rockObstacles;
        public float HullRadius => hullRadius;

        public float PointerHitDistance(Ray ray)
        {
            float nearest = float.PositiveInfinity;
            foreach (MeshCollider collider in pointerColliders)
            {
                if (collider.gameObject.activeInHierarchy && collider.Raycast(ray, out RaycastHit hit, nearest))
                    nearest = hit.distance;
            }
            return nearest;
        }

        private void Awake()
        {
            statusCanvas.gameObject.SetActive(false);
            captureRing.SetVisibility(false);
            _camera = Camera.main;
            _canvasTransform = (RectTransform)statusCanvas.transform;
            statusCanvas.worldCamera = _camera;
        }

        private void LateUpdate()
        {
            if (!statusCanvas.gameObject.activeSelf)
            {
                return;
            }

            // Billboard at a constant screen size so the panel stays readable at every zoom level.
            Transform cameraTransform = _camera.transform;
            _canvasTransform.rotation = cameraTransform.rotation;
            float distance = Vector3.Distance(cameraTransform.position, _canvasTransform.position);
            float viewHeight = 2f * distance * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float worldScale = viewHeight * screenHeightFraction / _canvasTransform.rect.height;
            _canvasTransform.localScale = Vector3.one * (worldScale / transform.lossyScale.y);
        }

        public void Render(
            OwnerRelation owner,
            CaptureSiteState state,
            SiteFacilityType facilityType,
            string facilityName,
            OwnerRelation capturer,
            float captureProgress,
            float constructionProgress,
            bool isContested,
            OwnerRelation contestingFirst = OwnerRelation.Neutral,
            OwnerRelation contestingSecond = OwnerRelation.Neutral)
        {
            bool hidden = state is CaptureSiteState.Constructing or CaptureSiteState.Operational;
            // The own empty site blinks as a reminder to build; a site without facilities has nothing to remind of.
            bool blink = state == CaptureSiteState.Owned && owner == OwnerRelation.Own &&
                facilityType != SiteFacilityType.None && capturer == OwnerRelation.Neutral && !isContested;
            captureRing.Render(owner, isContested, blink, hidden, capturer, contestingFirst, contestingSecond);

            bool isConstructing = state == CaptureSiteState.Constructing;
            _hasFacility = hidden;
            ApplyModelVisibility();

            bool isCapturing = capturer != OwnerRelation.Neutral;
            float displayedProgress = isCapturing ? captureProgress
                : isConstructing ? constructionProgress
                : owner == OwnerRelation.Neutral ? 0f
                : 1f;
            // Sprite-free Images display progress through their rect width.
            progressFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(displayedProgress), 1f);
            Color progressColor = captureRing.GetColor(isCapturing ? capturer : owner, isContested);
            progressColor.a = 0.95f;
            progressFill.color = progressColor;

            // The label rebuilds only when a shown value changes: formatting it every frame allocated per site.
            var statusKey = (owner, state, facilityName, capturer, Mathf.RoundToInt(Mathf.Clamp01(captureProgress) * 100f),
                Mathf.RoundToInt(Mathf.Clamp01(constructionProgress) * 100f), isContested);
            if (_hasStatus && statusKey.Equals(_statusKey)) return;
            _statusKey = statusKey;
            _hasStatus = true;
            statusText.text = GetStatus(owner, state, facilityName, capturer,
                captureProgress, constructionProgress, isContested);
        }

        public void SetVisibility(bool isVisible, bool showStatus)
        {
            captureRing.SetVisibility(isVisible);
            statusCanvas.gameObject.SetActive(false);
            if (_isVisible == isVisible)
            {
                return;
            }

            _isVisible = isVisible;
            ApplyModelVisibility();
        }

        private void ApplyModelVisibility() => asteroidRocks.gameObject.SetActive(_isVisible && !_hasFacility);

        private static string GetStatus(
            OwnerRelation owner,
            CaptureSiteState state,
            string facilityName,
            OwnerRelation capturer,
            float captureProgress,
            float constructionProgress,
            bool isContested)
        {
            if (isContested)
            {
                return "CONTESTED";
            }

            if (capturer != OwnerRelation.Neutral)
            {
                int capturePercent = Mathf.RoundToInt(Mathf.Clamp01(captureProgress) * 100f);
                return capturer switch
                {
                    OwnerRelation.Own => $"CAPTURING {capturePercent}%",
                    OwnerRelation.Ally => $"ALLY CAPTURE {capturePercent}%",
                    _ => $"ENEMY CAPTURE {capturePercent}%"
                };
            }

            string ownerLabel = owner switch
            {
                OwnerRelation.Own => "ALLIED",
                OwnerRelation.Ally => "ALLY",
                _ => "ENEMY"
            };
            return state switch
            {
                CaptureSiteState.Constructing =>
                    $"{(owner == OwnerRelation.Own ? "BUILDING" : ownerLabel)} {facilityName} " +
                    $"{Mathf.RoundToInt(Mathf.Clamp01(constructionProgress) * 100f)}%",
                CaptureSiteState.Operational => $"{ownerLabel} {facilityName}",
                CaptureSiteState.Owned => facilityName.Length > 0 && (owner == OwnerRelation.Own || owner == OwnerRelation.Ally)
                    ? $"{ownerLabel} SITE - SELECT TO BUILD" : $"{ownerLabel} SITE",
                _ => "NEUTRAL SITE"
            };
        }
    }
}
