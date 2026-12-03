using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Ui.Hud.ShipSelection
{
    public interface IShipIconProvider
    {
        Sprite GetShipIcon(ShipType shipType);

        Sprite GetSquadronIcon(SquadronType squadronType);
    }
}
