using UnityEngine;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSite
    {
        CaptureSiteKind Kind { get; }
        int PointId { get; }
        PlayerId Owner { get; }
        CaptureSiteState State { get; }
        SiteFacilityType FacilityType { get; }
        float CaptureProgress { get; }
        float ConstructionProgress { get; }
        Vector3 Center { get; }
        Vector3 FacilityPosition { get; }
        /// <summary>The local team sees the site right now.</summary>
        bool IsRevealed { get; }
        /// <summary>The local team has seen or owned the site; until then nothing shows where it is.</summary>
        bool IsDiscovered { get; }
        bool IsOperational { get; }

        float PointerHitDistance(Ray ray);

        bool Contains(Vector3 position, float clearance = 0f);
    }
}
