using System;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Saves;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class SaveMigrationStepsTests
    {
        [Test]
        public void Steps_RunByOrder_NotByRegistration()
        {
            var steps = new SaveMigrationSteps(new ISaveMigrationStep[]
            {
                new AddSlotStep(2, TestAbilities.BOOST_WEAPON_POWER), new AddSlotStep(1, TestAbilities.BOOST_SHIELD_POWER)
            });

            AbilitySlotSave[] slots = steps.MigrateAbilities(UnitTypeId.FromShipId(0), Array.Empty<AbilitySlotSave>());

            Assert.That(slots.Select(slot => slot.Id),
                Is.EqualTo(new[] { TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_WEAPON_POWER }));
        }

        [Test]
        public void WithoutSteps_ASaveStaysAsItIs()
        {
            var steps = new SaveMigrationSteps(Array.Empty<ISaveMigrationStep>());
            var slots = new[] { AbilitySlotSave.Ready(TestAbilities.BOOST_SHIELD_POWER) };

            Assert.That(steps.MigrateAbilities(UnitTypeId.FromShipId(0), slots), Is.SameAs(slots));
            Assert.That(steps.TryMigrateHangar(null, null, 0, out _), Is.False);
            Assert.That(steps.TryGetShipSeller(default(FactionType), default(ShipType), out _), Is.False);
        }

        private sealed class AddSlotStep : ISaveMigrationStep
        {
            private readonly ShipAbilityId _ability;

            public AddSlotStep(int order, ShipAbilityId ability)
            {
                Order = order;
                _ability = ability;
            }

            public int Order { get; }

            public AbilitySlotSave[] MigrateAbilities(UnitTypeId unit, AbilitySlotSave[] slots) =>
                slots.Append(AbilitySlotSave.Ready(_ability)).ToArray();
        }
    }
}
