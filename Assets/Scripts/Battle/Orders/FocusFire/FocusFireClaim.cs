using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Orders
{
    public sealed class FocusFireClaim : IFocusFireClaim
    {
        private readonly IFocusFireSlots _slots;
        private readonly IEntityLocator _locator;
        private readonly IPlayerRoster _roster;
        private readonly long _entityId;
        private bool? _isAi;

        public FocusFireClaim(IFocusFireSlots slots, IEntityLocator locator, IPlayerRoster roster, long entityId)
        {
            _slots = slots;
            _locator = locator;
            _roster = roster;
            _entityId = entityId;
        }

        private IEntity Self => _locator.GetEntity(_entityId);

        public bool HasSlot(IEntity target) => _slots.HasSlotFor(Self, target);

        public bool TryClaim(IEntity target) => _slots.TryClaim(Self, target);

        public void Release() => _slots.Release(_entityId);

        // The owner never changes: read once.
        public bool AppliesToEveryPick => _isAi ??= _roster.Get(Self.Owner).IsAi;
    }
}
