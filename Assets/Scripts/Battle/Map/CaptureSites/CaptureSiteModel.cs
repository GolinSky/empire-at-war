using System;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// Neutral → Owned → Constructing → Operational; the owner picks the facility when construction starts
    /// and losing the facility returns the site to Neutral.
    /// A facility locks the site from the start of construction until it is destroyed.
    /// A site with <see cref="SiteFacilityType.None"/> builds nothing, so it stays capturable forever.
    /// </summary>
    public sealed class CaptureSiteModel : Model
    {
        private readonly CaptureControl _capture;

        public event Action<PlayerId, PlayerId, SiteFacilityType> Captured;
        public event Action<PlayerId, SiteFacilityType> Lost;

        public PlayerId Owner => _capture.Owner;
        public CaptureSiteState State { get; private set; } = CaptureSiteState.Neutral;
        public PlayerId CapturingPlayer => _capture.CapturingPlayer;
        public PlayerId ContestingFirst => IsCapturable ? _capture.ContestingFirst : PlayerId.None;
        public PlayerId ContestingSecond => IsCapturable ? _capture.ContestingSecond : PlayerId.None;
        public float CaptureProgress => _capture.CaptureProgress;
        public SiteFacilityType FacilityType { get; private set; }
        public float ConstructionProgress { get; private set; }
        public bool IsContested => IsCapturable && _capture.IsContested;
        public bool IsCapturable => State is CaptureSiteState.Neutral or CaptureSiteState.Owned;
        public bool CanStartConstruction => State == CaptureSiteState.Owned && FacilityType != SiteFacilityType.None;

        public CaptureSiteModel(IPlayerRelations relations, float captureDuration, float captureSpeedPerNetShip,
            PlayerId startingOwner = default, SiteFacilityType facilityType = SiteFacilityType.Mining)
        {
            FacilityType = facilityType;
            _capture = new CaptureControl(relations, startingOwner, captureDuration, captureSpeedPerNetShip);
            State = startingOwner == PlayerId.None ? CaptureSiteState.Neutral : CaptureSiteState.Owned;
        }

        public bool TickCapture(float deltaTime, CaptureStrength tally)
        {
            PlayerId previousOwner = Owner;
            if (!IsCapturable) _capture.ResetCapture();
            if (!_capture.Tick(deltaTime, tally, IsCapturable)) return false;
            State = Owner == PlayerId.None ? CaptureSiteState.Neutral : CaptureSiteState.Owned;
            ConstructionProgress = 0f;
            if (Owner != PlayerId.None) Captured?.Invoke(previousOwner, Owner, FacilityType);
            return true;
        }

        public void StartConstruction(SiteFacilityType facilityType)
        {
            FacilityType = facilityType;
            _capture.ResetCapture();
            ConstructionProgress = 0f;
            State = CaptureSiteState.Constructing;
        }

        /// <returns>True on the frame the construction completes.</returns>
        public bool SetConstructionProgress(float progress)
        {
            if (State != CaptureSiteState.Constructing)
            {
                return false;
            }

            ConstructionProgress = progress;
            if (ConstructionProgress < 1f)
            {
                return false;
            }

            ConstructionProgress = 1f;
            State = CaptureSiteState.Operational;
            return true;
        }

        /// <summary>Loads a saved site; contested flags are recomputed on the next capture tick.</summary>
        public void Restore(PlayerId owner, CaptureSiteState state, PlayerId capturingPlayer, float captureProgress,
            SiteFacilityType facilityType, float constructionProgress)
        {
            _capture.Restore(owner, capturingPlayer, captureProgress, false);
            State = state;
            FacilityType = facilityType;
            ConstructionProgress = constructionProgress;
        }

        public void ReleaseFacility()
        {
            PlayerId previousOwner = Owner;
            _capture.Release();
            State = CaptureSiteState.Neutral;
            ConstructionProgress = 0f;
            if (previousOwner != PlayerId.None) Lost?.Invoke(previousOwner, FacilityType);
        }

    }
}
