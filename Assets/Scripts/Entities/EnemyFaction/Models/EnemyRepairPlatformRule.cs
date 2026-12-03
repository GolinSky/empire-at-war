using EmpireAtWar.Battle.Entities.DefendPlatforms;

namespace EmpireAtWar.Entities.EnemyFaction.Models
{
    /// <summary>
    /// The unarmed XQ-6 repair platform only supports armed platforms: never the first platform, then one per started
    /// group of <see cref="ARMED_PLATFORMS_PER_REPAIR_PLATFORM"/> armed platforms, so the first armed platform already
    /// gets one (2026-11-29 F2: a Rebel AI with one armed platform never built a repairer). It is placed beside an
    /// armed platform that no own repairer covers yet.
    /// </summary>
    public static class EnemyRepairPlatformRule
    {
        public const int ARMED_PLATFORMS_PER_REPAIR_PLATFORM = 2;

        public static bool IsRepairPlatform(DefendPlatformType type) => type == DefendPlatformType.Xq6Repair;

        public static bool CanAdd(int armedPlatforms, int repairPlatforms) =>
            repairPlatforms < (armedPlatforms + ARMED_PLATFORMS_PER_REPAIR_PLATFORM - 1) /
            ARMED_PLATFORMS_PER_REPAIR_PLATFORM;
    }
}
