using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Tests.Selection;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyShipTargetCommitmentTests
    {
        [Test]
        public void RetargetReason_NamesWhyAStrikeShipChangesTarget()
        {
            var previous = new SelectionInputTests.FakeEntity(null, TestPlayers.Human, 1);
            var target = new SelectionInputTests.FakeEntity(null, TestPlayers.Human, 2);

            Assert.That(EnemyShipTargetCommitment.GetRetargetReason(null, target, keepTargets: true),
                Is.EqualTo(EnemyRetargetReason.New), "No target before.");
            Assert.That(EnemyShipTargetCommitment.GetRetargetReason(target, target, keepTargets: false),
                Is.EqualTo(EnemyRetargetReason.Slot), "Same target, new formation slot.");
            Assert.That(EnemyShipTargetCommitment.GetRetargetReason(previous, target, keepTargets: true),
                Is.EqualTo(EnemyRetargetReason.OutOfReach), "A kept live target was dropped.");
            Assert.That(EnemyShipTargetCommitment.GetRetargetReason(previous, target, keepTargets: false),
                Is.EqualTo(EnemyRetargetReason.New), "A state that keeps no targets just picks a new one.");

            previous.Health.Destroy();
            Assert.That(EnemyShipTargetCommitment.GetRetargetReason(previous, target, keepTargets: true),
                Is.EqualTo(EnemyRetargetReason.Dead));
        }
    }
}
