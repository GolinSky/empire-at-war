using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>How close a tactical marker request must be to count as the same place.</summary>
    public static class AllyAiMarkerRange
    {
        public const float REQUEST_RADIUS = 1000f;

        public static bool Near(Vector3 first, Vector3 second)
        {
            first.y = second.y;
            return (first - second).sqrMagnitude <= REQUEST_RADIUS * REQUEST_RADIUS;
        }
    }
}
