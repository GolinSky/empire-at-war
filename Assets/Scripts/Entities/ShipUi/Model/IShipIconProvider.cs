using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Models.ShipUi
{
    public interface IShipIconProvider
    {
        Sprite GetShipIcon(ShipType shipType);

        Sprite GetSquadronIcon(SquadronType squadronType);
    }
}
