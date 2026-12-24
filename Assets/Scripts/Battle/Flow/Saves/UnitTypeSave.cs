using System;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    [Serializable]
    public sealed class UnitTypeSave
    {
        [SerializeField] private bool isShip;
        [SerializeField] private int shipType;
        [SerializeField] private int squadronType;

        public UnitTypeId UnitType => isShip ? UnitTypeId.FromShipId(shipType) : UnitTypeId.FromSquadronId(squadronType);

        public static UnitTypeSave From(UnitTypeId unit) => new UnitTypeSave
        {
            isShip = unit.IsShip,
            shipType = unit.IsShip ? unit.Id : 0,
            squadronType = unit.IsSquadron ? unit.Id : 0
        };
    }
}
