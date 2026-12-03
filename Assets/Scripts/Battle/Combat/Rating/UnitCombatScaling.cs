using System.Collections.Generic;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>How damage to a unit scales its rated offense and shield regeneration.</summary>
    public static class UnitCombatScaling
    {
        /// <summary>A unit that lost its shield generator regenerates nothing.</summary>
        public static float GetShieldRegen(UnitCombatProfile profile, IHealthModelObserver health) =>
            health.IsLostShieldGenerator ? 0f : profile.ShieldRegen;

        /// <summary>Destroyed hardpoints (ship systems, squadron fighters) stop firing.</summary>
        public static float GetOffenseScale(IHealthModelObserver health)
        {
            IReadOnlyList<IReadOnlyHardPointModel> hardPoints = health.HardPointModels;
            if (hardPoints.Count == 0)
            {
                return 1f;
            }

            // Indexed: foreach over the interface boxes an enumerator per call (~250 calls/frame).
            int alive = 0;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                if (!hardPoints[i].IsDestroyed)
                {
                    alive++;
                }
            }

            return (float)alive / hardPoints.Count;
        }
    }
}
