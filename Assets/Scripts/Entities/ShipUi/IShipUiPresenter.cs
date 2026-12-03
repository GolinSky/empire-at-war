using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Entities.ShipUi;
using EmpireAtWar.Services.ShipAbilities;

namespace EmpireAtWar.Entities.ShipUi
{
    public interface IShipUiPresenter
    {
        void CloseSelection();

        void TapSelectedShipIcon();

        void SelectShip(long entityId);

        void SelectShipGroup(ShipType shipType);

        void SelectSquadronGroup(SquadronType squadronType);

        void PressAbility(ShipAbilityId id);
    }
}
