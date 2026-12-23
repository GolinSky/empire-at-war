using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Ui.Base.Tooltip;

namespace EmpireAtWar.Ui.Hud.Economy
{
    public interface IProductionPresenter
    {
        /// <summary>Submits the purchase; false when it was rejected (the presenter already played the refusal).</summary>
        bool TryPurchaseUnit(UnitRequest unitRequest);

        bool IsUnitAvailable(FactionData data);
        /// <summary>Unlocked by the current station level, for the tutorial's new-units mark.</summary>
        bool IsUnlockedAtCurrentLevel(FactionData data);
        /// <summary>A ship with squadron bays, which the tutorial prefers as the new unit to build.</summary>
        bool IsCarrier(UnitRequest request);
        bool IsScout(UnitRequest request);
        bool IsUnitLimitReached(UnitRequest request);
        ShipClass GetUnitClass(UnitRequest request);
        int GetUnitSortOrder(UnitRequest request);

        TooltipContent BuildTooltip(UnitRequest request);
    }
}
