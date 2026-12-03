using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Ui.Hud.ShipSelection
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
