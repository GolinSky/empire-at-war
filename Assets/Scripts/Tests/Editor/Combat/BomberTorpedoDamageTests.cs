using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Entities.Units;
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
            Assert.That(BomberTorpedoDamage.GetMultiplier(ShipClass.Bomber, WeaponFamily.FighterTorpedo, target),
                Is.GreaterThan(1f));
        }

        [Test]
        public void BomberTorpedo_BonusGrowsWithTheShip()
        {
            float capital = BomberTorpedoDamage.GetMultiplier(ShipClass.Bomber, WeaponFamily.FighterTorpedo, ShipClass.Capital);
            float battleCruiser = BomberTorpedoDamage.GetMultiplier(ShipClass.Bomber, WeaponFamily.FighterTorpedo,
                ShipClass.BattleCruiser);
            float dreadnought = BomberTorpedoDamage.GetMultiplier(ShipClass.Bomber, WeaponFamily.FighterTorpedo,
                ShipClass.Dreadnought);

            Assert.That(battleCruiser, Is.GreaterThan(capital));
            Assert.That(dreadnought, Is.GreaterThan(battleCruiser));
        }

        [TestCase(ShipClass.Capital, WeaponFamily.Torpedo, ShipClass.Dreadnought)]
        [TestCase(ShipClass.Dreadnought, WeaponFamily.Torpedo, ShipClass.Capital)]
        [TestCase(ShipClass.Fighter, WeaponFamily.FighterTorpedo, ShipClass.Capital)]
        [TestCase(ShipClass.Bomber, WeaponFamily.FighterMissile, ShipClass.Capital)]
        [TestCase(ShipClass.Bomber, WeaponFamily.FighterTorpedo, ShipClass.Frigate)]
        [TestCase(ShipClass.Bomber, WeaponFamily.FighterTorpedo, ShipClass.Structure)]
        public void OnlyBomberSquadronTorpedoesOnCapitalClassesGetTheBonus(ShipClass attacker, WeaponFamily family,
            ShipClass target)
        {
            Assert.That(BomberTorpedoDamage.GetMultiplier(attacker, family, target), Is.EqualTo(1f));
        }
    }
}
