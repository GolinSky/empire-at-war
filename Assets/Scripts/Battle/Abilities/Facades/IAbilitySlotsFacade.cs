using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>Read-only view of a unit's ability slots, for code that lists or saves them but never casts.</summary>
    public interface IAbilitySlotsFacade : IEntityFacade
    {
        IReadOnlyList<ShipAbilitySlot> Slots { get; }
        /// <summary>Stable id that stays readable after the entity has left the locator (despawn, teardown).</summary>
        long EntityId { get; }
    }
}
