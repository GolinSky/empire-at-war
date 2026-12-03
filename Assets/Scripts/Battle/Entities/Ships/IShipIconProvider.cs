using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IShipIconProvider
    {
        Sprite GetShipIcon(ShipType shipType);

        Sprite GetSquadronIcon(SquadronType squadronType);
    }
}
