using System;
using UnityEngine;
using EmpireAtWar.Battle.Abilities;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    public sealed class AbilitySlotSave
    {
        [SerializeField] private ShipAbilityId id;
        [SerializeField] private ShipAbilityState state;
        [SerializeField] private float timeLeft;

        public ShipAbilityId Id => id;
        public ShipAbilityState State => state;
        public float TimeLeft => timeLeft;

        public static AbilitySlotSave Ready(ShipAbilityId abilityId) =>
            new AbilitySlotSave { id = abilityId, state = ShipAbilityState.Ready };

        public AbilitySlotSave WithId(ShipAbilityId abilityId) =>
            new AbilitySlotSave { id = abilityId, state = state, timeLeft = timeLeft };

        /// <summary>
        /// An active ability is saved as recovering for its remaining time plus the full recovery delay;
        /// its running effect is not saved.
        /// </summary>
        public static AbilitySlotSave From(ShipAbilitySlot slot) => slot.State == ShipAbilityState.Active
            ? new AbilitySlotSave
            {
                id = slot.Id, state = ShipAbilityState.Recovering,
                timeLeft = (slot.RunningAbility is IShipAbilityRemainingTime timed
                    ? timed.RemainingTime : slot.TimeLeft) + slot.Definition.RecoveryDelay
            }
            : new AbilitySlotSave { id = slot.Id, state = slot.State, timeLeft = slot.TimeLeft };
    }
}
