using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSiteComponent
    {

        Vector3 Center { get; }
        float Radius { get; }
        float CaptureDuration { get; }
        Vector3 FacilityPosition { get; }

        float PointerHitDistance(Ray ray);

        void Render(
            OwnerRelation owner,
            CaptureSiteState state,
            SiteFacilityType facilityType,
            string facilityName,
            OwnerRelation capturer,
            float captureProgress,
            float constructionProgress,
            bool isContested,
            OwnerRelation contestingFirst = OwnerRelation.Neutral,
            OwnerRelation contestingSecond = OwnerRelation.Neutral);

        void SetVisibility(bool isVisible, bool showStatus);

        /// <summary>Draws the empty site's model (rocks or satellite base); a built facility always replaces it.</summary>
        void SetModelVisible(bool isVisible);
    }
}
