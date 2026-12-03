using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Mvc;

namespace EmpireAtWar.Ui.Hud.ShipSelection
{
    public interface IShipUiModelObserver : IModelObserver
    {
        event Action OnSelectionChanged;

        bool HasShips { get; }
        ShipType? SelectedShipType { get; }
        SquadronType? SelectedSquadronType { get; }
        ShipAbilityId? PendingAbilityId { get; }
        bool IsPendingCaster(IEntity entity);
    }
}
