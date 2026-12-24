using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class BomberTorpedoDamageTests
    {
        [TestCase(ShipClass.Capital)]
        [TestCase(ShipClass.BattleCruiser)]
        [TestCase(ShipClass.Dreadnought)]
        public void BomberTorpedo_HitsCapitalClassesHarder(ShipClass target)
        {
            Assert.That(BomberTorpedoDamage.GetMultiplier(ShipClass.Bomber, WeaponTraits.BomberTorpedo, target),
                Is.GreaterThan(1f));
        }

        [Test]
        public void BomberTorpedo_BonusGrowsWithTheShip()
        {
            float capital = BomberTorpedoDamage.GetMultiplier(ShipClass.Bomber, WeaponTraits.BomberTorpedo, ShipClass.Capital);
            float battleCruiser = BomberTorpedoDamage.GetMultiplier(ShipClass.Bomber, WeaponTraits.BomberTorpedo,
                ShipClass.BattleCruiser);
            float dreadnought = BomberTorpedoDamage.GetMultiplier(ShipClass.Bomber, WeaponTraits.BomberTorpedo,
                ShipClass.Dreadnought);

            Assert.That(battleCruiser, Is.GreaterThan(capital));
            Assert.That(dreadnought, Is.GreaterThan(battleCruiser));
        }

        [TestCase(ShipClass.Capital, TestWeaponFamilies.TORPEDO, ShipClass.Dreadnought)]
        [TestCase(ShipClass.Dreadnought, TestWeaponFamilies.TORPEDO, ShipClass.Capital)]
        [TestCase(ShipClass.Fighter, TestWeaponFamilies.FIGHTER_TORPEDO, ShipClass.Capital)]
        [TestCase(ShipClass.Bomber, TestWeaponFamilies.FIGHTER_MISSILE, ShipClass.Capital)]
        [TestCase(ShipClass.Bomber, TestWeaponFamilies.FIGHTER_TORPEDO, ShipClass.Frigate)]
        [TestCase(ShipClass.Bomber, TestWeaponFamilies.FIGHTER_TORPEDO, ShipClass.Structure)]
        public void OnlyBomberSquadronTorpedoesOnCapitalClassesGetTheBonus(ShipClass attacker, WeaponFamily family,
            ShipClass target)
        {
            Assert.That(BomberTorpedoDamage.GetMultiplier(attacker, TestWeaponFamilies.GetTraits(family), target), Is.EqualTo(1f));
        }
    }
}
