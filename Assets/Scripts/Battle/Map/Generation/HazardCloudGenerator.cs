using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Builds hazard zones.</summary>
    public static class HazardCloudGenerator
    {
        /// <summary>A round zone: one circular lobe with a plain outline, matching the EaW nebula sphere view.</summary>
        public static HazardSpot CreateRound(SpaceHazardData data, Vector3 center, float radius, float cellSize)
        {
            HazardFrame frame = new HazardFrame(center, Vector3.right, false, Vector2.zero);
            HazardLobe[] lobes = { new HazardLobe(center, Vector3.right, radius, radius) };
            return new HazardSpot(data, lobes, frame, 0f, cellSize);
        }
    }
}
