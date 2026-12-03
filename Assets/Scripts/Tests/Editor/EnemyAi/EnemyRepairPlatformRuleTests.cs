using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Entities.EnemyFaction.Models;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyRepairPlatformRuleTests
    {
        [Test]
        public void OnlyTheXq6RepairPlatformIsARepairPlatform()
        {
            Assert.That(EnemyRepairPlatformRule.IsRepairPlatform(DefendPlatformType.Xq6Repair), Is.True);
            Assert.That(EnemyRepairPlatformRule.IsRepairPlatform(DefendPlatformType.Xq6), Is.False);
            Assert.That(EnemyRepairPlatformRule.IsRepairPlatform(DefendPlatformType.GolanIII), Is.False);
        }

        [Test]
        public void ARepairPlatformIsNeverTheFirstPlatform()
        {
            Assert.That(EnemyRepairPlatformRule.CanAdd(0, 0), Is.False);
        }

        // 2026-11-29 F2: the first armed platform already gets a repairer.
        [Test]
        public void TheFirstArmedPlatformSupportsARepairPlatform()
        {
            Assert.That(EnemyRepairPlatformRule.CanAdd(1, 0), Is.True);
            Assert.That(EnemyRepairPlatformRule.CanAdd(1, 1), Is.False);
        }

        [Test]
        public void EachStartedGroupOfArmedPlatformsSupportsOneRepairPlatform()
        {
            int group = EnemyRepairPlatformRule.ARMED_PLATFORMS_PER_REPAIR_PLATFORM;
            Assert.That(EnemyRepairPlatformRule.CanAdd(group, 1), Is.False);
            Assert.That(EnemyRepairPlatformRule.CanAdd(group + 1, 1), Is.True);
            Assert.That(EnemyRepairPlatformRule.CanAdd(2 * group, 2), Is.False);
        }
    }
}
