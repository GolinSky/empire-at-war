using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>One unit's view of <see cref="IFocusFireSlots"/>: its own claim and whether a target has room for it.</summary>
    public interface IFocusFireClaim
    {
        bool HasSlot(IEntity target);

        /// <summary>Holds <paramref name="target"/> when a slot is free; otherwise the unit attacks it without a slot.</summary>
        bool TryClaim(IEntity target);

        void Release();

        /// <summary>
        /// User 2026-12-07: the unit's every pick follows the slots (attack-move facing, replacement after a kill), not
        /// only its attack orders. True for AI-controlled units; a human's attack-move is unchanged.
        /// </summary>
        bool AppliesToEveryPick => false;
    }
}
