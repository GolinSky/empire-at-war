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
                new AddSlotStep(2, ShipAbilityId.BoostWeaponPower), new AddSlotStep(1, ShipAbilityId.BoostShieldPower)
            });

            AbilitySlotSave[] slots = steps.MigrateAbilities(UnitTypeId.FromShipId(0), Array.Empty<AbilitySlotSave>());

            Assert.That(slots.Select(slot => slot.Id),
                Is.EqualTo(new[] { ShipAbilityId.BoostShieldPower, ShipAbilityId.BoostWeaponPower }));
        }

        [Test]
        public void WithoutSteps_ASaveStaysAsItIs()
        {
            var steps = new SaveMigrationSteps(Array.Empty<ISaveMigrationStep>());
            var slots = new[] { AbilitySlotSave.Ready(ShipAbilityId.BoostShieldPower) };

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
