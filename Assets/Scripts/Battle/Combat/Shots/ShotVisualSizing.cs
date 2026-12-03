using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>Sizes shot visuals: pooled stock per weapon and impact size per target.</summary>
    internal static class ShotVisualSizing
    {
        private const float MIN_IMPACT_SIZE = 0.75f;
        private const float STRIKECRAFT_IMPACT_SCALE = 0.3f;

        /// <summary>One salvo plus every further salvo fired while the slowest shot is still flying; sizes visual stock.</summary>
        internal static int ExpectedShotsInFlight(WeaponProfile profile) => ExpectedShotsInFlight(profile, 1f, 1f);

        internal static int ExpectedShotsInFlight(WeaponProfile profile, float reloadMultiplier, float intervalMultiplier)
        {
            // A lease lasts until the visual ends: flight plus trail fade or beam hold.
            float flightSeconds = (profile.ProjectileSpeed > 0f ? profile.Range / profile.ProjectileSpeed : 0f) +
                                  profile.ShotPrefab.PostImpactSeconds;
            float cycle = Mathf.Max(profile.Reload * reloadMultiplier,
                (profile.ShotsPerSalvo - 1) * profile.ShotInterval * intervalMultiplier);
            int salvos = 1 + Mathf.CeilToInt(flightSeconds / Mathf.Max(cycle, 0.01f));
            return profile.ShotsPerSalvo * salvos;
        }

        internal static float GetImpactSize(WeaponProfile profile, ShipClass targetClass)
        {
            float size = Mathf.Max(profile.Size.x, MIN_IMPACT_SIZE);
            return targetClass.IsStrikecraft() ? size * STRIKECRAFT_IMPACT_SCALE : size;
        }
    }
}
