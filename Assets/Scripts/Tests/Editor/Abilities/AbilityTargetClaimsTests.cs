using EmpireAtWar.Entities.Ship.Abilities;
using EmpireAtWar.Services.ShipAbilities;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Abilities")]
    public sealed class AbilityTargetClaimsTests
    {
        private const long CASTER = 1;
        private const long OTHER_CASTER = 2;
        private const long TARGET = 10;
        private AbilityTargetClaims _claims;
        private ShipAbilitySlot _tractor;
        private ShipAbilitySlot _otherTractor;
        private ShipAbilitySlot _laser;

        [SetUp]
        public void SetUp()
        {
            _claims = new AbilityTargetClaims();
            _tractor = new ShipAbilitySlot(null, new ShipAbilityDefinition(), ShipAbilityId.TractorBeam);
            _otherTractor = new ShipAbilitySlot(null, new ShipAbilityDefinition(), ShipAbilityId.TractorBeam);
            _laser = new ShipAbilitySlot(null, new ShipAbilityDefinition(), ShipAbilityId.XystonSuperlaser);
        }

        [Test]
        public void Reservation_BlocksTheSameAbilityOfAnotherCasterOnly()
        {
            _claims.Reserve(_tractor, CASTER, TARGET, 0f, now: 0f, expiresAt: 1f);

            Assert.That(_claims.IsTaken(TARGET, _otherTractor, 0.5f), Is.True);
            Assert.That(_claims.IsTaken(TARGET, _tractor, 0.5f), Is.False, "A caster never blocks itself.");
            Assert.That(_claims.IsTaken(TARGET, _laser, 0.5f), Is.False, "Another ability is another system.");
            Assert.That(_claims.IsTaken(TARGET + 1, _otherTractor, 0.5f), Is.False);
        }

        [Test]
        public void Reservation_Expires()
        {
            _claims.Reserve(_tractor, CASTER, TARGET, 5f, now: 0f, expiresAt: 1f);

            Assert.That(_claims.IsTaken(TARGET, _otherTractor, 1f), Is.False);
            Assert.That(_claims.ClaimedDamage(TARGET, _otherTractor, 1f), Is.Zero);
        }

        [Test]
        public void NewReservation_ReplacesTheSlotsOldTarget()
        {
            _claims.Reserve(_tractor, CASTER, TARGET, 0f, now: 0f, expiresAt: 1f);
            _claims.Reserve(_tractor, CASTER, TARGET + 1, 0f, now: 0f, expiresAt: 1f);

            Assert.That(_claims.IsTaken(TARGET, _otherTractor, 0.5f), Is.False);
            Assert.That(_claims.IsTaken(TARGET + 1, _otherTractor, 0.5f), Is.True);
        }

        [Test]
        public void ClaimedDamage_SumsTheOtherCasters()
        {
            _claims.Reserve(_tractor, CASTER, TARGET, 3f, now: 0f, expiresAt: 1f);
            _claims.Reserve(_otherTractor, OTHER_CASTER, TARGET, 4f, now: 0f, expiresAt: 1f);

            Assert.That(_claims.ClaimedDamage(TARGET, _laser, 0.5f), Is.EqualTo(7f));
            Assert.That(_claims.ClaimedDamage(TARGET, _tractor, 0.5f), Is.EqualTo(4f));
        }

        [TestCase(CASTER)]
        [TestCase(TARGET)]
        public void RemovedEntity_DropsItsClaimsAndTheClaimsOnIt(long removedId)
        {
            _claims.Reserve(_tractor, CASTER, TARGET, 0f, now: 0f, expiresAt: 1f);

            _claims.ReleaseEntity(removedId);

            Assert.That(_claims.IsTaken(TARGET, _otherTractor, 0.5f), Is.False);
        }

        [Test]
        public void RunningClaim_CountsOnlyWhileItsSlotIsActive()
        {
            _claims.Claim(_tractor, CASTER, TARGET, 0f);

            Assert.That(_tractor.State, Is.EqualTo(ShipAbilityState.Ready));
            Assert.That(_claims.IsTaken(TARGET, _otherTractor, 0f), Is.False);
        }
    }
}
