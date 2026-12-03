using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Services.ShipAbilities;

namespace EmpireAtWar.Ui.Hud.ShipSelection
{
    public sealed class ShipUiEntry
    {
        public IReadOnlyList<ShipAbilitySlot> AbilitySlots { get; }
        public IHealthModelObserver Health { get; }
        public IEntity Entity { get; }

        public ShipUiEntry(IReadOnlyList<ShipAbilitySlot> abilitySlots,
            IHealthModelObserver health, IEntity entity)
        {
            AbilitySlots = abilitySlots;
            Health = health;
            Entity = entity;
        }
    }
}
